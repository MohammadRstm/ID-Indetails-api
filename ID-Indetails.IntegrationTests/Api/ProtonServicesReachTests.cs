using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Proton;
using ID_Indetails.api.DTO.Response.Talent;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Proton.Actions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>Every family of Proton's actions switched on, with Meta answered by the fake: for the service areas' reach.</summary>
public sealed class ProtonServicesApiFactory : ProtonApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        foreach (var family in new[] { "Lifecycle", "Deletes", "Access", "CompanyRules", "PayRules", "Money", "Messaging", "Website", "Social" })
        {
            builder.UseSetting($"Proton:Actions:{family}", "true");
        }

        builder.UseSetting("Proton:Actions:MaxConfirmedActionsPerHour", "500");
        builder.UseSetting("Social:Meta:Enabled", "true");
        builder.UseSetting("Social:Meta:AppId", "1000");
        builder.UseSetting("Social:Meta:AppSecret", "not a real secret");
        builder.UseSetting("Social:Meta:AccessToken", "not a real token");
        builder.UseSetting("Social:Meta:PageId", "111");
    }
}

/// <summary>
/// What Proton reaches in the service areas (the public website, Talent, Lead Search and Social media), with a scripted
/// model: each read for those who may read it and no one else, and each card proposed with nothing changed, confirmed
/// through the area's own service, and refused to someone without the endpoint's permission. Every test class shares
/// one database, so each test follows its own rows.
/// </summary>
public class ProtonServicesReachTests : IClassFixture<ProtonServicesApiFactory>
{
    private readonly ProtonServicesApiFactory _api;
    private readonly AuthTestSteps _steps;

    public ProtonServicesReachTests(ProtonServicesApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        ((MemoryCache)api.Services.GetRequiredService<IMemoryCache>()).Clear();
        api.Meta.Reset();
    }

    private HttpClient Client => _steps.Client;

    private static string Unique(string text) => $"{text} {Guid.NewGuid().ToString("N")[..6]}";

    /// <summary>One tool call on a question of its own, in the words <paramref name="said"/>: the reply and the tool's result.</summary>
    private async Task<(ProtonReplyResponse Reply, JsonNode Result)> AskAsync(AuthResponse who, string tool, object input, string said = "Please make that change.")
    {
        _api.Anthropic.Reset();
        _api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Here it is."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = said }, who.AccessToken);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        var result = JsonNode.Parse(_api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!;
        return (await response.ReadAsync<ProtonReplyResponse>(), result);
    }

    private async Task<JsonNode> ReadAsync(AuthResponse who, string tool, object input)
    {
        var (_, result) = await AskAsync(who, tool, input, "Tell me about it.");
        result["status"]!.GetValue<string>().ShouldBe("ok", result.ToJsonString());
        return result["data"]!;
    }

    private async Task<string> StatusAsync(AuthResponse who, string tool, object input, string said = "Please make that change.")
        => (await AskAsync(who, tool, input, said)).Result["status"]!.GetValue<string>();

    private Task<HttpResponseMessage> TryConfirmAsync(AuthResponse who, ProtonReplyResponse reply)
        => Client.PostJsonAsync($"/api/proton/actions/{reply.PendingAction.ShouldNotBeNull().Id}/confirm", new { reply.ConversationId }, who.AccessToken);

    private async Task<ProtonActionOutcomeResponse> ConfirmAsync(AuthResponse who, ProtonReplyResponse reply)
    {
        var response = await TryConfirmAsync(who, reply);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<ProtonActionOutcomeResponse>();
    }

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    /// <summary>Someone of <paramref name="domain"/> given <paramref name="codes"/> by the super admin.</summary>
    private async Task<AuthResponse> GrantedAsync(AuthResponse superAdmin, string role, string domain, params string[] codes)
    {
        var (_, _, person) = await _steps.InviteAndAcceptAsync(superAdmin, role, domain);
        if (codes.Length > 0)
        {
            var grant = await Client.PutJsonAsync($"/api/users/{person.User.Id}/permissions",
                new { changes = codes.Select(code => new { code, action = "grant", reason = "Integration test" }) }, superAdmin.AccessToken);
            grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());
        }

        return person;
    }

    // ---- The website's content (the read declared the projects' endpoint until 14 December 2026) ----

    [Fact]
    public async Task The_websites_content_is_read_with_website_view_and_refused_without_it()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var viewer = await GrantedAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design, PermissionCodes.WebsiteView);
        var (_, _, outsider) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        (await ReadAsync(superAdmin, "get_website_content", new { }))["services"].ShouldNotBeNull();
        (await ReadAsync(viewer, "get_website_content", new { }))["social_links"].ShouldNotBeNull();

        (await StatusAsync(outsider, "get_website_content", new { }, "What does the website say?")).ShouldBe("forbidden");
        _api.Anthropic.ToolsOffered(0).ShouldNotContain("get_website_content");
    }

    // ---- Talent's job openings ----

    private const string JobText = "Designs villas and apartments from the first sketch to the construction drawings, with the site team.";

    private Task<JobPositionResponse> JobAsync(AuthResponse who, long id) => OkAsync<JobPositionResponse>(Client.GetAsync($"/api/talent/jobs/{id}", who.AccessToken));

    /// <summary>A draft job written on its page, with a pay range shown: Proton never reads or changes it.</summary>
    private async Task<JobPositionResponse> JobWithPayAsync(AuthResponse who) => await OkAsync<JobPositionResponse>(Client.PostJsonAsync("/api/talent/jobs", new
    {
        title = Unique("Site architect"), city = "Beirut", country = "LB", workplace = "hybrid", contractType = "full_time", description = JobText,
        payMin = 1200, payMax = 1800, payCurrency = "USD", payShown = true, portfolio = "optional",
        requirements = new[] { new { text = "3 years of residential design", mustHave = true } },
    }, who.AccessToken));

    [Fact]
    public async Task A_job_is_read_whole_and_changed_opened_and_closed_through_cards_keeping_its_pay()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var job = await JobWithPayAsync(superAdmin);
        var id = job.Summary.Id;

        var read = await ReadAsync(superAdmin, "get_job_opening", new { job_id = id });
        read["description"]!.GetValue<string>().ShouldBe(JobText);
        read["requirements"]!.AsArray().Single()!["must_have"]!.GetValue<bool>().ShouldBeTrue();
        read.AsObject().Select(p => p.Key).ShouldNotContain(key => key.Contains("pay"));

        var changed = "Leads the design of villas from the first sketch to the handover, and guides two juniors on site.";
        var (reply, result) = await AskAsync(superAdmin, "propose_job", new
        {
            step = "update", job_id = id, description = changed,
            requirements = new[] { new { text = "5 years of residential design", must_have = true }, new { text = "Knows Revit", must_have = false } },
        });
        result["status"]!.GetValue<string>().ShouldBe("proposed", result.ToJsonString());
        reply.PendingAction!.Preview.Changes.ShouldContain(c => c.Label == "Description" && c.After == changed);
        reply.PendingAction.Preview.Changes.ShouldContain(c => c.Label == "Requirement 2" && c.After == "nice-to-have: Knows Revit");
        (await JobAsync(superAdmin, id)).Description.ShouldBe(JobText);

        await ConfirmAsync(superAdmin, reply);
        var updated = await JobAsync(superAdmin, id);
        updated.Description.ShouldBe(changed);
        updated.Requirements.Count.ShouldBe(2);
        (updated.PayMin, updated.PayMax, updated.PayCurrency, updated.PayShown).ShouldBe((1200m, 1800m, "USD", true));

        var (open, _) = await AskAsync(superAdmin, "propose_job", new { step = "open", job_id = id });
        open.PendingAction!.Preview.Note.ShouldNotBeNull().ShouldContain("careers page");
        (await JobAsync(superAdmin, id)).Summary.Status.ShouldBe(JobPositionStatus.Draft);
        await ConfirmAsync(superAdmin, open);
        (await JobAsync(superAdmin, id)).Summary.TakingApplications.ShouldBeTrue();

        var (close, _) = await AskAsync(superAdmin, "propose_job", new { step = "close", job_id = id });
        await ConfirmAsync(superAdmin, close);
        (await JobAsync(superAdmin, id)).Summary.Status.ShouldBe(JobPositionStatus.Closed);
    }

    [Fact]
    public async Task A_job_proton_writes_is_a_draft_without_pay_and_one_nobody_applied_to_is_deleted()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var title = Unique("Interior designer");
        var (reply, result) = await AskAsync(superAdmin, "propose_job", new
        {
            step = "create", title, city = "Beirut", country = "LB", workplace = "on_site", contract_type = "full_time", description = JobText,
            requirements = new[] { new { text = "2 years of interior design", must_have = true } },
        });
        result["status"]!.GetValue<string>().ShouldBe("proposed", result.ToJsonString());
        reply.PendingAction!.Preview.Changes.ShouldContain(c => c.Label == "Description" && c.After == JobText);
        reply.PendingAction.Preview.Changes.ShouldContain(new ProtonChange("Place", null, "Beirut, Lebanon"));
        reply.PendingAction.Preview.Phrase.ShouldBe(title);

        var created = await ConfirmAsync(superAdmin, reply);
        var jobs = await OkAsync<JobPositionsResponse>(Client.GetAsync("/api/talent/jobs", superAdmin.AccessToken));
        var job = await JobAsync(superAdmin, jobs.Jobs.Single(j => j.Title == title).Id);
        job.Summary.Status.ShouldBe(JobPositionStatus.Draft);
        (job.PayMin, job.PayShown, job.Summary.Country).ShouldBe((null, false, "Lebanon"), created.Message);

        var (delete, _) = await AskAsync(superAdmin, "propose_delete_job", new { job_id = job.Summary.Id });
        delete.PendingAction!.Preview.Irreversible.ShouldBeTrue();
        await ConfirmAsync(superAdmin, delete);
        (await Client.GetAsync($"/api/talent/jobs/{job.Summary.Id}", superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_job_asking_who_someone_is_is_refused_on_the_card()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (reply, result) = await AskAsync(superAdmin, "propose_job", new
        {
            step = "create", title = Unique("Draughtsman"), city = "Beirut", country = "LB", workplace = "on_site", contract_type = "full_time",
            description = JobText, requirements = new[] { new { text = "Under 30 years old", must_have = true } },
        });

        result["status"]!.GetValue<string>().ShouldBe("refused", result.ToJsonString());
        reply.PendingAction.ShouldBeNull();
    }

    [Fact]
    public async Task Job_cards_need_talent_manage_and_the_talent_area()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var job = await JobWithPayAsync(superAdmin);
        var reader = await GrantedAsync(superAdmin, RoleCodes.Admin, DomainCodes.Talent, PermissionCodes.ProtonUse);
        var revoke = await Client.PutJsonAsync($"/api/users/{reader.User.Id}/permissions",
            new { changes = new[] { new { code = PermissionCodes.TalentManage, action = "revoke", reason = "Integration test" } } }, superAdmin.AccessToken);
        revoke.IsSuccessStatusCode.ShouldBeTrue(await revoke.Content.ReadAsStringAsync());
        var (_, _, outsider) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        (await ReadAsync(reader, "get_job_opening", new { job_id = job.Summary.Id }))["title"]!.GetValue<string>().ShouldBe(job.Summary.Title);
        (await StatusAsync(reader, "propose_job", new { step = "close", job_id = job.Summary.Id })).ShouldBe("forbidden");
        (await StatusAsync(reader, "propose_delete_job", new { job_id = job.Summary.Id })).ShouldBe("forbidden");

        (await StatusAsync(outsider, "get_job_opening", new { job_id = job.Summary.Id }, "Tell me about the job.")).ShouldBe("forbidden");
        _api.Anthropic.ToolsOffered(0).ShouldNotContain("propose_job");
    }
}
