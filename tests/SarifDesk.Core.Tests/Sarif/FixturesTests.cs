using System.Text.Json;
using Xunit;

namespace SarifDesk.Core.Tests.Sarif;

public sealed class FixturesTests
{
    public static TheoryData<string> NonHostileFixtures()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "fixtures", "sarif");
        var data = new TheoryData<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.sarif", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}hostile{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            data.Add(Path.GetRelativePath(root, file));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(NonHostileFixtures))]
    public void Fixtures_AllNonHostile_AreValidJson(string relativePath)
    {
        var fullPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "sarif", relativePath);
        using var stream = File.OpenRead(fullPath);
        using var doc = JsonDocument.Parse(stream);

        Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
        Assert.Equal("2.1.0", doc.RootElement.GetProperty("version").GetString());
    }
}
