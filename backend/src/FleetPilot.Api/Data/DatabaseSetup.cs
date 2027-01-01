using Microsoft.EntityFrameworkCore;

namespace FleetPilot.Api.Data;

/// <summary>Chooses the database engine. Replaced in tests, which run on SQLite.</summary>
public interface IDatabaseEngine
{
    void Configure(DbContextOptionsBuilder options, string connectionString, string schema);
}

public sealed class SqlServerEngine : IDatabaseEngine
{
    public void Configure(DbContextOptionsBuilder options, string connectionString, string schema) =>
        options.UseSqlServer(connectionString, sql => sql
            .EnableRetryOnFailure()
            // The migration history sits next to our tables so it never mixes with the client's own.
            .MigrationsHistoryTable("__EFMigrationsHistory", schema));
}
