using System.Net;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Projects;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

public class ProjectProgressTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;
    private ProjectTestSteps Projects => new(_steps);

    private async Task<ProjectResponse> SetAsync(long projectId, int? percent, string token)
    {
        var response = await Client.PutJsonAsync($"/api/projects/{projectId}/progress", new { progressPct = percent }, token);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<ProjectResponse>();
    }

    private Task<HttpResponseMessage> AddRequirementAsync(long projectId, string token)
        => Client.PostJsonAsync($"/api/projects/{projectId}/requirements", new { text = "Plans " + Guid.NewGuid().ToString("N")[..6] }, token);

    [Fact]
    public async Task Progress_set_by_hand_stays_while_requirements_change_until_it_goes_back_to_automatic()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);

        var set = await SetAsync(project.Id, 65, superAdmin.AccessToken);
        set.ShouldSatisfyAllConditions(
            p => p.ProgressPct.ShouldBe(65),
            p => p.ProgressSetAt.ShouldNotBeNull(),
            p => p.ProgressSetBy!.Id.ShouldBe(superAdmin.User.Id));

        // a requirement added would make it 0% automatically; the hand value stays
        ((int)(await AddRequirementAsync(project.Id, superAdmin.AccessToken)).StatusCode).ShouldBe(201);
        (await (await Client.GetAsync($"/api/projects/{project.Id}", superAdmin.AccessToken)).ReadAsync<ProjectResponse>()).ProgressPct.ShouldBe(65);

        // back to automatic: the one open requirement makes it 0%
        var automatic = await SetAsync(project.Id, null, superAdmin.AccessToken);
        automatic.ShouldSatisfyAllConditions(
            p => p.ProgressPct.ShouldBe(0),
            p => p.ProgressSetAt.ShouldBeNull(),
            p => p.ProgressSetBy.ShouldBeNull());

        (await _steps.ScalarAsync<long>(
                "SELECT COUNT(*) FROM activity_events WHERE project_id = @p AND kind = 'progress_set'", ("@p", project.Id)))
            .ShouldBe(2);
    }

    [Fact]
    public async Task Progress_is_a_whole_percentage_of_an_open_project_set_by_whoever_edits_it()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var project = await Projects.CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Design);
        var url = $"/api/projects/{project.Id}/progress";

        (await Client.PutJsonAsync(url, new { progressPct = 101 }, superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Client.PutJsonAsync(url, new { progressPct = -1 }, superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Client.PutJsonAsync(url, new { progressPct = 40 }, employee.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Client.PutJsonAsync("/api/projects/999999/progress", new { progressPct = 40 }, superAdmin.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // completing puts it back to automatic, and a closed project's can't be set
        await SetAsync(project.Id, 40, superAdmin.AccessToken);
        var completed = await Client.PostEmptyAsync($"/api/projects/{project.Id}/complete", superAdmin.AccessToken);
        ((int)completed.StatusCode).ShouldBe(200, await completed.Content.ReadAsStringAsync());
        var closed = await completed.ReadAsync<ProjectResponse>();
        closed.ProgressSetAt.ShouldBeNull();
        closed.ProgressPct.ShouldBe(100);
        await (await Client.PutJsonAsync(url, new { progressPct = 40 }, superAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.ProjectClosed);
    }
}
