using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Execution;

/// <summary>
/// What an active Execution site needs its lead's attention for: a deadline that is near or has passed (the site's own,
/// and each work item's), an item well behind its plan, and an item under way that nothing was said of for a week.
/// </summary>
public static class SiteWarningRules
{
    /// <summary>A deadline this many days away, or fewer, is near.</summary>
    public const int NearDays = 7;

    public const int QuietDays = 7;

    /// <summary>One of a site's items as it stands.</summary>
    /// <param name="Start">When it counts from; null while nobody knows.</param>
    /// <param name="LastSaidOn">The last day its percentage was said, with hours or without, or, before any, the day it was put on the site.</param>
    public sealed record Item(long Id, byte ProgressPct, DateOnly? Start, DateOnly Deadline, DateOnly LastSaidOn);

    /// <param name="ItemId">Null for the site's own deadline.</param>
    /// <param name="Day">The deadline it is about or, for a quiet item, the day it has been quiet since.</param>
    /// <param name="Days">How many days are left to the deadline, or have passed since <paramref name="Day"/>.</param>
    public sealed record Warning(SiteWarningKind Kind, long? ItemId, DateOnly Day, int Days);

    /// <summary>The site's own warning first, then each item's. An item due with its site is covered by the site's deadline.</summary>
    public static IReadOnlyList<Warning> Of(byte siteProgressPct, DateOnly? siteDeadline, IReadOnlyList<Item> items, DateOnly today)
    {
        var warnings = new List<Warning>();
        if (siteDeadline is { } siteDue && siteProgressPct < 100 && CheckDeadline(null, siteDue, today) is { } siteWarning)
        {
            warnings.Add(siteWarning);
        }

        foreach (var item in items.Where(i => i.ProgressPct < 100))
        {
            if (item.Deadline != siteDeadline && CheckDeadline(item.Id, item.Deadline, today) is { } due)
            {
                warnings.Add(due);
            }

            if (WorkItemRules.StateOf(item.ProgressPct, item.Start, item.Deadline, today) == WorkItemState.Behind)
            {
                warnings.Add(new Warning(SiteWarningKind.Behind, item.Id, item.Deadline, item.Deadline.DayNumber - today.DayNumber));
            }

            if (CheckQuiet(item, today) is { } quiet)
            {
                warnings.Add(quiet);
            }
        }

        return warnings;
    }

    private static Warning? CheckDeadline(long? itemId, DateOnly deadline, DateOnly today)
    {
        var left = deadline.DayNumber - today.DayNumber;
        return left < 0 ? new Warning(SiteWarningKind.DeadlinePassed, itemId, deadline, -left)
            : left <= NearDays ? new Warning(SiteWarningKind.DeadlineNear, itemId, deadline, left)
            : null;
    }

    /// <summary>An item with no start isn't under way yet; one that should have started counts from that day.</summary>
    private static Warning? CheckQuiet(Item item, DateOnly today)
    {
        if (item.Start is not { } start)
        {
            return null;
        }

        var since = start > item.LastSaidOn ? start : item.LastSaidOn;
        var days = today.DayNumber - since.DayNumber;
        return days >= QuietDays ? new Warning(SiteWarningKind.Quiet, item.Id, since, days) : null;
    }

    /// <summary>
    /// What a warning is sent once under (at most 64 characters): it holds the deadline, or the day the item went quiet,
    /// so a new deadline or another quiet week warns again.
    /// </summary>
    public static string KeyOf(long siteId, SiteWarningKind kind, long? itemId, DateOnly day)
        => $"{(itemId is { } id ? $"work-item-{id}" : $"site-{siteId}")}-{kind.ToString().ToLowerInvariant()}-{day:yyyy-MM-dd}";
}
