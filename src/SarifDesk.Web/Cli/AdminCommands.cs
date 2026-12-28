using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SarifDesk.Core.Keys;
using SarifDesk.Data;
using SarifDesk.Data.Entities;
using SarifDesk.Web.Application;

namespace SarifDesk.Web.Cli;

/// <summary>
/// The <c>migrate</c> and <c>keys</c> admin commands (API_CONTRACTS §5).
/// Exit codes: 0 success, 1 failure, 2 usage error.
/// </summary>
public static class AdminCommands
{
    private const int Success = 0;
    private const int Failure = 1;
    private const int UsageError = 2;

    private const string Usage = """
        usage:
          migrate
          keys create --name <name> --scope <ingest|read|triage>[,...]
          keys list
          keys revoke <keyId>
          seed-demo [--new-key]
        """;

    /// <summary>A first argument that is not a <c>--setting</c> means an admin command, not the web server.</summary>
    public static bool IsAdminInvocation(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Length > 0 && !args[0].StartsWith('-');
    }

    /// <summary>Runs one command using the host's usual configuration sources.</summary>
    public static Task<int> RunAsync(string[] args) =>
        RunAsync(args, WebApplication.CreateBuilder().Configuration, TimeProvider.System, Console.Out, Console.Error);

    /// <summary>Runs one command; output streams and configuration are injected for tests.</summary>
    public static async Task<int> RunAsync(
        string[] args, IConfiguration configuration, TimeProvider time, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        var command = Parse(args);
        if (command is null)
        {
            await error.WriteLineAsync(Usage);
            return UsageError;
        }

        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString(DataServiceCollectionExtensions.ConnectionStringName)))
        {
            await error.WriteLineAsync("error: ConnectionStrings__SarifDesk is not set.");
            return Failure;
        }

        var services = new ServiceCollection()
            .AddSingleton(configuration)
            .AddSingleton(time)
            .AddSarifDeskData()
            .AddScoped<KeyService>()
            .AddScoped<IngestService>();

        try
        {
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            return await command(scope.ServiceProvider, output, error);
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException or InvalidOperationException or ArgumentException)
        {
            // Only the type: exception messages can repeat connection details.
            await error.WriteLineAsync($"error: database operation failed ({ex.GetType().Name}).");
            return Failure;
        }
    }

    private static Func<IServiceProvider, TextWriter, TextWriter, Task<int>>? Parse(string[] args) => args switch
    {
        ["migrate"] => MigrateAsync,
        ["keys", "list"] => ListAsync,
        ["keys", "revoke", var keyId] => (services, _, error) => RevokeAsync(services, keyId, error),
        ["keys", "create", .. var options] => ParseCreate(options),
        ["seed-demo"] => (services, output, error) => SeedDemoAsync(services, newKey: false, output, error),
        ["seed-demo", "--new-key"] => (services, output, error) => SeedDemoAsync(services, newKey: true, output, error),
        _ => null,
    };

    private static Func<IServiceProvider, TextWriter, TextWriter, Task<int>>? ParseCreate(string[] options)
    {
        var (name, rawScopes) = options switch
        {
            ["--name", var n, "--scope", var s] => (n, s),
            ["--scope", var s, "--name", var n] => (n, s),
            _ => (null, null),
        };
        if (!KeyService.IsValidName(name))
        {
            return null;
        }

        KeyScope scopes;
        try
        {
            scopes = KeyScopeExtensions.Parse(rawScopes);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return async (services, output, _) =>
        {
            await output.WriteLineAsync(await services.GetRequiredService<KeyService>().CreateAsync(name, scopes));
            return Success;
        };
    }

    private static async Task<int> MigrateAsync(IServiceProvider services, TextWriter output, TextWriter error)
    {
        await services.GetRequiredService<SarifDeskDbContext>().Database.MigrateAsync();
        await output.WriteLineAsync("Database is up to date.");
        return Success;
    }

    private static async Task<int> ListAsync(IServiceProvider services, TextWriter output, TextWriter error)
    {
        await output.WriteLineAsync("keyId\tname\tscopes\tcreatedAt\tlastUsedAt\trevokedAt");
        foreach (var key in await services.GetRequiredService<KeyService>().ListAsync())
        {
            await output.WriteLineAsync(string.Join('\t',
                key.KeyId, key.Name, string.Join(',', key.Scopes),
                Format(key.CreatedAt), Format(key.LastUsedAt), Format(key.RevokedAt)));
        }

        return Success;
    }

    private static async Task<int> RevokeAsync(IServiceProvider services, string keyId, TextWriter error)
    {
        if (await services.GetRequiredService<KeyService>().RevokeAsync(keyId))
        {
            return Success;
        }

        await error.WriteLineAsync("error: unknown key ID.");
        return Failure;
    }

    private static async Task<int> SeedDemoAsync(
        IServiceProvider services, bool newKey, TextWriter output, TextWriter error)
    {
        var db = services.GetRequiredService<SarifDeskDbContext>();
        var keys = services.GetRequiredService<KeyService>();
        var ingest = services.GetRequiredService<IngestService>();
        var time = services.GetRequiredService<TimeProvider>();

        var project = await db.Projects.SingleOrDefaultAsync(p => p.Slug == "demo");
        if (project is null)
        {
            project = new Project
            {
                Id = Guid.NewGuid(),
                Slug = "demo",
                Name = "Demo Project",
                CreatedAt = time.GetUtcNow(),
            };
            db.Projects.Add(project);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                db.Entry(project).State = EntityState.Detached;
                project = await db.Projects.SingleAsync(p => p.Slug == "demo");
            }
        }

        string[] resourceNames =
        [
            "SarifDesk.Web.demo.run1.sarif",
            "SarifDesk.Web.demo.run2.sarif",
            "SarifDesk.Web.demo.run3.sarif",
        ];

        var existingHashes = await db.Runs
            .Where(r => r.ProjectId == project.Id)
            .Select(r => r.ContentSha256)
            .ToListAsync();

        var existingSet = new HashSet<string>(existingHashes, StringComparer.Ordinal);
        var anyMissing = false;
        var assembly = typeof(AdminCommands).Assembly;

        var ingestKeyId = await db.ApiKeys
            .Where(k => k.Name == "demo-ingest" && k.RevokedAt == null)
            .Select(k => k.Id)
            .FirstOrDefaultAsync();

        for (var i = 0; i < resourceNames.Length; i++)
        {
            await using var stream = assembly.GetManifestResourceStream(resourceNames[i]);
            if (stream is null)
            {
                await error.WriteLineAsync($"error: missing embedded demo fixture '{resourceNames[i]}'.");
                return Failure;
            }

            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            var bytes = ms.ToArray();
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));

            if (existingSet.Contains(hash))
            {
                continue;
            }

            anyMissing = true;
            if (ingestKeyId == Guid.Empty)
            {
                _ = await keys.CreateAsync("demo-ingest", KeyScope.Ingest);
                ingestKeyId = await db.ApiKeys
                    .Where(k => k.Name == "demo-ingest" && k.RevokedAt == null)
                    .Select(k => k.Id)
                    .FirstAsync();
            }

            var commit = $"demo00{i + 1}";
            await ingest.IngestAsync(new IngestRequest(project.Id, bytes, commit, "main", ingestKeyId), CancellationToken.None);
        }

        if (!anyMissing)
        {
            await output.WriteLineAsync("Demo data is already seeded. Run 'seed-demo --new-key' to create a new read key.");
            if (newKey)
            {
                await output.WriteLineAsync(await keys.CreateAsync("demo-read", KeyScope.Read));
            }

            return Success;
        }

        await output.WriteLineAsync(await keys.CreateAsync("demo-read", KeyScope.Read));
        return Success;
    }

    private static string Format(DateTimeOffset? value) =>
        value?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) ?? "-";
}
