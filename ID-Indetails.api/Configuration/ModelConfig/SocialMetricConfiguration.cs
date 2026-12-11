using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class SocialPublishedItemConfiguration : IEntityTypeConfiguration<SocialPublishedItem>
{
    public void Configure(EntityTypeBuilder<SocialPublishedItem> builder)
    {
        builder.ToTable("social_published_items", t =>
            t.HasCheckConstraint("ck_social_published_items_format", SnakeCaseEnum.CheckSql<SocialItemFormat>("format")));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ExternalId).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Permalink).HasMaxLength(500);
        builder.Property(x => x.Caption).HasMaxLength(300);
        builder.Property(x => x.ThumbnailKey).HasMaxLength(200);

        builder.HasIndex(x => new { x.AccountId, x.ExternalId }).IsUnique();
        builder.HasIndex(x => x.TargetId).IsUnique();
        builder.HasIndex(x => x.PublishedAt);

        builder.HasOne<SocialAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SocialPostTarget>().WithMany().HasForeignKey(x => x.TargetId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialPostMetricConfiguration : IEntityTypeConfiguration<SocialPostMetric>
{
    public void Configure(EntityTypeBuilder<SocialPostMetric> builder)
    {
        builder.ToTable("social_post_metrics");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.SkipRate).HasPrecision(5, 2);

        // one reading a day for each item
        builder.HasIndex(x => new { x.ItemId, x.Day }).IsUnique();

        // an item is never removed, so its figures never lose it
        builder.HasOne<SocialPublishedItem>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialAccountMetricConfiguration : IEntityTypeConfiguration<SocialAccountMetric>
{
    public void Configure(EntityTypeBuilder<SocialAccountMetric> builder)
    {
        builder.ToTable("social_account_metrics");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Reach7d).HasColumnName("reach_7d");
        builder.Property(x => x.Reach28d).HasColumnName("reach_28d");

        builder.HasIndex(x => new { x.AccountId, x.Day }).IsUnique();

        builder.HasOne<SocialAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialAccountBreakdownConfiguration : IEntityTypeConfiguration<SocialAccountBreakdown>
{
    public void Configure(EntityTypeBuilder<SocialAccountBreakdown> builder)
    {
        builder.ToTable("social_account_breakdowns", t =>
        {
            t.HasCheckConstraint("ck_social_account_breakdowns_metric", SnakeCaseEnum.CheckSql<SocialBreakdownMetric>("metric"));
            t.HasCheckConstraint("ck_social_account_breakdowns_dimension", SnakeCaseEnum.CheckSql<SocialBreakdownDimension>("dimension"));
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Key).IsRequired().HasMaxLength(80);

        builder.HasIndex(x => new { x.AccountId, x.Day, x.Metric, x.Dimension, x.Key }).IsUnique();

        builder.HasOne<SocialAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialAudienceSnapshotConfiguration : IEntityTypeConfiguration<SocialAudienceSnapshot>
{
    public void Configure(EntityTypeBuilder<SocialAudienceSnapshot> builder)
    {
        builder.ToTable("social_audience_snapshots", t =>
        {
            t.HasCheckConstraint("ck_social_audience_snapshots_audience", SnakeCaseEnum.CheckSql<SocialAudience>("audience"));
            t.HasCheckConstraint("ck_social_audience_snapshots_dimension", SnakeCaseEnum.CheckSql<SocialAudienceDimension>("dimension"));
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Key).IsRequired().HasMaxLength(80);

        builder.HasIndex(x => new { x.AccountId, x.Day, x.Audience, x.Dimension, x.Key }).IsUnique();

        builder.HasOne<SocialAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialFollowerHourConfiguration : IEntityTypeConfiguration<SocialFollowerHour>
{
    public void Configure(EntityTypeBuilder<SocialFollowerHour> builder)
    {
        builder.ToTable("social_follower_hours", t => t.HasCheckConstraint("ck_social_follower_hours_hour", "`hour` BETWEEN 0 AND 23"));

        builder.HasKey(x => x.Id);

        builder.HasIndex(x => new { x.AccountId, x.Day, x.Hour }).IsUnique();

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
