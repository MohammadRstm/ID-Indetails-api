using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Execution;

/// <param name="InUse">A site has it, or had it: it can only be archived.</param>
public sealed record WorkTypeResponse(long Id, string Name, int Position, bool Archived, bool InUse);

/// <param name="Archived">It can't be picked for another site any more.</param>
public sealed record WorkTypeRefResponse(long Id, string Name, bool Archived);

/// <summary>The latest percentage said for an item: when and by whom. Never how long anyone worked.</summary>
public sealed record WorkItemLastReportResponse(DateTime At, PersonRefResponse By, WorkItemReportKind Kind);

/// <param name="StartsOn">When it should start, as planned; null when nobody said.</param>
/// <param name="StartedOn">When it counts from: its planned start, or the day of the first hours or progress on it.</param>
/// <param name="Weight">Its part of the site, a fraction (0.25 is 25%).</param>
/// <param name="PlannedPct">Where it should be by today; null while it has no start.</param>
/// <param name="DaysLeft">Days to its deadline, below zero once it has passed.</param>
public sealed record SiteWorkItemResponse(
    long Id,
    WorkTypeRefResponse WorkType,
    DateOnly? StartsOn,
    DateOnly? StartedOn,
    DateOnly Deadline,
    decimal Weight,
    int ProgressPct,
    int? PlannedPct,
    WorkItemState State,
    int DaysLeft,
    WorkItemLastReportResponse? LastReport);

/// <summary>Something an active site needs attention for, as its lead is told.</summary>
/// <param name="WorkItemId">The item it is about; null for the site's own deadline, which covers the items due with it.</param>
/// <param name="Day">The deadline or, for a quiet item, the day it has been quiet since.</param>
/// <param name="Days">Days left to the deadline (near, behind), since it passed, or since the item went quiet.</param>
/// <param name="ProgressPct">How far along the item, or the site, is.</param>
/// <param name="PlannedPct">Where the item should be by today; null while it has no start, and for the site.</param>
public sealed record SiteWarningResponse(
    SiteWarningKind Kind, long? WorkItemId, string? WorkType, DateOnly Day, int Days, int ProgressPct, int? PlannedPct);

/// <summary>An Execution site's progress by work type.</summary>
/// <param name="ProgressPct">The site's progress: its items' by weight, or, while it isn't set up, what it was before.</param>
/// <param name="IsSetUp">It has work items, which its progress comes from.</param>
/// <param name="EqualWeights">The items share the site equally.</param>
/// <param name="Deadline">The site's own deadline.</param>
/// <param name="CanManage">The caller sets the items up and corrects them.</param>
/// <param name="CanChange">They may do so now: the site is open.</param>
/// <param name="Warnings">What needs attention now; none unless the site is active.</param>
public sealed record SiteProgressResponse(
    long ProjectId,
    int ProgressPct,
    bool IsSetUp,
    bool EqualWeights,
    DateOnly StartDate,
    DateOnly? Deadline,
    int? DaysLeft,
    bool CanManage,
    bool CanChange,
    IReadOnlyList<SiteWorkItemResponse> Items,
    IReadOnlyList<SiteWarningResponse> Warnings);

/// <summary>A percentage said for an item, oldest first: by whoever leads the site, or with hours (never how many).</summary>
/// <param name="At">When it counts from: when it was said, or, with hours, when that work ended.</param>
/// <param name="PreviousPct">What it was at before; null for its first.</param>
/// <param name="Reason">Why it was corrected.</param>
public sealed record WorkItemReportResponse(
    long WorkItemId,
    WorkItemReportKind Kind,
    DateTime At,
    int ProgressPct,
    int? PreviousPct,
    PersonRefResponse By,
    string? Reason);

public sealed record ProgressPointResponse(DateTime At, int ProgressPct);

/// <summary>How a site's items, and the whole site, moved over time.</summary>
public sealed record SiteProgressHistoryResponse(IReadOnlyList<WorkItemReportResponse> Reports, IReadOnlyList<ProgressPointResponse> Overall);
