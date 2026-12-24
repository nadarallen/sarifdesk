using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Cli;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Cli;

[Collection(PostgresGroup.Name)]
[Trait("Category", "Integration")]
public sealed class AdminCommandsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await postgres.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task KeysCreate_PrintsKeyOnce_StoresOnlyHash()
    {
        var (code, output, error) = await RunAsync("keys", "create", "--name", "dev", "--scope", "read,triage");

        Assert.Equal(0, code);
        Assert.Empty(error);
        var printed = Assert.Single(output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.True(ApiKeyFormat.TryParse(printed, out var keyId, out var hash));

        await using var db = postgres.CreateContext();
        var row = await db.ApiKeys.SingleAsync(Ct);
        Assert.Equal(keyId, row.KeyId);
        Assert.True(ApiKeyFormat.Verify(row.SecretSha256, hash));
        Assert.Equal(["read", "triage"], row.Scopes);
        Assert.Equal("dev", row.Name);
    }

    [Fact]
    public async Task KeysList_NeverPrintsSecret()
    {
        var (_, created, _) = await RunAsync("keys", "create", "--name", "dev", "--scope", "ingest");
        var secret = created.Trim()[13..];

        var (code, output, _) = await RunAsync("keys", "list");

        Assert.Equal(0, code);
        Assert.Contains("ingest", output, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, output, StringComparison.Ordinal);
        Assert.DoesNotContain("sdk_", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeysRevoke_KnownThenUnknown_ExitsZeroThenOne()
    {
        var (_, created, _) = await RunAsync("keys", "create", "--name", "dev", "--scope", "read");

        Assert.Equal(0, (await RunAsync("keys", "revoke", created.Split('_')[1])).Code);
        Assert.Equal(1, (await RunAsync("keys", "revoke", "zzzzzzzz")).Code);

        await using var db = postgres.CreateContext();
        Assert.NotNull((await db.ApiKeys.SingleAsync(Ct)).RevokedAt);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("keys")]
    [InlineData("keys", "create")]
    [InlineData("keys", "create", "--name", "x", "--scope", "admin")]
    [InlineData("keys", "create", "--name", "a\tb", "--scope", "read")]
    [InlineData("keys", "create", "--name", "", "--scope", "read")]
    public async Task Run_BadUsage_ExitsTwo(params string[] args)
    {
        var (code, output, error) = await RunAsync(args);

        Assert.Equal(2, code);
        Assert.Empty(output);
        Assert.Contains("usage:", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Migrate_UpToDateDatabase_ExitsZero() => Assert.Equal(0, (await RunAsync("migrate")).Code);

    [Fact]
    public async Task Run_DatabaseUnreachable_ExitsOneWithoutConnectionDetails()
    {
        var (code, _, error) = await RunWithAsync("Host=127.0.0.1;Port=1;Database=x;Username=someone;Timeout=2", "keys", "list");

        Assert.Equal(1, code);
        Assert.DoesNotContain("someone", error, StringComparison.Ordinal);
    }

    private Task<(int Code, string Output, string Error)> RunAsync(params string[] args) =>
        RunWithAsync(postgres.ConnectionString, args);

    private static async Task<(int Code, string Output, string Error)> RunWithAsync(string connectionString, params string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:SarifDesk", connectionString)])
            .Build();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await AdminCommands.RunAsync(args, configuration, TimeProvider.System, output, error);
        return (code, output.ToString(), error.ToString());
    }
}
