using System.Net;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Boa;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

public class BoaTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);

    [Fact]
    public async Task A_super_admin_keeps_the_rows_by_day_and_can_move_one_to_another_day()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var url = $"/api/projects/{project.Id}/boa";

        var later = await AddAsync(url, superAdmin.AccessToken, new { date = "2026-04-02", submissions = "Revision 2 of the plans", outsideScope = false });
        var first = await AddAsync(url, superAdmin.AccessToken, new
        {
            date = "2026-03-23", receipts = "  Request to add a server room\non the ground floor  ", outsideScope = true,
        });
        await AddAsync(url, superAdmin.AccessToken, new { date = "2026-03-30", minutes = "Coordination meeting", clientComments = "Approved option 2" });

        first.Receipts.ShouldBe("Request to add a server room\non the ground floor");
        first.Submissions.ShouldBeNull();
        first.UpdatedBy.ShouldNotBeNull();

        var list = await (await Client.GetAsync(url, superAdmin.AccessToken)).ReadAsync<BoaResponse>();
        list.Entries.Select(e => e.Date).ShouldBe([new DateOnly(2026, 3, 23), new DateOnly(2026, 3, 30), new DateOnly(2026, 4, 2)]);
        list.ShouldSatisfyAllConditions(
            l => l.Receipts.ShouldBe(1),
            l => l.Submissions.ShouldBe(1),
            l => l.Meetings.ShouldBe(1),
            l => l.OutsideScope.ShouldBe(1));

        // the day moves, the texts are replaced
        var moved = await (await Client.PutJsonAsync($"{url}/{later.Id}", new { date = "2026-03-01", submissions = "Revision 1 of the plans", outsideScope = true }, superAdmin.AccessToken))
            .ReadAsync<BoaEntryResponse>();
        moved.ShouldSatisfyAllConditions(
            m => m.Date.ShouldBe(new DateOnly(2026, 3, 1)),
            m => m.Submissions.ShouldBe("Revision 1 of the plans"),
            m => m.OutsideScope.ShouldBeTrue(),
            m => m.UpdatedAt.ShouldNotBeNull());
        (await (await Client.GetAsync(url, superAdmin.AccessToken)).ReadAsync<BoaResponse>()).Entries[0].Id.ShouldBe(later.Id);

        (await Client.DeleteAsync($"{url}/{first.Id}", superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await (await Client.GetAsync(url, superAdmin.AccessToken)).ReadAsync<BoaResponse>()).Entries.Count.ShouldBe(2);
        (await Client.DeleteAsync($"{url}/{first.Id}", superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_row_needs_a_text_and_the_BOA_is_Design_s_only()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var site = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);

        (await Client.PostJsonAsync($"/api/projects/{project.Id}/boa", new { date = "2026-03-23", receipts = "  " }, superAdmin.AccessToken))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Client.PostJsonAsync($"/api/projects/{project.Id}/boa", new { date = "2026-03-23", receipts = new string('x', 4001) }, superAdmin.AccessToken))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Client.PostJsonAsync($"/api/projects/{site.Id}/boa", new { date = "2026-03-23", receipts = "A request" }, superAdmin.AccessToken))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Client.GetAsync("/api/projects/999999/boa", superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_holders_of_boa_manage_see_or_change_it()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var url = $"/api/projects/{project.Id}/boa";
        var row = await AddAsync(url, superAdmin.AccessToken, new { date = "2026-03-23", receipts = "A request" });

        foreach (var token in new[] { admin.AccessToken, employee.AccessToken })
        {
            (await Client.GetAsync(url, token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await Client.PostJsonAsync(url, new { date = "2026-03-24", receipts = "Another" }, token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await Client.PutJsonAsync($"{url}/{row.Id}", new { date = "2026-03-24", receipts = "Changed" }, token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await Client.DeleteAsync($"{url}/{row.Id}", token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await Client.GetAsync($"{url}/pdf", token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await Client.GetAsync($"{url}/xlsx", token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task It_downloads_as_a_PDF_and_as_an_Excel_workbook()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var url = $"/api/projects/{project.Id}/boa";
        await AddAsync(url, superAdmin.AccessToken, new { date = "2026-03-23", receipts = "=SUM(A1:A9)\nA request", outsideScope = true });
        await AddAsync(url, superAdmin.AccessToken, new { date = "2026-05-02", submissions = "Revision 3", minutes = "Site meeting" });

        var pdf = await Client.GetAsync($"{url}/pdf", superAdmin.AccessToken);
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        (await pdf.Content.ReadAsByteArrayAsync()).Take(4).ShouldBe("%PDF"u8.ToArray());

        var xlsx = await Client.GetAsync($"{url}/xlsx?from=2026-03-01&to=2026-03-31", superAdmin.AccessToken);
        xlsx.StatusCode.ShouldBe(HttpStatusCode.OK);
        xlsx.Content.Headers.ContentType!.MediaType.ShouldBe("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        (xlsx.Content.Headers.ContentDisposition!.FileNameStar ?? xlsx.Content.Headers.ContentDisposition.FileName)!.Trim('"').ShouldEndWith(".xlsx");
        (await xlsx.Content.ReadAsByteArrayAsync()).Take(2).ShouldBe("PK"u8.ToArray());

        (await Client.GetAsync($"{url}/pdf?from=2026-05-01&to=2026-04-01", superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Client.GetAsync($"{url}/pdf?from=2030-01-01", superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<BoaEntryResponse> AddAsync(string url, string token, object body)
    {
        var response = await Client.PostJsonAsync(url, body, token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await response.ReadAsync<BoaEntryResponse>();
    }
}
