using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class SocialAssetConfiguration : IEntityTypeConfiguration<SocialAsset>
{
    public void Configure(EntityTypeBuilder<SocialAsset> builder)
    {
        builder.ToTable("social_assets", t =>
        {
            t.HasCheckConstraint("ck_social_assets_kind", SnakeCaseEnum.CheckSql<SocialAssetKind>("kind"));
            t.HasCheckConstraint("ck_social_assets_status", SnakeCaseEnum.CheckSql<SocialAssetStatus>("status"));
            t.HasCheckConstraint("ck_social_assets_source", SnakeCaseEnum.CheckSql<SocialAssetSource>("source"));
            t.HasCheckConstraint("ck_social_assets_original_bytes_positive", "`original_bytes` > 0");
            t.HasCheckConstraint("ck_social_assets_stored_bytes_non_negative", "`stored_bytes` >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.ContentType).IsRequired().HasMaxLength(100);
        builder.Property(x => x.FailureNote).HasMaxLength(300);
        builder.Property(x => x.OriginalKey).HasMaxLength(255);
        builder.Property(x => x.WorkingKey).HasMaxLength(255);
        builder.Property(x => x.WorkingContentType).HasMaxLength(100);
        builder.Property(x => x.ThumbKey).HasMaxLength(255);
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.Property(x => x.Credit).HasMaxLength(150);

        // the library's list, newest first, and the worker's search for what still waits
        builder.HasIndex(x => new { x.DeletedAt, x.CreatedAt });
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        // a website picture is brought in once
        builder.HasIndex(x => new { x.Source, x.SourceRef });

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UploadedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
