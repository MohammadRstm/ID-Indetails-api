using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class ResearchSourceConfiguration : IEntityTypeConfiguration<ResearchSource>
{
    public void Configure(EntityTypeBuilder<ResearchSource> builder)
    {
        builder.ToTable("research_sources", t =>
        {
            // a page that may not be read can't be quoted either
            t.HasCheckConstraint("ck_research_sources_quote_needs_read", "`may_read` OR NOT `may_quote`");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Domain).IsRequired().HasMaxLength(ResearchSourceRules.MaxDomainLength);
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(ResearchSourceRules.MaxReasonLength);

        builder.HasIndex(x => x.Domain).IsUnique();
    }
}
