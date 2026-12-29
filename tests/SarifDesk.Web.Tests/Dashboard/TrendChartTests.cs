using System.Globalization;
using SarifDesk.Web.Api;
using SarifDesk.Web.Components;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Dashboard;

public sealed class TrendChartTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static TrendPoint MakePoint(int day, int total, int @new, int @fixed, string tool = "scanner") =>
        new(Guid.NewGuid(), new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc), tool, total, @new, @fixed, 0);

    [Fact]
    public void Geometry_Empty_NoPoints()
    {
        var geometry = TrendChartGeometry.From([]);

        Assert.True(geometry.IsEmpty);
        Assert.False(geometry.IsSinglePoint);
        Assert.Empty(geometry.OpenPoints);
        Assert.Empty(geometry.NewPoints);
        Assert.Empty(geometry.FixedPoints);
        Assert.Empty(geometry.YTicks);
    }

    [Fact]
    public void Geometry_SinglePoint_Centered()
    {
        var geometry = TrendChartGeometry.From([MakePoint(1, total: 10, @new: 4, @fixed: 2)]);

        Assert.False(geometry.IsEmpty);
        Assert.True(geometry.IsSinglePoint);
        Assert.NotNull(geometry.OpenDot);
        Assert.NotNull(geometry.NewDot);
        Assert.NotNull(geometry.FixedDot);

        var expectedCenterX = TrendChartGeometry.Left + (TrendChartGeometry.PlotWidth / 2.0);
        Assert.Equal(expectedCenterX, geometry.OpenDot.X);
        Assert.Equal(expectedCenterX, geometry.NewDot.X);
        Assert.Equal(expectedCenterX, geometry.FixedDot.X);
        Assert.Equal(TrendChartGeometry.Top, geometry.OpenDot.Y);
    }

    [Fact]
    public void Geometry_ScalesToMax()
    {
        var geometry = TrendChartGeometry.From(
        [
            MakePoint(1, total: 0, @new: 0, @fixed: 0),
            MakePoint(2, total: 20, @new: 10, @fixed: 5),
        ]);

        Assert.False(geometry.IsEmpty);
        Assert.False(geometry.IsSinglePoint);
        Assert.Equal(20, geometry.MaxY);

        var bottomY = TrendChartGeometry.Fmt(TrendChartGeometry.Top + TrendChartGeometry.PlotHeight);
        var topY = TrendChartGeometry.Fmt(TrendChartGeometry.Top);
        var x0 = TrendChartGeometry.Fmt(TrendChartGeometry.Left);
        var x1 = TrendChartGeometry.Fmt(TrendChartGeometry.Left + TrendChartGeometry.PlotWidth);

        Assert.Equal($"{x0},{bottomY} {x1},{topY}", geometry.OpenPoints);
        Assert.Equal(0, geometry.YTicks[0].Value);
        Assert.Equal(20, geometry.YTicks[^1].Value);
    }

    [Fact]
    public void Geometry_AllZero_DrawsAtBottomWithoutDivideByZero()
    {
        var geometry = TrendChartGeometry.From(
        [
            MakePoint(1, total: 0, @new: 0, @fixed: 0),
            MakePoint(2, total: 0, @new: 0, @fixed: 0),
        ]);

        var bottomY = TrendChartGeometry.Fmt(TrendChartGeometry.Top + TrendChartGeometry.PlotHeight);
        var x0 = TrendChartGeometry.Fmt(TrendChartGeometry.Left);
        var x1 = TrendChartGeometry.Fmt(TrendChartGeometry.Left + TrendChartGeometry.PlotWidth);

        Assert.Equal(0, geometry.MaxY);
        Assert.Equal($"{x0},{bottomY} {x1},{bottomY}", geometry.OpenPoints);
        Assert.Single(geometry.YTicks);
        Assert.Equal(0, geometry.YTicks[0].Value);
    }

    [Fact]
    public void Geometry_GermanCulture_UsesInvariantDecimalPoint()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            var commaDecimalCulture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            commaDecimalCulture.NumberFormat.NumberDecimalSeparator = ",";
            CultureInfo.CurrentCulture = commaDecimalCulture;
            var geometry = TrendChartGeometry.From(
            [
                MakePoint(1, total: 3, @new: 1, @fixed: 0),
                MakePoint(2, total: 7, @new: 2, @fixed: 1),
                MakePoint(3, total: 5, @new: 0, @fixed: 2),
            ]);

            Assert.DoesNotContain(';', geometry.OpenPoints);
            // Comma only separates x,y pairs; decimal points must be '.' not ','
            var pairs = geometry.OpenPoints.Split(' ');
            Assert.Equal(3, pairs.Length);
            foreach (var pair in pairs)
            {
                Assert.Equal(2, pair.Split(',').Length);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void TrendChartGeometry_ThreeTicks_LabelPositionsEqualTickLinesInPercent()
    {
        var geometry = TrendChartGeometry.From([MakePoint(1, total: 4, @new: 1, @fixed: 0)]);

        Assert.Equal(3, geometry.YTicks.Count);
        foreach (var tick in geometry.YTicks)
        {
            var lineY = double.Parse(tick.YText, CultureInfo.InvariantCulture);
            var expectedPercent = $"{TrendChartGeometry.Fmt(lineY / TrendChartGeometry.Height * 100.0)}%";
            Assert.Equal(expectedPercent, tick.YPercentText);
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task TrendChart_RendersSvgWithTitle()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateProjectAsync("trend-proj", "Trend Project");

        var sarif = """
            {
              "version": "2.1.0",
              "$schema": "https://json.schemastore.org/sarif-2.1.0.json",
              "runs": [
                {
                  "tool": { "driver": { "name": "trend-scanner" } },
                  "results": [
                    {
                      "ruleId": "SEC001",
                      "level": "warning",
                      "message": { "text": "Test finding" }
                    }
                  ]
                }
              ]
            }
            """;

        using var apiClient = factory.CreateClientWithKey(key);

        using var ingestResponse = await apiClient.PostAsync(
            "/api/v1/projects/trend-proj/runs",
            new StringContent(sarif, System.Text.Encoding.UTF8, "application/sarif+json"),
            ct);
        ingestResponse.EnsureSuccessStatusCode();

        using var client = factory.CreateClient(new()
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var loginPage = await client.GetAsync("/login", ct);
        var loginHtml = await loginPage.Content.ReadAsStringAsync(ct);
        var tokenMatch = System.Text.RegularExpressions.Regex.Match(
            loginHtml,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(tokenMatch.Success);
        var token = System.Net.WebUtility.HtmlDecode(tokenMatch.Groups[1].Value);

        using var post = new HttpRequestMessage(HttpMethod.Post, "/session/login")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("key", key),
                new KeyValuePair<string, string>("__RequestVerificationToken", token),
            ]),
        };
        if (loginPage.Headers.TryGetValues("Set-Cookie", out var cookies))
        {
            foreach (var c in cookies)
            {
                post.Headers.Add("Cookie", c.Split(';', 2)[0]);
            }
        }

        var loginResponse = await client.SendAsync(post, ct);
        Assert.Equal(System.Net.HttpStatusCode.Redirect, loginResponse.StatusCode);

        var response = await client.GetAsync("/projects/trend-proj", ct);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(ct);

        Assert.Contains("<svg", html, StringComparison.Ordinal);
        Assert.Contains("preserveAspectRatio=\"none\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"trend-y-labels\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"trend-x-labels\"", html, StringComparison.Ordinal);
        // Browsers draw <text> only; a prefixed <svg:text> leaves the axis without numbers.
        Assert.Matches("<text [^>]*>0</text>", html);
        Assert.DoesNotContain("svg:text", html, StringComparison.Ordinal);
        Assert.Contains("role=\"img\"", html, StringComparison.Ordinal);
        Assert.Contains("<title id=\"trend-title\">", html, StringComparison.Ordinal);
        Assert.Contains("Findings trend for trend-scanner", html, StringComparison.Ordinal);
        Assert.DoesNotContain("_chartTool", html, StringComparison.Ordinal);
        Assert.Contains("Trend data table", html, StringComparison.Ordinal);
    }
}
