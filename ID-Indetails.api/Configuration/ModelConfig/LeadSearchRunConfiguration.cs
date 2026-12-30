using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class LeadSearchRunConfiguration : IEntityTypeConfiguration<LeadSearchRun>
{
    public void Configure(EntityTypeBuilder<LeadSearchRun> builder)
    {
        builder.ToTable("lead_search_runs", t =>
        {
            t.HasCheckConstraint("ck_lead_search_runs_kind", SnakeCaseEnum.CheckSql<LeadSearchRunKind>("kind"));
            t.HasCheckConstraint("ck_lead_search_runs_status", SnakeCaseEnum.CheckSql<ResearchSearchStatus>("status"));
            t.HasCheckConstraint("ck_lead_search_runs_stop_reason", SnakeCaseEnum.CheckSql<LeadSearchStopReason>("stop_reason"));
            // a deeper look is about one lead; a search is about none
            t.HasCheckConstraint(
                "ck_lead_search_runs_lead_with_deeper_look",
                "(`kind` = 'deeper_look') = (`lead_id` IS NOT NULL)");
            // a drafting run may be for one market and language, both or neither; other runs are for none
            t.HasCheckConstraint(
                "ck_lead_search_runs_pair_with_draft",
                "(`market` IS NULL) = (`language` IS NULL) AND (`market` IS NULL OR `kind` = 'objective_draft')");
            t.HasCheckConstraint(
                "ck_lead_search_runs_amounts_non_negative",
                "`estimate_usd` >= 0 AND `cap_usd` >= 0 AND `spent_usd` >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Market).HasMaxLength(2).IsFixedLength();
        builder.Property(x => x.Language).HasMaxLength(LeadSearchRules.MaxLanguageLength);
        builder.Property(x => x.EstimateUsd).HasPrecision(12, 6);
        builder.Property(x => x.CapUsd).HasPrecision(12, 6);
        builder.Property(x => x.SpentUsd).HasPrecision(12, 6);

        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.QueuedAt);

        builder.HasOne(x => x.Lead)
            .WithMany()
            .HasForeignKey(x => x.LeadId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.StartedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
