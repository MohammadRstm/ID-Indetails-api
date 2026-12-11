using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class SocialPaidRulesTests
{
    [Theory]
    [InlineData(SocialAdGoal.Seen, SocialPaidResult.Impressions)]
    [InlineData(SocialAdGoal.Messages, SocialPaidResult.Messages)]
    [InlineData(SocialAdGoal.Leads, SocialPaidResult.Leads)]
    public void A_goal_counts_what_it_asks_for(SocialAdGoal goal, SocialPaidResult kind) => SocialPaidRules.ResultOf(goal).ShouldBe(kind);

    [Fact]
    public void A_campaign_s_result_is_chats_leads_or_times_shown()
    {
        SocialPaidRules.Results(SocialAdGoal.Seen, 1400, 3, 2).ShouldBe(1400);
        SocialPaidRules.Results(SocialAdGoal.Messages, 1400, 3, 2).ShouldBe(3);
        SocialPaidRules.Results(SocialAdGoal.Leads, 1400, 3, 2).ShouldBe(2);
        SocialPaidRules.Results(SocialAdGoal.Leads, 1400, 3, null).ShouldBeNull();
        // a part of a campaign that counts being seen has no chats or leads to count
        SocialPaidRules.Results(SocialAdGoal.Seen, 3, 2).ShouldBeNull();
    }

    [Fact]
    public void A_result_s_cost_is_for_one_chat_or_lead_and_for_a_thousand_times_shown()
    {
        SocialPaidRules.CostPerResult(SocialPaidResult.Leads, 20m, 4).ShouldBe(5m);
        SocialPaidRules.CostPerResult(SocialPaidResult.Messages, 10m, 3).ShouldBe(3.33m);
        SocialPaidRules.CostPerResult(SocialPaidResult.Impressions, 20m, 2200).ShouldBe(9.09m);
    }

    [Fact]
    public void No_result_is_no_cost_rather_than_a_cost_of_zero()
    {
        SocialPaidRules.CostPerResult(SocialPaidResult.Leads, 20m, 0).ShouldBeNull();
        SocialPaidRules.CostPerResult(SocialPaidResult.Leads, 20m, null).ShouldBeNull();
    }

    [Fact]
    public void A_part_s_key_is_trimmed_and_cut_to_its_column()
    {
        SocialPaidRules.Key(" instagram.feed ").ShouldBe("instagram.feed");
        SocialPaidRules.Key(new string('x', 200)).Length.ShouldBe(SocialPaidRules.KeyLength);
    }

    [Fact]
    public void Every_way_of_splitting_is_read() => SocialPaidRules.Breakdowns.Select(b => b.Dimension).ShouldBe(Enum.GetValues<SocialAdDimension>());
}
