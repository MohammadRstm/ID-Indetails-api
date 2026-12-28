using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ID_Indetails.api.Configuration.ModelConfig;

public class ProjectWorkItemConfiguration : IEntityTypeConfiguration<ProjectWorkItem>
{
    public void Configure(EntityTypeBuilder<ProjectWorkItem> builder)
    {
        builder.ToTable("project_work_items", t =>
        {
            t.HasCheckConstraint("ck_project_work_items_weight", "`weight` > 0 AND `weight` <= 1");
            t.HasCheckConstraint("ck_project_work_items_progress_pct", "`progress_pct` <= 100");
            t.HasCheckConstraint("ck_project_work_items_dates", "`starts_on` IS NULL OR `starts_on` <= `deadline`");
        });

        builder.HasKey(x => x.Id);

        // one row per work type and site: taken off and put back is the same row
        builder.HasIndex(x => new { x.ProjectId, x.WorkTypeId }).IsUnique();

        builder.Property(x => x.Weight).HasPrecision(5, 4);

        builder.HasOne(x => x.Project)
            .WithMany()
            .HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        // a type a site has, or had, can't be deleted: archive it instead
        builder.HasOne(x => x.WorkType)
            .WithMany()
            .HasForeignKey(x => x.WorkTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ProjectWorkItemChangeConfiguration : IEntityTypeConfiguration<ProjectWorkItemChange>
{
    public void Configure(EntityTypeBuilder<ProjectWorkItemChange> builder)
    {
        builder.ToTable("project_work_item_changes", t =>
            t.HasCheckConstraint("ck_project_work_item_changes_progress_pct", "`progress_pct` <= 100"));

        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.WorkItemId, x.ChangedAt });

        builder.Property(x => x.Reason).HasMaxLength(WorkItemRules.MaxReasonLength);

        builder.HasOne(x => x.WorkItem)
            .WithMany()
            .HasForeignKey(x => x.WorkItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ChangedBy)
            .WithMany()
            .HasForeignKey(x => x.ChangedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
