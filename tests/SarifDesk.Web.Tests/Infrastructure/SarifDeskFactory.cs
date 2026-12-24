using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace SarifDesk.Web.Tests.Infrastructure;

/// <summary>Host pointed at the test database, with a controllable clock.</summary>
public sealed class SarifDeskFactory(string connectionString, IReadOnlyDictionary<string, string>? settings = null)
    : WebApplicationFactory<Program>
{
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 1, 5, 9, 0, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:SarifDesk", connectionString);

        // High limits keep unrelated tests from tripping the limiter; rate-limit tests override them.
        builder.UseSetting("SarifDesk:RateLimits:IngestPerMinute", "100000");
        builder.UseSetting("SarifDesk:RateLimits:ApiPerMinute", "100000");
        builder.UseSetting("SarifDesk:RateLimits:AuthFailuresPerMinute", "100000");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Time)));
    }
}
