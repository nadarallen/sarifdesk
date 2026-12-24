using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SarifDesk.Data.Entities;

namespace SarifDesk.Data.Configurations;

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("projects");
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(100);
        builder.HasIndex(p => p.Slug).IsUnique();
    }
}

internal sealed class RunConfiguration : IEntityTypeConfiguration<Run>
{
    public void Configure(EntityTypeBuilder<Run> builder)
    {
        builder.ToTable("runs");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.CommitSha).HasMaxLength(64);
        builder.Property(r => r.Branch).HasMaxLength(255);
        builder.HasOne(r => r.Project).WithMany().HasForeignKey(r => r.ProjectId);
        builder.HasOne<ApiKey>().WithMany().HasForeignKey(r => r.UploadedByKeyId).OnDelete(DeleteBehavior.Restrict);
        // Not unique: the same bytes are stored again when a newer upload came in between (FR-011).
        builder.HasIndex(r => new { r.ProjectId, r.ContentSha256, r.RunIndex });
        builder.HasIndex(r => new { r.ProjectId, r.ToolName, r.CreatedAt }).IsDescending(false, false, true);
    }
}

internal sealed class FindingConfiguration : IEntityTypeConfiguration<Finding>
{
    public void Configure(EntityTypeBuilder<Finding> builder)
    {
        builder.ToTable("findings");
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.SecuritySeverity).HasPrecision(3, 1);
        builder.Property(f => f.Level).HasConversion<string>();
        builder.Property(f => f.Status).HasConversion<string>();
        builder.Property(f => f.Triage).HasConversion<string>();
        builder.HasOne<Project>().WithMany().HasForeignKey(f => f.ProjectId);
        builder.HasIndex(f => new { f.ProjectId, f.ToolName, f.Fingerprint }).IsUnique();
        builder.HasIndex(f => new { f.ProjectId, f.Status });
        builder.HasIndex(f => new { f.ProjectId, f.Triage });
    }
}

internal sealed class OccurrenceConfiguration : IEntityTypeConfiguration<Occurrence>
{
    public void Configure(EntityTypeBuilder<Occurrence> builder)
    {
        builder.ToTable("occurrences");
        builder.HasKey(o => new { o.RunId, o.FindingId });
        builder.Property(o => o.Level).HasConversion<string>();
        builder.HasOne(o => o.Run).WithMany().HasForeignKey(o => o.RunId);
        builder.HasOne(o => o.Finding).WithMany().HasForeignKey(o => o.FindingId);
        builder.HasIndex(o => o.FindingId);
    }
}

internal sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        builder.ToTable("api_keys");
        builder.Property(k => k.Id).ValueGeneratedNever();
        builder.Property(k => k.KeyId).HasMaxLength(8);
        builder.HasIndex(k => k.KeyId).IsUnique();
    }
}
