using Microsoft.EntityFrameworkCore;
using Npgsql;
using SportTournaments.Infrastructure.Persistence;

namespace SportTournaments.IntegrationTests.Infrastructure;

public sealed class PostgreSqlFixture : IAsyncLifetime
{
    private readonly string _connectionString;

    public string ConnectionString => _connectionString;

    public PostgreSqlFixture()
    {
        _connectionString = Environment.GetEnvironmentVariable(
            "SPORTS_TOURNAMENT_TEST_CONNECTION")
            ?? throw new InvalidOperationException(
                "Environment variable " +
                "'SPORTS_TOURNAMENT_TEST_CONNECTION' is not configured.");
    }

    public async Task InitializeAsync()
    {
        var dbContext = CreateDbContext();

        await using (dbContext.ConfigureAwait(false))
        {
            await dbContext.Database.MigrateAsync().ConfigureAwait(false);
        }
    }

    public Task DisposeAsync()
    {
        return Task.CompletedTask;
    }

    public PlatformDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options;

        return new PlatformDbContext(options);
    }
}

[CollectionDefinition(nameof(PostgreSqlTestGroup))]
public sealed class PostgreSqlTestGroup : ICollectionFixture<PostgreSqlFixture>
{
}
