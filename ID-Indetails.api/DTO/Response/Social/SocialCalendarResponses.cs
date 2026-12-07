using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Social;

/// <summary>A post on the calendar.</summary>
/// <param name="At">When it went out, or when it is set (or asked) to.</param>
/// <param name="Day">The company-time day <paramref name="At"/> falls on, so the calendar needs no time-zone arithmetic.</param>
/// <param name="Time">The company-time hour and minute, as <c>HH:mm</c>.</param>
/// <param name="CanMove">Whether the caller may give it another time: someone who publishes sets it, anyone else asks for it.</param>
public sealed record SocialCalendarPostResponse(
    long Id,
    SocialPostStatus Status,
    DateTime At,
    DateOnly Day,
    string Time,
    string Caption,
    string? Pillar,
    int Pictures,
    string? ThumbnailUrl,
    IReadOnlyList<SocialPostTargetSummaryResponse> Targets,
    bool ByProton,
    bool CanMove);

public sealed record SocialCalendarHolidayResponse(DateOnly Day, string Name);

/// <summary>The posts of a span of days, with the company holidays that fall in it.</summary>
public sealed record SocialCalendarResponse(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<SocialCalendarPostResponse> Items,
    IReadOnlyList<SocialCalendarHolidayResponse> Holidays,
    bool CanManage,
    bool CanPublish,
    DateTime LinksExpireAt);

/// <summary>One square of the Instagram grid.</summary>
public sealed record SocialGridPostResponse(long Id, SocialPostStatus Status, DateTime At, string Caption, string? ThumbnailUrl);

/// <summary>
/// The Instagram profile as it will look: the posts still to come, the last to go out first, then the ones already out,
/// newest first.
/// </summary>
/// <param name="AccountName">The Instagram account; null when none is connected.</param>
public sealed record SocialGridResponse(
    string? AccountName, IReadOnlyList<SocialGridPostResponse> Upcoming, IReadOnlyList<SocialGridPostResponse> Published, DateTime LinksExpireAt);
