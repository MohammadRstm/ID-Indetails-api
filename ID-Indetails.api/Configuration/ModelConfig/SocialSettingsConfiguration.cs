using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class SocialSettingsConfiguration : IEntityTypeConfiguration<SocialSettings>
{
    public void Configure(EntityTypeBuilder<SocialSettings> builder)
    {
        builder.ToTable("social_settings", t =>
        {
            t.HasCheckConstraint("ck_social_settings_single_row", $"`id` = {SocialSettings.SingletonId}");
            t.HasCheckConstraint(
                "ck_social_settings_retention_days",
                $"`retention_days` BETWEEN {SocialRules.MinRetentionDays} AND {SocialRules.MaxRetentionDays}");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.CaptionSignOff).HasMaxLength(SocialRules.MaxSignOffLength);

        builder.HasOne<SocialAsset>()
            .WithMany()
            .HasForeignKey(x => x.LogoAssetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UpdatedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
