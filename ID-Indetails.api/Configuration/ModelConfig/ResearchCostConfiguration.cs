using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class ResearchCostConfiguration : IEntityTypeConfiguration<ResearchCost>
{
    public void Configure(EntityTypeBuilder<ResearchCost> builder)
    {
        builder.ToTable("research_costs", t =>
        {
            t.HasCheckConstraint("ck_research_costs_service", SnakeCaseEnum.CheckSql<ResearchService>("service"));
            t.HasCheckConstraint("ck_research_costs_provider", SnakeCaseEnum.CheckSql<ResearchProvider>("provider"));
            t.HasCheckConstraint("ck_research_costs_cost_non_negative", "`cost_usd` >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Purpose).IsRequired().HasMaxLength(40);
        builder.Property(x => x.Model).HasMaxLength(64);
        builder.Property(x => x.CostUsd).HasPrecision(12, 6);

        // a service's spend this month, and one search's spend
        builder.HasIndex(x => new { x.Service, x.OccurredAt });
        builder.HasIndex(x => new { x.Service, x.SearchId });
    }
}
