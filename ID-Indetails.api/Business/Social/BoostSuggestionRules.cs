using System.Globalization;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>
/// Which published posts are worth boosting (docs/social-media.md, "Worth boosting"). Pure. It is a suggestion only: it
/// never sets a budget and never boosts. Two things count:
/// <list type="bullet">
/// <item>the company's mark: the project types it mostly gets, by count and agreed revenue over the last three years,
/// their usual size and where their clients live;</item>
/// <item>how the post did on its own against the same platform's posts.</item>
/// </list>
/// Every suggestion says why, in words.
/// </summary>
public static class BoostSuggestionRules
{
    /// <summary>How far back the client projects that make the mark go.</summary>
    public const int MarkYears = 3;

    /// <summary>A type with at least this share of the weight is part of the mark.</summary>
    public const decimal MarkShare = 0.15m;

    /// <summary>The top this many types are part of the mark whatever their share.</summary>
    public const int MarkTop = 3;

    /// <summary>A type needs this many projects with an area before it has a usual size.</summary>
    public const int SizeMinProjects = 3;

    /// <summary>How many countries are suggested for a type's boost.</summary>
    public const int Countries = 3;

    /// <summary>How many posts are suggested.</summary>
    public const int Suggestions = 5;

    /// <summary>Posts older than this aren't suggested.</summary>
    public const int LookbackDays = 180;

    /// <summary>A post is compared with the same platform's posts of this many days.</summary>
    public const int PeerDays = 90;

    /// <summary>A post younger than this hasn't settled its figures yet.</summary>
    public const int SettleDays = 2;

    /// <summary>A post boosted within this many days isn't suggested again.</summary>
    public const int BoostedDays = 30;

    /// <summary>A post is fully fresh up to this age, then counts less until <see cref="LookbackDays"/>.</summary>
    public const int FreshDays = 60;

    public const int FitPoints = 50;
    public const int SizePoints = 10;
    public const int PerformancePoints = 35;
    public const int FreshPoints = 5;

    /// <summary>A client project of the last <see cref="MarkYears"/> years.</summary>
    /// <param name="RevenueUsd">Its agreed revenue from the shared calculator, USD net of TVA.</param>
    /// <param name="ClientCountry">Where its client lives (ISO code), when known.</param>
    public sealed record MarkProject(long ProjectId, long? ClientId, long? TypeId, string? TypeName, decimal? AreaM2, decimal RevenueUsd, string? ClientCountry);

    /// <param name="Weight">Half its share of the projects with a type, half its share of their agreed revenue; 0 to 1.</param>
    /// <param name="UsualAreaFrom">The 25th percentile of its projects' areas, with at least <see cref="SizeMinProjects"/> of them.</param>
    /// <param name="UsualAreaTo">The 75th percentile.</param>
    /// <param name="Countries">Where its clients live, most clients first.</param>
    public sealed record MarkType(
        long TypeId,
        string Name,
        int Projects,
        decimal Weight,
        decimal? UsualAreaFrom,
        decimal? UsualAreaTo,
        IReadOnlyList<string> Countries,
        bool InMark);

    /// <param name="Types">Heaviest first.</param>
    /// <param name="WithoutType">Projects left out of the mark because they have no type.</param>
    /// <param name="ClientsWithoutCountry">Clients of these projects with no country.</param>
    public sealed record Mark(IReadOnlyList<MarkType> Types, int Projects, int WithoutType, int WithoutArea, int ClientsWithoutCountry);

    /// <summary>The project a post shows.</summary>
    public sealed record PostProject(long ProjectId, string Title, long? TypeId, decimal? AreaM2);

    /// <summary>One published place of a post (its Facebook post, its Instagram post or reel).</summary>
    /// <param name="Reach">The platform's latest reach; null when it gave none.</param>
    /// <param name="BoostedRecently">Boosted now, or within <see cref="BoostedDays"/> days.</param>
    public sealed record Candidate(
        long TargetId,
        long PostId,
        SocialPlatform Platform,
        DateOnly PublishedOn,
        long? Reach,
        long Interactions,
        PostProject? Project,
        bool BoostedRecently);

    /// <param name="Score">Out of 100.</param>
    /// <param name="Countries">Where the post's type's clients live, to show the boost there too; empty when unknown.</param>
    public sealed record Suggestion(
        long TargetId,
        long PostId,
        SocialPlatform Platform,
        int Score,
        long? ProjectId,
        string? TypeName,
        IReadOnlyList<string> Reasons,
        IReadOnlyList<string> Countries);

    public static Mark MarkOf(IReadOnlyList<MarkProject> projects)
    {
        var typed = projects.Where(p => p.TypeId is not null).ToList();
        var revenue = typed.Sum(p => Math.Max(p.RevenueUsd, 0));
        var weighed = typed
            .GroupBy(p => p.TypeId!.Value)
            .Select(g =>
            {
                var countShare = (decimal)g.Count() / typed.Count;
                var weight = revenue > 0 ? (countShare + g.Sum(p => Math.Max(p.RevenueUsd, 0)) / revenue) / 2 : countShare;
                return (Group: g, Weight: weight);
            })
            .OrderByDescending(t => t.Weight)
            .ThenByDescending(t => t.Group.Count())
            .ThenBy(t => t.Group.First().TypeName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var types = weighed.Select((t, index) =>
        {
            var areas = t.Group.Where(p => p.AreaM2 is > 0).Select(p => p.AreaM2!.Value).Order().ToList();
            var usual = areas.Count >= SizeMinProjects ? (Percentile(areas, 0.25m), Percentile(areas, 0.75m)) : ((decimal?)null, (decimal?)null);
            return new MarkType(
                t.Group.Key,
                t.Group.First().TypeName ?? "",
                t.Group.Count(),
                Math.Round(t.Weight, 4),
                usual.Item1,
                usual.Item2,
                CountriesOf(t.Group),
                t.Weight >= MarkShare || index < MarkTop);
        }).ToList();

        var clientsWithoutCountry = projects
            .Where(p => p.ClientId is not null && string.IsNullOrEmpty(p.ClientCountry))
            .Select(p => p.ClientId)
            .Distinct()
            .Count();
        return new Mark(types, projects.Count, projects.Count - typed.Count, projects.Count(p => p.AreaM2 is not > 0), clientsWithoutCountry);
    }

    /// <summary>
    /// The posts most worth boosting, best first: fit with the mark (50), the usual size (10), how it did against the same
    /// platform's posts of the last <see cref="PeerDays"/> days (35) and freshness (5). Posts boosted lately, younger than
    /// <see cref="SettleDays"/> days or older than <see cref="LookbackDays"/> days are left out.
    /// </summary>
    public static IReadOnlyList<Suggestion> Rank(IReadOnlyList<Candidate> candidates, Mark mark, DateOnly today, int limit = Suggestions)
    {
        var byType = mark.Types.ToDictionary(t => t.TypeId);
        var top = mark.Types.Count > 0 ? mark.Types[0].Weight : 0;
        var peers = candidates
            .Where(c => Age(c, today) <= PeerDays)
            .GroupBy(c => c.Platform)
            .ToDictionary(g => g.Key, g => g.ToList());

        return candidates
            .Where(c => !c.BoostedRecently && Age(c, today) >= SettleDays && Age(c, today) <= LookbackDays)
            .Select(c => Score(c, byType, top, peers.GetValueOrDefault(c.Platform) ?? [c], today))
            .OrderByDescending(s => s.Suggestion.Score)
            .ThenByDescending(s => s.PublishedOn)
            .ThenBy(s => s.Suggestion.TargetId)
            .Take(limit)
            .Select(s => s.Suggestion)
            .ToList();
    }

    /// <summary>Where a value sits among others, 0 to 1: the share below it, ties counting half.</summary>
    public static decimal PercentileOf(decimal value, IReadOnlyList<decimal> among)
        => among.Count == 0
            ? 0.5m
            : (among.Count(v => v < value) + among.Count(v => v == value) / 2m) / among.Count;

    /// <summary>Points for freshness: full up to <see cref="FreshDays"/> days, none from <see cref="LookbackDays"/>.</summary>
    public static decimal Freshness(int ageDays)
        => ageDays <= FreshDays ? FreshPoints
            : ageDays >= LookbackDays ? 0
            : FreshPoints * (LookbackDays - ageDays) / (decimal)(LookbackDays - FreshDays);

    private static (Suggestion Suggestion, DateOnly PublishedOn) Score(
        Candidate c,
        IReadOnlyDictionary<long, MarkType> byType,
        decimal top,
        IReadOnlyList<Candidate> peers,
        DateOnly today)
    {
        var reasons = new List<string>();
        var type = c.Project?.TypeId is { } typeId ? byType.GetValueOrDefault(typeId) : null;

        decimal fit = 0;
        if (c.Project is null)
        {
            reasons.Add("Not linked to a project, so ranked on its figures only.");
        }
        else if (c.Project.TypeId is null)
        {
            reasons.Add($"Its project ({c.Project.Title}) has no type yet, so it can't be matched with your usual work.");
        }
        else if (type is null)
        {
            reasons.Add("Its project's type isn't among your client projects of the last three years.");
        }
        else
        {
            fit = top > 0 ? FitPoints * type.Weight / top : 0;
            reasons.Add(type.Weight >= MarkShare
                ?$"{type.Name}: {Pct(type.Weight)} of your work of the last three years."
                : $"{type.Name}: only {Pct(type.Weight)} of your work of the last three years.");
        }

        decimal size = 0;
        if (type is { UsualAreaFrom: { } from, UsualAreaTo: { } to } && c.Project?.AreaM2 is { } area)
        {
            if (area >= from && area <= to)
            {
                size = SizePoints;
                reasons.Add($"{Num(area)} m², in your usual {type.Name.ToLowerInvariant()} range ({Num(from)} to {Num(to)} m²).");
            }
            else
            {
                reasons.Add($"{Num(area)} m², outside your usual {type.Name.ToLowerInvariant()} range ({Num(from)} to {Num(to)} m²).");
            }
        }

        var reachP = PercentileOf(c.Reach ?? 0, peers.Select(p => (decimal)(p.Reach ?? 0)).ToList());
        var rateP = PercentileOf(Rate(c), peers.Select(Rate).ToList());
        var performance = PerformancePoints * (reachP + rateP) / 2;
        var platform = c.Platform == SocialPlatform.Instagram ? "Instagram" : "Facebook";
        if (reachP >= 0.75m)
        {
            reasons.Add($"Reach in the top {TopShare(reachP)} of {platform} posts of the last {PeerDays} days.");
        }

        if (rateP >= 0.75m)
        {
            reasons.Add($"Interactions per person reached in the top {TopShare(rateP)} of {platform} posts.");
        }

        if (reachP < 0.5m && rateP < 0.5m)
        {
            reasons.Add($"Below the middle of {platform} posts on its own.");
        }

        var score = (int)Math.Round(fit + size + performance + Freshness(Age(c, today)), MidpointRounding.AwayFromZero);
        return (new Suggestion(c.TargetId, c.PostId, c.Platform, score, c.Project?.ProjectId, type?.Name, reasons, type?.Countries ?? []), c.PublishedOn);
    }

    private static decimal Rate(Candidate c) => c.Reach is > 0 ? (decimal)c.Interactions / c.Reach.Value : 0;

    private static int Age(Candidate c, DateOnly today) => today.DayNumber - c.PublishedOn.DayNumber;

    private static IReadOnlyList<string> CountriesOf(IEnumerable<MarkProject> projects)
        => projects
            .Where(p => !string.IsNullOrEmpty(p.ClientCountry))
            .Select(p => (Client: p.ClientId ?? -p.ProjectId, Country: p.ClientCountry!))
            .Distinct()
            .GroupBy(p => p.Country)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(Countries)
            .Select(g => g.Key)
            .ToList();

    /// <summary>Linear between the closest ranks, on values already in order.</summary>
    private static decimal Percentile(IReadOnlyList<decimal> ordered, decimal p)
    {
        var rank = p * (ordered.Count - 1);
        var low = (int)Math.Floor(rank);
        var high = (int)Math.Ceiling(rank);
        return Math.Round(ordered[low] + (ordered[high] - ordered[low]) * (rank - low), 2);
    }

    private static string Pct(decimal share) => $"{Math.Round(share * 100, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture)}%";

    private static string TopShare(decimal percentile) => $"{Math.Max(1, Math.Ceiling((1 - percentile) * 100)).ToString("0", CultureInfo.InvariantCulture)}%";

    private static string Num(decimal value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);
}
