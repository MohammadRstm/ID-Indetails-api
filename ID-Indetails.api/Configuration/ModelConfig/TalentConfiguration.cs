using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Business.Website;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class JobPositionConfiguration : IEntityTypeConfiguration<JobPosition>
{
    public void Configure(EntityTypeBuilder<JobPosition> builder)
    {
        builder.ToTable("job_positions", t =>
        {
            t.HasCheckConstraint("ck_job_positions_status", SnakeCaseEnum.CheckSql<JobPositionStatus>("status"));
            t.HasCheckConstraint("ck_job_positions_workplace", SnakeCaseEnum.CheckSql<JobWorkplace>("workplace"));
            t.HasCheckConstraint("ck_job_positions_contract_type", SnakeCaseEnum.CheckSql<JobContractType>("contract_type"));
            t.HasCheckConstraint("ck_job_positions_portfolio", SnakeCaseEnum.CheckSql<JobPortfolioRule>("portfolio"));
            // a pay range names its currency, and its top isn't below its bottom
            t.HasCheckConstraint(
                "ck_job_positions_pay",
                "(`pay_min` IS NULL AND `pay_max` IS NULL AND `pay_currency` IS NULL) OR (`pay_currency` IS NOT NULL AND (`pay_min` IS NOT NULL OR `pay_max` IS NOT NULL))");
            t.HasCheckConstraint("ck_job_positions_pay_range", "`pay_min` IS NULL OR `pay_max` IS NULL OR `pay_max` >= `pay_min`");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Slug).IsRequired().HasMaxLength(WebsiteRules.MaxSlugLength);
        builder.Property(x => x.Title).IsRequired().HasMaxLength(TalentRules.MaxTitleLength);
        builder.Property(x => x.City).IsRequired().HasMaxLength(TalentRules.MaxPlaceLength);
        builder.Property(x => x.Country).IsRequired().HasMaxLength(TalentRules.MaxPlaceLength);
        builder.Property(x => x.Description).IsRequired().HasColumnType("text");
        builder.Property(x => x.PayMin).HasPrecision(14, 2);
        builder.Property(x => x.PayMax).HasPrecision(14, 2);
        builder.Property(x => x.PayCurrency).HasMaxLength(3).IsFixedLength();

        builder.HasIndex(x => x.Slug).IsUnique();
        builder.HasIndex(x => x.Status);

        builder.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UpdatedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Requirements).WithOne().HasForeignKey(x => x.JobPositionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class JobRequirementConfiguration : IEntityTypeConfiguration<JobRequirement>
{
    public void Configure(EntityTypeBuilder<JobRequirement> builder)
    {
        builder.ToTable("job_requirements");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Text).IsRequired().HasMaxLength(TalentRules.MaxRequirementLength);

        builder.HasIndex(x => new { x.JobPositionId, x.Position }).IsUnique();
    }
}

public class ApplicantConfiguration : IEntityTypeConfiguration<Applicant>
{
    public void Configure(EntityTypeBuilder<Applicant> builder)
    {
        builder.ToTable("applicants");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).IsRequired().HasMaxLength(TalentRules.MaxNameLength);
        builder.Property(x => x.Email).IsRequired().HasMaxLength(TalentRules.MaxEmailLength);
        builder.Property(x => x.Phone).HasMaxLength(TalentRules.MaxPhoneLength);
        builder.Property(x => x.City).HasMaxLength(TalentRules.MaxPlaceLength);
        builder.Property(x => x.Country).HasMaxLength(TalentRules.MaxPlaceLength);

        builder.HasIndex(x => x.Email).IsUnique();

        builder.HasMany(x => x.Applications).WithOne().HasForeignKey(x => x.ApplicantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class JobApplicationConfiguration : IEntityTypeConfiguration<JobApplication>
{
    public void Configure(EntityTypeBuilder<JobApplication> builder)
    {
        builder.ToTable("job_applications", t =>
        {
            t.HasCheckConstraint("ck_job_applications_status", SnakeCaseEnum.CheckSql<JobApplicationStatus>("status"));
            t.HasCheckConstraint("ck_job_applications_right_to_work", SnakeCaseEnum.CheckSql<RightToWork>("right_to_work"));
            t.HasCheckConstraint("ck_job_applications_expected_pay", "(`expected_pay` IS NULL) = (`expected_pay_currency` IS NULL)");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.CvKey).IsRequired().HasMaxLength(100);
        builder.Property(x => x.CvName).IsRequired().HasMaxLength(TalentRules.MaxCvNameLength);
        builder.Property(x => x.CvType).IsRequired().HasMaxLength(TalentRules.MaxCvTypeLength);
        builder.Property(x => x.ExpectedPay).HasPrecision(14, 2);
        builder.Property(x => x.ExpectedPayCurrency).HasMaxLength(3).IsFixedLength();
        builder.Property(x => x.PortfolioUrl).HasMaxLength(TalentRules.MaxUrlLength);
        builder.Property(x => x.HeardFrom).HasMaxLength(TalentRules.MaxHeardFromLength);
        builder.Property(x => x.Source).HasMaxLength(TalentRules.MaxSourceLength);
        builder.Property(x => x.PrivacyNoticeVersion).HasMaxLength(TalentRules.MaxNoticeVersionLength);
        builder.Property(x => x.Note).HasColumnType("text");

        builder.HasIndex(x => x.CvKey).IsUnique();
        builder.HasIndex(x => new { x.JobPositionId, x.Status });
        // one application per applicant and job; the general pool (no job) is kept to one by the service
        builder.HasIndex(x => new { x.ApplicantId, x.JobPositionId }).IsUnique();

        // a job someone applied to is closed, never deleted
        builder.HasOne<JobPosition>().WithMany().HasForeignKey(x => x.JobPositionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.AddedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.StatusChangedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UpdatedById).OnDelete(DeleteBehavior.Restrict);
    }
}
