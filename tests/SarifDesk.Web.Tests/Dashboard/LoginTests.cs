using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SarifDesk.Core.Keys;
using SarifDesk.Web.Application;
using SarifDesk.Web.Components.Shared;
using SarifDesk.Web.Tests.Infrastructure;
using Xunit;

namespace SarifDesk.Web.Tests.Dashboard;

public sealed partial class LoginTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static WebApplicationFactoryClientOptions HttpsNoRedirect() => new()
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    };

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = AntiforgeryTokenRegex().Match(html);
        Assert.True(match.Success, "Expected antiforgery hidden input in login HTML.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static async Task<(string Token, IEnumerable<string> Cookies)> GetLoginFormAsync(HttpClient client)
    {
        var response = await client.GetAsync("/login", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var token = ExtractAntiforgeryToken(html);
        var cookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];
        return (token, cookies);
    }

    private static HttpRequestMessage BuildLoginPost(
        string key,
        string? token,
        IEnumerable<string> cookies,
        string? returnUrl = null)
    {
        var form = new List<KeyValuePair<string, string>>
        {
            new("key", key),
        };
        if (token is not null)
        {
            form.Add(new("__RequestVerificationToken", token));
        }

        if (returnUrl is not null)
        {
            form.Add(new("returnUrl", returnUrl));
        }

        var request = new HttpRequestMessage(HttpMethod.Post, "/session/login")
        {
            Content = new FormUrlEncodedContent(form),
        };
        foreach (var cookie in cookies)
        {
            var pair = cookie.Split(';', 2)[0];
            request.Headers.Add("Cookie", pair);
        }

        return request;
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Login_ValidReadKey_SetsHttpOnlyStrictCookie()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        using var client = factory.CreateClient(HttpsNoRedirect());

        var (token, cookies) = await GetLoginFormAsync(client);
        using var request = BuildLoginPost(key, token, cookies);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
        var setCookies = response.Headers.GetValues("Set-Cookie").ToList();
        var sessionCookie = Assert.Single(setCookies, c => c.Contains("sarifdesk=", StringComparison.Ordinal));
        Assert.Contains("httponly", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", sessionCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Login_IngestOnlyKey_Rejected()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateKeyAsync(KeyScope.Ingest);
        using var client = factory.CreateClient(HttpsNoRedirect());

        var (token, cookies) = await GetLoginFormAsync(client);
        using var request = BuildLoginPost(key, token, cookies);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login?error=1", response.Headers.Location?.OriginalString);
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out _));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Login_WithoutAntiforgery_Rejected()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        using var client = factory.CreateClient(HttpsNoRedirect());

        using var request = BuildLoginPost(key, token: null, cookies: []);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Login_ExternalReturnUrl_RedirectsHome()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        using var client = factory.CreateClient(HttpsNoRedirect());

        var (token, cookies) = await GetLoginFormAsync(client);
        using var request = BuildLoginPost(key, token, cookies, "https://evil.example/steal");
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Dashboard_Anonymous_RedirectsToLogin()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        using var client = factory.CreateClient(HttpsNoRedirect());

        var response = await client.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://localhost/login", response.Headers.Location?.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Dashboard_KeyRevoked_SessionEnds()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        using var client = factory.CreateClient(HttpsNoRedirect());

        var (token, cookies) = await GetLoginFormAsync(client);
        using var loginRequest = BuildLoginPost(key, token, cookies);
        var loginResponse = await client.SendAsync(loginRequest, TestContext.Current.CancellationToken);
        var sessionCookie = loginResponse.Headers.GetValues("Set-Cookie")
            .First(c => c.Contains("sarifdesk=", StringComparison.Ordinal))
            .Split(';', 2)[0];

        using var okRequest = new HttpRequestMessage(HttpMethod.Get, "/");
        okRequest.Headers.Add("Cookie", sessionCookie);
        var okResponse = await client.SendAsync(okRequest, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, okResponse.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var keyService = scope.ServiceProvider.GetRequiredService<KeyService>();
            var keyId = key.Split('_')[1];
            Assert.True(await keyService.RevokeAsync(keyId, TestContext.Current.CancellationToken));
        }

        using var revokedRequest = new HttpRequestMessage(HttpMethod.Get, "/");
        revokedRequest.Headers.Add("Cookie", sessionCookie);
        var revokedResponse = await client.SendAsync(revokedRequest, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, revokedResponse.StatusCode);
        Assert.StartsWith("https://localhost/login", revokedResponse.Headers.Location?.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Login_SixthAttemptPerMinute_429()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        using var client = factory.CreateClient(HttpsNoRedirect());
        var (token, cookies) = await GetLoginFormAsync(client);

        for (var i = 0; i < 5; i++)
        {
            using var attempt = BuildLoginPost("sdk_invalid_secret", token, cookies);
            var res = await client.SendAsync(attempt, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        }

        using var sixth = BuildLoginPost("sdk_invalid_secret", token, cookies);
        var sixthResponse = await client.SendAsync(sixth, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, sixthResponse.StatusCode);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Api_DashboardCookieAlone_Returns401()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        using var client = factory.CreateClient(HttpsNoRedirect());

        var (token, cookies) = await GetLoginFormAsync(client);
        using var loginRequest = BuildLoginPost(key, token, cookies);
        var loginResponse = await client.SendAsync(loginRequest, TestContext.Current.CancellationToken);
        var sessionCookie = loginResponse.Headers.GetValues("Set-Cookie")
            .First(c => c.Contains("sarifdesk=", StringComparison.Ordinal))
            .Split(';', 2)[0];

        using var apiRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/projects");
        apiRequest.Headers.Add("Cookie", sessionCookie);
        var apiResponse = await client.SendAsync(apiRequest, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, apiResponse.StatusCode);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Logout_FromDashboardPage_EndsSession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        using var client = factory.CreateClient(HttpsNoRedirect());

        var (loginToken, loginCookies) = await GetLoginFormAsync(client);
        using var loginRequest = BuildLoginPost(key, loginToken, loginCookies);
        var loginResponse = await client.SendAsync(loginRequest, ct);
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
        var sessionCookie = loginResponse.Headers.GetValues("Set-Cookie")
            .First(c => c.Contains("sarifdesk=", StringComparison.Ordinal))
            .Split(';', 2)[0];

        using var homeRequest = new HttpRequestMessage(HttpMethod.Get, "/");
        homeRequest.Headers.Add("Cookie", sessionCookie);
        var homeResponse = await client.SendAsync(homeRequest, ct);
        Assert.Equal(HttpStatusCode.OK, homeResponse.StatusCode);
        var homeHtml = await homeResponse.Content.ReadAsStringAsync(ct);
        var logoutToken = ExtractAntiforgeryToken(homeHtml);

        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/session/logout")
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("__RequestVerificationToken", logoutToken)]),
        };
        logoutRequest.Headers.Add("Cookie", sessionCookie);
        if (homeResponse.Headers.TryGetValues("Set-Cookie", out var homeCookies))
        {
            foreach (var c in homeCookies)
            {
                logoutRequest.Headers.Add("Cookie", c.Split(';', 2)[0]);
            }
        }

        var logoutResponse = await client.SendAsync(logoutRequest, ct);
        Assert.Equal(HttpStatusCode.Redirect, logoutResponse.StatusCode);
        Assert.Equal("/login", logoutResponse.Headers.Location?.OriginalString);
        var setCookies = logoutResponse.Headers.GetValues("Set-Cookie").ToList();
        Assert.Contains(setCookies, c => c.StartsWith("sarifdesk=;", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Logout_WithoutAntiforgery_Rejected()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        using var client = factory.CreateClient(HttpsNoRedirect());

        var (loginToken, loginCookies) = await GetLoginFormAsync(client);
        using var loginRequest = BuildLoginPost(key, loginToken, loginCookies);
        var loginResponse = await client.SendAsync(loginRequest, ct);
        var sessionCookie = loginResponse.Headers.GetValues("Set-Cookie")
            .First(c => c.Contains("sarifdesk=", StringComparison.Ordinal))
            .Split(';', 2)[0];

        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/session/logout")
        {
            Content = new FormUrlEncodedContent([]),
        };
        logoutRequest.Headers.Add("Cookie", sessionCookie);

        var logoutResponse = await client.SendAsync(logoutRequest, ct);
        Assert.Equal(HttpStatusCode.BadRequest, logoutResponse.StatusCode);
        if (logoutResponse.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            Assert.DoesNotContain(setCookies, c => c.StartsWith("sarifdesk=;", StringComparison.Ordinal));
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Logout_Anonymous_RedirectsToLogin()
    {
        await using var factory = new SarifDeskFactory(postgres.ConnectionString);
        using var client = factory.CreateClient(HttpsNoRedirect());

        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/session/logout")
        {
            Content = new FormUrlEncodedContent([]),
        };
        var logoutResponse = await client.SendAsync(logoutRequest, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, logoutResponse.StatusCode);
        Assert.StartsWith("https://localhost/login", logoutResponse.Headers.Location?.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SafeLink_JavascriptUri_RendersSpan()
    {
        var services = new ServiceCollection();
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(SafeLink.Href)] = "javascript:alert(1)",
                [nameof(SafeLink.Text)] = "Click me",
            });
            var output = await renderer.RenderComponentAsync<SafeLink>(parameters);
            return output.ToHtmlString();
        });

        Assert.Equal("<span>Click me</span>", html);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Production_DefaultCookies_AreSecureWithHostPrefixAndLoginWorksOverHttps()
    {
        await using var factory = new SarifDeskFactory(
            postgres.ConnectionString,
            new Dictionary<string, string> { ["environment"] = "Production" });
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        using var client = factory.CreateClient(HttpsNoRedirect());

        var (token, afCookies) = await GetLoginFormAsync(client);
        var afCookie = Assert.Single(afCookies);
        Assert.StartsWith("__Host-sarifdesk-af=", afCookie, StringComparison.Ordinal);
        Assert.Contains("secure", afCookie, StringComparison.OrdinalIgnoreCase);

        using var loginRequest = BuildLoginPost(key, token, afCookies);
        var loginResponse = await client.SendAsync(loginRequest, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);

        var authCookies = loginResponse.Headers.GetValues("Set-Cookie").ToList();
        var authCookie = Assert.Single(authCookies, c => c.StartsWith("__Host-sarifdesk=", StringComparison.Ordinal));
        Assert.Contains("secure", authCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Production_AllowInsecureCookiesTrue_AllowsHttpLoginPageAndSignOut()
    {
        await using var factory = new SarifDeskFactory(
            postgres.ConnectionString,
            new Dictionary<string, string>
            {
                ["environment"] = "Production",
                ["SarifDesk:AllowInsecureCookies"] = "true",
            });
        var key = await factory.CreateKeyAsync(KeyScope.Read);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"),
            AllowAutoRedirect = false,
        });

        var (token, afCookies) = await GetLoginFormAsync(client);
        var afCookie = Assert.Single(afCookies);
        Assert.StartsWith("sarifdesk-af=", afCookie, StringComparison.Ordinal);

        using var loginRequest = BuildLoginPost(key, token, afCookies);
        var loginResponse = await client.SendAsync(loginRequest, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);

        var authCookies = loginResponse.Headers.GetValues("Set-Cookie").ToList();
        var authCookie = Assert.Single(authCookies, c => c.StartsWith("sarifdesk=", StringComparison.Ordinal));

        using var pageRequest = new HttpRequestMessage(HttpMethod.Get, "/");
        pageRequest.Headers.Add("Cookie", authCookie.Split(';', 2)[0]);
        var pageResponse = await client.SendAsync(pageRequest, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, pageResponse.StatusCode);

        var pageHtml = await pageResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var pageToken = ExtractAntiforgeryToken(pageHtml);
        var pageAfCookies = pageResponse.Headers.TryGetValues("Set-Cookie", out var setCookies)
            ? setCookies
            : afCookies;

        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/session/logout")
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("__RequestVerificationToken", pageToken)]),
        };
        logoutRequest.Headers.Add("Cookie", authCookie.Split(';', 2)[0]);
        foreach (var c in pageAfCookies)
        {
            logoutRequest.Headers.Add("Cookie", c.Split(';', 2)[0]);
        }

        var logoutResponse = await client.SendAsync(logoutRequest, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, logoutResponse.StatusCode);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Production_AllowInsecureCookiesYes_LeavesSettingOff()
    {
        await using var factory = new SarifDeskFactory(
            postgres.ConnectionString,
            new Dictionary<string, string>
            {
                ["environment"] = "Production",
                ["SarifDesk:AllowInsecureCookies"] = "yes",
            });
        using var client = factory.CreateClient(HttpsNoRedirect());

        var (_, afCookies) = await GetLoginFormAsync(client);
        var afCookie = Assert.Single(afCookies);
        Assert.StartsWith("__Host-sarifdesk-af=", afCookie, StringComparison.Ordinal);
        Assert.Contains("secure", afCookie, StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""")]
    private static partial Regex AntiforgeryTokenRegex();
}
