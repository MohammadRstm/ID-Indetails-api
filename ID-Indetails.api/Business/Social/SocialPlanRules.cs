using System.Globalization;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>
/// "Plan with Proton" runs (docs/social-media.md, "Planning with Proton"): the period a run may plan, what it is
/// expected to cost, how a run ends from its campaigns, and the request Proton is given for each campaign. Pure.
/// </summary>
public static class SocialPlanRules
{
    public const int MaxCampaigns = 10;

    /// <summary>The longest period one run plans, both ends counted.</summary>
    public const int MaxDays = 31;

    public const int MaxErrorLength = 500;

    public const int MaxSummaryLength = 2000;

    /// <summary>How long after it ended a run still shows as the Calendar's current one.</summary>
    public static readonly TimeSpan ShownAfterEnd = TimeSpan.FromHours(12);

    /// <summary>A run's expected cost in USD, and how many past campaigns it rests on (0 for the fallback).</summary>
    public sealed record Estimate(decimal Usd, int BasedOnRuns);

    /// <summary>
    /// Why a period can't be planned, or null when it can: it starts tomorrow at the earliest (company days), ends on or
    /// after its start, and spans at most <see cref="MaxDays"/> days.
    /// </summary>
    public static string? PeriodProblem(DateOnly from, DateOnly to, DateOnly today)
    {
        if (from <= today)
        {
            return "The period starts tomorrow at the earliest.";
        }

        if (to < from)
        {
            return "The last day comes before the first.";
        }

        return to.DayNumber - from.DayNumber + 1 > MaxDays ? $"A run plans at most {MaxDays} days." : null;
    }

    /// <summary>
    /// What a run of <paramref name="campaigns"/> campaigns is expected to cost: the median cost of one campaign in
    /// <paramref name="recentCosts"/> (the latest finished ones that cost something) times the campaigns. With fewer than
    /// <paramref name="minRuns"/> of them, <paramref name="fallbackPerCampaign"/> stands in, based on none.
    /// </summary>
    public static Estimate EstimateOf(IReadOnlyList<decimal> recentCosts, int campaigns, int minRuns, decimal fallbackPerCampaign)
    {
        var costs = recentCosts.Where(c => c > 0).ToList();
        return costs.Count < minRuns
            ? new Estimate(Math.Round(fallbackPerCampaign * campaigns, 4), 0)
            : new Estimate(Math.Round(Median(costs) * campaigns, 4), costs.Count);
    }

    public static decimal Median(IReadOnlyList<decimal> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    /// <summary>
    /// How a run that went to its end finishes: done when every campaign was planned, failed otherwise. A stopped run
    /// stays stopped whatever its campaigns.
    /// </summary>
    public static SocialPlanRunStatus Outcome(IReadOnlyCollection<SocialPlanCampaignStatus> campaigns)
        => campaigns.Count > 0 && campaigns.All(c => c == SocialPlanCampaignStatus.Done) ? SocialPlanRunStatus.Done : SocialPlanRunStatus.Failed;

    /// <summary>Whether a run still holds the company's one place: it is waiting or being planned.</summary>
    public static bool IsGoingOn(SocialPlanRunStatus status) => status is SocialPlanRunStatus.Queued or SocialPlanRunStatus.Running;

    /// <summary>Whether the Calendar shows the run as its current one: going on, or ended within <see cref="ShownAfterEnd"/>.</summary>
    public static bool IsCurrent(SocialPlanRunStatus status, DateTime? finishedAt, DateTime now)
        => IsGoingOn(status) || finishedAt is null || now - finishedAt.Value <= ShownAfterEnd;

    /// <summary>Text kept on a campaign's row: trimmed, cut to <paramref name="max"/> characters, null when empty.</summary>
    public static string? Cut(string? text, int max)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length <= max ? trimmed : trimmed[..(max - 1)].TrimEnd() + "…";
    }

    /// <summary>
    /// The request Proton is given for one campaign, written by the server: never text a client sent. The campaign's
    /// name is quoted as the data it is.
    /// </summary>
    public static string Request(string campaignName, long campaignId, DateOnly from, DateOnly to)
    {
        static string Day(DateOnly day) => day.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture);
        return $"Plan the social media campaign \"{campaignName}\" (campaign_id {campaignId}) for the period from {Day(from)} to {Day(to)}, "
            + "following your instructions for planning a span of posts. First read the campaign (get_social_campaign), its project's "
            + "website material and pictures (get_social_material), the project's files if you can read them, and the posts and "
            + "analytics of the last two months, starting with the findings (get_social_findings) if you can read them. Then schedule the campaign's posts across that period, on days inside it only, with "
            + $"schedule_social_campaign and campaign_id {campaignId}. Nobody is reading along: don't ask questions or offer options. "
            + "Then summarise in a few lines what you scheduled, and which finding each choice rests on when one did.";
    }
}
