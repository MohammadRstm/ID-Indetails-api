using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class SocialUploadConfiguration : IEntityTypeConfiguration<SocialUpload>
{
    public void Configure(EntityTypeBuilder<SocialUpload> builder)
    {
        builder.ToTable("social_uploads", t =>
        {
            t.HasCheckConstraint("ck_social_uploads_status", SnakeCaseEnum.CheckSql<PortalUploadStatus>("status"));
            t.HasCheckConstraint("ck_social_uploads_size_positive", "`size_bytes` > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ClientToken).IsRequired().HasMaxLength(64);
        builder.Property(x => x.StorageKey).IsRequired().HasMaxLength(255);
        builder.Property(x => x.StoreUploadId).IsRequired().HasMaxLength(1024);
        builder.Property(x => x.FileName).IsRequired().HasMaxLength(255);

        builder.HasIndex(x => x.StorageKey).IsUnique();
        // the same file started twice by the same person is the same upload
        builder.HasIndex(x => new { x.CreatedById, x.ClientToken }).IsUnique();
        // the clean-up's search for abandoned uploads
        builder.HasIndex(x => new { x.Status, x.LastActivityAt });

        builder.HasOne<SocialAsset>()
            .WithMany()
            .HasForeignKey(x => x.AssetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
