using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SarifDesk.Data;

/// <summary>
/// Database registration shared by the web host and the admin commands.
/// </summary>
public static class DataServiceCollectionExtensions
{
    /// <summary>Name of the connection string (<c>ConnectionStrings__SarifDesk</c>).</summary>
    public const string ConnectionStringName = "SarifDesk";

    /// <summary>
    /// Registers <see cref="SarifDeskDbContext"/>. The connection string is read when a context is first
    /// created, so the host can start (and answer liveness) without a database.
    /// </summary>
    public static IServiceCollection AddSarifDeskData(this IServiceCollection services) =>
        services.AddDbContext<SarifDeskDbContext>((provider, options) =>
            options.UseNpgsql(provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName)));
}
