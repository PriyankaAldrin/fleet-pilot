using FleetPilot.Api.Options;
using FleetPilot.Api.Platform;
using FleetPilot.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FleetPilot.Api.Data;

/// <summary>Prepares the master database. Client databases are only changed from the panel.</summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, bool migrate)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");

        if (migrate)
        {
            logger.LogInformation("Applying master database migrations");
            await db.Database.MigrateAsync();
        }

        if (await db.PanelUsers.AnyAsync()) return;

        var seed = scope.ServiceProvider.GetRequiredService<IOptions<PanelAdminOptions>>().Value;
        if (string.IsNullOrWhiteSpace(seed.Email) || string.IsNullOrWhiteSpace(seed.Password))
        {
            logger.LogWarning("No panel user exists and PanelAdmin:Email / PanelAdmin:Password are not set. Nobody can open the panel yet.");
            return;
        }

        db.PanelUsers.Add(new PanelUser
        {
            Name = seed.Name,
            Email = seed.Email.Trim().ToLowerInvariant(),
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(seed.Password),
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        logger.LogInformation("Created panel user {Email}. Change this password after the first sign in.", seed.Email);
    }
}
