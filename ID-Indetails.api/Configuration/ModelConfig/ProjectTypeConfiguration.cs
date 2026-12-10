using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class ProjectTypeConfiguration : IEntityTypeConfiguration<ProjectType>
{
    public void Configure(EntityTypeBuilder<ProjectType> builder)
    {
        builder.ToTable("project_types");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).IsRequired().HasMaxLength(ProjectTypeRules.MaxName);
        builder.HasIndex(x => x.Name).IsUnique();

        var seeded = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
        string[] names = ["Villa", "Apartment building", "Apartment", "Commercial", "Hospitality", "Interior", "Landscape", "Renovation", "Other"];
        builder.HasData(names.Select((name, i) => new ProjectType { Id = i + 1, Name = name, Position = i + 1, CreatedAt = seeded }));
    }
}
