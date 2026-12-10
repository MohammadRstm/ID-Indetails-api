using Shouldly;

namespace LeadSearchPilot.Tests;

public class CheckTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    private static readonly ScoringSettings Scoring_ = new()
    {
        IntentWeights = new() { ["explicit"] = 1.0, ["indirect"] = 0.6, ["prospect"] = 0.2 },
        StageStrengths = new() { ["planning"] = 1.0, ["tender"] = 1.0, ["construction"] = 0.5, ["completed"] = 0.0, ["unknown"] = 0.5 },
        FreshnessHalfLifeDays = 90,
        UnknownDateFreshness = 0.5,
    };

    private static VerifiedLead Qualified() => new()
    {
        Key = "example.org/notice",
        Url = "https://example.org/notice",
        Fetched = true,
        PageMatchesClaim = true,
        Organisation = "Example Developments",
        BusinessContact = "tenders@example.org",
        PublishedDate = "2026-11-20",
        Deadline = "2027-01-15",
        Stage = "tender",
        Intent = "explicit",
        SuggestedLabel = Labels.QualifiedExplicit,
        LabelReason = "Open tender for design services.",
        Evidence = [new Evidence { Field = "intent", Quote = "Invitation to bid for architectural design services", Confirmed = true }],
    };

    private static Lead LeadFor(VerifiedLead v, string? providerDate = null) => new() { Key = v.Key, Url = v.Url, ProviderDate = providerDate };

    // ---------- Rules.Apply ----------

    [Fact]
    public void A_qualified_lead_with_a_quote_an_open_deadline_and_a_fetched_page_stays_qualified()
    {
        var v = Qualified();
        Rules.Apply(v, LeadFor(v), Today).SuggestedLabel.ShouldBe(Labels.QualifiedExplicit);
        v.DateSource.ShouldBe("page");
    }

    [Fact]
    public void A_page_that_could_not_be_fetched_is_unverifiable_whatever_the_verifier_said()
    {
        var v = Qualified();
        v.Fetched = false;
        Rules.Apply(v, LeadFor(v), Today).SuggestedLabel.ShouldBe(Labels.Unverifiable);
    }

    [Fact]
    public void A_qualified_lead_whose_deadline_has_passed_is_expired()
    {
        var v = Qualified();
        v.Deadline = "2026-12-01";
        Rules.Apply(v, LeadFor(v), Today).SuggestedLabel.ShouldBe(Labels.Expired);
    }

    [Fact]
    public void A_qualified_lead_with_no_quote_is_only_a_prospect()
    {
        var v = Qualified();
        v.Evidence = [new Evidence { Field = "intent", Quote = "  " }];
        Rules.Apply(v, LeadFor(v), Today).SuggestedLabel.ShouldBe(Labels.ProspectOnly);
    }

    [Fact]
    public void A_private_persons_name_and_contact_are_never_kept()
    {
        var v = Qualified();
        v.PrivatePerson = true;
        Rules.Apply(v, LeadFor(v), Today);
        v.Organisation.ShouldBe("private person");
        v.BusinessContact.ShouldBe("");
    }

    [Fact]
    public void Without_a_date_on_the_page_the_providers_estimate_is_used_and_marked()
    {
        var v = Qualified();
        v.PublishedDate = "";
        Rules.Apply(v, LeadFor(v, "2026-10-03T08:00:00.000Z"), Today);
        v.PublishedDate.ShouldBe("2026-10-03");
        v.DateSource.ShouldBe("estimated");
    }

    [Fact]
    public void Quotes_are_cut_to_25_words()
    {
        var v = Qualified();
        v.Evidence[0].Quote = string.Join(" ", Enumerable.Range(1, 40).Select(i => $"w{i}"));
        Rules.Apply(v, LeadFor(v), Today);
        v.Evidence[0].Quote.ShouldBe(string.Join(" ", Enumerable.Range(1, 25).Select(i => $"w{i}")) + " …");
        Rules.ShortQuote("  a   short\nquote ").ShouldBe("a short quote");
    }

    // ---------- Scoring ----------

    [Theory]
    [InlineData("explicit", "planning", "2026-12-07", 100.0)]
    [InlineData("explicit", "planning", "2026-09-08", 50.0)]
    [InlineData("indirect", "construction", "2026-06-10", 7.5)]
    [InlineData("explicit", "tender", "", 50.0)]
    [InlineData("explicit", "something else", "2026-12-07", 50.0)]
    [InlineData("none", "planning", "2026-12-07", 0.0)]
    [InlineData("explicit", "completed", "2026-12-07", 0.0)]
    [InlineData("prospect", "planning", "2027-01-01", 20.0)]
    public void Score_is_intent_times_stage_times_freshness(string intent, string stage, string published, double expected)
    {
        var v = new VerifiedLead { Intent = intent, Stage = stage, PublishedDate = published };
        Scoring.Score(v, Scoring_, Today).ShouldBe(expected);
    }

    // ---------- Urls ----------

    [Theory]
    [InlineData("https://www.Example.com/Path/?utm_source=x&b=2&a=1#top", "example.com/Path?a=1&b=2")]
    [InlineData("http://m.facebook.com/groups/123/?fbclid=abc", "facebook.com/groups/123")]
    [InlineData("https://tenders.example/notice?reference=ABC&ref=home", "tenders.example/notice?reference=ABC")]
    [InlineData("https://example.com/%D9%85%D8%B4%D8%B1%D9%88%D8%B9", "example.com/مشروع")]
    [InlineData("  not a url  ", "not a url")]
    public void Canonical_gives_one_key_per_page(string url, string expected)
    {
        Urls.Canonical(url).ShouldBe(expected);
    }

    [Fact]
    public void Merge_groups_results_for_the_same_page_and_keeps_every_approach()
    {
        var leads = Checks.Merge(
        [
            new Candidate { Approach = "B", ObjectiveId = "EN-02", Url = "https://www.tenders.example/n/1?utm_medium=x", Snippet = "short" },
            new Candidate { Approach = "A", ObjectiveId = "EN-09", Url = "https://tenders.example/n/1/", Snippet = "a longer snippet", ProviderDate = "2026-11-01" },
            new Candidate { Approach = "A", ObjectiveId = "EN-09", Url = "not a url" },
        ]);

        var lead = leads.ShouldHaveSingleItem();
        lead.Key.ShouldBe("tenders.example/n/1");
        lead.Approaches.ShouldBe(new[] { "A", "B" });
        lead.ObjectiveIds.ShouldBe(new[] { "EN-02", "EN-09" });
        lead.Snippet.ShouldBe("a longer snippet");
        lead.ProviderDate.ShouldBe("2026-11-01");
        lead.Hits.ShouldBe(2);
    }

    // ---------- Sample ----------

    private static List<Lead> Pool()
    {
        var leads = new List<Lead>();
        for (var i = 0; i < 60; i++)
        {
            leads.Add(new Lead
            {
                Key = $"site{i:00}.example/page",
                Approaches = i % 3 == 0 ? ["A", "B"] : [i % 2 == 0 ? "A" : "B"],
                Keep = i % 10 == 9 ? false : i % 10 == 8 ? null : true,
            });
        }

        return leads;
    }

    [Fact]
    public void The_sample_is_the_same_every_time_for_the_same_seed()
    {
        var first = Checks.Sample(Pool(), 10, 7).Select(l => l.Key).ToList();
        var second = Checks.Sample(Pool(), 10, 7).Select(l => l.Key).ToList();
        first.ShouldBe(second);
        Checks.Sample(Pool(), 10, 8).Select(l => l.Key).SequenceEqual(first).ShouldBeFalse();
    }

    [Fact]
    public void A_lead_chosen_from_the_full_pool_was_already_chosen_from_any_smaller_pool_holding_it()
    {
        var full = Pool();
        var smaller = full.Take(30).ToList();
        var fromSmaller = Checks.Sample(smaller, 5, 7).Select(l => l.Key).ToHashSet();
        var smallerKeys = smaller.Select(l => l.Key).ToHashSet();
        Checks.Sample(full, 5, 7).Where(l => smallerKeys.Contains(l.Key)).ShouldAllBe(l => fromSmaller.Contains(l.Key));
    }

    // ---------- Approach A's subset and platforms ----------

    [Fact]
    public void A_runs_only_on_its_subset_when_one_is_set()
    {
        var all = new[] { new Objective { Id = "AR-01" }, new Objective { Id = "AR-02" }, new Objective { Id = "FR-09" } };
        Approaches.ObjectivesForA(new ApproachASettings { Ids = ["FR-09", "AR-01"] }, all).Select(o => o.Id).ShouldBe(new[] { "AR-01", "FR-09" });
        Approaches.ObjectivesForA(new ApproachASettings(), all).Count.ShouldBe(3);
    }

    [Fact]
    public void A_never_names_a_platform_its_crawler_cannot_reach()
    {
        Approaches.DomainsForA(new Objective { Platforms = ["x.com", "reddit.com"] }).ShouldBe(new[] { "x.com" });
        Approaches.DomainsForA(new Objective { Id = "EN-02" }).ShouldBeNull();
    }

    [Fact]
    public void The_sample_takes_only_kept_leads_and_at_least_the_quota_for_each_approach()
    {
        var sample = Checks.Sample(Pool(), 10, 7);
        sample.ShouldAllBe(l => l.Keep == true);
        sample.Count.ShouldBeLessThanOrEqualTo(20);
        sample.Count(l => l.Approaches.Contains("A")).ShouldBeGreaterThanOrEqualTo(10);
        sample.Count(l => l.Approaches.Contains("B")).ShouldBeGreaterThanOrEqualTo(10);
    }
}
