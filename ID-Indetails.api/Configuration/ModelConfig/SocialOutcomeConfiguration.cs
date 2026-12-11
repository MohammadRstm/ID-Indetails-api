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
