using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class WorkTypeConfiguration : IEntityTypeConfiguration<WorkType>
{
    public void Configure(EntityTypeBuilder<WorkType> builder)
    {
        builder.ToTable("work_types");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).IsRequired().HasMaxLength(WorkTypeRules.MaxName);
        builder.HasIndex(x => x.Name).IsUnique();

        var seeded = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);
        string[] names =
            ["HVAC", "Sanitary", "Electrical work", "Flooring tile", "Ceiling work", "Paint", "Wood work", "Glass and doors", "Furniture"];
        builder.HasData(names.Select((name, i) => new WorkType { Id = i + 1, Name = name, Position = i + 1, CreatedAt = seeded }));
    }
}
