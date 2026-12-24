using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class WorkEntryRefusalConfiguration : IEntityTypeConfiguration<WorkEntryRefusal>
{
    public void Configure(EntityTypeBuilder<WorkEntryRefusal> builder)
    {
        builder.ToTable("work_entry_refusals");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Reason).IsRequired().HasMaxLength(RefusalRules.MaxReasonLength);

        builder.HasOne(x => x.WorkEntry)
            .WithMany()
            .HasForeignKey(x => x.WorkEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.RefusedBy)
            .WithMany()
            .HasForeignKey(x => x.RefusedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.RelogOpenedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UndoneById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
