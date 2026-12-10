using System.Net;
using System.Text.Json.Nodes;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Clients;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.LeadSearch;
using ID_Indetails.api.DTO.Response.Notifications;
using ID_Indetails.api.DTO.Response.Proton;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Proton.Ui;
using ID_Indetails.api.Services.LeadSearch.Abstraction;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>Lead Search with both providers answered by <see cref="FakeResearch"/>, and Proton's model by the fake.</summary>
public sealed class LeadSearchApiFactory : ProtonApiFactory
{
    public FakeResearch Research { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Research:Exa:Enabled", "true");
        builder.UseSetting("Research:Exa:ApiKey", "not a real key");
        builder.UseSetting("Research:AnthropicKeys:LeadSearch", "not a real key");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IExaClient>();
            services.AddSingleton<IExaClient>(Research);
            services.RemoveAll<IResearchClaude>();
            services.AddSingleton<IResearchClaude>(Research);
        });
    }
}

/// <summary>
/// Lead Search (docs/lead-search.md): who may use it, a search from start to end with the rules applied to what the check
/// recorded, the local client match, the caps, cancelling, the deeper look, the setup and Proton's read tools. The
/// background job is off: each test runs the queued run itself. Nothing reaches a provider.
/// </summary>
public class LeadSearchTests : IClassFixture<LeadSearchApiFactory>
{
    private const string Leads = "/api/lead-search/leads";
    private const string Searches = "/api/lead-search/searches";
    private const string Objectives = "/api/lead-search/objectives";

    private readonly LeadSearchApiFactory _api;
    private readonly AuthTestSteps _steps;

    public LeadSearchTests(LeadSearchApiFactory api)
    {
        _api = api;
        _steps = new AuthTestSteps(api);
        api.Research.Reset();
        api.Research.Spending = api.Services.GetRequiredService<IResearchSpending>();
    }

    private HttpClient Client => _steps.Client;

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> call, int status = 200)
    {
        var response = await call;
        ((int)response.StatusCode).ShouldBe(status, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    /// <summary>A page found by every Exa search: the check reads <paramref name="text"/> there and records <paramref name="check"/>.</summary>
    private string Page(string path, string text, object? check)
    {
        var url = $"https://{path}.example.org/{Guid.NewGuid():N}";
        _api.Research.Results.Add(new ExaResult(url, $"Title of {path}", "2026-12-01T00:00:00Z", "a short excerpt", ""));
        _api.Research.Pages[url] = text;
        if (check is not null) _api.Research.Checks[url] = check;
        return url;
    }

    private static object Check(
        string organisation, string quote, string label = "qualified_explicit", string deadline = "", bool privatePerson = false,
        string contact = "") => new
    {
        private_person = privatePerson,
        organisation,
        description = $"{organisation} wants a new building designed.",
        market = "LB",
        city = "Beirut",
        service = "architecture",
        published_date = "2026-12-01",
        deadline,
        stage = "planning",
        intent = "explicit",
        business_contact = contact,
        evidence = new[] { new { field = "intent", quote, page_url = "", confirmed = true } },
        label,
        label_reason = "The page asks for an architect.",
    };

    private async Task<LeadSearchRunResponse> StartAsync(AuthResponse who)
        => await OkAsync<LeadSearchRunResponse>(Client.PostEmptyAsync(Searches, who.AccessToken), 201);

    private async Task<bool> RunNextAsync()
    {
        await using var scope = _api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ILeadSearchRunner>().RunNextAsync();
    }

    private async Task<LeadSearchRunDetailResponse> SearchAsync(AuthResponse who, long id)
        => await OkAsync<LeadSearchRunDetailResponse>(Client.GetAsync($"{Searches}/{id}", who.AccessToken));

    private async Task<LeadResponse> LeadAtAsync(AuthResponse who, string url)
    {
        var list = await OkAsync<LeadsResponse>(Client.GetAsync($"{Leads}?includeHidden=true&pageSize=100", who.AccessToken));
        var id = list.Items.Single(l => l.Url == url).Id;
        return await OkAsync<LeadResponse>(Client.GetAsync($"{Leads}/{id}", who.AccessToken));
    }

    private async Task<AuthResponse> GrantAsync(AuthResponse superAdmin, string role, string domain, params string[] codes)
    {
        var (_, _, person) = await _steps.InviteAndAcceptAsync(superAdmin, role, domain);
        if (codes.Length > 0)
        {
            var granted = await Client.PutJsonAsync($"/api/users/{person.User.Id}/permissions",
                new { changes = codes.Select(code => new { code, action = "grant", reason = "Looks at leads" }) }, superAdmin.AccessToken);
            granted.IsSuccessStatusCode.ShouldBeTrue(await granted.Content.ReadAsStringAsync());
        }

        return person;
    }

    [Fact]
    public async Task Only_those_given_Lead_Search_see_it_and_only_runners_start_searches()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var designAdmin = await GrantAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var viewer = await GrantAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design, PermissionCodes.LeadSearchView);

        await (await Client.GetAsync(Leads, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync(Searches, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync("/api/lead-search/settings", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        (await OkAsync<LeadSearchRunsResponse>(Client.GetAsync(Searches, viewer.AccessToken))).CanRun.ShouldBeFalse();
        (await OkAsync<LeadObjectivesResponse>(Client.GetAsync("/api/lead-search/objectives", viewer.AccessToken))).CanEdit.ShouldBeFalse();
        await (await Client.PostEmptyAsync(Searches, viewer.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        (await OkAsync<LeadSearchRunsResponse>(Client.GetAsync(Searches, superAdmin.AccessToken))).CanRun.ShouldBeTrue();
    }

    [Fact]
    public async Task A_search_runs_to_its_end_keeps_only_quotes_on_the_page_and_matches_clients_here()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var marker = Guid.NewGuid().ToString("N")[..8];
        var clientName = $"Zephyrine Haddad {marker}";
        var client = await OkAsync<ClientResponse>(Client.PostJsonAsync("/api/clients", new
        {
            name = clientName,
            domainCode = DomainCodes.Design,
            label = "Client",
            contacts = new[] { new { kind = "email", value = $"office@cedar{marker}.example.org", isWhatsapp = false } },
        }, superAdmin.AccessToken), 201);

        var qualified = Page("school", "The municipality invites architects to design a new public school.",
            Check("Municipality of Byblos", "invites architects to design a new public school"));
        var unbacked = Page("villa", "A family is thinking about a house.",
            Check("Someone Holdings", "we have signed with an architect already"));
        var known = Page($"cedar{marker}", "Cedar is planning a new headquarters and needs a designer.",
            Check("Cedar Group", "planning a new headquarters and needs a designer"));

        var estimate = await OkAsync<LeadSearchEstimateResponse>(Client.GetAsync($"{Searches}/estimate", superAdmin.AccessToken));
        estimate.CanStart.ShouldBeTrue(estimate.Blocker);
        estimate.TotalUsd.ShouldBe(estimate.ExaUsd + estimate.TriageUsd + estimate.ApproachAUsd + estimate.CheckUsd, 0.02m);

        var started = await StartAsync(superAdmin);
        started.Status.ShouldBe(ResearchSearchStatus.Queued);
        (await RunNextAsync()).ShouldBeTrue();

        var run = (await SearchAsync(superAdmin, started.Id)).Run;
        run.Status.ShouldBe(ResearchSearchStatus.Completed);
        run.StopReason.ShouldBeNull();
        run.Results.ShouldBe(3);
        run.Checked.ShouldBe(3);
        run.Qualified.ShouldBe(2);
        run.SpentUsd.ShouldBeGreaterThan(0);

        var school = await LeadAtAsync(superAdmin, qualified);
        school.Label.ShouldBe(LeadLabel.QualifiedExplicit);
        school.Evidence.ShouldHaveSingleItem().Quote.ShouldBe("invites architects to design a new public school");
        school.FoundBy.ShouldNotBeEmpty();
        school.Client.ShouldBeNull();
        school.CanLookDeeper.ShouldBeTrue();

        // the model's quote isn't on the page: it is dropped, and the lead can't stay qualified
        var villa = await LeadAtAsync(superAdmin, unbacked);
        villa.Evidence.ShouldBeEmpty();
        villa.Label.ShouldBe(LeadLabel.ProspectOnly);

        // the page is on the client's email domain: matched here, and named to someone who may see the client
        var cedar = await LeadAtAsync(superAdmin, known);
        cedar.Client.ShouldNotBeNull().Match.ShouldBe(LeadClientMatch.Existing);
        cedar.Client.ClientId.ShouldBe(client.Id);
        cedar.Client.Name.ShouldBe(clientName);
        cedar.CanLookDeeper.ShouldBeFalse();

        // no client and no company name ever left for a provider
        var sent = _api.Research.Sent;
        sent.ShouldNotBeEmpty();
        sent.ShouldAllBe(text => !text.Contains("Zephyrine") && !text.Contains("InDetails"));

        var notices = (await OkAsync<PagedResponse<NotificationResponse>>(Client.GetAsync("/api/notifications?pageSize=100", superAdmin.AccessToken))).Items;
        var finished = notices.Single(n => n.Kind == NotificationKinds.LeadSearchFinished && n.SubjectId == started.Id);
        finished.Payload!.Value.GetProperty("qualified").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task A_page_already_checked_is_never_paid_for_again()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var url = Page("again", "The ministry invites architects to design a clinic.", Check("Ministry of Health", "invites architects to design a clinic"));

        await StartAsync(superAdmin);
        (await RunNextAsync()).ShouldBeTrue();
        var second = await StartAsync(superAdmin);
        (await RunNextAsync()).ShouldBeTrue();

        var run = (await SearchAsync(superAdmin, second.Id)).Run;
        run.Results.ShouldBe(1);
        run.Checked.ShouldBe(0);
        (await LeadAtAsync(superAdmin, url)).FoundBy.Select(f => f.RunId).Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public async Task A_search_stops_at_its_cap_and_keeps_what_it_found()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        for (var i = 0; i < 5; i++)
        {
            Page($"capped{i}", "The council invites designers for a new library.", Check($"Council {i}", "invites designers for a new library"));
        }

        _api.Research.CheckCostUsd = 4m;
        var started = await StartAsync(superAdmin);
        (await RunNextAsync()).ShouldBeTrue();

        var detail = await SearchAsync(superAdmin, started.Id);
        detail.Run.Status.ShouldBe(ResearchSearchStatus.Completed);
        detail.Run.StopReason.ShouldBe(LeadSearchStopReason.SearchCap);
        detail.Run.Checked.ShouldBeInRange(1, 4);
        detail.Run.SpentUsd.ShouldBeGreaterThan(detail.Run.CapUsd - 1m);
        detail.AnthropicUsd.ShouldBeGreaterThan(detail.ExaUsd);
    }

    [Fact]
    public async Task Only_one_run_at_a_time_and_a_queued_search_is_cancelled_at_once()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var first = await StartAsync(superAdmin);

        await (await Client.PostEmptyAsync(Searches, superAdmin.AccessToken)).ShouldFailWithAsync(409, ErrorCodes.LeadSearchBusy);
        (await OkAsync<LeadSearchEstimateResponse>(Client.GetAsync($"{Searches}/estimate", superAdmin.AccessToken))).Blocker
            .ShouldBe(ErrorCodes.LeadSearchBusy);

        var cancelled = await OkAsync<LeadSearchRunResponse>(Client.PostEmptyAsync($"{Searches}/{first.Id}/cancel", superAdmin.AccessToken));
        cancelled.Status.ShouldBe(ResearchSearchStatus.Cancelled);
        (await RunNextAsync()).ShouldBeFalse();
        await (await Client.PostEmptyAsync($"{Searches}/{first.Id}/cancel", superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.LeadSearchEnded);
    }

    [Fact]
    public async Task A_deeper_look_adds_its_note_and_quotes_but_is_refused_on_clients_and_private_people()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var marker = Guid.NewGuid().ToString("N")[..8];
        await OkAsync<ClientResponse>(Client.PostJsonAsync("/api/clients", new
        {
            name = "Known Client",
            organisation = $"Pinewood {marker}",
            domainCode = DomainCodes.Design,
            label = "Client",
            contacts = new[] { new { kind = "phone", value = "+96170000001", isWhatsapp = false } },
        }, superAdmin.AccessToken), 201);

        var open = Page("hotel", "A developer plans a hotel and asks for an architect.", Check("Seaside Developments", "plans a hotel and asks for an architect"));
        var client = Page("pinewood", "Pinewood is building offices and needs a designer.", Check($"Pinewood {marker}", "building offices and needs a designer"));
        var person = Page("person", "I am looking for an architect for my house.",
            Check("Jane Doe", "looking for an architect for my house", privatePerson: true, contact: "jane@gmail.com"));
        await StartAsync(superAdmin);
        (await RunNextAsync()).ShouldBeTrue();

        var clientLead = await LeadAtAsync(superAdmin, client);
        clientLead.Client.ShouldNotBeNull().Match.ShouldBe(LeadClientMatch.Existing);
        await (await Client.PostEmptyAsync($"{Leads}/{clientLead.Id}/deeper-look", superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.LeadIsClient);

        var personLead = await LeadAtAsync(superAdmin, person);
        personLead.Organisation.ShouldBeNull();
        await (await Client.PostEmptyAsync($"{Leads}/{personLead.Id}/deeper-look", superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.LeadPrivatePerson);

        var lead = await LeadAtAsync(superAdmin, open);
        lead.Deadline.ShouldBeNull();
        const string tenderPage = "https://tenders.example.org/hotel";
        _api.Research.DeeperLookPages.Add((tenderPage, "Proposals for the hotel's design are due by 10 February 2027."));
        _api.Research.DeeperLook = new
        {
            summary = "The developer published a call for design proposals.",
            deadline = "2027-02-10",
            evidence = new[] { new { field = "deadline", quote = "Proposals for the hotel's design are due by 10 February 2027", page_url = tenderPage, confirmed = true } },
        };

        var look = await OkAsync<LeadSearchRunResponse>(Client.PostEmptyAsync($"{Leads}/{lead.Id}/deeper-look", superAdmin.AccessToken), 201);
        look.Kind.ShouldBe(LeadSearchRunKind.DeeperLook);
        (await RunNextAsync()).ShouldBeTrue();

        var looked = await OkAsync<LeadResponse>(Client.GetAsync($"{Leads}/{lead.Id}", superAdmin.AccessToken));
        looked.DeeperLookNote.ShouldBe("The developer published a call for design proposals.");
        looked.LookedIntoAt.ShouldNotBeNull();
        looked.Deadline.ShouldBe(new DateOnly(2027, 2, 10));
        looked.Evidence.ShouldContain(e => e.Source == LeadEvidenceSource.DeeperLook && e.PageUrl == tenderPage);
        (await SearchAsync(superAdmin, look.Id)).Run.Status.ShouldBe(ResearchSearchStatus.Completed);
    }

    [Fact]
    public async Task A_lead_is_shortlisted_or_dismissed_and_a_dismissed_one_is_hidden_unless_asked_for()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var url = Page("decide", "The school invites architects for its new wing.", Check("Hillside School", "invites architects for its new wing"));
        await StartAsync(superAdmin);
        (await RunNextAsync()).ShouldBeTrue();
        var lead = await LeadAtAsync(superAdmin, url);

        var shortlisted = await OkAsync<LeadResponse>(Client.PatchJsonAsync($"{Leads}/{lead.Id}", new { status = "shortlisted", note = "Call them" }, superAdmin.AccessToken));
        shortlisted.Status.ShouldBe(LeadStatus.Shortlisted);
        shortlisted.Note.ShouldBe("Call them");
        shortlisted.DecidedBy.ShouldNotBeNull().Id.ShouldBe(superAdmin.User.Id);

        await OkAsync<LeadResponse>(Client.PatchJsonAsync($"{Leads}/{lead.Id}", new { status = "dismissed" }, superAdmin.AccessToken));
        (await OkAsync<LeadsResponse>(Client.GetAsync($"{Leads}?pageSize=100", superAdmin.AccessToken))).Items.ShouldNotContain(l => l.Id == lead.Id);
        (await OkAsync<LeadsResponse>(Client.GetAsync($"{Leads}?status=dismissed&pageSize=100", superAdmin.AccessToken))).Items.ShouldContain(l => l.Id == lead.Id);

        await (await Client.PatchJsonAsync($"{Leads}/{lead.Id}", new { }, superAdmin.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task The_setup_keeps_every_market_an_active_objective_searches_and_objective_codes_unique()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var settings = await OkAsync<LeadSearchSettingsResponse>(Client.GetAsync("/api/lead-search/settings", superAdmin.AccessToken));
        settings.CanEdit.ShouldBeTrue();
        settings.Markets.ShouldContain(m => m.Code == "GH");

        object Body(IEnumerable<LeadMarketResponse> markets, string description) => new
        {
            description,
            settings.Services,
            settings.ProjectTypes,
            markets = markets.Select(m => new { m.Code, m.Name, m.Languages }),
            settings.IdealClients,
            settings.Exclusions,
            settings.Signals,
            settings.PagesToCheck,
        };

        await (await Client.PutJsonAsync("/api/lead-search/settings", Body(settings.Markets.Where(m => m.Code != "GH"), settings.Description), superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.LeadSearchMarketInUse);
        var saved = await OkAsync<LeadSearchSettingsResponse>(
            Client.PutJsonAsync("/api/lead-search/settings", Body(settings.Markets, settings.Description + " "), superAdmin.AccessToken));
        saved.UpdatedBy.ShouldNotBeNull().Id.ShouldBe(superAdmin.User.Id);
        saved.Description.ShouldBe(settings.Description);

        var code = $"T-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        object Objective(string market, string objectiveCode) => new
        {
            code = objectiveCode, market, language = "en", category = "Tenders", window = "tender", intent = "explicit",
            brief = "Tenders for school design", queries = new[] { "school design tender", " " }, active = false,
        };

        await (await Client.PostJsonAsync("/api/lead-search/objectives", Objective("FR", code), superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.LeadObjectiveMarketUnknown);
        var created = await OkAsync<LeadObjectiveResponse>(Client.PostJsonAsync("/api/lead-search/objectives", Objective("GH", code), superAdmin.AccessToken), 201);
        created.Queries.ShouldBe(["school design tender"]);
        await (await Client.PostJsonAsync("/api/lead-search/objectives", Objective("GH", code.ToLowerInvariant()), superAdmin.AccessToken))
            .ShouldFailWithAsync(409, ErrorCodes.LeadObjectiveCodeTaken);
        await (await Client.PostJsonAsync("/api/lead-search/objectives", Objective("GH", "bad code!"), superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
    }

    private static object Drafted(string market, string language, string category, params string[] queries) => new
    {
        market, language, dialect = false, city = "", category, window = "signal", intent = "indirect", brief = $"{category} being planned.", queries,
    };

    private static object ObjectiveBody(LeadObjectiveResponse o, bool active) => new
    {
        o.Code, o.Market, o.Language, o.Dialect, o.City, o.Category, o.Window, o.Intent, o.Brief, o.Queries, active, o.HighValue, o.NeedsReview,
    };

    [Fact]
    public async Task Drafts_are_checked_and_added_switched_off_for_review_then_discarded_or_switched_on()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var marker = Guid.NewGuid().ToString("N")[..8];
        await OkAsync<ClientResponse>(Client.PostJsonAsync("/api/clients", new
        {
            name = $"Cedar Client {marker}",
            organisation = $"Cedar Holdings {marker}",
            domainCode = DomainCodes.Design,
            label = "Client",
            contacts = new[] { new { kind = "phone", value = "+96170000002", isWhatsapp = false } },
        }, superAdmin.AccessToken), 201);

        var before = await OkAsync<LeadObjectivesResponse>(Client.GetAsync(Objectives, superAdmin.AccessToken));
        before.Pairs.ShouldContain(p => p.Market == "OM" && p.Language == "en" && p.MarketName == "Oman");
        foreach (var pair in before.Pairs)
        {
            pair.Active.ShouldBe(before.Items.Count(o => o.Active && o.Market == pair.Market && o.Language == pair.Language));
            pair.Gap.ShouldBe(pair.Active <= 1);
        }

        var taken = before.Items.First(o => o.Active).Queries[0];
        _api.Research.Drafts = new
        {
            objectives = new object[]
            {
                Drafted("OM", "en", "Hotels", $"muscat hotel architect {marker}", $"oman resort design {marker}"),
                Drafted("OM", "en", "Repeats", taken.ToUpperInvariant()),
                Drafted("GH", "en", "Elsewhere", $"accra hotel architect {marker}"),
                Drafted("OM", "en", "Too many", "a", "b", "c", "d", "e", "f"),
            },
        };
        var asked = await OkAsync<LeadSearchRunResponse>(
            Client.PostJsonAsync($"{Objectives}/drafts", new { market = "om", language = "EN", count = 3 }, superAdmin.AccessToken), 201);
        asked.ShouldSatisfyAllConditions(
            r => r.Kind.ShouldBe(LeadSearchRunKind.ObjectiveDraft),
            r => r.Market.ShouldBe("OM"),
            r => r.Language.ShouldBe("en"),
            r => r.Objectives.ShouldBe(3));
        (await RunNextAsync()).ShouldBeTrue();

        var run = (await SearchAsync(superAdmin, asked.Id)).Run;
        run.Status.ShouldBe(ResearchSearchStatus.Completed);
        run.Results.ShouldBe(4);
        run.Kept.ShouldBe(1);
        // Claude was given the profile and the objectives' own wording: no client
        var sent = string.Join("\n", _api.Research.Sent);
        sent.ShouldContain("Draft up to 3 new objectives for Oman (OM) in English.");
        sent.ShouldNotContain(marker);

        var after = await OkAsync<LeadObjectivesResponse>(Client.GetAsync(Objectives, superAdmin.AccessToken));
        var draft = after.Items.Single(o => o.Queries.Contains($"muscat hotel architect {marker}"));
        draft.ShouldSatisfyAllConditions(
            d => d.Code.ShouldMatch(@"^EN-\d{2,}$"),
            d => d.Market.ShouldBe("OM"),
            d => d.Active.ShouldBeFalse(),
            d => d.NeedsReview.ShouldBeTrue(),
            d => d.HighValue.ShouldBeFalse(),
            d => d.DraftedAt.ShouldNotBeNull());
        after.Items.ShouldNotContain(o => o.Queries.Contains($"accra hotel architect {marker}"));

        // a draft is discarded; an objective that isn't one never is
        (await Client.DeleteAsync($"{Objectives}/{draft.Id}", superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await OkAsync<LeadObjectivesResponse>(Client.GetAsync(Objectives, superAdmin.AccessToken))).Items.ShouldNotContain(o => o.Id == draft.Id);
        var seeded = before.Items.Single(o => o.Code == "EN-02");
        await (await Client.DeleteAsync($"{Objectives}/{seeded.Id}", superAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.LeadObjectiveNotDraft);

        // for the gaps: a draft switched on is an ordinary objective from then on
        _api.Research.Drafts = new { objectives = new[] { Drafted("OM", "ar", "Hotels", $"فندق مسقط {marker}") } };
        var gaps = await OkAsync<LeadSearchRunResponse>(Client.PostJsonAsync($"{Objectives}/drafts", new { }, superAdmin.AccessToken), 201);
        gaps.Market.ShouldBeNull();
        gaps.Objectives.ShouldBe(12);
        (await RunNextAsync()).ShouldBeTrue();
        var arabic = (await OkAsync<LeadObjectivesResponse>(Client.GetAsync(Objectives, superAdmin.AccessToken))).Items
            .Single(o => o.Queries.Contains($"فندق مسقط {marker}"));
        arabic.Code.ShouldStartWith("AR-");
        var on = await OkAsync<LeadObjectiveResponse>(Client.PutJsonAsync($"{Objectives}/{arabic.Id}", ObjectiveBody(arabic, active: true), superAdmin.AccessToken));
        on.Active.ShouldBeTrue();
        on.DraftedAt.ShouldBeNull();
        await (await Client.DeleteAsync($"{Objectives}/{arabic.Id}", superAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.LeadObjectiveNotDraft);

        // switched off again, so the other tests' searches don't search it
        await OkAsync<LeadObjectiveResponse>(Client.PutJsonAsync($"{Objectives}/{arabic.Id}", ObjectiveBody(arabic, active: false), superAdmin.AccessToken));
    }

    [Fact]
    public async Task Drafting_needs_lead_search_run_a_pair_of_the_profile_and_no_other_run_and_an_empty_answer_adds_nothing()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var designAdmin = await GrantAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var viewer = await GrantAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design, PermissionCodes.LeadSearchView);

        await (await Client.GetAsync($"{Objectives}/drafts/estimate", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        var estimate = await OkAsync<LeadObjectiveDraftEstimateResponse>(Client.GetAsync($"{Objectives}/drafts/estimate", viewer.AccessToken));
        estimate.ShouldSatisfyAllConditions(
            e => e.EstimateUsd.ShouldBe(0.13m),
            e => e.MostItCanSpendUsd.ShouldBe(0.40m),
            e => e.DraftCapUsd.ShouldBe(1m),
            e => e.MaxForPair.ShouldBe(5),
            e => e.MaxForGaps.ShouldBe(12));
        await (await Client.PostJsonAsync($"{Objectives}/drafts", new { }, viewer.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.DeleteAsync($"{Objectives}/1", viewer.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        await (await Client.PostJsonAsync($"{Objectives}/drafts", new { market = "OM" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync($"{Objectives}/drafts", new { market = "OM", language = "en", count = 6 }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync($"{Objectives}/drafts", new { market = "OM", language = "fr" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.LeadObjectiveMarketUnknown);

        // one run at a time, whatever its kind; a queued drafting run is cancelled at once
        var queued = await OkAsync<LeadSearchRunResponse>(
            Client.PostJsonAsync($"{Objectives}/drafts", new { market = "OM", language = "en", count = 2 }, superAdmin.AccessToken), 201);
        await (await Client.PostEmptyAsync(Searches, superAdmin.AccessToken)).ShouldFailWithAsync(409, ErrorCodes.LeadSearchBusy);
        await (await Client.PostJsonAsync($"{Objectives}/drafts", new { }, superAdmin.AccessToken)).ShouldFailWithAsync(409, ErrorCodes.LeadSearchBusy);
        (await OkAsync<LeadObjectiveDraftEstimateResponse>(Client.GetAsync($"{Objectives}/drafts/estimate", superAdmin.AccessToken))).Blocker
            .ShouldBe(ErrorCodes.LeadSearchBusy);
        (await OkAsync<LeadSearchRunResponse>(Client.PostEmptyAsync($"{Searches}/{queued.Id}/cancel", superAdmin.AccessToken))).Status
            .ShouldBe(ResearchSearchStatus.Cancelled);
        (await RunNextAsync()).ShouldBeFalse();

        // Claude answered nothing: the run ends with nothing added
        var empty = await OkAsync<LeadSearchRunResponse>(
            Client.PostJsonAsync($"{Objectives}/drafts", new { market = "OM", language = "en", count = 2 }, superAdmin.AccessToken), 201);
        (await RunNextAsync()).ShouldBeTrue();
        var ended = (await SearchAsync(superAdmin, empty.Id)).Run;
        ended.Status.ShouldBe(ResearchSearchStatus.Completed);
        ended.Kept.ShouldBe(0);
    }

    [Fact]
    public async Task Proton_reads_the_leads_without_their_quotes_and_opens_one()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        const string quote = "invites architects to design a riverside museum";
        var url = Page("museum", $"The city {quote}.", Check("City of Tyre", quote));
        await StartAsync(superAdmin);
        (await RunNextAsync()).ShouldBeTrue();
        var lead = await LeadAtAsync(superAdmin, url);

        var one = await AskAsync(superAdmin, "get_leads", new { lead_id = lead.Id });
        one["status"]!.GetValue<string>().ShouldBe("ok", one.ToJsonString());
        one["data"]!["who"]!.GetValue<string>().ShouldBe("City of Tyre");
        one["data"]!["quotes"]!.GetValue<int>().ShouldBe(1);
        one.ToJsonString().ShouldNotContain("riverside museum");

        var searches = await AskAsync(superAdmin, "get_lead_searches", new { });
        searches["status"]!.GetValue<string>().ShouldBe("ok", searches.ToJsonString());

        _api.Anthropic.Reset();
        _api.Anthropic.Reply(FakeAnthropic.ToolUse("open_page", new { page = "lead_search_leads", lead_id = lead.Id }), FakeAnthropic.Text("Opened."));
        var reply = await OkAsync<ProtonReplyResponse>(Client.PostJsonAsync("/api/proton/messages", new { text = "Open that lead." }, superAdmin.AccessToken));
        var command = reply.UiCommands.ShouldHaveSingleItem();
        command.Page.ShouldBe(ProtonPage.LeadSearchLeads);
        command.Id.ShouldBe(lead.Id);
        command.Label.ShouldBe("City of Tyre");

        // someone who doesn't see the Leads area isn't offered its tools
        var designAdmin = await GrantAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var denied = await AskAsync(designAdmin, "get_leads", new { });
        denied["status"]!.GetValue<string>().ShouldNotBe("ok");
        _api.Anthropic.ToolsOffered(0).ShouldNotContain("get_leads");
    }

    private async Task<JsonNode> AskAsync(AuthResponse who, string tool, object input)
    {
        _api.Anthropic.Reset();
        _api.Anthropic.Reply(FakeAnthropic.ToolUse(tool, input), FakeAnthropic.Text("Here it is."));
        var response = await Client.PostJsonAsync("/api/proton/messages", new { text = "What about the leads?" }, who.AccessToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return JsonNode.Parse(_api.Anthropic.ToolResults(1).Single()["content"]!.GetValue<string>())!;
    }
}

/// <summary>Without provider keys on the server, a search can't start, and says why.</summary>
public class LeadSearchNotConfiguredTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);

    [Fact]
    public async Task A_search_or_drafting_without_provider_keys_is_refused_as_not_configured()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();

        await (await _steps.Client.PostEmptyAsync("/api/lead-search/searches", superAdmin.AccessToken))
            .ShouldFailWithAsync(503, ErrorCodes.ResearchNotConfigured);
        var estimate = await (await _steps.Client.GetAsync("/api/lead-search/searches/estimate", superAdmin.AccessToken)).ReadAsync<LeadSearchEstimateResponse>();
        estimate.CanStart.ShouldBeFalse();
        estimate.Blocker.ShouldBe(ErrorCodes.ResearchNotConfigured);

        await (await _steps.Client.PostJsonAsync("/api/lead-search/objectives/drafts", new { }, superAdmin.AccessToken))
            .ShouldFailWithAsync(503, ErrorCodes.ResearchNotConfigured);
        var drafting = await (await _steps.Client.GetAsync("/api/lead-search/objectives/drafts/estimate", superAdmin.AccessToken))
            .ReadAsync<LeadObjectiveDraftEstimateResponse>();
        drafting.Blocker.ShouldBe(ErrorCodes.ResearchNotConfigured);
    }
}
