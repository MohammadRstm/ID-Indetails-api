using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Extensions;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class LeadObjectiveConfiguration : IEntityTypeConfiguration<LeadObjective>
{
    public void Configure(EntityTypeBuilder<LeadObjective> builder)
    {
        builder.ToTable("lead_objectives", t =>
        {
            t.HasCheckConstraint("ck_lead_objectives_window", SnakeCaseEnum.CheckSql<LeadObjectiveWindow>("window"));
            t.HasCheckConstraint("ck_lead_objectives_intent", SnakeCaseEnum.CheckSql<LeadIntent>("intent"));
            // a draft waits switched off until a person switches it on, which makes it an ordinary objective
            t.HasCheckConstraint("ck_lead_objectives_draft_off", "`drafted_by_run_id` IS NULL OR NOT `active`");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).IsRequired().HasMaxLength(LeadSearchRules.MaxObjectiveCodeLength);
        builder.Property(x => x.Market).IsRequired().HasMaxLength(2).IsFixedLength();
        builder.Property(x => x.Language).IsRequired().HasMaxLength(LeadSearchRules.MaxLanguageLength);
        builder.Property(x => x.City).HasMaxLength(LeadSearchRules.MaxCityLength);
        builder.Property(x => x.Category).IsRequired().HasMaxLength(LeadSearchRules.MaxCategoryLength);
        builder.Property(x => x.Brief).IsRequired().HasMaxLength(LeadSearchRules.MaxBriefLength);
        builder.Property(x => x.Queries).IsRequired().IsJson();

        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasOne<LeadSearchRun>()
            .WithMany()
            .HasForeignKey(x => x.DraftedByRunId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
