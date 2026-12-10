using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class LeadHitConfiguration : IEntityTypeConfiguration<LeadHit>
{
    public void Configure(EntityTypeBuilder<LeadHit> builder)
    {
        builder.ToTable("lead_hits", t =>
        {
            t.HasCheckConstraint("ck_lead_hits_approach", SnakeCaseEnum.CheckSql<LeadApproach>("approach"));
        });

        builder.HasKey(x => x.Id);

        builder.HasIndex(x => new { x.LeadId, x.RunId, x.ObjectiveId, x.Approach }).IsUnique();
        builder.HasIndex(x => new { x.ObjectiveId, x.RunId });

        // what found a lead is part of it
        builder.HasOne(x => x.Lead)
            .WithMany(x => x.Hits)
            .HasForeignKey(x => x.LeadId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<LeadSearchRun>()
            .WithMany()
            .HasForeignKey(x => x.RunId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<LeadObjective>()
            .WithMany()
            .HasForeignKey(x => x.ObjectiveId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
