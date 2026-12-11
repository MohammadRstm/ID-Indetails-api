using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>
/// What the ad money bought (docs/social-media.md, "Campaigns and paid media"). A campaign's result is what its goal
/// asks for, and its cost is set against that; reach is never added up over days, so the tab speaks of impressions.
/// </summary>
public static class SocialPaidRules
{
    /// <summary>The ways Meta splits a campaign's days, as it names them.</summary>
    public static readonly IReadOnlyList<(SocialAdDimension Dimension, string MetaBreakdowns)> Breakdowns =
    [
        (SocialAdDimension.Platform, "publisher_platform"),
        (SocialAdDimension.Position, "publisher_platform,platform_position"),
        (SocialAdDimension.AgeGender, "age,gender"),
        (SocialAdDimension.Country, "country"),
    ];

    /// <summary>How many parts of a split a list shows.</summary>
    public const int TopParts = 10;

    public const int KeyLength = 80;

    /// <summary>A part's key as kept: trimmed and cut to the column.</summary>
    public static string Key(string key)
    {
        var trimmed = key.Trim();
        return trimmed.Length <= KeyLength ? trimmed : trimmed[..KeyLength];
    }

    public static SocialPaidResult ResultOf(SocialAdGoal goal) => goal switch
    {
        SocialAdGoal.Messages => SocialPaidResult.Messages,
        SocialAdGoal.Leads => SocialPaidResult.Leads,
        _ => SocialPaidResult.Impressions,
    };

    /// <summary>What a goal counts as its result, where a row keeps chats and leads apart; null for a goal that counts being seen.</summary>
    public static long? Results(SocialAdGoal goal, long? messages, long? leads) => goal switch
    {
        SocialAdGoal.Messages => messages,
        SocialAdGoal.Leads => leads,
        _ => null,
    };

    /// <summary>A campaign's result over some days: chats, leads, or times shown.</summary>
    public static long? Results(SocialAdGoal goal, long? impressions, long? messages, long? leads)
        => ResultOf(goal) == SocialPaidResult.Impressions ? impressions : Results(goal, messages, leads);

    /// <summary>
    /// What one result cost: a chat or a lead, or a thousand times shown. Null with no result, which is not a cost of zero.
    /// </summary>
    public static decimal? CostPerResult(SocialPaidResult kind, decimal spend, long? results)
        => results is not > 0 ? null
            : Math.Round(kind == SocialPaidResult.Impressions ? spend * 1000m / results.Value : spend / results.Value, 2, MidpointRounding.AwayFromZero);
}
