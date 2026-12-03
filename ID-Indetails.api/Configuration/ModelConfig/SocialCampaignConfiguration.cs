using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class SocialCampaignConfiguration : IEntityTypeConfiguration<SocialCampaign>
{
    public void Configure(EntityTypeBuilder<SocialCampaign> builder)
    {
        builder.ToTable("social_campaigns");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).IsRequired().HasMaxLength(SocialCampaignRules.MaxNameLength);
        builder.Property(x => x.Brief).HasMaxLength(SocialCampaignRules.MaxBriefLength);

        builder.HasIndex(x => new { x.DeletedAt, x.CreatedAt });

        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        // a website project can be deleted: its campaign stays, about nothing in particular
        builder.HasOne<WebsiteProject>().WithMany().HasForeignKey(x => x.WebsiteProjectId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
    }
}
