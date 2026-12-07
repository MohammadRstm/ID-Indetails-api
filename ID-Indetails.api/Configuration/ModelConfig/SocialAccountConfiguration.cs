using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class SocialAccountConfiguration : IEntityTypeConfiguration<SocialAccount>
{
    public void Configure(EntityTypeBuilder<SocialAccount> builder)
    {
        builder.ToTable("social_accounts", t =>
        {
            t.HasCheckConstraint("ck_social_accounts_platform", SnakeCaseEnum.CheckSql<SocialPlatform>("platform"));
            t.HasCheckConstraint("ck_social_accounts_status", SnakeCaseEnum.CheckSql<SocialAccountStatus>("status"));
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ExternalId).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(150);
        builder.Property(x => x.Username).HasMaxLength(100);
        builder.Property(x => x.StatusNote).HasMaxLength(500);

        // a platform's account is listed once
        builder.HasIndex(x => new { x.Platform, x.ExternalId }).IsUnique();
    }
}
