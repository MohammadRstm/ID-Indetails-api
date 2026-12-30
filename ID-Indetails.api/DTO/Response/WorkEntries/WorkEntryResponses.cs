using ID_Indetails.api.DTO.Response.Files;
namespace ID_Indetails.api.DTO.Response.WorkEntries;

/// <param name="Domain">Its business: a Design project or an Execution site.</param>
public sealed record WorkEntryProjectResponse(long Id, string Title, string? Icon, string? Tint, string Domain);

public sealed record WorkEntryPersonResponse(long Id, string Name);

/// <param name="OvertimeMinutes">The part of it that is overtime, taking the person's whole day into account; the rest is normal time.</param>
/// <param name="CanEdit">Whether the caller may still edit or delete it: their own entry, within the edit window, on a project that accepts work, and in the current month (past months never change).</param>
/// <param name="OutsideScope">Work the client asked for beyond the project's original scope.</param>
/// <param name="WorkItemId">On an Execution site, the work item worked on; null on a Design project, as the next two are.</param>
/// <param name="WorkType">The name of that item's work type.</param>
/// <param name="ProgressPct">How far along the item was after this work, as its writer said.</param>
public sealed record WorkEntryResponse(
    long Id,
    WorkEntryPersonResponse Person,
    WorkEntryProjectResponse Project,
    string Description,
    DateTime StartedAt,
    DateTime EndedAt,
    int Minutes,
    int OvertimeMinutes,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    bool CanEdit,
    int CommentCount,
    FileResponse? Attachment,
    bool OutsideScope,
    long? WorkItemId,
    string? WorkType,
    int? ProgressPct);

/// <param name="Role">super_admin, admin or employee, for the badge next to the name.</param>
public sealed record WorkEntryCommentAuthorResponse(long Id, string Name, string Role);

public sealed record WorkEntryCommentResponse(long Id, WorkEntryCommentAuthorResponse Author, string Body, bool SentToGroup, DateTime CreatedAt);

/// <param name="SameDay">The same person's other entries on the same project that day (company time zone), oldest first.</param>
public sealed record WorkEntryDetailResponse(
    WorkEntryResponse Entry,
    IReadOnlyList<WorkEntryCommentResponse> Comments,
    IReadOnlyList<WorkEntryResponse> SameDay);
