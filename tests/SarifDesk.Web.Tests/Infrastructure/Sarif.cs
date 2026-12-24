using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SarifDesk.Web.Tests.Infrastructure;

/// <summary>Fixture loading, small generated logs, and upload helpers.</summary>
public static class Sarif
{
    public static byte[] Fixture(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "sarif", name));

    public static object Run(string tool, IEnumerable<object> results, IEnumerable<object>? rules = null) => new
    {
        tool = new { driver = new { name = tool, rules = rules ?? [] } },
        results,
    };

    public static object Result(string ruleId, string fingerprint, string message = "m", string level = "warning") => new
    {
        ruleId,
        level,
        message = new { text = message },
        fingerprints = new { id = fingerprint },
    };

    public static byte[] Log(params object[] runs) => JsonSerializer.SerializeToUtf8Bytes(new { version = "2.1.0", runs });

    public static byte[] Text(string json) => Encoding.UTF8.GetBytes(json);

    public static async Task<HttpResponseMessage> UploadAsync(
        this HttpClient client, string slug, byte[] body, string query = "", string contentType = "application/sarif+json")
    {
        using var content = new ByteArrayContent(body);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        return await client.PostAsync($"/api/v1/projects/{slug}/runs{query}", content, TestContext.Current.CancellationToken);
    }
}
