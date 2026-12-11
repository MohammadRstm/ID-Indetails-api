using System.Text.Json;
using System.Text.Json.Serialization;
using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>Where an ad is shown: a whole country, or a city with a radius around it.</summary>
public enum SocialAdPlaceKind
{
    Country,
    City,
}

/// <summary>A place a boost is shown in, by Meta's key for it (a country's code, or a city's number).</summary>
public sealed record SocialAdPlace(string Key, string Name, SocialAdPlaceKind Kind, int? RadiusKm = null);

/// <summary>An interest Meta targets by, by its id.</summary>
public sealed record SocialAdInterest(string Id, string Name);

/// <summary>Who a boost is shown to, and on which platforms.</summary>
public sealed record SocialAdAudience(
    IReadOnlyList<SocialAdPlace> Places,
    int AgeMin,
    int AgeMax,
    IReadOnlyList<SocialAdInterest> Interests,
    bool Facebook,
    bool Instagram);

/// <summary>One question of an instant form and what the person answered.</summary>
public sealed record SocialLeadAnswer(string Question, string Answer);

public sealed record MetaAdAccount(string Id, string Currency, bool Active);

/// <summary>A campaign on the ad account. Budgets are in the account's currency (not Meta's cents).</summary>
public sealed record MetaAdCampaign(
    string Id,
    string Name,
    string? Objective,
    string? EffectiveStatus,
    decimal? DailyBudget,
    decimal? LifetimeBudget,
    DateTime? StartTime,
    DateTime? StopTime);

/// <summary>What a campaign spent and brought on one day.</summary>
public sealed record MetaAdDay(DateOnly Day, decimal Spend, long? Reach, long? Impressions, long? Clicks, long? Messages, long? Leads);

/// <summary>One part of a campaign's day, split one way. The key joins the platform's values with a dot ("instagram.feed", "25-34.female").</summary>
public sealed record MetaAdPart(DateOnly Day, string Key, decimal Spend, long? Reach, long? Impressions, long? Clicks, long? Messages, long? Leads);

public sealed record MetaCampaignRequest(string Name, string Objective, bool Housing);

/// <summary>An ad set: the budget (in the account's currency), the dates and who sees it (Meta's targeting, as JSON).</summary>
public sealed record MetaAdSetRequest(
    string CampaignId,
    string Name,
    string OptimizationGoal,
    string? DestinationType,
    decimal? DailyBudget,
    decimal? TotalBudget,
    DateTime StartTime,
    DateTime EndTime,
    string Targeting,
    string PageId);

/// <summary>The ad: an existing Facebook post or Instagram media, and the instant form a Leads ad opens.</summary>
public sealed record MetaAdRequest(string AdSetId, string Name, string PageId, string? PagePostId, string? InstagramMediaId, string? LeadFormId);

public sealed record MetaTargetingOption(string Key, string Name, string Kind, string? CountryCode);

public sealed record MetaLeadForm(string Id, string Name, bool Active);

public sealed record MetaLead(string Id, DateTime SentAt, string? CampaignId, string FormId, IReadOnlyList<SocialLeadAnswer> Fields);

/// <summary>
/// The rules of the company's Meta ads (docs/social-media.md, "Ads"): what may be boosted and for how much, how Meta's
/// statuses read in Hourline, and how a lead's answers are split. Every boost is made paused, step by step, and only
/// its last step switches it on, so a step tried twice never spends twice.
/// </summary>
public static class SocialAdRules
{
    public const int MaxNameLength = 200;
    public const int MaxDays = 90;
    public const int MinAge = 18;
    public const int MaxAge = 65;
    public const int MinRadiusKm = 1;
    public const int MaxRadiusKm = 80;

    /// <summary>Meta's housing category: a city's radius of at least 15 km, no age or interest targeting.</summary>
    public const int HousingMinRadiusKm = 15;

    public const int MaxPlaces = 25;
    public const int MaxInterests = 10;
    public const int MaxNoteLength = 1000;
    public const int MaxSearchLength = 100;
    public const int MaxErrorLength = 500;
    public const int MaxAnswersLength = 8000;

    /// <summary>The most a cap can be set to, in the ad account's currency.</summary>
    public const decimal MaxCap = 100_000m;

    public const string NotConfiguredMessage =
        "Ads aren't connected yet: the company's Meta ad account isn't set on the server. Nothing can be boosted until it is.";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    /// <summary>What a boost plans to spend in all: its total budget, or its daily budget times its days.</summary>
    public static decimal Planned(decimal? dailyBudget, decimal? totalBudget, int days)
        => totalBudget ?? (dailyBudget ?? 0) * days;

    /// <summary>What a boost is checked against before anything is sent to Meta.</summary>
    /// <param name="PlannedThisMonth">What the boosts started this calendar month already plan to spend.</param>
    public sealed record BoostCheck(
        bool TargetPublished,
        SocialPlatform TargetPlatform,
        SocialPlacement TargetPlacement,
        SocialAdGoal Goal,
        decimal? DailyBudget,
        decimal? TotalBudget,
        int Days,
        SocialAdAudience Audience,
        bool Housing,
        SocialAdChat? Chat,
        string? LeadFormId,
        decimal MinDailyBudget,
        decimal? CapPerBoost,
        decimal? CapPerMonth,
        decimal PlannedThisMonth);

    public static RuleDenial? CheckBoost(BoostCheck c)
    {
        if (!c.TargetPublished)
        {
            return RuleDenial.BusinessRule(ErrorCodes.SocialAdNotBoostable, "Only a post that went out can be boosted.");
        }

        if (c.TargetPlacement == SocialPlacement.Story)
        {
            return RuleDenial.BusinessRule(ErrorCodes.SocialAdNotBoostable, "A story can't be boosted: it is gone after a day. Boost a post or a reel.");
        }

        if (c.Goal == SocialAdGoal.Other)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "goal", "Choose what the boost is for: being seen, messages or leads.");
        }

        var onItsPlatform = c.TargetPlatform == SocialPlatform.Facebook ? c.Audience.Facebook : c.Audience.Instagram;
        if (!onItsPlatform)
        {
            return RuleDenial.Invalid(
                ErrorCodes.ValidationFailed, "audience",
                $"A {(c.TargetPlatform == SocialPlatform.Facebook ? "Facebook" : "Instagram")} post is boosted on {(c.TargetPlatform == SocialPlatform.Facebook ? "Facebook" : "Instagram")} at least.");
        }

        if (c.Goal == SocialAdGoal.Messages && c.Chat is null)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "chat", "Choose where people write to the company: Messenger or Instagram.");
        }

        if (c is { Goal: SocialAdGoal.Messages, Chat: SocialAdChat.InstagramDirect } && !c.Audience.Instagram)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "chat", "Chats on Instagram need the boost to show on Instagram.");
        }

        if (c.Goal == SocialAdGoal.Leads && string.IsNullOrWhiteSpace(c.LeadFormId))
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "leadFormId", "Choose the instant form people fill in.");
        }

        if (c.Goal == SocialAdGoal.Leads && c.TargetPlatform == SocialPlatform.Instagram)
        {
            return RuleDenial.BusinessRule(ErrorCodes.SocialAdNotBoostable, "A leads boost is made from the Facebook post: Meta attaches instant forms to Page posts.");
        }

        var perDay = c.DailyBudget ?? (c.TotalBudget ?? 0) / Math.Max(c.Days, 1);
        if (perDay < c.MinDailyBudget)
        {
            return RuleDenial.Invalid(
                ErrorCodes.ValidationFailed, c.DailyBudget is null ? "totalBudget" : "dailyBudget",
                $"Meta needs at least {c.MinDailyBudget:0.##} a day.");
        }

        if (c.Housing)
        {
            if (c.Audience.AgeMin != MinAge || c.Audience.AgeMax != MaxAge || c.Audience.Interests.Count > 0)
            {
                return RuleDenial.Invalid(
                    ErrorCodes.ValidationFailed, "audience",
                    $"A housing ad is shown to every age from {MinAge} to {MaxAge}+ and can't target interests: Meta's rule for housing.");
            }

            if (c.Audience.Places.Any(p => p.Kind == SocialAdPlaceKind.City && (p.RadiusKm ?? 0) < HousingMinRadiusKm))
            {
                return RuleDenial.Invalid(
                    ErrorCodes.ValidationFailed, "audience", $"A housing ad's cities need a radius of at least {HousingMinRadiusKm} km: Meta's rule for housing.");
            }
        }

        var planned = Planned(c.DailyBudget, c.TotalBudget, c.Days);
        if (c.CapPerBoost is { } perBoost && planned > perBoost)
        {
            return RuleDenial.BusinessRule(
                ErrorCodes.SocialAdCapExceeded, $"This boost would spend up to {planned:0.##}, more than the cap of {perBoost:0.##} for one boost.");
        }

        if (c.CapPerMonth is { } perMonth && c.PlannedThisMonth + planned > perMonth)
        {
            return RuleDenial.BusinessRule(
                ErrorCodes.SocialAdCapExceeded,
                $"The boosts started this month already plan {c.PlannedThisMonth:0.##}; this one would pass the month's cap of {perMonth:0.##}.");
        }

        return null;
    }

    /// <summary>How Meta's effective status reads in Hourline; a campaign past its end date is finished.</summary>
    public static SocialAdStatus StatusOf(string? metaStatus, DateTime? endsAt, DateTime now)
        => metaStatus switch
        {
            "DISAPPROVED" or "WITH_ISSUES" => SocialAdStatus.Rejected,
            "ARCHIVED" or "DELETED" => SocialAdStatus.Stopped,
            _ when endsAt is { } end && end <= now => SocialAdStatus.Finished,
            "ACTIVE" => SocialAdStatus.Active,
            "PAUSED" or "CAMPAIGN_PAUSED" or "ADSET_PAUSED" => SocialAdStatus.Paused,
            "IN_PROCESS" or "PENDING_REVIEW" or "PREAPPROVED" or "PENDING_BILLING_INFO" => SocialAdStatus.InReview,
            _ => SocialAdStatus.InReview,
        };

    /// <summary>What a campaign made in Ads Manager is for, from its Meta objective.</summary>
    public static SocialAdGoal GoalOf(string? objective)
        => objective switch
        {
            "OUTCOME_AWARENESS" or "REACH" or "BRAND_AWARENESS" => SocialAdGoal.Seen,
            "OUTCOME_LEADS" or "LEAD_GENERATION" => SocialAdGoal.Leads,
            "MESSAGES" => SocialAdGoal.Messages,
            _ => SocialAdGoal.Other,
        };

    public static string Objective(SocialAdGoal goal)
        => goal switch
        {
            SocialAdGoal.Seen => "OUTCOME_AWARENESS",
            SocialAdGoal.Messages => "OUTCOME_ENGAGEMENT",
            SocialAdGoal.Leads => "OUTCOME_LEADS",
            _ => throw new ArgumentOutOfRangeException(nameof(goal)),
        };

    public static string OptimizationGoal(SocialAdGoal goal)
        => goal switch
        {
            SocialAdGoal.Seen => "REACH",
            SocialAdGoal.Messages => "CONVERSATIONS",
            SocialAdGoal.Leads => "LEAD_GENERATION",
            _ => throw new ArgumentOutOfRangeException(nameof(goal)),
        };

    public static string? DestinationType(SocialAdGoal goal, SocialAdChat? chat)
        => goal switch
        {
            SocialAdGoal.Messages => chat == SocialAdChat.InstagramDirect ? "INSTAGRAM_DIRECT" : "MESSENGER",
            SocialAdGoal.Leads => "ON_AD",
            _ => null,
        };

    /// <summary>Meta's targeting for an audience, as the JSON its ad set takes.</summary>
    public static string Targeting(SocialAdAudience audience, bool housing)
    {
        var countries = audience.Places.Where(p => p.Kind == SocialAdPlaceKind.Country).Select(p => p.Key).ToList();
        var cities = audience.Places.Where(p => p.Kind == SocialAdPlaceKind.City)
            .Select(p => new Dictionary<string, object> { ["key"] = p.Key, ["radius"] = p.RadiusKm ?? (housing ? HousingMinRadiusKm : 25), ["distance_unit"] = "kilometer" })
            .ToList();
        var geo = new Dictionary<string, object>();
        if (countries.Count > 0)
        {
            geo["countries"] = countries;
        }

        if (cities.Count > 0)
        {
            geo["cities"] = cities;
        }

        var platforms = new List<string>();
        if (audience.Facebook)
        {
            platforms.Add("facebook");
        }

        if (audience.Instagram)
        {
            platforms.Add("instagram");
        }

        var targeting = new Dictionary<string, object>
        {
            ["geo_locations"] = geo,
            ["age_min"] = audience.AgeMin,
            ["age_max"] = audience.AgeMax,
            ["publisher_platforms"] = platforms,
        };
        if (audience.Interests.Count > 0)
        {
            targeting["flexible_spec"] = new[] { new Dictionary<string, object> { ["interests"] = audience.Interests.Select(i => new { id = i.Id, name = i.Name }) } };
        }

        return JsonSerializer.Serialize(targeting);
    }

    /// <summary>Spend divided by what it brought; null when it brought nothing.</summary>
    public static decimal? CostPer(decimal spend, long? count) => count is > 0 ? Math.Round(spend / count.Value, 2) : null;

    public static bool CanPause(SocialAdStatus status) => status is SocialAdStatus.Active or SocialAdStatus.InReview;

    public static bool CanResume(SocialAdStatus status) => status == SocialAdStatus.Paused;

    public static bool CanStop(SocialAdStatus status) => status is SocialAdStatus.Active or SocialAdStatus.InReview or SocialAdStatus.Paused;

    public static bool CanRetry(SocialAdStatus status) => status == SocialAdStatus.Failed;

    /// <summary>The name, phone and email of a lead's answers, by Meta's standard question names, and every other answer.</summary>
    public static (string? FullName, string? Phone, string? Email, IReadOnlyList<SocialLeadAnswer> Others) SplitLead(IReadOnlyList<SocialLeadAnswer> fields)
    {
        string? Take(params string[] names)
            => fields.FirstOrDefault(f => names.Contains(f.Question, StringComparer.OrdinalIgnoreCase))?.Answer is { Length: > 0 } value ? value : null;

        var first = Take("first_name");
        var last = Take("last_name");
        var fullName = Take("full_name") ?? (first is null && last is null ? null : $"{first} {last}".Trim());
        string[] known = ["full_name", "first_name", "last_name", "phone_number", "phone", "email"];
        return (
            fullName,
            Take("phone_number", "phone"),
            Take("email"),
            fields.Where(f => !known.Contains(f.Question, StringComparer.OrdinalIgnoreCase)).ToList());
    }
}
