using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Extensions;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class LeadSearchSettingsConfiguration : IEntityTypeConfiguration<LeadSearchSettings>
{
    public void Configure(EntityTypeBuilder<LeadSearchSettings> builder)
    {
        builder.ToTable("lead_search_settings", t =>
        {
            t.HasCheckConstraint("ck_lead_search_settings_single_row", $"`id` = {LeadSearchSettings.SingletonId}");
            t.HasCheckConstraint(
                "ck_lead_search_settings_pages_to_check",
                $"`pages_to_check` BETWEEN {LeadSearchRules.MinPagesToCheck} AND {LeadSearchRules.MaxPagesToCheck}");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Description).IsRequired().HasMaxLength(LeadSearchRules.MaxDescriptionLength);
        builder.Property(x => x.Services).IsRequired().IsJson();
        builder.Property(x => x.ProjectTypes).IsRequired().IsJson();
        builder.Property(x => x.Markets).IsRequired().IsJson();
        builder.Property(x => x.IdealClients).IsRequired().IsJson();
        builder.Property(x => x.Exclusions).IsRequired().IsJson();
        builder.Property(x => x.Signals).IsRequired().IsJson();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UpdatedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
