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
