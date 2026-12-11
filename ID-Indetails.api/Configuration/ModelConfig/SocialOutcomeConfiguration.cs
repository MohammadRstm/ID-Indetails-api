using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Business.Website;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Data;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class SocialLinkVisitConfiguration : IEntityTypeConfiguration<SocialLinkVisit>
{
    public void Configure(EntityTypeBuilder<SocialLinkVisit> builder)
    {
        builder.ToTable("social_link_visits");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Source).IsRequired().HasMaxLength(40);
        builder.Property(x => x.Medium).IsRequired().HasMaxLength(40);
        builder.Property(x => x.Campaign).IsRequired().HasMaxLength(100);

        builder.HasIndex(x => new { x.Day, x.Source, x.Medium, x.Campaign }).IsUnique();
    }
}

public class WebsiteEnquiryConfiguration : IEntityTypeConfiguration<WebsiteEnquiry>
{
    public void Configure(EntityTypeBuilder<WebsiteEnquiry> builder)
    {
        builder.ToTable("website_enquiries", t =>
            t.HasCheckConstraint("ck_website_enquiries_status", SnakeCaseEnum.CheckSql<SocialLeadStatus>("status")));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).IsRequired().HasMaxLength(WebsiteContactRules.MaxNameLength);
        builder.Property(x => x.Email).IsRequired().HasMaxLength(254);
        builder.Property(x => x.Phone).HasMaxLength(WebsiteContactRules.MaxPhoneLength);
        builder.Property(x => x.Message).IsRequired().HasMaxLength(WebsiteContactRules.MaxMessageLength);
        builder.Property(x => x.Source).HasMaxLength(SocialEnquiryRules.MaxSourceLength);
        builder.Property(x => x.Medium).HasMaxLength(SocialEnquiryRules.MaxSourceLength);
        builder.Property(x => x.Campaign).HasMaxLength(SocialEnquiryRules.MaxCampaignLength);
        builder.Property(x => x.Note).HasMaxLength(SocialAdRules.MaxNoteLength);

        builder.HasIndex(x => new { x.Status, x.ReceivedAt });
        builder.HasIndex(x => new { x.Campaign, x.ReceivedAt });

        builder.HasOne<User>().WithMany().HasForeignKey(x => x.HandledById).OnDelete(DeleteBehavior.Restrict);
        // a client can be deleted: the enquiry stays, about no one in particular
        builder.HasOne<Client>().WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.SetNull);
    }
}
