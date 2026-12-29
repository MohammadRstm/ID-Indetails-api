using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Execution;

/// <summary>
/// An Execution site's work items: the work types it has, each with a deadline inside the site's own, an optional start
/// and a weight. The weights add up to exactly 1, and the site's progress is the items' percentages by weight.
/// </summary>
public static class WorkItemRules
{
    public const int MaxItems = 50;

    public const int MaxReasonLength = 500;

    /// <summary>An item this many points under where it should be by today is behind.</summary>
    public const int BehindPoints = 20;

    /// <summary>One item as its site is being set up.</summary>
    /// <param name="Weight">Null to share the site equally, which then goes for every item.</param>
    public sealed record Planned(long WorkTypeId, DateOnly? StartsOn, DateOnly Deadline, decimal? Weight);

    /// <summary>One of a site's items, by name.</summary>
    public sealed record Dated(string Name, DateOnly Deadline);

    /// <summary>
    /// A site's items: at least one, each work type once, each inside the site's dates, and weights for all of them,
    /// adding up to 100%, or for none (they then share the site equally).
    /// </summary>
    public static RuleDenial? CheckItems(IReadOnlyList<Planned> items, DateOnly siteStart, DateOnly siteDeadline)
    {
        if (siteDeadline < siteStart)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "siteDeadline", "The site's deadline can't be before its start date.");
        }

        if (items.Count == 0)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "items", "Pick at least one work type.");
        }

        if (items.Select(i => i.WorkTypeId).Distinct().Count() != items.Count)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "items", "Pick each work type once.");
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (CheckDates(items[i], $"items[{i}]", siteStart, siteDeadline) is { } denial)
            {
                return denial;
            }
        }

        return CheckWeights(items.Select(i => i.Weight).ToList());
    }

    private static RuleDenial? CheckDates(Planned item, string field, DateOnly siteStart, DateOnly siteDeadline)
    {
        if (item.Deadline > siteDeadline)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, $"{field}.deadline", $"This is after the site's deadline ({siteDeadline:d MMM yyyy}).");
        }

        if (item.Deadline < siteStart)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, $"{field}.deadline", $"This is before the site starts ({siteStart:d MMM yyyy}).");
        }

        if (item.StartsOn < siteStart)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, $"{field}.startsOn", $"This is before the site starts ({siteStart:d MMM yyyy}).");
        }

        return item.StartsOn > item.Deadline
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, $"{field}.startsOn", "It can't start after its deadline.")
            : null;
    }

    private static RuleDenial? CheckWeights(IReadOnlyList<decimal?> weights)
    {
        if (weights.All(w => w is null))
        {
            return null;
        }

        for (var i = 0; i < weights.Count; i++)
        {
            if (weights[i] is not { } weight)
            {
                return RuleDenial.Invalid(ErrorCodes.ValidationFailed, $"items[{i}].weight", "Give every item a weight, or none of them.");
            }

            if (weight is <= 0 or > 1 || decimal.Round(weight, 4) != weight)
            {
                return RuleDenial.Invalid(ErrorCodes.ValidationFailed, $"items[{i}].weight", "A weight is above 0% and at most 100%, to two decimal places.");
            }
        }

        return weights.Sum() == 1
            ? null
            : RuleDenial.Invalid(ErrorCodes.ValidationFailed, "items", "The weights must add up to 100%.");
    }

    /// <summary>The items' weights as given, or equal ones when none was given.</summary>
    public static IReadOnlyList<decimal> WeightsOf(IReadOnlyList<Planned> items)
        => items.All(i => i.Weight is null)
            ? ProjectDepartmentRules.EqualShares(items.Count)
            : items.Select(i => i.Weight ?? 0).ToList();

    /// <summary>Whether the weights are the ones an equal split gives, in any order.</summary>
    public static bool AreEqual(IReadOnlyCollection<decimal> weights)
        => weights.Order().SequenceEqual(ProjectDepartmentRules.EqualShares(weights.Count).Order());

    /// <summary>A starting figure is only for an item being put on the site: one already there is corrected, with a reason.</summary>
    public static RuleDenial? CheckStartingFigure(bool given, bool alreadyOnSite, int index)
        => given && alreadyOnSite
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, $"items[{index}].progressPct", "This item is already on the site: correct its percentage instead.")
            : null;

    /// <summary>
    /// A new deadline for a site that has items: it needs one, and an item can't end after it. The items that would are
    /// moved with it when asked for; otherwise the change is refused, naming them.
    /// </summary>
    public static RuleDenial? CheckSiteDeadline(DateOnly? deadline, IReadOnlyList<Dated> items, bool moveItems)
    {
        if (items.Count == 0)
        {
            return null;
        }

        if (deadline is not { } day)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "targetDate", "This site's work types have deadlines, so it needs one too.");
        }

        var past = items.Where(i => i.Deadline > day).OrderBy(i => i.Deadline).Select(i => $"{i.Name} ({i.Deadline:d MMM yyyy})").ToList();
        return past.Count == 0 || moveItems
            ? null
            : RuleDenial.BusinessRule(ErrorCodes.WorkItemsPastDeadline,
                $"These end after the site's new deadline: {string.Join(", ", past)}. Move them to it too, or change their deadlines first.");
    }

    /// <summary>
    /// The site's progress: its items' percentages by weight, rounded down, so 100% is only ever a site whose every item
    /// is done. Rounded to a tenth first: an equal split's weights are a hair off (0.3333), and 60% of a third is 20%.
    /// </summary>
    public static byte Overall(IReadOnlyCollection<(decimal Weight, byte ProgressPct)> items)
        => items.Count > 0 && items.All(i => i.ProgressPct == 100)
            ? (byte)100
            : (byte)Math.Min(99, Math.Floor(Math.Round(items.Sum(i => i.Weight * i.ProgressPct), 1)));

    /// <summary>
    /// Where an item should be by the start of <paramref name="today"/>, working evenly from its start to the end of its
    /// deadline. Null while nobody knows when it starts.
    /// </summary>
    public static int? PlannedPct(DateOnly? start, DateOnly deadline, DateOnly today)
    {
        if (start is not { } from)
        {
            return null;
        }

        var days = deadline.DayNumber - from.DayNumber + 1;
        return days <= 0 ? 100 : Math.Clamp((today.DayNumber - from.DayNumber) * 100 / days, 0, 100);
    }

    public static WorkItemState StateOf(byte progressPct, DateOnly? start, DateOnly deadline, DateOnly today)
    {
        if (progressPct == 100)
        {
            return WorkItemState.Done;
        }

        if (today > deadline)
        {
            return WorkItemState.Late;
        }

        if (PlannedPct(start, deadline, today) is { } planned && planned - progressPct >= BehindPoints)
        {
            return WorkItemState.Behind;
        }

        return progressPct == 0 && (start is null || start > today) ? WorkItemState.NotStarted : WorkItemState.OnTrack;
    }

    /// <summary>
    /// What logged work says of a project's progress: on a site, one of its work items and how far along that is now; on a
    /// Design project, neither.
    /// </summary>
    /// <param name="items">The items work on the site can be about; none when it isn't set up yet.</param>
    public static RuleDenial? CheckReport(string domainCode, IReadOnlyCollection<long> items, long? workItemId, int? progressPct)
    {
        if (domainCode != DomainCodes.Execution)
        {
            return workItemId is null && progressPct is null
                ? null
                : RuleDenial.Invalid(ErrorCodes.ValidationFailed, workItemId is null ? "progressPct" : "workItemId",
                    "Only work on an Execution site has a work type and a percentage.");
        }

        if (items.Count == 0)
        {
            return RuleDenial.BusinessRule(ErrorCodes.SiteNotSetUp,
                "This site has no work types yet. Its owner or an Execution admin picks them on the site's page first.");
        }

        if (workItemId is not { } id || !items.Contains(id))
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "workItemId", workItemId is null ? "Pick a work type." : "Pick one of this site's work types.");
        }

        return progressPct is null ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "progressPct", "Say how far along it is now.") : null;
    }

    /// <summary>
    /// When the percentage logged with work counts from: the end of the work, or, for work still ahead, when it was logged
    /// or last changed. The latest percentage of an item, by this or by when it was corrected, is where the item is.
    /// </summary>
    public static DateTime SaidAt(DateTime endedAt, DateTime loggedAt) => endedAt < loggedAt ? endedAt : loggedAt;

    /// <summary>A correction changes the figure.</summary>
    public static RuleDenial? CheckCorrection(byte current, int next)
        => next == current
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "progressPct", $"It is already at {current}%.")
            : null;
}
