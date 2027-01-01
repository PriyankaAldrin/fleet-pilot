using FleetPilot.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace FleetPilot.Api.Platform;

/// <summary>The master database: the list of clients and who can manage them.</summary>
public class PlatformDbContext(DbContextOptions<PlatformDbContext> options) : DbContext(options)
{
    public const string Schema = "panel";

    public DbSet<Client> Clients => Set<Client>();
    public DbSet<PanelUser> PanelUsers => Set<PanelUser>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b) =>
        b.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);
        b.Entity<Client>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(40).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.TimeZone).HasMaxLength(100).IsRequired();
            e.Property(x => x.ConnectionStringEncrypted).HasMaxLength(4000).IsRequired();
            e.Property(x => x.ApiKeyHash).HasMaxLength(64);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.ApiKeyHash).IsUnique().HasFilter("[ApiKeyHash] IS NOT NULL");
        });
        b.Entity<PanelUser>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
        });
    }
}
