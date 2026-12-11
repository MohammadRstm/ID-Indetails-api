using System.ComponentModel;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Proton.Tools;

public sealed record SocialAdsInput
{
    [Description("The first day (yyyy-MM-dd, company time). Leave both out for the last 30 days.")]
    public DateOnly? From { get; init; }

    [Description("The last day, at most 366 days after the first.")]
    public DateOnly? To { get; init; }
}

/// <param name="Spend">In <c>Currency</c>, the ad account's.</param>
/// <param name="Reach">Each day's reach added up, so someone reached on two days counts twice.</param>
public sealed record SocialAdLine(
    long Id, string Name, string Goal, string Status, bool FromHourline, long? PostId, string? Where,
    decimal Spend, long Reach, long Clicks, long Messages, long Leads, string? Starts, string? Ends);

/// <param name="Reach">Each day's reach added up, so someone reached on two days counts twice.</param>
public sealed record SocialAdsReport(
    DateOnly From, DateOnly To, bool Connected, string? LastRead, string? Currency,
    decimal Spend, long Reach, long Clicks, long Messages, long Leads, decimal? CostPerMessage, decimal? CostPerLead,
    decimal? CapPerBoost, decimal? CapPerMonth, decimal SpentThisMonth, IReadOnlyList<SocialAdLine> Campaigns);

/// <summary>What the company's ads spent and brought over a span, from the figures Hourline reads from Meta each day.</summary>
public sealed class GetSocialAdsTool(ISocialAdsService ads, IClock clock) : ProtonTool<SocialAdsInput>
{
    public override string Name => "get_social_ads";

    public override string Description =>
        "What the company's Facebook and Instagram ads spent and brought over a span of days (the last 30 by default): the " +
        "spend, reach, clicks, chats started (messages) and leads, the cost per message and per lead, the spending caps and this " +
        "month's spend, and each campaign (boosts made in Hourline and campaigns made in Ads Manager) with its goal, status and " +
        "results. Ad spend is a company expense, never a project's. The figures are Meta's own, read once a day; say when. " +
        "Reach, the total's and each campaign's, is each day's reach added up, so someone reached on two days counts twice: " +
        "call it daily reach added up, never how many people saw an ad.";

    public override ProtonEndpoint Endpoint { get; } = ProtonEndpoint.Of<SocialAdsController>(nameof(SocialAdsController.Get));

    public override string? OnlyInDomain => DomainCodes.Social;

    protected override async Task<ProtonToolOutput> RunAsync(SocialAdsInput input, ProtonToolContext context, CancellationToken cancellationToken)
    {
        var query = new SocialAdsQuery { From = input.From, To = input.To };
        await context.ValidateAsync(query, cancellationToken);
        var report = await ads.GetAsync(query, cancellationToken);
        var t = report.Totals;
        return new ProtonToolOutput(
            new SocialAdsReport(
                report.From, report.To, report.Connected, report.LastReadAt is { } read ? clock.Local(read) : null, t.Currency,
                t.Spend, t.Reach, t.Clicks, t.Messages, t.Leads, t.CostPerMessage, t.CostPerLead,
                report.Caps.PerBoost, report.Caps.PerMonth, report.Caps.SpentThisMonth,
                report.Campaigns.Select(c => new SocialAdLine(
                    c.Id, c.Name, SocialWords.Of(c.Goal), SocialWords.Of(c.Status), c.FromHourline, c.PostId,
                    c.Platform is { } platform ? SocialWords.Of(platform) : null,
                    c.Spend, c.Reach, c.Clicks, c.Messages, c.Leads,
                    c.StartsAt is { } start ? clock.Local(start) : null, c.EndsAt is { } end ? clock.Local(end) : null)).ToList()),
            []);
    }
}

public sealed record SocialLeadsInput
{
    [Description("Only leads in this state: new, contacted, became_client or not_interested. Leave out for all.")]
    public SocialLeadStatus? Status { get; init; }

    [Description("Words in a lead's name, phone, email or form.")]
    public string? Search { get; init; }
}

public sealed record SocialLeadLine(
    long Id, string? Name, string? Phone, string? Email, string? Form, string? Campaign, string Sent, string Status, bool BecameClient,
    IReadOnlyList<SocialLeadAnswer> Answers);

public sealed record SocialLeadsReport(int Total, int New, IReadOnlyList<SocialLeadLine> Latest);

/// <summary>The people who filled in the company's ad forms, newest first. Personal data, for holders of social_leads:view.</summary>
public sealed class GetSocialLeadsTool(ISocialLeadsService leads, IClock clock) : ProtonTool<SocialLeadsInput>
{
    private const int Max = 30;

    public override string Name => "get_social_leads";

    public override string Description =>
        "The people who filled in the company's Facebook and Instagram ad forms (leads), newest first: name, phone, email, the form " +
        "and campaign they came from, what they answered on the form (the kind of project, budget, when to start...), when, and whether someone contacted them, they became a client or weren't interested. " +
        "Personal details: give them only to the person asking, never in a message to anyone else.";

    public override ProtonEndpoint Endpoint { get; } = ProtonEndpoint.Of<SocialLeadsController>(nameof(SocialLeadsController.List));

    public override string? OnlyInDomain => DomainCodes.Social;

    protected override async Task<ProtonToolOutput> RunAsync(SocialLeadsInput input, ProtonToolContext context, CancellationToken cancellationToken)
    {
        var query = new SocialLeadsQuery { Status = input.Status, Search = input.Search, PageSize = Max };
        await context.ValidateAsync(query, cancellationToken);
        var page = await leads.ListAsync(query, cancellationToken);
        return new ProtonToolOutput(
            new SocialLeadsReport(
                page.TotalCount,
                page.NewCount,
                page.Items.Select(l => new SocialLeadLine(
                    l.Id, l.FullName, l.Phone, l.Email, l.FormName, l.CampaignName, clock.Local(l.SentAt), SocialWords.Of(l.Status), l.ClientId is not null, l.Answers)).ToList()),
            []);
    }
}

/// <param name="Share">Its share of the company's work, 0 to 1: half by number of client projects, half by agreed revenue.</param>
/// <param name="UsualArea">The middle half of its projects' areas, e.g. "300 to 500 m²"; null with fewer than three areas.</param>
public sealed record SocialMarkLine(string Type, int Projects, decimal Share, string? UsualArea, IReadOnlyList<string> ClientsLiveIn, bool InMark);

public sealed record SocialBoostIdea(
    long PostId, string Where, string WentOut, string Text, int Score, string? Project, string? Type,
    long? Reach, long Interactions, IReadOnlyList<string> Why, IReadOnlyList<string> AlsoShowIn);

/// <param name="Missing">What the mark couldn't count, so the user knows how far to trust it.</param>
public sealed record SocialBoostIdeas(
    string Since, IReadOnlyList<SocialMarkLine> Mark, IReadOnlyList<SocialBoostIdea> Posts, IReadOnlyList<string> Missing, string? FiguresRead);

/// <summary>Which published posts are worth boosting, ranked by the company's mark and how each did. A suggestion only.</summary>
public sealed class SuggestSocialBoostsTool(ISocialBoostSuggestionService suggestions, IClock clock) : ProtonTool<NoSettingsInput>
{
    public override string Name => "suggest_social_boosts";

    public override string Description =>
        "Which published posts are most worth boosting, best first, each with a score out of 100 and its reasons. The score " +
        "weighs the company's mark (the project types it mostly gets, by number of client projects and agreed revenue over the " +
        "last three years: 50 points), whether the post's project is of the usual size (10), how the post did against the same " +
        "platform's posts of the last 90 days (35) and how fresh it is (5). Posts boosted in the last 30 days are left out. It " +
        "also gives the mark itself and the countries the clients of each type live in, to suggest where a boost could show. A " +
        "suggestion only: it never sets a budget and never boosts.";

    public override ProtonEndpoint Endpoint { get; } = ProtonEndpoint.Of<SocialAdsController>(nameof(SocialAdsController.Suggestions));

    public override string? OnlyInDomain => DomainCodes.Social;

    protected override async Task<ProtonToolOutput> RunAsync(NoSettingsInput input, ProtonToolContext context, CancellationToken cancellationToken)
    {
        var r = await suggestions.GetAsync(cancellationToken);
        var missing = new List<string>();
        if (r.ProjectsWithoutType > 0)
        {
            missing.Add($"{r.ProjectsWithoutType} of {r.Projects} client projects have no type, so they aren't in the mark.");
        }

        if (r.ProjectsWithoutArea > 0)
        {
            missing.Add($"{r.ProjectsWithoutArea} of {r.Projects} client projects have no area.");
        }

        if (r.ClientsWithoutCountry > 0)
        {
            missing.Add($"{r.ClientsWithoutCountry} clients have no country they live in.");
        }

        return new ProtonToolOutput(
            new SocialBoostIdeas(
                r.Since.ToString("yyyy-MM-dd"),
                r.Mark.Select(t => new SocialMarkLine(
                    t.Name, t.Projects, t.Share,
                    t.UsualAreaFrom is { } from && t.UsualAreaTo is { } to ? $"{from:0.##} to {to:0.##} m²" : null,
                    t.Countries, t.InMark)).ToList(),
                r.Posts.Select(p => new SocialBoostIdea(
                    p.PostId, $"{SocialWords.Of(p.Platform)} {SocialWords.Of(p.Placement)}", p.PublishedOn.ToString("yyyy-MM-dd"), p.Caption,
                    p.Score, p.ProjectTitle, p.TypeName, p.Reach, p.Interactions, p.Reasons, p.Countries)).ToList(),
                missing,
                r.FiguresReadAt is { } read ? clock.Local(read) : null),
            []);
    }
}
