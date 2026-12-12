using System.Text.Json;
using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

/// <summary>Drafting objectives from the profile (docs/lead-search.md, "Drafting objectives").</summary>
public class LeadObjectiveDraftRulesTests
{
    private static readonly LeadSearchProfile Profile = new(
        "An architecture and construction company.", ["architectural design"], ["villas"],
        [new LeadMarket("LB", "Lebanon", ["ar", "en"]), new LeadMarket("OM", "Oman", ["ar", "en"])],
        ["developers"], ["roads"], ["a tender"]);

    private static LeadObjective Objective(string code, string market, string language, bool active, params string[] queries) => new()
    {
        Code = code, Market = market, Language = language, Active = active, Category = "Tenders", Brief = "Tenders",
        Queries = JsonSerializer.Serialize(queries),
    };

    private static LeadObjectiveDraft Draft(string market = "LB", string language = "en", params string[] queries) => new(
        market, language, false, null, "Hotels", LeadObjectiveWindow.Signal, LeadIntent.Indirect, "New hotels being planned.",
        queries.Length == 0 ? ["new hotel project architect"] : queries);

    [Fact]
    public void Each_pair_counts_its_active_objectives_and_the_gaps_put_none_before_one()
    {
        var objectives = new[]
        {
            Objective("AR-01", "LB", "ar", true, "a"), Objective("AR-02", "LB", "ar", true, "b"),
            Objective("EN-01", "LB", "en", true, "c"), Objective("EN-02", "OM", "en", false, "d"),
        };

        var pairs = LeadObjectiveDraftRules.Pairs(Profile, objectives);
        pairs.Select(p => (p.Market, p.Language, p.Active)).ShouldBe([("LB", "ar", 2), ("LB", "en", 1), ("OM", "ar", 0), ("OM", "en", 0)]);
        LeadObjectiveDraftRules.Gaps(pairs).Select(p => $"{p.Market}-{p.Language}").ShouldBe(["OM-ar", "OM-en", "LB-en"]);
    }

    [Fact]
    public void A_draft_outside_the_profile_the_pair_asked_for_or_the_form_limits_is_dropped_never_cut_to_fit()
    {
        var drafts = new[]
        {
            Draft("GH", "en", "ghana hotel tender"),
            Draft("LB", "fr", "projet hotel beyrouth"),
            Draft("LB", "en", "one", "two", "three", "four", "five", "six"),
            Draft("LB", "en", new string('q', LeadObjectiveRules.MaxQueryLength + 1)),
            Draft("LB", "en", " ", ""),
            Draft("LB", "en", "beirut hotel architect") with { Brief = " " },
            Draft("LB", "en", "beirut hotel design") with { Category = new string('c', LeadSearchRules.MaxCategoryLength + 1) },
            Draft("LB", "en", "beirut new hotel") with { City = new string('b', LeadSearchRules.MaxCityLength + 1) },
            Draft("OM", "en", "muscat hotel architect"),
            Draft("LB", "en", "beirut hotel planned"),
        };

        LeadObjectiveDraftRules.Keep(drafts, Profile, [], null, null, 12).Select(d => d.Queries[0])
            .ShouldBe(["muscat hotel architect", "beirut hotel planned"]);
        LeadObjectiveDraftRules.Keep(drafts, Profile, [], "LB", "en", 5).Select(d => d.Queries[0]).ShouldBe(["beirut hotel planned"]);
    }

    [Fact]
    public void A_draft_repeating_a_query_ignoring_case_and_spacing_is_dropped_and_no_more_than_asked_are_kept()
    {
        var existing = new[] { Objective("EN-01", "LB", "en", false, "School design tender") };
        var drafts = new[]
        {
            Draft("LB", "en", "new hotel beirut", "  school   DESIGN tender "),
            Draft("LB", "en", "villa architect beirut"),
            Draft("LB", "en", "Villa  architect Beirut", "another one"),
            Draft("LB", "en", "office tower design"),
            Draft("LB", "en", "mall design competition"),
        };

        LeadObjectiveDraftRules.Keep(drafts, Profile, existing, null, null, 12).Select(d => d.Queries[0])
            .ShouldBe(["villa architect beirut", "office tower design", "mall design competition"]);
        LeadObjectiveDraftRules.Keep(drafts, Profile, existing, "LB", "en", 2).Count.ShouldBe(2);
    }

    [Fact]
    public void Queries_are_trimmed_without_repeats_and_dialect_stays_only_on_Arabic()
    {
        var drafts = new[]
        {
            Draft("LB", "en", " hotel beirut ", "hotel beirut", "") with { Dialect = true },
            Draft("LB", "ar", "مشروع فندق بيروت") with { Dialect = true },
        };

        var kept = LeadObjectiveDraftRules.Keep(drafts, Profile, [], null, null, 12);
        kept[0].Queries.ShouldBe(["hotel beirut"]);
        kept[0].Dialect.ShouldBeFalse();
        kept[1].Dialect.ShouldBeTrue();
    }

    [Fact]
    public void Claudes_answer_is_read_leaving_out_items_with_no_window_or_no_intent()
    {
        var answer = JsonSerializer.SerializeToElement(new
        {
            objectives = new object[]
            {
                new { market = "lb", language = "EN", dialect = false, city = "", category = "Hotels", window = "signal", intent = "indirect", brief = "Hotels.", queries = new[] { "hotel", "resort" } },
                new { market = "LB", language = "en", dialect = false, city = "Beirut", category = "Hotels", window = "someday", intent = "indirect", brief = "Hotels.", queries = new[] { "x" } },
                new { market = "LB", language = "en", dialect = false, city = "", category = "Hotels", window = "tender", intent = "none", brief = "Hotels.", queries = new[] { "y" } },
                "not an objective",
            },
        });

        var drafts = LeadObjectiveDraftRules.Read(answer);
        drafts.Count.ShouldBe(1);
        drafts[0].ShouldSatisfyAllConditions(
            d => d.Market.ShouldBe("LB"),
            d => d.Language.ShouldBe("en"),
            d => d.City.ShouldBeNull(),
            d => d.Queries.ShouldBe(["hotel", "resort"]));
        LeadObjectiveDraftRules.Read(null).ShouldBeEmpty();
        LeadObjectiveDraftRules.Read(JsonSerializer.SerializeToElement(new { leads = Array.Empty<object>() })).ShouldBeEmpty();
    }

    [Fact]
    public void Codes_carry_on_each_languages_series_from_its_highest_number()
    {
        var taken = new[] { "AR-01", "AR-20", "EN-07", "SP-AR-1", "SP-EN-4", "FR-1" };

        LeadObjectiveDraftRules.Codes(taken, ["ar", "en", "ar", "fr", "en"]).ShouldBe(["AR-21", "EN-08", "AR-22", "FR-02", "EN-09"]);
        LeadObjectiveDraftRules.Codes([], ["en"]).ShouldBe(["EN-01"]);
    }

    [Fact]
    public void The_request_names_the_pair_or_lists_the_gaps_and_sends_only_the_objectives_own_wording()
    {
        var objectives = new[] { Objective("EN-01", "LB", "en", true, "school design tender", "hospital design tender") };
        var gaps = LeadObjectiveDraftRules.Gaps(LeadObjectiveDraftRules.Pairs(Profile, objectives));

        var forPair = LeadSearchPrompts.DraftUser(Profile, objectives, gaps, "OM", "ar", 3);
        forPair.ShouldContain("EN-01 | LB | en | Tenders");
        forPair.ShouldContain("Queries: school design tender | hospital design tender");
        forPair.ShouldEndWith("Draft up to 3 new objectives for Oman (OM) in Arabic.");

        var forGaps = LeadSearchPrompts.DraftUser(Profile, objectives, gaps, null, null, LeadObjectiveDraftRules.MaxForGaps);
        forGaps.ShouldContain("Draft up to 12 new objectives");
        forGaps.ShouldContain("Lebanon (LB) in Arabic, none active; Oman (OM) in Arabic, none active; Oman (OM) in English, none active; Lebanon (LB) in English, 1 active.");
        LeadSearchPrompts.DraftUser(Profile, objectives, [], null, null, 12).ShouldContain("Every market and language has at least two active objectives");

        var schema = LeadSearchPrompts.DraftSchema(Profile).GetRawText();
        schema.ShouldContain("\"enum\":[\"LB\",\"OM\"]");
    }
}
