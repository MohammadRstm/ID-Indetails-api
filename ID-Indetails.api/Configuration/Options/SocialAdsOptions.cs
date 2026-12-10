using System.ComponentModel.DataAnnotations;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>
/// The company's Meta ad account (docs/social-media.md, "Ads"). Off unless switched on with the account's id; it also
/// needs <see cref="MetaOptions"/> on, whose token must hold <c>ads_read</c>, <c>ads_management</c> and
/// <c>leads_retrieval</c>. Payment is set in Meta, never here.
/// </summary>
public sealed class SocialAdsOptions
{
    public const string SectionName = "Social:Ads";

    public bool Enabled { get; init; }

    /// <summary>The ad account's id, with or without Meta's <c>act_</c> in front.</summary>
    public string AdAccountId { get; init; } = string.Empty;

    /// <summary>Whether the reading job runs. The integration tests switch it off and read by hand.</summary>
    public bool ReadingEnabled { get; init; } = true;

    /// <summary>How many days back each reading asks Meta for a campaign's daily figures: late charges settle within days.</summary>
    [Range(3, 90)]
    public int ReadDays { get; init; } = 7;

    /// <summary>How often new leads are read.</summary>
    [Range(5, 240)]
    public int LeadsEveryMinutes { get; init; } = 15;

    /// <summary>The least a boost may spend a day, in the ad account's currency (Meta's own minimum is about 1 USD).</summary>
    [Range(typeof(decimal), "0.5", "1000")]
    public decimal MinDailyBudget { get; init; } = 1m;

    /// <summary>The ad account as Meta's paths name it: <c>act_</c> and its number.</summary>
    public string AccountPath => AdAccountId.StartsWith("act_", StringComparison.Ordinal) ? AdAccountId : $"act_{AdAccountId}";

    public string? Problem()
        => !Enabled ? null
            : AdAccountId.Replace("act_", string.Empty) is not { Length: > 0 and <= 32 } digits || !digits.All(char.IsAsciiDigit)
                ? "Social:Ads:AdAccountId must be the ad account's id (a number, with or without act_) when Social:Ads is enabled."
                : null;
}
