using Microsoft.EntityFrameworkCore;
using SarifDesk.Data;
using Testcontainers.PostgreSql;
using Xunit;

namespace SarifDesk.Web.Tests.Infrastructure;

/// <summary>One PostgreSQL container per test collection; the schema comes from the real migrations.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public SarifDeskDbContext CreateContext(string? connectionString = null) =>
        new(new DbContextOptionsBuilder<SarifDeskDbContext>()
            .UseNpgsql(connectionString ?? ConnectionString)
            .Options);

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync(TestContext.Current.CancellationToken);
        await using var db = CreateContext();
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public async Task ResetAsync()
    {
        await using var db = CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "TRUNCATE TABLE occurrences, findings, runs, projects, api_keys CASCADE",
            TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class PostgresGroup : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
