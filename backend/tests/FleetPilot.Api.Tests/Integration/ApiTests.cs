using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FleetPilot.Api.Common;
using FleetPilot.Api.Data;
using FleetPilot.Api.Domain;
using FleetPilot.Api.Dtos;
using FleetPilot.Api.Infrastructure.Storage;
using FleetPilot.Api.Platform;
using FleetPilot.Api.Services;
using FleetPilot.Api.Tests.Support;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FleetPilot.Api.Tests.Integration;

/// <summary>Each connection string is its own shared in-memory SQLite database.</summary>
public sealed class SqliteEngine : IDatabaseEngine
{
    private readonly List<SqliteConnection> _keepAlive = [];

    public void Configure(DbContextOptionsBuilder options, string connectionString, string schema)
    {
        var name = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString).InitialCatalog;
        var sqlite = $"DataSource={name};Mode=Memory;Cache=Shared";
        lock (_keepAlive)
        {
            if (_keepAlive.All(c => c.ConnectionString != sqlite))
            {
                var c = new SqliteConnection(sqlite);
                c.Open();
                _keepAlive.Add(c);
            }
        }
        options.UseSqlite(sqlite);
    }
}

/// <summary>Runs the real HTTP pipeline (auth, policies, validation, multipart) against SQLite, with two clients.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _id = Guid.NewGuid().ToString("N");
    private bool _seeded;

    public string RoyalKey { get; private set; } = "";
    public int RoyalId { get; private set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:SigningKey", "integration-test-signing-key-0123456789");
        builder.UseSetting("Master:EncryptionKey", "integration-test-encryption-key-0123456789");
        builder.UseSetting("ConnectionStrings:Master", $"Server=x;Database=master{_id}");
        builder.UseSetting("RateLimit:LoginsPerMinute", "1000");
        builder.UseSetting("Serilog:WriteTo:1:Name", "Console");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDatabaseEngine>();
            services.AddSingleton<IDatabaseEngine, SqliteEngine>();
            services.RemoveAll<IPhotoStorage>();
            services.AddSingleton<IPhotoStorage, InMemoryPhotoStorage>();
        });
    }

    public async Task SeedAsync()
    {
        if (_seeded) return;
        _seeded = true;
        using var scope = Services.CreateScope();
        var master = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        await master.Database.EnsureCreatedAsync();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        master.PanelUsers.Add(new PanelUser { Name = "Owner", Email = "owner@x.io", PasswordHash = hasher.Hash("Password1") });
        await master.SaveChangesAsync();

        var admin = scope.ServiceProvider.GetRequiredService<ClientAdminService>();
        foreach (var code in new[] { "royal", "city" })
        {
            var client = await admin.SaveAsync(null, new ClientForm
            {
                Name = code, Code = code, Server = "x", Database = code + _id, DbUser = "u", DbPassword = "p",
            }, default);
            await admin.SetUpAsync(client.Id, new FirstAdmin("Root", $"root@{code}.io", "Password1"), default);
            if (code != "royal") continue;
            RoyalId = client.Id;
            RoyalKey = await admin.NewApiKeyAsync(client.Id, default);
        }
    }
}

public class ApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly ApiFactory _factory;

    public ApiTests(ApiFactory factory) => _factory = factory;

    public Task InitializeAsync() => _factory.SeedAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<HttpClient> SignIn(string email, string client = "royal")
    {
        var http = _factory.CreateClient();
        var res = await http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(client, email, "Password1"));
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var auth = await res.Content.ReadFromJsonAsync<AuthResponse>(Json);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return http;
    }

    [Fact]
    public async Task Full_driver_day_through_the_api()
    {
        var admin = await SignIn("root@royal.io");

        // Validation errors come back as 400 problem details.
        var bad = await admin.PostAsJsonAsync("/api/v1/drivers", new CreateDriverRequest("", "not-an-email", null, "short", "", null));
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bad.Content.ReadAsStringAsync()).Should().Contain("errors").And.Contain("email");

        var driverRes = await admin.PostAsJsonAsync("/api/v1/drivers",
            new CreateDriverRequest("Omar K", "omar@x.io", "+971 50 000 0000", "Password1", "DXB-123", new DateOnly(2028, 1, 1)));
        driverRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var vehicleRes = await admin.PostAsJsonAsync("/api/v1/vehicles",
            new CreateVehicleRequest("DXB L 5555", "Mercedes", "S580", 2025, "Black", 12_000));
        vehicleRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var vehicle = await vehicleRes.Content.ReadFromJsonAsync<VehicleDto>(Json);

        var driver = await SignIn("omar@x.io");

        // Drivers cannot use admin endpoints.
        (await driver.GetAsync("/api/v1/drivers")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var available = await driver.GetFromJsonAsync<List<VehicleDto>>("/api/v1/vehicles/available", Json);
        available.Should().Contain(v => v.Id == vehicle!.Id);

        (await driver.GetAsync("/api/v1/shifts/active")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var start = new MultipartFormDataContent
        {
            { new StringContent(Guid.NewGuid().ToString()), "clientId" },
            { new StringContent(vehicle!.Id.ToString()), "vehicleId" },
            { new StringContent("12010"), "startKm" },
            { new StringContent("12010"), "ocrKm" },
            { new StringContent("0.96"), "ocrConfidence" },
            { Jpeg(), "photo", "start.jpg" },
        };
        var startRes = await driver.PostAsync("/api/v1/shifts/start", start);
        startRes.StatusCode.Should().Be(HttpStatusCode.OK, await startRes.Content.ReadAsStringAsync());
        var shift = await startRes.Content.ReadFromJsonAsync<ShiftDto>(Json);

        var photo = await driver.GetAsync(shift!.StartPhotoUrl);
        photo.StatusCode.Should().Be(HttpStatusCode.OK);

        using var end = new MultipartFormDataContent
        {
            { new StringContent("12000"), "endKm" },
            { Jpeg(), "photo", "end.jpg" },
        };
        var lowEnd = await driver.PostAsync($"/api/v1/shifts/{shift.Id}/end", end);
        lowEnd.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        using var end2 = new MultipartFormDataContent
        {
            { new StringContent("12190"), "endKm" },
            { new StringContent("12190"), "ocrKm" },
            { new StringContent("0.93"), "ocrConfidence" },
            { Jpeg(), "photo", "end.jpg" },
        };
        var endRes = await driver.PostAsync($"/api/v1/shifts/{shift.Id}/end", end2);
        endRes.StatusCode.Should().Be(HttpStatusCode.OK, await endRes.Content.ReadAsStringAsync());
        (await endRes.Content.ReadFromJsonAsync<ShiftDto>(Json))!.DistanceKm.Should().Be(180);

        var dashboard = await admin.GetFromJsonAsync<DashboardDto>("/api/v1/dashboard", Json);
        dashboard!.ActiveShifts.Should().Be(0);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var pdf = await admin.GetAsync($"/api/v1/reports/vehicles/{vehicle.Id}?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}&format=pdf");
        pdf.StatusCode.Should().Be(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");

        var audit = await admin.GetFromJsonAsync<JsonElement>("/api/v1/audit-logs", Json);
        audit.GetProperty("totalCount").GetInt32().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task A_client_only_reaches_its_own_data()
    {
        // The same email means nothing at another client.
        var wrong = await _factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("city", "root@royal.io", "Password1"));
        wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var royal = await SignIn("root@royal.io");
        var city = await SignIn("root@city.io", "city");
        (await royal.PostAsJsonAsync("/api/v1/vehicles", new CreateVehicleRequest("ROYAL 1", "BMW", "i7", 2025, null, 1)))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        (await royal.GetStringAsync("/api/v1/vehicles")).Should().Contain("ROYAL 1");
        (await city.GetStringAsync("/api/v1/vehicles")).Should().NotContain("ROYAL 1");
    }

    [Fact]
    public async Task Refresh_finds_the_right_client_and_stops_when_it_is_turned_off()
    {
        var http = _factory.CreateClient();
        var login = await (await http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("CITY ", "root@city.io", "Password1")))
            .Content.ReadFromJsonAsync<AuthResponse>(Json);
        var refreshed = await http.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(login!.RefreshToken));
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK, await refreshed.Content.ReadAsStringAsync());
        var tokens = await refreshed.Content.ReadFromJsonAsync<AuthResponse>(Json);

        using var scope = _factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<ClientAdminService>();
        var cityId = (await admin.ListAsync(default)).Single(c => c.Code == "city").Id;
        await admin.SetActiveAsync(cityId, false, default);
        try
        {
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens!.AccessToken);
            (await http.GetAsync("/api/v1/vehicles")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await http.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(tokens.RefreshToken)))
                .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        finally
        {
            await admin.SetActiveAsync(cityId, true, default);
        }
    }

    [Fact]
    public async Task The_panel_needs_its_own_sign_in()
    {
        var options = new WebApplicationFactoryClientOptions { AllowAutoRedirect = false };
        // The home and API pages are open to everyone.
        (await _factory.CreateClient(options).GetStringAsync("/")).Should().Contain("Manage clients");
        (await _factory.CreateClient(options).GetStringAsync("/help")).Should().Contain("api/v1/dispatch/bookings/cancel");

        var anonymous = await _factory.CreateClient(options).GetAsync("/panel");
        anonymous.StatusCode.Should().Be(HttpStatusCode.Redirect);
        anonymous.Headers.Location!.ToString().Should().Contain("/panel/login");

        // A client's admin is not a panel user.
        var token = (await SignIn("root@royal.io")).DefaultRequestHeaders.Authorization;
        var app = _factory.CreateClient(options);
        app.DefaultRequestHeaders.Authorization = token;
        (await app.GetAsync("/panel")).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task The_saved_connection_is_encrypted_and_keeps_its_password_on_edit()
    {
        using var scope = _factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<ClientAdminService>();
        var client = await admin.GetAsync(_factory.RoyalId, default);
        client.ConnectionStringEncrypted.Should().NotContain("Password");

        var form = admin.ToForm(client);
        form.DbPassword.Should().BeNull();
        form.Name = "Royal Limo";
        var saved = await admin.SaveAsync(client.Id, form, default);
        scope.ServiceProvider.GetRequiredService<IClientDirectory>().ToInfo(saved).ConnectionString.Should().Contain("Password=p");
        saved.TablesReadyAt.Should().NotBeNull();

        form.Code = "city";
        await FluentActions.Awaiting(() => admin.SaveAsync(client.Id, form, default)).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Dispatch_booking_goes_to_the_driver_and_back()
    {
        var admin = await SignIn("root@royal.io");
        (await admin.PostAsJsonAsync("/api/v1/drivers",
            new CreateDriverRequest("Ali", "ali@x.io", null, "Password1", "L1", null, true, "D-7"))).StatusCode.Should().Be(HttpStatusCode.Created);
        var booking = new { reference = "BK/1001", driverCode = "D-7", pickupTime = "2026-03-10T18:30:00", pickupLocation = "DXB Terminal 3" };

        var dispatch = _factory.CreateClient();
        (await dispatch.PostAsJsonAsync("/api/v1/dispatch/bookings", booking)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        dispatch.DefaultRequestHeaders.Add("X-Api-Key", _factory.RoyalKey);
        var pushed = await dispatch.PostAsJsonAsync("/api/v1/dispatch/bookings", booking);
        pushed.StatusCode.Should().Be(HttpStatusCode.OK, await pushed.Content.ReadAsStringAsync());

        var driver = await SignIn("ali@x.io");
        var raw = await driver.GetStringAsync("/api/v1/bookings?open=true");
        raw.Should().Contain("2026-03-10T14:30:00Z"); // 18:30 in Dubai, marked as UTC
        var id = JsonDocument.Parse(raw).RootElement.GetProperty("items")[0].GetProperty("id").GetInt32();
        (await admin.PostAsync($"/api/v1/bookings/{id}/accept", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await driver.PostAsync($"/api/v1/bookings/{id}/accept", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await driver.PostAsync($"/api/v1/bookings/{id}/finish", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await dispatch.GetStringAsync("/api/v1/dispatch/bookings?reference=BK%2F1001")).Should().Contain("\"status\":\"Completed\"");
    }

    [Fact]
    public async Task Anonymous_requests_are_rejected()
    {
        var client = _factory.CreateClient();
        (await client.GetAsync("/api/v1/shifts")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static ByteArrayContent Jpeg()
    {
        var c = new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);
        c.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return c;
    }
}
