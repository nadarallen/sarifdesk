using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Cli;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Cli;

[Collection(PostgresGroup.Name)]
[Trait("Category", "Integration")]
public sealed class SeedDemoTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await postgres.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task SeedDemo_CreatesProjectRunsAndKey()
    {
        var (code, output, error) = await RunAsync("seed-demo");

        Assert.Equal(0, code);
        Assert.Empty(error);
        var printed = Assert.Single(output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.True(ApiKeyFormat.TryParse(printed, out _, out _));

        await using var db = postgres.CreateContext();
        var project = await db.Projects.SingleAsync(p => p.Slug == "demo", Ct);
        var runs = await db.Runs.Where(r => r.ProjectId == project.Id).ToListAsync(Ct);
        Assert.Equal(3, runs.Count);
    }

    [Fact]
    public async Task SeedDemo_SecondRun_NoDuplicates()
    {
        var (firstCode, firstOutput, _) = await RunAsync("seed-demo");
        Assert.Equal(0, firstCode);
        Assert.Contains("sdk_", firstOutput, StringComparison.Ordinal);

        var (secondCode, secondOutput, secondError) = await RunAsync("seed-demo");
        Assert.Equal(0, secondCode);
        Assert.Empty(secondError);
        Assert.Contains("already seeded", secondOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("sdk_", secondOutput, StringComparison.Ordinal);

        var (keyCode, keyOutput, _) = await RunAsync("seed-demo", "--new-key");
        Assert.Equal(0, keyCode);
        Assert.Contains("sdk_", keyOutput, StringComparison.Ordinal);

        await using var db = postgres.CreateContext();
        Assert.Equal(1, await db.Projects.CountAsync(p => p.Slug == "demo", Ct));
        Assert.Equal(3, await db.Runs.CountAsync(Ct));
    }

    private async Task<(int Code, string Output, string Error)> RunAsync(params string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:SarifDesk", postgres.ConnectionString)])
            .Build();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await AdminCommands.RunAsync(args, configuration, TimeProvider.System, output, error);
        return (code, output.ToString(), error.ToString());
    }
}
