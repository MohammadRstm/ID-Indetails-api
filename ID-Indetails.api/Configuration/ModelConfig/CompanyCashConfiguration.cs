using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class CompanyCashOpeningConfiguration : IEntityTypeConfiguration<CompanyCashOpening>
{
    public void Configure(EntityTypeBuilder<CompanyCashOpening> builder)
    {
        builder.ToTable("company_cash_openings");

        builder.HasKey(x => x.Year);
        builder.Property(x => x.Year).ValueGeneratedNever();
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(300);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.SetById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class CompanyCashAdjustmentConfiguration : IEntityTypeConfiguration<CompanyCashAdjustment>
{
    public void Configure(EntityTypeBuilder<CompanyCashAdjustment> builder)
    {
        builder.ToTable("company_cash_adjustments", t =>
            t.HasCheckConstraint("ck_company_cash_adjustments_amount_not_zero", "`amount` <> 0"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Reason).IsRequired().HasMaxLength(300);

        builder.HasIndex(x => x.Day);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
