using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace ProductStorageAPI.Data;

// Separate context keeps PostgreSQL migrations independent of the local SQL Server history.
public sealed class PostgresDbContext(DbContextOptions<PostgresDbContext> options) : AppDbContext(options);

public static class NilePostgresOptions
{
    public static string ConnectionString(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Set ConnectionStrings__DefaultConnection for PostgreSQL.");

        // Nile rejects DISCARD, which Npgsql normally uses when reusing pooled connections.
        // Close the physical connection instead of reusing unreset session state.
        // Put this in the connection string so EF's cloned migration connections inherit it.
        return new NpgsqlConnectionStringBuilder(connection) { Pooling = false }.ConnectionString;
    }

    public static void Configure(NpgsqlDbContextOptionsBuilder options)
    {
        // Nile connections can stall while loading pg_catalog type metadata.
        // This application uses built-in types only (no custom enums/composites).
        // Apply the same workaround to both migrations and runtime connections.
        options.ConfigureDataSource(source =>
            source.ConfigureTypeLoading(types => types.EnableTypeLoading(false)));
    }
}

public sealed class PostgresDbContextFactory : IDesignTimeDbContextFactory<PostgresDbContext>
{
    public PostgresDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Database=rafio;Username=postgres";
        return new PostgresDbContext(new DbContextOptionsBuilder<PostgresDbContext>()
            .UseNpgsql(NilePostgresOptions.ConnectionString(connection), NilePostgresOptions.Configure).Options);
    }
}
