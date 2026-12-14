using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.DTO.Response.Proton;
using ID_Indetails.api.DTO.Response.Talent;
using ID_Indetails.api.Proton.Ui;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// The pages, tabs and windows Proton reaches for a super admin, with a scripted model: each opens only for whoever may
/// open it, its record or period is checked first, and the app is told what to open by meaning, never by address.
/// </summary>
public class ProtonNavigationReachTests(ProtonApiFactory api) : IClassFixture<ProtonApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);

    private async Task<ProtonReplyResponse> AskAsync(AuthResponse who, object body)
    {
        var response = await Client.PostJsonAsync("/api/proton/messages", body, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<ProtonReplyResponse>();
    }

    private JsonNode Result(int request) => JsonNode.Parse(api.Anthropic.ToolResults(request).Single()["content"]!.GetValue<string>())!;

    private async Task<(AuthResponse SuperAdmin, AuthResponse DesignAdmin)> PeopleAsync()
    {
        api.Anthropic.Reset();
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        return (superAdmin, designAdmin);
    }

    /// <summary>One tool call on its own typed question: what the app is told to open, if anything, and the tool's result.</summary>
    private async Task<(ProtonUiCommand? Opened, JsonNode Result)> CallAsync(AuthResponse who, string tool, object input)
    {
        api.Anthropic.Reset();
        api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Done."));
        var reply = await AskAsync(who, new { text = "Open it" });
        return (reply.UiCommands.SingleOrDefault(), Result(1));
    }

    private static string Status(JsonNode result) => result["status"]!.GetValue<string>();

    private async Task<ProjectResponse> InternalProjectAsync(AuthResponse who)
    {
        var response = await Client.PostJsonAsync("/api/projects",
            new { title = "Studio " + Guid.NewGuid().ToString("N")[..8], domainCode = DomainCodes.Design, billingType = "internal" }, who.AccessToken);
        ((int)response.StatusCode).ShouldBe(201, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<ProjectResponse>();
    }

    /// <summary>
    /// The pages a super admin couldn't reach before open, each behind its own endpoint's permission: a Design admin is
    /// refused the company's, and social_enquiries (missing from the table once) opens instead of failing.
    /// </summary>
    [Fact]
    public async Task The_pages_a_super_admin_was_missing_open_for_those_who_may_open_them()
    {
        var (superAdmin, designAdmin) = await PeopleAsync();

        (await CallAsync(superAdmin, "open_page", new { page = "social_enquiries" })).Opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenPage, "the website's enquiries", Page: ProtonPage.SocialEnquiries));
        (await CallAsync(superAdmin, "open_page", new { page = "not_logging" })).Opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenPage, "who isn't logging", Domain: DomainCodes.Design, Page: ProtonPage.NotLogging));
        (await CallAsync(superAdmin, "open_page", new { page = "time_off" })).Opened!.Page.ShouldBe(ProtonPage.TimeOff);
        (await CallAsync(superAdmin, "open_page", new { page = "my_advances" })).Opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenPage, "your salary advances", Domain: DomainCodes.Design, Page: ProtonPage.MyAdvances));
        (await CallAsync(superAdmin, "open_page", new { page = "assistant" })).Opened!.Page.ShouldBe(ProtonPage.Assistant);
        (await CallAsync(superAdmin, "open_page", new { page = "change_password" })).Opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenPage, "the change password page", Page: ProtonPage.ChangePassword));
        (await CallAsync(superAdmin, "open_page", new { page = "website_settings" })).Opened!.Page.ShouldBe(ProtonPage.WebsiteSettings);
        (await CallAsync(superAdmin, "open_page", new { page = "talent_staff" })).Opened!.Page.ShouldBe(ProtonPage.TalentStaff);
        (await CallAsync(superAdmin, "open_page", new { page = "talent_settings" })).Opened!.Page.ShouldBe(ProtonPage.TalentSettings);
        (await CallAsync(superAdmin, "open_page", new { page = "reports", tab = "money" })).Opened!.Tab.ShouldBe(ProtonPageTab.Money);

        // the company's own pages are not a Design admin's
        Status((await CallAsync(designAdmin, "open_page", new { page = "company_reports" })).Result).ShouldBe("forbidden");
        Status((await CallAsync(designAdmin, "open_page", new { page = "company_calendar" })).Result).ShouldBe("forbidden");
        Status((await CallAsync(designAdmin, "open_page", new { page = "social_enquiries" })).Result).ShouldBe("forbidden");
        // an admin's own time off is the company's page; an employee's page isn't theirs
        Status((await CallAsync(designAdmin, "open_page", new { page = "my_time_off" })).Result).ShouldNotBe("ok");
    }

    /// <summary>The company's reports and calendar open on the period asked for, and on none that isn't one.</summary>
    [Fact]
    public async Task The_company_reports_and_calendar_open_on_a_real_period()
    {
        var (superAdmin, _) = await PeopleAsync();
        var lastYear = DateTime.UtcNow.Year - 1;

        (await CallAsync(superAdmin, "open_page", new { page = "company_reports", tab = "annual", year = lastYear })).Opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenPage, "the company's reports", Page: ProtonPage.CompanyReports, Tab: ProtonPageTab.Annual, Year: lastYear));
        (await CallAsync(superAdmin, "open_page", new { page = "company_reports", year = lastYear, month = 3 })).Opened!.Month.ShouldBe(3);
        (await CallAsync(superAdmin, "open_page", new { page = "company_calendar", year = lastYear, month = 11 })).Opened!.Year.ShouldBe(lastYear);
        var day = new DateOnly(lastYear, 11, 4);
        (await CallAsync(superAdmin, "open_page", new { page = "company_calendar", day = day.ToString("yyyy-MM-dd") })).Opened!.Day.ShouldBe(day);

        // a report for a year still to come, an annual report's month, a day with a month, or a period on another page
        Status((await CallAsync(superAdmin, "open_page", new { page = "company_reports", year = lastYear + 2 })).Result).ShouldBe("invalid");
        Status((await CallAsync(superAdmin, "open_page", new { page = "company_reports", tab = "annual", year = lastYear, month = 2 })).Result).ShouldBe("invalid");
        Status((await CallAsync(superAdmin, "open_page", new { page = "company_calendar", day = day.ToString("yyyy-MM-dd"), month = 2 })).Result).ShouldBe("invalid");
        Status((await CallAsync(superAdmin, "open_page", new { page = "company_calendar", month = 13, year = lastYear })).Result).ShouldBe("invalid");
        Status((await CallAsync(superAdmin, "open_page", new { page = "financials", year = lastYear })).Result).ShouldBe("invalid");
    }

    /// <summary>
    /// The tabs, topics and sections a page has, as the page shows them: analytics' paid tab for those who run the ads,
    /// a settings section only for whoever may change something in it, media in the Social media area, departments on
    /// the company overview for those who reach it, and a Design project's BOA for those who keep it.
    /// </summary>
    [Fact]
    public async Task Tabs_topics_and_sections_open_as_their_pages_show_them()
    {
        var (superAdmin, designAdmin) = await PeopleAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);

        (await CallAsync(superAdmin, "open_page", new { page = "social_analytics", tab = "paid" })).Opened!.Tab.ShouldBe(ProtonPageTab.Paid);
        (await CallAsync(superAdmin, "open_page", new { page = "pocket", tab = "transactions" })).Opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenPage, "the pocket money", Domain: DomainCodes.Execution, Page: ProtonPage.Pocket, Tab: ProtonPageTab.Transactions));
        (await CallAsync(superAdmin, "open_page", new { page = "help", topic = "money" })).Opened!.HelpTopic.ShouldBe(ProtonHelpTopic.Money);
        Status((await CallAsync(superAdmin, "open_page", new { page = "projects", topic = "money" })).Result).ShouldBe("invalid");
        Status((await CallAsync(superAdmin, "open_page", new { page = "pocket", tab = "paid" })).Result).ShouldBe("invalid");

        (await CallAsync(superAdmin, "open_record", new { type = "project", id = project.Id, section = "boa" })).Opened!.Section.ShouldBe(ProtonProjectSection.Boa);
        // a site has no BOA, and a Design admin doesn't keep it by default: each opens on the first tab
        (await CallAsync(superAdmin, "open_record", new { type = "project", id = site.Id, section = "boa" })).Opened!.Section.ShouldBeNull();

        (await CallAsync(superAdmin, "open_surface", new { surface = "settings_section", section = "types" })).Opened!.SettingsSection.ShouldBe(ProtonSettingsSection.Types);
        (await CallAsync(superAdmin, "open_surface", new { surface = "settings_section", section = "media" })).Opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenSurface, "settings", Domain: DomainCodes.Social, Surface: ProtonSurface.SettingsSection, SettingsSection: ProtonSettingsSection.Media));
        Status((await CallAsync(designAdmin, "open_surface", new { surface = "settings_section", section = "types" })).Result).ShouldBe("invalid");
        Status((await CallAsync(designAdmin, "open_surface", new { surface = "settings_section", section = "media" })).Result).ShouldBe("invalid");
        // a super admin manages departments on the company overview
        Status((await CallAsync(superAdmin, "open_surface", new { surface = "settings_section", section = "teams" })).Result).ShouldBe("invalid");
        (await CallAsync(superAdmin, "open_surface", new { surface = "company_overview_tab", tab = "meetings" })).Opened!.CompanyTab.ShouldBe(ProtonCompanyTab.Meetings);
    }

    /// <summary>A job opening by its id: its title comes from the job, an id that isn't one opens nothing.</summary>
    [Fact]
    public async Task A_job_opening_opens_by_its_id_for_those_who_see_the_talent_area()
    {
        var (superAdmin, designAdmin) = await PeopleAsync();
        var title = $"Architect {Guid.NewGuid():N}"[..20];
        var created = await Client.PostJsonAsync("/api/talent/jobs", new
        {
            title, city = "Beirut", country = "LB", workplace = "hybrid", contractType = "full_time",
            description = "Designs villas and apartments from the first sketch to the construction drawings, with the site team.",
            payShown = false, portfolio = "optional", requirements = new[] { new { text = "3 years of residential design", mustHave = true } },
        }, superAdmin.AccessToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var job = (await created.ReadAsync<JobPositionResponse>()).Summary;

        (await CallAsync(superAdmin, "open_page", new { page = "talent_jobs", job_id = job.Id })).Opened.ShouldBe(new ProtonUiCommand(
            ProtonUiCommandType.OpenPage, title, job.Id, Page: ProtonPage.TalentJobs));
        Status((await CallAsync(superAdmin, "open_page", new { page = "talent_jobs", job_id = 9_999_999 })).Result).ShouldBe("not_found");
        Status((await CallAsync(superAdmin, "open_page", new { page = "talent_applicants", job_id = job.Id })).Result).ShouldBe("invalid");
        Status((await CallAsync(designAdmin, "open_page", new { page = "talent_jobs", job_id = job.Id })).Result).ShouldBe("forbidden");
    }

    /// <summary>
    /// The customer payment window is checked on the endpoint it saves through and only on a Design client project;
    /// Contact the developer opens on a click too, since opening it sends nothing.
    /// </summary>
    [Fact]
    public async Task The_payment_window_and_contact_the_developer_open_as_their_pages_offer_them()
    {
        var (superAdmin, _) = await PeopleAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var studio = await InternalProjectAsync(superAdmin);

        (await CallAsync(superAdmin, "open_surface", new { surface = "project_payment_terms", id = project.Id })).Opened!.Surface
            .ShouldBe(ProtonSurface.ProjectPaymentTerms);
        Status((await CallAsync(superAdmin, "open_surface", new { surface = "project_payment_terms", id = studio.Id })).Result).ShouldBe("invalid");

        api.Anthropic.Reset();
        var other = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        api.Anthropic.Reply(
            FakeAnthropic.ToolUse("find", new { text = project.Title }),
            FakeAnthropic.ToolUse("find", new { text = other.Title }),
            FakeAnthropic.ToolUse("offer_choices", new { question = "Which?", options = new[] { new { type = "project", id = project.Id }, new { type = "project", id = other.Id } } }),
            FakeAnthropic.Text("Which one?"),
            // a click, not the user's words: opening the form is still fine, as it sends nothing
            FakeAnthropic.ToolUse("open_surface", new { surface = "report_bug" }),
            FakeAnthropic.Text("Opened."));
        var offered = await AskAsync(superAdmin, new { text = "Which project?" });
        var picked = await AskAsync(superAdmin, new { conversationId = offered.ConversationId, choice = new { type = "project", id = project.Id } });
        picked.UiCommands.ShouldBe([new ProtonUiCommand(ProtonUiCommandType.OpenSurface, "the Contact the developer form", Domain: DomainCodes.Design, Surface: ProtonSurface.ReportBug)]);
    }
}
