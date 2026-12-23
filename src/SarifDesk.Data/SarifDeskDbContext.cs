using System.Text;
using Microsoft.EntityFrameworkCore;
using SarifDesk.Data.Entities;

namespace SarifDesk.Data;

/// <summary>
/// EF Core database context for the data model in ARCHITECTURE §6.
/// </summary>
public sealed class SarifDeskDbContext(DbContextOptions<SarifDeskDbContext> options) : DbContext(options)
{
    /// <summary>Projects.</summary>
    public DbSet<Project> Projects => Set<Project>();

    /// <summary>Uploaded runs.</summary>
    public DbSet<Run> Runs => Set<Run>();

    /// <summary>Tracked findings.</summary>
    public DbSet<Finding> Findings => Set<Finding>();

    /// <summary>Per-run sightings of findings.</summary>
    public DbSet<Occurrence> Occurrences => Set<Occurrence>();

    /// <summary>API keys.</summary>
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SarifDeskDbContext).Assembly);

        // PostgreSQL folds unquoted names to lower case, so snake_case columns keep psql queries readable.
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
            }
        }
    }

    private static string ToSnakeCase(string name)
    {
        var builder = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var ch = name[i];
            if (char.IsUpper(ch) && i > 0 && !char.IsUpper(name[i - 1]) && !char.IsDigit(name[i - 1]))
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(ch));
        }

        return builder.ToString();
    }
}
