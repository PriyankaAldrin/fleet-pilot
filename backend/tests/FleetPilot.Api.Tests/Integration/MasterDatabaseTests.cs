using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FleetPilot.Api.Tests.Integration;

public class MasterDatabaseTests
{
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)] // visitors are not shown the details
    public async Task Without_a_database_the_site_opens_and_explains(string environment, bool details)
    {
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseEnvironment(environment)
            .UseSetting("Jwt:SigningKey", new string('k', 40))
            .UseSetting("Master:EncryptionKey", new string('e', 40))
            .UseSetting("ConnectionStrings:Master", "Server=YOUR_SQL_SERVER"));
        var http = app.CreateClient();

        var page = await http.GetAsync("/");
        page.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var html = await page.Content.ReadAsStringAsync();
        html.Should().Contain("connect to its database");
        html.Contains("has not been filled in").Should().Be(details);

        var api = await http.GetAsync("/api/v1/vehicles");
        api.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        api.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
    }
}
