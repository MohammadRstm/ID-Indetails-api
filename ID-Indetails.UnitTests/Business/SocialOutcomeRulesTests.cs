using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Enums;
using Shouldly;
using static ID_Indetails.api.Business.Social.SocialOutcomeRules;

namespace ID_Indetails.UnitTests.Business;

public class SocialOutcomeRulesTests
{
    private static readonly PostOut[] Posts = [new(7, 1000), new(7, 400), new(7, null), new(9, null), new(null, 5000)];

    private static readonly Visit[] Visits =
    [
        new("instagram", "hl-c7", 40, 30, 2), new("facebook", "hl-c7", 10, 9, 1), new("instagram", "hl-bio", 6, 5, 0),
        // a tag Hourline didn't write is nobody's line
        new("instagram", "hl-newsletter", 99, 99, 9),
    ];

    private static readonly Enquiry[] Enquiries =
    [
        new("instagram", "hl-c7", 50), new("instagram", "hl-c7", 50), new("facebook", "hl-c7", null), new("instagram", "hl-bio", 51),
        new(null, null, 52), new("newsletter", "spring", null),
    ];

    [Fact]
    public void Each_campaign_and_the_bio_link_get_a_line_with_every_step_counted_its_own_way()
    {
        var outcome = Of(Posts, Visits, Enquiries, null);

        outcome.Lines.Select(l => l.CampaignId).ShouldBe([7, null, 9]);
        var campaign = outcome.Lines[0];
        // reach is added up over the posts that were read; a client two enquiries name is one client
        (campaign.PostsOut, campaign.PostReach, campaign.Sessions, campaign.Visitors, campaign.ContactSends, campaign.Enquiries)
            .ShouldBe((3, 1400, 50, 39, 3, 3));
        campaign.Clients.ShouldBe([50]);

        var bio = outcome.Lines[1];
        (bio.PostsOut, bio.PostReach, bio.Sessions, bio.Enquiries).ShouldBe((0, null, 6, 1));
        bio.Clients.ShouldBe([51]);

        // a campaign with posts out and nothing after them still shows, with its reach unread
        (outcome.Lines[2].PostsOut, outcome.Lines[2].PostReach, outcome.Lines[2].Sessions, outcome.Lines[2].Enquiries).ShouldBe((1, null, 0, 0));
    }

    [Fact]
    public void An_enquiry_by_a_link_hourline_did_not_tag_is_untraced_never_a_line()
    {
        var outcome = Of(Posts, Visits, Enquiries, null);
        outcome.Untraced.ShouldBe(2);
        outcome.UntracedClients.ShouldBe([52]);
        outcome.Lines.Sum(l => l.Enquiries).ShouldBe(4);
    }

    [Fact]
    public void A_platform_keeps_only_its_visits_and_enquiries_and_every_untraced_one()
    {
        var outcome = Of(Posts, Visits, Enquiries, SocialPlatform.Facebook);
        var campaign = outcome.Lines.Single(l => l.CampaignId == 7);
        (campaign.Sessions, campaign.Enquiries).ShouldBe((10, 1));
        campaign.Clients.ShouldBeEmpty();
        // the bio link had nothing on Facebook, so it has no line
        outcome.Lines.ShouldNotContain(l => l.CampaignId == null);
        outcome.Untraced.ShouldBe(2);
    }

    [Fact]
    public void Nothing_out_and_nothing_arrived_is_no_lines()
        => Of([], [], [], null).ShouldSatisfyAllConditions(o => o.Lines.ShouldBeEmpty(), o => o.Untraced.ShouldBe(0));
}
