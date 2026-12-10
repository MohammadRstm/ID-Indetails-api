using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// An ad campaign on the company's Meta ad account (docs/social-media.md, "Ads"): one boosted from Hourline, with the
/// ids of the campaign, ad set and ad it made at Meta, or one made in Ads Manager, read in with its figures. Its spend
/// is a company expense (<see cref="SocialAdMetric"/>), never a project's.
/// </summary>
public class SocialAdCampaign
{
    public long Id { get; set; }

    /// <summary>Meta's id of the campaign; null until a boost's first step is made.</summary>
    public string? ExternalId { get; set; }

    public string? AdSetExternalId { get; set; }

    public string? AdExternalId { get; set; }

    public string Name { get; set; } = string.Empty;

    public SocialAdGoal Goal { get; set; }

    public SocialAdStatus Status { get; set; }

    /// <summary>Meta's own status as last read (<c>ACTIVE</c>, <c>PAUSED</c>, <c>DISAPPROVED</c>...).</summary>
    public string? MetaStatus { get; set; }

    /// <summary>How far a boost got at Meta. A campaign made in Ads Manager is <see cref="SocialAdStep.Live"/>.</summary>
    public SocialAdStep Step { get; set; }

    /// <summary>The ad account's currency, in which its budget and spend are.</summary>
    public string Currency { get; set; } = string.Empty;

    public decimal? DailyBudget { get; set; }

    public decimal? TotalBudget { get; set; }

    public DateTime? StartsAt { get; set; }

    public DateTime? EndsAt { get; set; }

    /// <summary>Who a boost is shown to, as JSON (<c>SocialAdAudience</c>); null for a campaign made in Ads Manager.</summary>
    public string? Audience { get; set; }

    /// <summary>Meta's housing category: the boost is about selling or renting homes, so Meta limits its targeting.</summary>
    public bool Housing { get; set; }

    /// <summary>The published place of a post the boost promotes.</summary>
    public long? TargetId { get; set; }

    /// <summary>What an ad made in Ads Manager shows, when it is something that went out on an account.</summary>
    public long? ItemId { get; set; }

    public SocialAdChat? Chat { get; set; }

    public string? LeadFormId { get; set; }

    public string? LeadFormName { get; set; }

    /// <summary>Boosted from Hourline, rather than made in Ads Manager.</summary>
    public bool FromHourline { get; set; }

    public long? CreatedById { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    /// <summary>When Meta's figures and status were last read.</summary>
    public DateTime? ReadAt { get; set; }

    /// <summary>Why a step or the ad was refused, in Meta's words where it gave some.</summary>
    public string? ErrorMessage { get; set; }

    public SocialPostTarget? Target { get; set; }
}

/// <summary>What an ad campaign spent and brought on a day, as Meta reports it. Reading a day again replaces its row.</summary>
public class SocialAdMetric
{
    public long Id { get; set; }

    public long CampaignId { get; set; }

    public DateOnly Day { get; set; }

    /// <summary>In the campaign's currency.</summary>
    public decimal Spend { get; set; }

    public long? Reach { get; set; }

    public long? Impressions { get; set; }

    public long? Clicks { get; set; }

    /// <summary>Chats started.</summary>
    public long? Messages { get; set; }

    public long? Leads { get; set; }

    public long? LinkClicks { get; set; }

    public long? PostEngagements { get; set; }

    public long? VideoPlays { get; set; }

    public long? WatchMsAvg { get; set; }

    /// <summary>How many times each person reached saw it, on average.</summary>
    public decimal? Frequency { get; set; }

    public DateTime FetchedAt { get; set; }
}

/// <summary>
/// Someone who filled in one of the Page's instant forms. Personal data: it is shown only to holders of
/// <c>social_leads:view</c>, and never logged or put in a push.
/// </summary>
public class SocialLead
{
    public long Id { get; set; }

    /// <summary>Meta's id of the lead; it is read once.</summary>
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>The campaign it came from, when Hourline knows it.</summary>
    public long? CampaignId { get; set; }

    public string FormId { get; set; } = string.Empty;

    public string? FormName { get; set; }

    public string? FullName { get; set; }

    public string? Phone { get; set; }

    public string? Email { get; set; }

    /// <summary>The form's other questions and answers, as JSON (<c>SocialLeadAnswer</c>).</summary>
    public string? Answers { get; set; }

    /// <summary>When the person sent the form.</summary>
    public DateTime SentAt { get; set; }

    public DateTime ReceivedAt { get; set; }

    public SocialLeadStatus Status { get; set; }

    public string? Note { get; set; }

    public long? HandledById { get; set; }

    public DateTime? HandledAt { get; set; }

    /// <summary>The client the lead became.</summary>
    public long? ClientId { get; set; }

    public SocialAdCampaign? Campaign { get; set; }
}

/// <summary>A campaign's day split one way, as Meta reports it. The keys are Meta's own.</summary>
public class SocialAdBreakdown
{
    public long Id { get; set; }

    public long CampaignId { get; set; }

    public DateOnly Day { get; set; }

    public SocialAdDimension Dimension { get; set; }

    public string Key { get; set; } = string.Empty;

    /// <summary>In the campaign's currency.</summary>
    public decimal Spend { get; set; }

    public long? Reach { get; set; }

    public long? Impressions { get; set; }

    public long? Clicks { get; set; }

    public long? Results { get; set; }
}
