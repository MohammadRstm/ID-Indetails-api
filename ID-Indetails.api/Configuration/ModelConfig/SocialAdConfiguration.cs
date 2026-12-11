using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class SocialAdCampaignConfiguration : IEntityTypeConfiguration<SocialAdCampaign>
{
    public void Configure(EntityTypeBuilder<SocialAdCampaign> builder)
    {
        builder.ToTable("social_ad_campaigns", t =>
        {
            t.HasCheckConstraint("ck_social_ad_campaigns_goal", SnakeCaseEnum.CheckSql<SocialAdGoal>("goal"));
            t.HasCheckConstraint("ck_social_ad_campaigns_status", SnakeCaseEnum.CheckSql<SocialAdStatus>("status"));
            t.HasCheckConstraint("ck_social_ad_campaigns_step", SnakeCaseEnum.CheckSql<SocialAdStep>("step"));
            t.HasCheckConstraint("ck_social_ad_campaigns_chat", SnakeCaseEnum.CheckSql<SocialAdChat>("chat"));
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ExternalId).HasMaxLength(40);
        builder.Property(x => x.AdSetExternalId).HasMaxLength(40);
        builder.Property(x => x.AdExternalId).HasMaxLength(40);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(SocialAdRules.MaxNameLength);
        builder.Property(x => x.MetaStatus).HasMaxLength(40);
        builder.Property(x => x.Currency).IsRequired().HasMaxLength(3).IsFixedLength();
        builder.Property(x => x.Audience).HasColumnType("text");
        builder.Property(x => x.LeadFormId).HasMaxLength(40);
        builder.Property(x => x.LeadFormName).HasMaxLength(200);
        builder.Property(x => x.ErrorMessage).HasMaxLength(SocialAdRules.MaxErrorLength);

        // Meta's id of a campaign is read in once
        builder.HasIndex(x => x.ExternalId).IsUnique();
        builder.HasIndex(x => new { x.Status, x.StartsAt });

        // a place that went out is never removed, so its boost never loses it
        builder.HasOne(x => x.Target).WithMany().HasForeignKey(x => x.TargetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SocialPublishedItem>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialAdMetricConfiguration : IEntityTypeConfiguration<SocialAdMetric>
{
    public void Configure(EntityTypeBuilder<SocialAdMetric> builder)
    {
        builder.ToTable("social_ad_metrics");

        builder.HasKey(x => x.Id);

        // one reading a day for each campaign
        builder.HasIndex(x => new { x.CampaignId, x.Day }).IsUnique();
        builder.HasIndex(x => x.Day);

        builder.Property(x => x.Frequency).HasPrecision(9, 4);

        builder.HasOne<SocialAdCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialAdBreakdownConfiguration : IEntityTypeConfiguration<SocialAdBreakdown>
{
    public void Configure(EntityTypeBuilder<SocialAdBreakdown> builder)
    {
        builder.ToTable("social_ad_breakdowns", t =>
            t.HasCheckConstraint("ck_social_ad_breakdowns_dimension", SnakeCaseEnum.CheckSql<SocialAdDimension>("dimension")));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Key).IsRequired().HasMaxLength(80);

        builder.HasIndex(x => new { x.CampaignId, x.Day, x.Dimension, x.Key }).IsUnique();

        builder.HasOne<SocialAdCampaign>().WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SocialLeadConfiguration : IEntityTypeConfiguration<SocialLead>
{
    public void Configure(EntityTypeBuilder<SocialLead> builder)
    {
        builder.ToTable("social_leads", t =>
            t.HasCheckConstraint("ck_social_leads_status", SnakeCaseEnum.CheckSql<SocialLeadStatus>("status")));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ExternalId).IsRequired().HasMaxLength(40);
        builder.Property(x => x.FormId).IsRequired().HasMaxLength(40);
        builder.Property(x => x.FormName).HasMaxLength(200);
        builder.Property(x => x.FullName).HasMaxLength(200);
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.Answers).HasColumnType("text");
        builder.Property(x => x.Note).HasMaxLength(SocialAdRules.MaxNoteLength);

        builder.HasIndex(x => x.ExternalId).IsUnique();
        builder.HasIndex(x => new { x.Status, x.SentAt });

        builder.HasOne(x => x.Campaign).WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.HandledById).OnDelete(DeleteBehavior.Restrict);
        // a client can be deleted: the lead stays, about no one in particular
        builder.HasOne<Client>().WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.SetNull);
    }
}
