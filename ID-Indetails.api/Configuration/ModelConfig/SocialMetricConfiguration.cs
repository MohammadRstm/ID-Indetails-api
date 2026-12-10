using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class SocialPostMetricConfiguration : IEntityTypeConfiguration<SocialPostMetric>
{
    public void Configure(EntityTypeBuilder<SocialPostMetric> builder)
    {
        builder.ToTable("social_post_metrics");

        builder.HasKey(x => x.Id);

        // one reading a day for each place of a post
        builder.HasIndex(x => new { x.TargetId, x.Day }).IsUnique();

        // a place that went out is never removed, so its figures never lose it
        builder.HasOne<SocialPostTarget>().WithMany().HasForeignKey(x => x.TargetId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialAccountMetricConfiguration : IEntityTypeConfiguration<SocialAccountMetric>
{
    public void Configure(EntityTypeBuilder<SocialAccountMetric> builder)
    {
        builder.ToTable("social_account_metrics");

        builder.HasKey(x => x.Id);

        builder.HasIndex(x => new { x.AccountId, x.Day }).IsUnique();

        builder.HasOne<SocialAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialMetricCheckConfiguration : IEntityTypeConfiguration<SocialMetricCheck>
{
    public void Configure(EntityTypeBuilder<SocialMetricCheck> builder)
    {
        builder.ToTable("social_metric_checks", t =>
        {
            t.HasCheckConstraint("ck_social_metric_checks_level", SnakeCaseEnum.CheckSql<SocialMetricLevel>("level"));
            t.HasCheckConstraint("ck_social_metric_checks_status", SnakeCaseEnum.CheckSql<SocialMetricStatus>("status"));
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Metric).IsRequired().HasMaxLength(80);
        builder.Property(x => x.Note).HasMaxLength(300);

        builder.HasIndex(x => new { x.Level, x.Metric }).IsUnique();
    }
}
