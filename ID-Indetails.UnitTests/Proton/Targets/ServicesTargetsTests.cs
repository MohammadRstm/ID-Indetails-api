using ID_Indetails.api.Constants;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Proton.Ui;
using ID_Indetails.api.Proton.Ui.Targets;
using Shouldly;

namespace ID_Indetails.UnitTests.Proton.Targets;

/// <summary>The Website, Talent and Lead Search catalogs and what their readers and window rules cover (16 December 2026).</summary>
public class ServicesTargetsTests
{
    [Fact]
    public void The_website_reader_reads_exactly_the_content_kinds()
    {
        var reader = new WebsiteRecordReader(null!);
        Kinds(reader).ShouldBe([ProtonRefType.WebsiteService, ProtonRefType.WebsiteLocation, ProtonRefType.WebsiteSocialLink], ignoreOrder: true);
        reader.Reads(ProtonRefType.WebsiteProject).ShouldBeFalse();
    }

    [Fact]
    public void The_talent_reader_reads_the_job_and_nothing_about_who_applied()
    {
        Kinds(new TalentRecordReader(null!)).ShouldBe([ProtonRefType.TalentJob]);
    }

    [Fact]
    public void The_lead_search_reader_reads_the_lead_the_run_and_the_objective()
    {
        Kinds(new LeadSearchRecordReader(null!, null!, null!)).ShouldBe(
            [ProtonRefType.LeadSearchLead, ProtonRefType.LeadSearchRun, ProtonRefType.LeadSearchObjective], ignoreOrder: true);
    }

    [Fact]
    public void Each_kind_names_its_own_area()
    {
        WebsiteTargets.Area.Records.Values.ShouldAllBe(k => k.Area == DomainCodes.Website);
        TalentTargets.Area.Records.Values.ShouldAllBe(k => k.Area == DomainCodes.Talent);
        LeadSearchTargets.Area.Records.Values.ShouldAllBe(k => k.Area == DomainCodes.Leads);
    }

    [Fact]
    public void No_window_in_these_areas_opens_on_an_item_so_none_has_rules_to_check()
    {
        foreach (var rules in new IProtonSurfaceRules[] { new WebsiteSurfaceRules(), new TalentSurfaceRules(), new LeadSearchSurfaceRules() })
        {
            Enum.GetValues<ProtonSurface>().ShouldNotContain(surface => rules.Checks(surface));
        }
    }

    [Fact]
    public void The_windows_that_email_someone_are_marked_and_the_money_ones_only_show()
    {
        WebsiteTargets.Area.Surfaces[ProtonSurface.InviteWebsiteStaff].EmailsSomeone.ShouldBeTrue();
        TalentTargets.Area.Surfaces[ProtonSurface.InviteTalentStaff].EmailsSomeone.ShouldBeTrue();
        LeadSearchTargets.Area.Surfaces[ProtonSurface.StartLeadSearch].EmailsSomeone.ShouldBeFalse();
        LeadSearchTargets.Area.Surfaces[ProtonSurface.LeadDeeperLook].Record.ShouldBe(ProtonRefType.LeadSearchLead);
        TalentTargets.Area.Surfaces[ProtonSurface.EditTalentJob].Record.ShouldBe(ProtonRefType.TalentJob);
    }

    private static IEnumerable<ProtonRefType> Kinds(IProtonRecordReader reader) =>
        Enum.GetValues<ProtonRefType>().Where(reader.Reads);
}
