using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class BoaEntryConfiguration : IEntityTypeConfiguration<BoaEntry>
{
    public void Configure(EntityTypeBuilder<BoaEntry> builder)
    {
        builder.ToTable("boa_entries");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Receipts).HasMaxLength(4000);
        builder.Property(x => x.Submissions).HasMaxLength(4000);
        builder.Property(x => x.Minutes).HasMaxLength(4000);
        builder.Property(x => x.ClientComments).HasMaxLength(4000);

        // a project's rows in date order
        builder.HasIndex(x => new { x.ProjectId, x.Date });

        builder.HasOne(x => x.Project)
            .WithMany()
            .HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.CreatedBy)
            .WithMany()
            .HasForeignKey(x => x.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.UpdatedBy)
            .WithMany()
            .HasForeignKey(x => x.UpdatedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
