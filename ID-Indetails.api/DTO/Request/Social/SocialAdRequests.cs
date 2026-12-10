using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Request.Social;

/// <summary>The Ads page: a period's spend and results (company days), and the campaigns.</summary>
public sealed record SocialAdsQuery
{
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public SocialAdGoal? Goal { get; init; }

    public SocialAdStatus? Status { get; init; }

    /// <summary>Words in a campaign's name.</summary>
    public string? Search { get; init; }

    /// <summary>Only the boosts of this post.</summary>
    public long? PostId { get; init; }
}

/// <summary>Boosts a published place of a post: one goal, a daily or a total budget, a number of days and an audience.</summary>
public sealed record BoostSocialPostRequest
{
    /// <summary>The post's place that went out (a Facebook post or an Instagram post or reel).</summary>
    public long TargetId { get; init; }

    public SocialAdGoal Goal { get; init; }

    /// <summary>In the ad account's currency. Give this or <see cref="TotalBudget"/>.</summary>
    public decimal? DailyBudget { get; init; }

    public decimal? TotalBudget { get; init; }

    /// <summary>How many days it runs from now.</summary>
    public int Days { get; init; }

    public SocialAdAudience Audience { get; init; } = new([], SocialAdRules.MinAge, SocialAdRules.MaxAge, [], true, true);

    /// <summary>Meta's housing category: the ad is about selling or renting homes.</summary>
    public bool Housing { get; init; }

    /// <summary>For a Messages boost: where people write to the company.</summary>
    public SocialAdChat? Chat { get; init; }

    /// <summary>For a Leads boost: the Page's instant form people fill in.</summary>
    public string? LeadFormId { get; init; }

    /// <summary>A name for the campaign; one is made from the post when left out.</summary>
    public string? Name { get; init; }
}

/// <summary>The caps on what boosts may spend, in the ad account's currency; null for no cap.</summary>
public sealed record UpdateSocialAdCapsRequest
{
    public decimal? PerBoost { get; init; }

    public decimal? PerMonth { get; init; }
}

public enum SocialAdTargetingKind
{
    Place,
    Interest,
}

public sealed record SocialAdTargetingQuery
{
    public SocialAdTargetingKind Kind { get; init; }

    public string Q { get; init; } = string.Empty;
}

/// <summary>The leads list: a page, newest first.</summary>
public sealed record SocialLeadsQuery
{
    public SocialLeadStatus? Status { get; init; }

    public long? CampaignId { get; init; }

    /// <summary>Words in a lead's name, phone, email or form.</summary>
    public string? Search { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 30;
}

/// <summary>How a lead was handled: its status, a note, and the client it became.</summary>
public sealed record UpdateSocialLeadRequest
{
    public SocialLeadStatus Status { get; init; }

    public string? Note { get; init; }

    /// <summary>Set with <see cref="SocialLeadStatus.BecameClient"/>: the client made from the lead.</summary>
    public long? ClientId { get; init; }
}
