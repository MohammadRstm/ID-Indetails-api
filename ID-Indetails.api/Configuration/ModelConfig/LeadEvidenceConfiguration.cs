using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class LeadEvidenceConfiguration : IEntityTypeConfiguration<LeadEvidence>
{
    public void Configure(EntityTypeBuilder<LeadEvidence> builder)
    {
        builder.ToTable("lead_evidence", t =>
        {
            t.HasCheckConstraint("ck_lead_evidence_source", SnakeCaseEnum.CheckSql<LeadEvidenceSource>("source"));
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Field).IsRequired().HasMaxLength(LeadSearchRules.MaxEvidenceFieldLength);
        builder.Property(x => x.Quote).IsRequired().HasMaxLength(QuoteRules.MaxLength);
        builder.Property(x => x.PageUrl).IsRequired().HasMaxLength(ResearchUrls.MaxLength);

        // a lead's quotes are part of it
        builder.HasOne(x => x.Lead)
            .WithMany(x => x.Evidence)
            .HasForeignKey(x => x.LeadId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<LeadSearchRun>()
            .WithMany()
            .HasForeignKey(x => x.RunId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
