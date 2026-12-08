using System.Text.Json;
using Shouldly;

namespace TalentSearchPilot.Tests;

public class RulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    [Theory]
    [InlineData("https://www.Example.com/Portfolio/?utm=x#top", "https://example.com/portfolio")]
    [InlineData("http://lb.linkedin.com/in/someone/", "https://linkedin.com/in/someone")]
    [InlineData("https://gh.linkedin.com/in/someone", "https://linkedin.com/in/someone")]
    public void Addresses_have_one_form(string url, string canonical)
    {
        Urls.Canonical(url).ShouldBe(canonical);
    }

    [Fact]
    public void The_same_person_found_twice_for_one_objective_is_kept_once()
    {
        var merged = Search.Merge(
        [
            new Candidate { ObjectiveId = "SITE-ACC-EN", Key = Urls.Canonical("https://www.example.com/me/") },
            new Candidate { ObjectiveId = "SITE-ACC-EN", Key = Urls.Canonical("https://example.com/me") },
            new Candidate { ObjectiveId = "BIM-BEY-EN", Key = Urls.Canonical("https://example.com/me") },
        ]);

        merged.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("Open to new opportunities", "I am OPEN to  new\nopportunities in Accra.")]
    [InlineData("à la recherche d'un poste", "Ingénieur à la recherche d’un poste à Brazzaville")]
    [InlineData("أبحث عن عمل", "مهندس مدني أَبحثُ عن عمل في الرياض")]
    [InlineData("Revit … Navisworks", "Revit 2024 for modelling and Navisworks for clashes")]
    [InlineData("إعداد التصاميم ثالثية األبعاد", "إعداد التصاميم ثلاثية الأبعاد باستخدام")] // a PDF text layer's lam-alef order
    [InlineData("العربية )لغة األم(", "العربية (لغة الأم)")] // and its mirrored brackets
    [InlineData("مواصفات اللازم", "مواصفات الالزم")]
    public void A_quote_is_found_despite_spacing_accents_and_letter_variants(string quote, string text)
    {
        Quotes.IsIn(quote, text).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Ten years of BIM", "Four years of BIM")]
    [InlineData("Navisworks … Revit", "Revit and Navisworks")]
    [InlineData("ثلاثة مشاريع", "ثلاث سنوات")]
    [InlineData("", "anything")]
    public void A_quote_that_is_not_in_the_text_is_not_found(string quote, string text)
    {
        Quotes.IsIn(quote, text).ShouldBeFalse();
    }

    [Fact]
    public void A_long_quote_is_cut_to_25_words()
    {
        var quote = string.Join(" ", Enumerable.Range(1, 40).Select(i => "w" + i));
        Quotes.Short(quote).Split(' ').Length.ShouldBe(26); // 25 words and the ellipsis
    }

    [Theory]
    [InlineData("Open to work", "2026-11-20", "stated_recently", 18)]
    [InlineData("Open to work", "2026-03-14", "stated_but_old", 269)]
    [InlineData("Open to work", "2026-11", "stated_recently", 37)]
    [InlineData("Open to work", "", "unknown", null)]
    [InlineData("Open to work", "2027-01-01", "unknown", null)]
    [InlineData("", "2026-12-01", "unknown", null)]
    public void Availability_comes_from_the_statement_and_its_date_only(string quote, string date, string state, int? age)
    {
        Availability.Of(quote, date, Today, 90).ShouldBe((state, age));
    }

    [Fact]
    public void A_claim_whose_quote_is_not_on_the_page_becomes_unknown()
    {
        var check = Check(("M1", "met", "BSc Civil Engineering"), ("M2", "met", "Twelve years on sites"));
        var result = CheckRules.Apply(check, Archetype(), [Page("BSc Civil Engineering, KNUST. Five years on sites.")], Today, 90);

        result.Items.Single(i => i.RequirementId == "M1").Status.ShouldBe("met");
        result.Items.Single(i => i.RequirementId == "M2").Status.ShouldBe("unknown");
        result.MandatoryMet.ShouldBe(1);
    }

    [Fact]
    public void Every_mandatory_item_met_on_the_page_is_qualified()
    {
        var check = Check(("M1", "met", "BSc Civil Engineering"), ("M2", "met", "Five years on sites"), ("P1", "not_shown", ""));
        check.AvailabilityQuote = "Open to work";
        check.AvailabilityDate = "2026-11-30";
        var result = CheckRules.Apply(check, Archetype(), [Page("BSc Civil Engineering. Five years on sites. Open to work.")], Today, 90);

        result.SuggestedLabel.ShouldBe(Labels.Qualified);
        result.AvailabilityState.ShouldBe(Availability.StatedRecently);
    }

    [Fact]
    public void An_availability_quote_not_on_the_page_is_dropped()
    {
        var check = Check(("M1", "met", "BSc Civil Engineering"));
        check.AvailabilityQuote = "Available immediately";
        check.AvailabilityDate = "2026-12-01";
        var result = CheckRules.Apply(check, Archetype(), [Page("BSc Civil Engineering.")], Today, 90);

        result.AvailabilityQuote.ShouldBe("");
        result.AvailabilityState.ShouldBe(Availability.Unknown);
    }

    [Fact]
    public void A_page_that_could_not_be_read_is_unverifiable_and_quotes_on_nothing_are_fabricated()
    {
        var unread = Check(("M1", "met", "BSc"));
        unread.Fetched = false;
        CheckRules.Apply(unread, Archetype(), [], Today, 90).SuggestedLabel.ShouldBe(Labels.Unverifiable);

        var invented = Check(("M1", "met", "PhD from MIT"), ("M2", "met", "Twenty years"));
        CheckRules.Apply(invented, Archetype(), [Page("A short page about something else.")], Today, 90).SuggestedLabel.ShouldBe(Labels.Fabricated);
    }

    [Fact]
    public void A_fetch_result_block_gives_its_text_and_an_error_block_its_code()
    {
        var ok = JsonDocument.Parse("""
            {"type":"web_fetch_tool_result","tool_use_id":"x","content":{"type":"web_fetch_result","url":"https://example.com/cv",
             "retrieved_at":"2026-12-08T10:00:00Z","content":{"type":"document","source":{"type":"text","media_type":"text/plain","data":"Site engineer"}}}}
            """).RootElement;
        var refused = JsonDocument.Parse("""
            {"type":"web_fetch_tool_result","tool_use_id":"y","content":{"type":"web_fetch_tool_error","error_code":"url_not_allowed"}}
            """).RootElement;

        FetchedPage.From(ok)!.Text.ShouldBe("Site engineer");
        FetchedPage.From(refused)!.Error.ShouldBe("url_not_allowed");
        FetchedPage.From(JsonDocument.Parse("""{"type":"text","text":"hi"}""").RootElement).ShouldBeNull();
    }

    [Fact]
    public void Recorded_candidates_are_read_with_their_canonical_address()
    {
        var recorded = JsonDocument.Parse("""
            {"queries_used":["site engineer Accra open to work"],"candidates":[
              {"profile_url":"https://www.example.com/kofi/","source_url":"https://example.com/post/1","role_on_page":"Site engineer",
               "place_on_page":"Accra","availability_quote":"Open to work","availability_date":"2026-11-30",
               "evidence":[{"requirement_id":"M1","quote":"BSc Civil Engineering"}]},
              {"profile_url":"","source_url":"","role_on_page":"","place_on_page":"","availability_quote":"","availability_date":"","evidence":[]}]}
            """).RootElement;

        var candidates = Search.CandidatesOf(recorded, "SITE-ACC-EN");

        candidates.Count.ShouldBe(1);
        candidates[0].Key.ShouldBe("https://example.com/kofi");
        candidates[0].Evidence.Single().RequirementId.ShouldBe("M1");
    }

    private static CandidateCheck Check(params (string Id, string Status, string Quote)[] items) => new()
    {
        Fetched = true,
        IndividualPerson = true,
        OwnPage = true,
        RoleMatches = true,
        Items = items.Select(i => new ItemEvidence { RequirementId = i.Id, Status = i.Status, Quote = i.Quote }).ToList(),
    };

    private static Archetype Archetype() => new()
    {
        Id = "SITE-ACC",
        Mandatory = [new Requirement { Id = "M1" }, new Requirement { Id = "M2" }],
        Preferred = [new Requirement { Id = "P1" }],
    };

    private static FetchedPage Page(string text) => new("https://example.com/cv", text, "2026-12-08T10:00:00Z", null);
}
