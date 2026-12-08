using System.ComponentModel;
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
        "results. Ad spend is a company expense, never a project's. The figures are Meta's own, read once a day; say when.";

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

public sealed record SocialLeadLine(long Id, string? Name, string? Phone, string? Email, string? Form, string? Campaign, string Sent, string Status, bool BecameClient);

public sealed record SocialLeadsReport(int Total, int New, IReadOnlyList<SocialLeadLine> Latest);

/// <summary>The people who filled in the company's ad forms, newest first. Personal data, for holders of social_leads:view.</summary>
public sealed class GetSocialLeadsTool(ISocialLeadsService leads, IClock clock) : ProtonTool<SocialLeadsInput>
{
    private const int Max = 30;

    public override string Name => "get_social_leads";

    public override string Description =>
        "The people who filled in the company's Facebook and Instagram ad forms (leads), newest first: name, phone, email, the form " +
        "and campaign they came from, when, and whether someone contacted them, they became a client or weren't interested. " +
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
                    l.Id, l.FullName, l.Phone, l.Email, l.FormName, l.CampaignName, clock.Local(l.SentAt), SocialWords.Of(l.Status), l.ClientId is not null)).ToList()),
            []);
    }
}
