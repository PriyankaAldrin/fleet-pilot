using System.Text.RegularExpressions;
using FleetPilot.Api.Common;
using FleetPilot.Api.Data;
using FleetPilot.Api.Domain;
using FleetPilot.Api.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace FleetPilot.Api.Platform;

/// <summary>What the panel form collects. A blank password keeps the saved one when editing.</summary>
public sealed class ClientForm
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string TimeZone { get; set; } = "Asia/Dubai";
    public string Server { get; set; } = string.Empty;
    public string Database { get; set; } = string.Empty;
    public string DbUser { get; set; } = string.Empty;
    public string? DbPassword { get; set; }
    public bool TrustServerCertificate { get; set; }
}

public sealed record FirstAdmin(string Name, string Email, string Password);

/// <summary>Everything the panel can do with clients.</summary>
public sealed partial class ClientAdminService(
    PlatformDbContext db,
    ISecretProtector secrets,
    IClientDirectory directory,
    IServiceScopeFactory scopes,
    IPasswordHasher hasher,
    IClock clock)
{
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,38}$")]
    private static partial Regex CodePattern();

    public Task<List<Client>> ListAsync(CancellationToken ct) => db.Clients.AsNoTracking().OrderBy(c => c.Name).ToListAsync(ct);

    public async Task<Client> GetAsync(int id, CancellationToken ct) =>
        await db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw NotFoundException.For("Client", id);

    public ClientForm ToForm(Client c)
    {
        var cs = new SqlConnectionStringBuilder(secrets.Unprotect(c.ConnectionStringEncrypted));
        return new ClientForm
        {
            Name = c.Name,
            Code = c.Code,
            TimeZone = c.TimeZone,
            Server = cs.DataSource,
            Database = cs.InitialCatalog,
            DbUser = cs.UserID,
            TrustServerCertificate = cs.TrustServerCertificate,
        };
    }

    public async Task<Client> SaveAsync(int? id, ClientForm f, CancellationToken ct)
    {
        var code = (f.Code ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(f.Name)) throw new BusinessRuleException("Enter the client's name.");
        if (!CodePattern().IsMatch(code))
            throw new BusinessRuleException("The client code may only have letters, numbers and dashes (2 to 39 characters).");
        if (string.IsNullOrWhiteSpace(f.Server) || string.IsNullOrWhiteSpace(f.Database) || string.IsNullOrWhiteSpace(f.DbUser))
            throw new BusinessRuleException("Enter the SQL Server name, database name and user.");
        try { CompanyTime.Resolve(f.TimeZone); }
        catch (InvalidOperationException ex) { throw new BusinessRuleException(ex.Message); }
        if (await db.Clients.AnyAsync(c => c.Code == code && c.Id != id, ct))
            throw new ConflictException($"The code '{code}' is already used by another client.");

        var client = id is { } existing ? await GetAsync(existing, ct) : new Client { CreatedAt = clock.UtcNow };
        var old = id is null ? null : new SqlConnectionStringBuilder(secrets.Unprotect(client.ConnectionStringEncrypted));
        var password = string.IsNullOrEmpty(f.DbPassword) ? old?.Password : f.DbPassword;
        if (string.IsNullOrEmpty(password)) throw new BusinessRuleException("Enter the database password.");

        var cs = new SqlConnectionStringBuilder
        {
            DataSource = f.Server.Trim(),
            InitialCatalog = f.Database.Trim(),
            UserID = f.DbUser.Trim(),
            Password = password,
            Encrypt = true,
            TrustServerCertificate = f.TrustServerCertificate,
            ConnectTimeout = 15,
        };
        // Pointing a client at another database means its tables have to be checked again.
        if (old is not null && (old.DataSource != cs.DataSource || old.InitialCatalog != cs.InitialCatalog))
            client.TablesReadyAt = null;

        client.Name = f.Name.Trim();
        client.Code = code;
        client.TimeZone = f.TimeZone.Trim();
        client.ConnectionStringEncrypted = secrets.Protect(cs.ConnectionString);
        if (id is null) db.Clients.Add(client);
        await db.SaveChangesAsync(ct);
        return client;
    }

    /// <summary>Opens a connection without changing anything.</summary>
    public async Task TestAsync(int id, CancellationToken ct)
    {
        var info = directory.ToInfo(await GetAsync(id, ct));
        using var scope = ScopeFor(info);
        await ConnectAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), ct);
    }

    /// <summary>
    /// Creates or updates Fleet Pilot's tables in the client's database, in their own "fleetpilot" schema,
    /// and adds the first app admin when there is none. Existing tables are not touched.
    /// </summary>
    public async Task SetUpAsync(int id, FirstAdmin? admin, CancellationToken ct)
    {
        var client = await GetAsync(id, ct);
        using var scope = ScopeFor(directory.ToInfo(client));
        var clientDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Connect first: migrating would otherwise create a missing database, hiding a typo in its name.
        await ConnectAsync(clientDb, ct);
        try
        {
            if (clientDb.Database.IsSqlServer()) await clientDb.Database.MigrateAsync(ct);
            else await clientDb.Database.EnsureCreatedAsync(ct);
        }
        catch (SqlException ex)
        {
            throw new BusinessRuleException($"The tables could not be created: {ex.Message}");
        }

        if (!await clientDb.Users.AnyAsync(u => u.Role == UserRole.Admin && !u.IsDeleted, ct))
        {
            if (admin is null || string.IsNullOrWhiteSpace(admin.Name) || string.IsNullOrWhiteSpace(admin.Email) || !admin.Email.Contains('@'))
                throw new BusinessRuleException("The tables are ready. Now enter a name, email and password for this client's first admin.");
            PasswordRules.Ensure(admin.Password);
            clientDb.Users.Add(new User
            {
                Name = admin.Name.Trim(),
                Email = admin.Email.Trim().ToLowerInvariant(),
                PasswordHash = hasher.Hash(admin.Password),
                Role = UserRole.Admin,
            });
            await clientDb.SaveChangesAsync(ct);
        }

        client.TablesReadyAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Returns the new key. Any earlier key stops working.</summary>
    public async Task<string> NewApiKeyAsync(int id, CancellationToken ct)
    {
        var client = await GetAsync(id, ct);
        var key = ApiKeys.Create();
        client.ApiKeyHash = ApiKeys.Hash(key);
        client.ApiKeyCreatedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task SetActiveAsync(int id, bool active, CancellationToken ct)
    {
        var client = await GetAsync(id, ct);
        client.IsActive = active;
        await db.SaveChangesAsync(ct);
    }

    private IServiceScope ScopeFor(ClientInfo info)
    {
        var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<ICurrentClient>().Use(info);
        return scope;
    }

    private static async Task ConnectAsync(AppDbContext clientDb, CancellationToken ct)
    {
        try
        {
            // Opened directly, so a wrong password fails at once instead of being retried.
            await clientDb.Database.GetDbConnection().OpenAsync(ct);
            await clientDb.Database.GetDbConnection().CloseAsync();
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            throw new BusinessRuleException($"Could not connect to the database: {ex.Message}");
        }
    }
}

public static class PasswordRules
{
    public static void Ensure(string? password)
    {
        if (password is null || password.Length is < 8 or > 72 || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            throw new BusinessRuleException("Passwords need at least 8 characters with a letter and a number.");
    }
}
