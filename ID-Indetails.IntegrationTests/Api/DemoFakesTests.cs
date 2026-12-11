using ID_Indetails.api.Business.Website;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Data;
using ID_Indetails.api.Services.GoogleAnalytics.Implementation;
using ID_Indetails.api.Services.Social.Implementation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// The demo server's stand-ins for Meta and Google Analytics (docs/demo.md): nothing leaves the server, and what they
/// answer follows the lead's own data. The test host replaces both clients with its own fakes, so these build them directly.
/// </summary>
public class DemoFakesTests(DemoApiFactory api) : IClassFixture<DemoApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);

    [Fact]
    public async Task Website_analytics_answer_on_the_demo_without_Google()
    {
        // GoogleAnalytics:Enabled is off here: without the demo the page would answer 503
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var response = await _steps.Client.GetAsync("/api/website/analytics", superAdmin.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Meta_answers_as_the_company_s_own_connected_accounts()
    {
        using var scope = api.Services.CreateScope();
        var name = await CompanyNamedAsync(scope, "Studio Kadmous");
        var meta = ActivatorUtilities.CreateInstance<DemoMetaClient>(scope.ServiceProvider);

        var page = await meta.GetPageAsync();
        page.Name.ShouldBe(name);
        page.CanPublish.ShouldBeTrue();
        page.Instagram.ShouldNotBeNull().Username.ShouldBe(name == "Studio Kadmous" ? "studiokadmous" : "ourstudio");
        (await meta.InspectTokenAsync()).IsValid.ShouldBeTrue();

        // publishing gives ids and links, and never calls Meta
        var post = await meta.AddPagePostAsync("token", "Hello", []);
        (await meta.GetPagePostLinkAsync("token", post)).ShouldNotBeNull().ShouldStartWith("https://www.facebook.com/");

        // ads: an active account, places and interests to aim at, and instant forms
        (await meta.GetAdAccountAsync("act_1")).Active.ShouldBeTrue();
        (await meta.SearchAdTargetingAsync("place", "bei")).ShouldContain(o => o.Name == "Beirut");
        (await meta.SearchAdTargetingAsync("interest", "archi")).ShouldContain(o => o.Name == "Architecture");
        (await meta.ListLeadFormsAsync("token")).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_made_up_analytics_carry_the_company_s_name_and_repeat_for_a_period()
    {
        using var scope = api.Services.CreateScope();
        var name = await CompanyNamedAsync(scope, "Studio Kadmous");
        var google = ActivatorUtilities.CreateInstance<DemoGoogleAnalyticsClient>(scope.ServiceProvider);
        var period = new AnalyticsPeriod(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 31));

        var first = await google.ReportAsync(period);
        var again = await google.ReportAsync(period);

        first.Totals.ShouldBe(again.Totals);
        first.Days.Count.ShouldBe(30);
        first.Totals.Visitors.ShouldBeGreaterThan(0);
        first.PreviousTotals.ShouldNotBeNull();
        first.Pages.ShouldContain(p => p.Path == "/" && p.Title == name);
        first.ProjectRegions.ShouldNotBeNull().Regions.ShouldNotBeEmpty();

        var now = await google.RealtimeAsync();
        now.VisitorsPerMinute.Count.ShouldBe(30);
    }

    [Fact]
    public async Task The_presentation_is_the_lead_s_own_script_from_its_files()
    {
        var path = Path.Combine(api.FilesRoot, "demo", "presentation.json");
        if (File.Exists(path)) File.Delete(path);
        await (await _steps.Client.GetAsync("/api/demo/presentation")).ShouldFailWithAsync(404, ErrorCodes.NotFound);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, """{"steps":[]}""");
        var response = await _steps.Client.GetAsync("/api/demo/presentation");
        ((int)response.StatusCode).ShouldBe(200);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        (await response.Content.ReadAsStringAsync()).ShouldBe("""{"steps":[]}""");
    }

    /// <summary>Names the company, when its settings exist yet; returns the name the fakes should show.</summary>
    private static async Task<string> CompanyNamedAsync(IServiceScope scope, string name)
    {
        var db = scope.ServiceProvider.GetRequiredService<IdIndetailsDbContext>();
        var settings = await db.CompanySettings.FirstOrDefaultAsync();
        if (settings is null)
        {
            return "Our studio";
        }

        settings.Name = name;
        await db.SaveChangesAsync();
        return name;
    }
}
