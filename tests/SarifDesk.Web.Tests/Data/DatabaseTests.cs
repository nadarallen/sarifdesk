using System.Net;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SarifDesk.Data.Entities;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Data;

[Collection(PostgresGroup.Name)]
[Trait("Category", "Integration")]
public sealed class DatabaseTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await postgres.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Migrations_ApplyToEmptyDatabase_Succeed()
    {
        var connection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Database = "empty_migration" };
        await using var db = postgres.CreateContext(connection.ConnectionString);
        await db.Database.EnsureDeletedAsync(Ct);

        await db.Database.MigrateAsync(Ct);

        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync(Ct));
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
        Assert.Equal(0, await db.Findings.CountAsync(Ct));
        await db.Database.EnsureDeletedAsync(Ct);
    }

    [Fact]
    public async Task Findings_DuplicateFingerprintSameTool_ViolatesUniqueIndex()
    {
        await using var db = postgres.CreateContext();
        var project = NewProject();
        db.Add(project);
        db.AddRange(NewFinding(project.Id), NewFinding(project.Id));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(ex.InnerException).SqlState);
    }

    [Fact]
    public async Task Runs_DuplicateContentHashAndIndex_ViolatesUniqueIndex()
    {
        await using var db = postgres.CreateContext();
        var project = NewProject();
        var key = new ApiKey
        {
            Id = Guid.CreateVersion7(),
            KeyId = "abcdefgh",
            Name = "t",
            SecretSha256 = new byte[32],
        };
        db.AddRange(project, key, NewRun(project.Id, key.Id), NewRun(project.Id, key.Id));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(ex.InnerException).SqlState);
    }

    [Fact]
    public async Task Ready_DatabaseUp_Returns200()
    {
        using var factory = new SarifDeskFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_DatabaseDown_Returns503()
    {
        using var factory = new SarifDeskFactory("Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=2");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync(Ct));
    }

    private static Project NewProject() => new() { Id = Guid.CreateVersion7(), Slug = "demo-shop", Name = "Demo Shop" };

    private static Finding NewFinding(Guid projectId) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        ToolName = "Tool",
        Fingerprint = "v1:same",
        RuleId = "r",
        Title = "t",
        LatestMessage = "m",
    };

    private static Run NewRun(Guid projectId, Guid keyId) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        ToolName = "Tool",
        ContentSha256 = "abc",
        UploadedByKeyId = keyId,
    };
}
