using Xunit;

namespace SarifDesk.Web.Tests.Architecture;

/// <summary>
/// Enforces SEC-003 by scanning all source files under <c>src/</c> for banned raw-markup APIs.
/// </summary>
public sealed class BannedApiTests
{
    [Fact]
    public void BannedApis_SrcContainsNoMarkupStringOrHtmlRaw()
    {
        var root = FindRepoRoot();
        var srcDir = Path.Combine(root, "src");
        Assert.True(Directory.Exists(srcDir), $"Expected src directory at {srcDir}");

        var files = Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(srcDir, "*.razor", SearchOption.AllDirectories))
            .ToList();

        Assert.NotEmpty(files);

        var banned = new[] { "MarkupString", "Html.Raw" };
        var violations = new List<string>();

        foreach (var file in files)
        {
            var content = File.ReadAllText(file);
            foreach (var token in banned)
            {
                if (content.Contains(token, StringComparison.Ordinal))
                {
                    violations.Add($"{Path.GetRelativePath(root, file)} contains {token}");
                }
            }
        }

        Assert.Empty(violations);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SarifDesk.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate SarifDesk.slnx from test base directory.");
    }
}
