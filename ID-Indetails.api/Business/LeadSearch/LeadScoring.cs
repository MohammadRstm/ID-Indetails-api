using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.LeadSearch;

/// <summary>
/// A lead's score out of 100: intent weight × stage strength × freshness, worked out here, never by a model. Freshness
/// halves every <see cref="FreshnessHalfLifeDays"/> days from the published date, and is <see cref="UnknownDateFreshness"/>
/// when the date is unknown. The weights are the Stage 0 pilot's.
/// </summary>
public static class LeadScoring
{
    public const int FreshnessHalfLifeDays = 90;

    public const double UnknownDateFreshness = 0.5;

    public static double IntentWeight(LeadIntent intent) => intent switch
    {
        LeadIntent.Explicit => 1.0,
        LeadIntent.Indirect => 0.6,
        LeadIntent.Prospect => 0.2,
        _ => 0,
    };

    public static double StageStrength(LeadStage stage) => stage switch
    {
        LeadStage.Idea => 0.7,
        LeadStage.Planning => 1.0,
        LeadStage.Permit => 0.9,
        LeadStage.Tender => 1.0,
        LeadStage.Construction => 0.5,
        LeadStage.Completed => 0,
        _ => 0.5,
    };

    public static decimal Score(LeadIntent intent, LeadStage stage, DateOnly? publishedOn, DateOnly today)
    {
        var freshness = publishedOn is { } date
            ? Math.Pow(0.5, Math.Max(0, today.DayNumber - date.DayNumber) / (double)FreshnessHalfLifeDays)
            : UnknownDateFreshness;
        return Math.Round((decimal)(100 * IntentWeight(intent) * StageStrength(stage) * freshness), 1);
    }
}
