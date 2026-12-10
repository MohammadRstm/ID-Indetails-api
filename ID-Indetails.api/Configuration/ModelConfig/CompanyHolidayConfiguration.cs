using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class CompanyHolidayConfiguration : IEntityTypeConfiguration<CompanyHoliday>
{
    public void Configure(EntityTypeBuilder<CompanyHoliday> builder)
    {
        builder.ToTable("company_holidays");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(HolidayRules.MaxNameLength);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class CompanyHolidayDayConfiguration : IEntityTypeConfiguration<CompanyHolidayDay>
{
    public void Configure(EntityTypeBuilder<CompanyHolidayDay> builder)
    {
        builder.ToTable("company_holiday_days", t =>
            t.HasCheckConstraint(
                "ck_company_holiday_days_start_minute",
                "`start_minute` IS NULL OR (`start_minute` > 0 AND `start_minute` < 1440 AND `start_minute` % 15 = 0)"));

        builder.HasKey(x => x.Id);

        // a day belongs to one holiday at most
        builder.HasIndex(x => x.Day).IsUnique();

        builder.HasOne(x => x.Holiday)
            .WithMany(x => x.Days)
            .HasForeignKey(x => x.HolidayId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
