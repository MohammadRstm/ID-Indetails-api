using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;
using static ID_Indetails.api.Business.Social.BoostSuggestionRules;

namespace ID_Indetails.UnitTests.Business;

public class BoostSuggestionRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private const long Villa = 1, Apartment = 2, Interior = 3, Landscape = 4;

    private static MarkProject P(long id, long? type, decimal revenue, decimal? area = null, long? client = null, string? country = null)
        => new(id, client ?? id, type, type switch { Villa => "Villa", Apartment => "Apartment", Interior => "Interior", Landscape => "Landscape", _ => null }, area, revenue, country);

    private static Candidate C(long target, SocialPlatform platform, int ageDays, long reach, long interactions, PostProject? project = null, bool boosted = false)
        => new(target, target, platform, Today.AddDays(-ageDays), reach, interactions, project, boosted);

    [Fact]
    public void A_type_s_weight_is_half_its_share_of_projects_and_half_its_share_of_revenue()
    {
        var mark = MarkOf([
            P(1, Villa, 300_000), P(2, Villa, 100_000),
            P(3, Interior, 50_000), P(4, Interior, 25_000), P(5, Interior, 25_000),
            P(6, null, 900_000),
        ]);

        mark.Projects.ShouldBe(6);
        mark.WithoutType.ShouldBe(1);
        // villa: 2/5 of the projects, 400k/500k of the revenue
        mark.Types[0].Name.ShouldBe("Villa");
        mark.Types[0].Weight.ShouldBe(0.6m);
        mark.Types[1].Name.ShouldBe("Interior");
        mark.Types[1].Weight.ShouldBe(0.4m);
    }

    [Fact]
    public void With_no_revenue_the_weight_is_the_share_of_projects()
    {
        var mark = MarkOf([P(1, Villa, 0), P(2, Villa, 0), P(3, Interior, 0), P(4, Interior, 0)]);

        mark.Types.ShouldAllBe(t => t.Weight == 0.5m);
    }

    [Fact]
    public void The_mark_is_every_type_with_15_percent_or_more_and_always_the_top_three()
    {
        var projects = new List<MarkProject>();
        for (var i = 0; i < 17; i++) projects.Add(P(i + 1, Villa, 0));
        projects.Add(P(100, Apartment, 0));
        projects.Add(P(101, Interior, 0));
        projects.Add(P(102, Landscape, 0));

        var mark = MarkOf(projects);

        mark.Types.Select(t => (t.Name, t.InMark)).ShouldBe([("Villa", true), ("Apartment", true), ("Interior", true), ("Landscape", false)]);
    }

    [Fact]
    public void A_usual_size_needs_three_areas_and_is_the_middle_half()
    {
        var mark = MarkOf([
            P(1, Villa, 0, 200), P(2, Villa, 0, 300), P(3, Villa, 0, 400), P(4, Villa, 0, 500), P(5, Villa, 0, 600),
            P(6, Interior, 0, 80), P(7, Interior, 0, 120), P(8, Interior, 0),
        ]);

        var villa = mark.Types.Single(t => t.Name == "Villa");
        villa.UsualAreaFrom.ShouldBe(300);
        villa.UsualAreaTo.ShouldBe(500);
        var interior = mark.Types.Single(t => t.Name == "Interior");
        interior.UsualAreaFrom.ShouldBeNull();
        interior.UsualAreaTo.ShouldBeNull();
        mark.WithoutArea.ShouldBe(1);
    }

    [Fact]
    public void A_type_s_countries_count_each_client_once_most_clients_first()
    {
        var mark = MarkOf([
            P(1, Villa, 0, client: 10, country: "AE"),
            P(2, Villa, 0, client: 10, country: "AE"),
            P(3, Villa, 0, client: 11, country: "LB"),
            P(4, Villa, 0, client: 12, country: "LB"),
            P(5, Villa, 0, client: 13, country: "SA"),
            P(6, Villa, 0, client: 14, country: "FR"),
            P(7, Villa, 0, client: 15),
        ]);

        mark.Types[0].Countries.ShouldBe(["LB", "AE", "FR"]);
        mark.ClientsWithoutCountry.ShouldBe(1);
    }

    [Fact]
    public void A_post_of_the_usual_work_outranks_a_stronger_post_of_rare_work()
    {
        var mark = MarkOf([P(1, Villa, 400_000, 300), P(2, Villa, 300_000, 350), P(3, Villa, 200_000, 400), P(4, Landscape, 10_000)]);
        var villa = new PostProject(1, "Villa Hadi", Villa, 340);
        var garden = new PostProject(4, "Garden", Landscape, null);

        var ranked = Rank([
            C(1, SocialPlatform.Instagram, 10, 2_000, 100, villa),
            C(2, SocialPlatform.Instagram, 10, 9_000, 900, garden),
            C(3, SocialPlatform.Instagram, 10, 1_000, 20),
        ], mark, Today);

        ranked[0].TargetId.ShouldBe(1);
        ranked[0].TypeName.ShouldBe("Villa");
        ranked[0].Reasons.ShouldContain(r => r.StartsWith("Villa: "));
        ranked[0].Reasons.ShouldContain(r => r.Contains("in your usual villa range"));
        ranked[1].TargetId.ShouldBe(2);
        ranked[1].Reasons.ShouldContain(r => r.StartsWith("Landscape: only"));
    }

    [Fact]
    public void A_post_with_no_project_is_still_ranked_on_its_figures()
    {
        var mark = MarkOf([P(1, Villa, 100)]);

        var ranked = Rank([C(1, SocialPlatform.Facebook, 5, 500, 50), C(2, SocialPlatform.Facebook, 5, 100, 1)], mark, Today);

        ranked.Select(r => r.TargetId).ShouldBe([1L, 2L]);
        ranked[0].Reasons.ShouldContain("Not linked to a project, so ranked on its figures only.");
        ranked[0].Countries.ShouldBeEmpty();
    }

    [Fact]
    public void Posts_are_compared_with_their_own_platform_only()
    {
        var mark = MarkOf([]);

        // the Facebook post is the best Facebook post, though Instagram's reach is far bigger
        var ranked = Rank([
            C(1, SocialPlatform.Facebook, 5, 300, 30),
            C(2, SocialPlatform.Facebook, 5, 100, 5),
            C(3, SocialPlatform.Instagram, 5, 10_000, 1_000),
            C(4, SocialPlatform.Instagram, 5, 20_000, 2_500),
        ], mark, Today);

        ranked.Single(r => r.TargetId == 1).Score.ShouldBe(ranked.Single(r => r.TargetId == 4).Score);
    }

    [Fact]
    public void Freshness_is_full_to_60_days_and_gone_at_180()
    {
        Freshness(0).ShouldBe(FreshPoints);
        Freshness(60).ShouldBe(FreshPoints);
        Freshness(120).ShouldBe(2.5m);
        Freshness(180).ShouldBe(0);
    }

    [Fact]
    public void Boosted_unsettled_and_old_posts_are_left_out()
    {
        var ranked = Rank([
            C(1, SocialPlatform.Facebook, 10, 100, 10, boosted: true),
            C(2, SocialPlatform.Facebook, 1, 100, 10),
            C(3, SocialPlatform.Facebook, 181, 100, 10),
            C(4, SocialPlatform.Facebook, 2, 100, 10),
            C(5, SocialPlatform.Facebook, 180, 100, 10),
        ], MarkOf([]), Today);

        ranked.Select(r => r.TargetId).ShouldBe([4L, 5L]);
    }

    [Fact]
    public void Equal_scores_go_newest_first_then_by_target()
    {
        var ranked = Rank([
            C(3, SocialPlatform.Facebook, 10, 100, 10),
            C(2, SocialPlatform.Facebook, 10, 100, 10),
            C(1, SocialPlatform.Facebook, 5, 100, 10),
        ], MarkOf([]), Today);

        ranked.Select(r => r.TargetId).ShouldBe([1L, 2L, 3L]);
    }

    [Fact]
    public void At_most_five_are_suggested()
    {
        var candidates = Enumerable.Range(1, 8).Select(i => C(i, SocialPlatform.Facebook, 5, i * 100, i)).ToList();

        Rank(candidates, MarkOf([]), Today).Count.ShouldBe(Suggestions);
    }

    [Fact]
    public void A_percentile_counts_ties_as_half()
    {
        PercentileOf(5, [1, 5, 9]).ShouldBe(0.5m);
        PercentileOf(9, [1, 5, 9]).ShouldBe(2.5m / 3);
        PercentileOf(3, []).ShouldBe(0.5m);
    }
}
