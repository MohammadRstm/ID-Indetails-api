using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Extensions;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class LeadConfiguration : IEntityTypeConfiguration<Lead>
{
    public void Configure(EntityTypeBuilder<Lead> builder)
    {
        builder.ToTable("leads", t =>
        {
            t.HasCheckConstraint("ck_leads_service", SnakeCaseEnum.CheckSql<LeadService>("service"));
            t.HasCheckConstraint("ck_leads_stage", SnakeCaseEnum.CheckSql<LeadStage>("stage"));
            t.HasCheckConstraint("ck_leads_intent", SnakeCaseEnum.CheckSql<LeadIntent>("intent"));
            t.HasCheckConstraint("ck_leads_label", SnakeCaseEnum.CheckSql<LeadLabel>("label"));
            t.HasCheckConstraint("ck_leads_date_source", SnakeCaseEnum.CheckSql<LeadDateSource>("date_source"));
            t.HasCheckConstraint("ck_leads_status", SnakeCaseEnum.CheckSql<LeadStatus>("status"));
            t.HasCheckConstraint("ck_leads_client_match", SnakeCaseEnum.CheckSql<LeadClientMatch>("client_match"));
            t.HasCheckConstraint("ck_leads_score", "`score` BETWEEN 0 AND 100");
            // a private person is never named
            t.HasCheckConstraint("ck_leads_private_person_unnamed", "NOT `private_person` OR `organisation` IS NULL");
            // client_match is set only with client_id, by the API: MySQL allows no check on a column whose key sets null,
            // and a deleted client leaves the match behind, which reads as no match.
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Url).IsRequired().HasMaxLength(ResearchUrls.MaxLength);
        builder.Property(x => x.UrlKey).IsRequired().HasMaxLength(ResearchUrls.MaxLength);
        builder.Property(x => x.UrlHash).IsRequired().HasMaxLength(64).IsFixedLength();
        builder.Property(x => x.Organisation).HasMaxLength(LeadSearchRules.MaxOrganisationLength);
        builder.Property(x => x.Description).HasMaxLength(LeadSearchRules.MaxDescriptionLength);
        builder.Property(x => x.Market).HasMaxLength(2).IsFixedLength();
        builder.Property(x => x.City).HasMaxLength(LeadSearchRules.MaxCityLength);
        builder.Property(x => x.Language).HasMaxLength(LeadSearchRules.MaxLanguageLength);
        builder.Property(x => x.LabelReason).HasMaxLength(LeadSearchRules.MaxLabelReasonLength);
        builder.Property(x => x.Score).HasPrecision(5, 1);
        builder.Property(x => x.Note).HasMaxLength(LeadSearchRules.MaxNoteLength);
        builder.Property(x => x.DeeperLookNote).IsLongText();

        builder.HasIndex(x => x.UrlHash).IsUnique();
        builder.HasIndex(x => new { x.Status, x.Label });
        builder.HasIndex(x => x.Deadline);

        // a client deleted later leaves its leads behind, unmatched
        builder.HasOne(x => x.Client)
            .WithMany()
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.DecidedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
