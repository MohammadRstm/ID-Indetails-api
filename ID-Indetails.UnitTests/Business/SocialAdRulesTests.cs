using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialAdRulesTests
{
    private static readonly SocialAdAudience Lebanon = new([new SocialAdPlace("LB", "Lebanon", SocialAdPlaceKind.Country)], 18, 65, [], true, true);

    private static SocialAdRules.BoostCheck Check(
        SocialAdGoal goal = SocialAdGoal.Seen,
        decimal? daily = 10m,
        decimal? total = null,
        int days = 5,
        SocialAdAudience? audience = null,
        bool housing = false,
        SocialAdChat? chat = null,
        string? form = null,
        SocialPlatform platform = SocialPlatform.Facebook,
        SocialPlacement placement = SocialPlacement.Feed,
        bool published = true,
        decimal? perBoost = null,
        decimal? perMonth = null,
        decimal plannedThisMonth = 0)
        => new(published, platform, placement, goal, daily, total, days, audience ?? Lebanon, housing, chat, form, 1m, perBoost, perMonth, plannedThisMonth);

    [Fact]
    public void A_published_post_with_a_goal_and_a_budget_can_be_boosted()
        => SocialAdRules.CheckBoost(Check()).ShouldBeNull();

    [Theory]
    [InlineData(false, SocialPlacement.Feed)]
    [InlineData(true, SocialPlacement.Story)]
    public void Only_a_published_post_or_reel_can_be_boosted(bool published, SocialPlacement placement)
        => SocialAdRules.CheckBoost(Check(published: published, placement: placement))!.Code.ShouldBe(ErrorCodes.SocialAdNotBoostable);

    [Fact]
    public void A_boost_shows_on_its_own_platform_at_least()
        => SocialAdRules.CheckBoost(Check(platform: SocialPlatform.Instagram, audience: Lebanon with { Instagram = false }))!.Field.ShouldBe("audience");

    [Fact]
    public void Messages_need_where_people_write_and_a_chat_on_instagram_needs_instagram()
    {
        SocialAdRules.CheckBoost(Check(SocialAdGoal.Messages))!.Field.ShouldBe("chat");
        SocialAdRules.CheckBoost(Check(SocialAdGoal.Messages, chat: SocialAdChat.InstagramDirect, audience: Lebanon with { Instagram = false }))!.Field.ShouldBe("chat");
        SocialAdRules.CheckBoost(Check(SocialAdGoal.Messages, chat: SocialAdChat.Messenger)).ShouldBeNull();
    }

    [Fact]
    public void Leads_need_a_form_and_come_from_the_facebook_post()
    {
        SocialAdRules.CheckBoost(Check(SocialAdGoal.Leads))!.Field.ShouldBe("leadFormId");
        SocialAdRules.CheckBoost(Check(SocialAdGoal.Leads, form: "77", platform: SocialPlatform.Instagram))!.Code.ShouldBe(ErrorCodes.SocialAdNotBoostable);
        SocialAdRules.CheckBoost(Check(SocialAdGoal.Leads, form: "77")).ShouldBeNull();
    }

    [Fact]
    public void A_day_gets_at_least_meta_s_minimum_whether_the_budget_is_daily_or_total()
    {
        SocialAdRules.CheckBoost(Check(daily: 0.5m))!.Field.ShouldBe("dailyBudget");
        SocialAdRules.CheckBoost(Check(daily: null, total: 4m, days: 5))!.Field.ShouldBe("totalBudget");
        SocialAdRules.CheckBoost(Check(daily: null, total: 5m, days: 5)).ShouldBeNull();
    }

    [Fact]
    public void A_housing_ad_shows_to_every_age_with_no_interests_and_wide_cities()
    {
        SocialAdRules.CheckBoost(Check(housing: true, audience: Lebanon with { AgeMin = 25 }))!.Field.ShouldBe("audience");
        SocialAdRules.CheckBoost(Check(housing: true, audience: Lebanon with { Interests = [new SocialAdInterest("6003", "Architecture")] }))!.Field.ShouldBe("audience");
        var narrow = Lebanon with { Places = [new SocialAdPlace("1234", "Beirut", SocialAdPlaceKind.City, 10)] };
        SocialAdRules.CheckBoost(Check(housing: true, audience: narrow))!.Field.ShouldBe("audience");
        SocialAdRules.CheckBoost(Check(housing: true, audience: narrow with { Places = [new SocialAdPlace("1234", "Beirut", SocialAdPlaceKind.City, 15)] })).ShouldBeNull();
    }

    [Fact]
    public void The_caps_hold_one_boost_and_the_month()
    {
        var perBoost = SocialAdRules.CheckBoost(Check(daily: 10m, days: 5, perBoost: 40m))!;
        (perBoost.Kind, perBoost.Code).ShouldBe((DenialKind.BusinessRule, ErrorCodes.SocialAdCapExceeded));
        SocialAdRules.CheckBoost(Check(daily: 10m, days: 5, perBoost: 50m)).ShouldBeNull();
        SocialAdRules.CheckBoost(Check(daily: 10m, days: 5, perMonth: 100m, plannedThisMonth: 60m))!.Code.ShouldBe(ErrorCodes.SocialAdCapExceeded);
        SocialAdRules.CheckBoost(Check(daily: 10m, days: 5, perMonth: 100m, plannedThisMonth: 50m)).ShouldBeNull();
    }

    [Theory]
    [InlineData("ACTIVE", SocialAdStatus.Active)]
    [InlineData("CAMPAIGN_PAUSED", SocialAdStatus.Paused)]
    [InlineData("PENDING_REVIEW", SocialAdStatus.InReview)]
    [InlineData("DISAPPROVED", SocialAdStatus.Rejected)]
    [InlineData("ARCHIVED", SocialAdStatus.Stopped)]
    public void Meta_s_statuses_read_in_hourline_s_words(string meta, SocialAdStatus status)
        => SocialAdRules.StatusOf(meta, null, DateTime.UtcNow).ShouldBe(status);

    [Fact]
    public void A_campaign_past_its_end_is_finished_unless_it_was_refused_or_stopped()
    {
        var past = DateTime.UtcNow.AddDays(-1);
        SocialAdRules.StatusOf("ACTIVE", past, DateTime.UtcNow).ShouldBe(SocialAdStatus.Finished);
        SocialAdRules.StatusOf("DISAPPROVED", past, DateTime.UtcNow).ShouldBe(SocialAdStatus.Rejected);
        SocialAdRules.StatusOf("ARCHIVED", past, DateTime.UtcNow).ShouldBe(SocialAdStatus.Stopped);
    }

    [Theory]
    [InlineData("OUTCOME_AWARENESS", SocialAdGoal.Seen)]
    [InlineData("OUTCOME_LEADS", SocialAdGoal.Leads)]
    [InlineData("OUTCOME_TRAFFIC", SocialAdGoal.Other)]
    public void A_campaign_from_ads_manager_takes_its_goal_from_its_objective(string objective, SocialAdGoal goal)
        => SocialAdRules.GoalOf(objective).ShouldBe(goal);

    [Fact]
    public void Planned_spend_is_the_total_or_the_daily_budget_times_the_days()
    {
        SocialAdRules.Planned(10m, null, 7).ShouldBe(70m);
        SocialAdRules.Planned(null, 45m, 7).ShouldBe(45m);
    }

    [Fact]
    public void Targeting_names_the_countries_cities_ages_and_platforms()
    {
        var audience = new SocialAdAudience(
            [new SocialAdPlace("LB", "Lebanon", SocialAdPlaceKind.Country), new SocialAdPlace("1234", "Beirut", SocialAdPlaceKind.City, 20)],
            25, 55, [new SocialAdInterest("6003", "Architecture")], false, true);

        var json = SocialAdRules.Targeting(audience, housing: false);

        json.ShouldContain("\"countries\":[\"LB\"]");
        json.ShouldContain("\"key\":\"1234\",\"radius\":20,\"distance_unit\":\"kilometer\"");
        json.ShouldContain("\"age_min\":25,\"age_max\":55");
        json.ShouldContain("\"publisher_platforms\":[\"instagram\"]");
        json.ShouldContain("\"interests\":[{\"id\":\"6003\",\"name\":\"Architecture\"}]");
    }

    [Fact]
    public void A_lead_s_name_phone_and_email_are_taken_out_of_its_answers()
    {
        var (name, phone, email, others) = SocialAdRules.SplitLead(
            [new("first_name", "Rana"), new("last_name", "Haddad"), new("phone_number", "+961 70 000 000"), new("EMAIL", "r@example.test"), new("budget", "Under 200k")]);

        (name, phone, email).ShouldBe(("Rana Haddad", "+961 70 000 000", "r@example.test"));
        others.ShouldBe([new SocialLeadAnswer("budget", "Under 200k")]);
    }

    [Fact]
    public void Cost_per_result_is_left_out_when_nothing_came()
    {
        SocialAdRules.CostPer(30m, 4).ShouldBe(7.5m);
        SocialAdRules.CostPer(30m, 0).ShouldBeNull();
        SocialAdRules.CostPer(30m, null).ShouldBeNull();
    }
}
