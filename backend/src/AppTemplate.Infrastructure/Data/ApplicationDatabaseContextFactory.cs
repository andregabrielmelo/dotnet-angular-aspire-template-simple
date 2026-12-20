using Microsoft.EntityFrameworkCore.Design;

namespace AppTemplate.Infrastructure.Data;

/// <summary>
/// Builds <see cref="ApplicationDatabaseContext"/> for EF Core's tools (<c>dotnet ef</c>, and a
/// migration bundle), without starting the API: its <c>Program.cs</c> needs settings the tools
/// don't have, such as the JWT key and the Redis connection string. The tools take this factory
/// over the application's service provider. Npgsql and snake_case, as
/// <see cref="InfrastructureServiceExtensions.AddInfrastructureServices"/> configures it, so both
/// build the same model; retrying, because a bundle can start before Postgres accepts
/// connections.
/// </summary>
public class ApplicationDatabaseContextFactory
    : IDesignTimeDbContextFactory<ApplicationDatabaseContext>
{
    /// <summary>
    /// Read when the tools connect; a bundle passes its own (<c>--connection</c>) instead.
    /// </summary>
    private const string ConnectionStringVariable = "ConnectionStrings__apptemplate";

    /// <summary>
    /// For the commands that never connect (<c>migrations add</c>, building a bundle).
    /// </summary>
    private const string PlaceholderConnectionString = "Host=localhost;Database=apptemplate";

    /// <inheritdoc />
    public ApplicationDatabaseContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? PlaceholderConnectionString;

        var options = new DbContextOptionsBuilder<ApplicationDatabaseContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
            .UseSnakeCaseNamingConvention()
            .Options;

        return new ApplicationDatabaseContext(options);
    }
}
