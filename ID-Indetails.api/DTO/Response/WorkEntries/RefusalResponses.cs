using ID_Indetails.api.DTO.Response.Files;

namespace ID_Indetails.api.DTO.Response.WorkEntries;

/// <summary>Logged time a super admin refused: it counts nowhere.</summary>
/// <param name="Day">The company day it was on.</param>
/// <param name="LogStartedAt">When the log it was cut from started, before the refusal.</param>
/// <param name="RelogOpen">Whether the person may log this time again.</param>
/// <param name="Attachment">The log's file, when the whole log was refused.</param>
public sealed record RefusedHoursResponse(
    long Id,
    DateOnly Day,
    WorkEntryPersonResponse Person,
    WorkEntryProjectResponse Project,
    string Description,
    DateTime StartedAt,
    DateTime EndedAt,
    int Minutes,
    DateTime LogStartedAt,
    DateTime LogEndedAt,
    string Reason,
    WorkEntryPersonResponse RefusedBy,
    DateTime RefusedAt,
    bool RelogOpen,
    FileResponse? Attachment);

/// <summary>
/// What refusing the time would do. The month is worked out as if it had ended with its remaining days worked in full.
/// </summary>
/// <param name="RefusedMinutes">The logged minutes refused.</param>
/// <param name="Before">The day and month as they stand.</param>
/// <param name="ExcuseGaveWay">Whether an excuse of that month gave way to hours the person logged: refusing hours doesn't bring it back.</param>
public sealed record RefusalPreviewResponse(DateOnly Day, int RefusedMinutes, RefusalFiguresResponse Before, RefusalFiguresResponse After, bool ExcuseGaveWay);

/// <param name="DayMinutes">What counts that day: the time logged, with the paid break taken where it counts.</param>
/// <param name="ShortMinutes">The month's short hours; null for someone no hours are expected of.</param>
/// <param name="Pay">The month's pay; null without <c>salary:view</c>, or for someone with no salary.</param>
public sealed record RefusalFiguresResponse(int DayMinutes, int? ShortMinutes, decimal? Pay, string? Currency);
