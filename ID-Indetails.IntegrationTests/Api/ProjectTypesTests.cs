using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.DTO.Response.Projects;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>Project types: one company-wide list, read by every signed-in person and edited by super admins.</summary>
public class ProjectTypesTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    private static string NewName() => "Type " + Guid.NewGuid().ToString("N")[..8];

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private Task<List<ProjectTypeResponse>> ListAsync(string token, bool includeArchived = false)
        => OkAsync<List<ProjectTypeResponse>>(Client.GetAsync($"/api/project-types?includeArchived={includeArchived.ToString().ToLowerInvariant()}", token));

    private Task<ProjectTypeResponse> AddAsync(string token, string name)
        => OkAsync<ProjectTypeResponse>(Client.PostJsonAsync("/api/project-types", new { name }, token));

    private Task<ProjectResponse> CreateProjectAsync(string token, long? projectTypeId)
        => OkAsync<ProjectResponse>(Client.PostJsonAsync("/api/projects",
            new { title = "Typed " + Guid.NewGuid().ToString("N")[..8], billingType = "internal", domainCode = DomainCodes.Design, projectTypeId }, token));

    [Fact]
    public async Task The_list_has_the_seeded_types_in_order_for_any_signed_in_person()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        List<string> seeded = ["Villa", "Apartment building", "Apartment", "Commercial", "Hospitality", "Interior", "Landscape", "Renovation", "Other"];

        var types = await ListAsync(employee.AccessToken);

        // the class's other tests may have put types of their own in between
        types.Select(t => t.Name).Where(seeded.Contains).ShouldBe(seeded);
        types.Select(t => t.Position).ShouldBe(types.Select(t => t.Position).Order());
        types.ShouldAllBe(t => !t.Archived);
        await (await Client.GetAsync("/api/project-types")).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
    }

    [Fact]
    public async Task A_super_admin_adds_renames_archives_restores_and_deletes_a_type()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var name = NewName();

        var added = await AddAsync(superAdmin.AccessToken, $"  {name}  ");
        added.ShouldSatisfyAllConditions(t => t.Name.ShouldBe(name), t => t.Archived.ShouldBeFalse(), t => t.InUse.ShouldBeFalse());
        (await ListAsync(superAdmin.AccessToken)).Last().Id.ShouldBe(added.Id);

        var renamed = await OkAsync<ProjectTypeResponse>(Client.PutJsonAsync($"/api/project-types/{added.Id}", new { name = name + " II" }, superAdmin.AccessToken));
        renamed.Name.ShouldBe(name + " II");

        var archived = await OkAsync<ProjectTypeResponse>(Client.PostEmptyAsync($"/api/project-types/{added.Id}/archive", superAdmin.AccessToken));
        archived.Archived.ShouldBeTrue();
        (await ListAsync(superAdmin.AccessToken)).ShouldNotContain(t => t.Id == added.Id);
        (await ListAsync(superAdmin.AccessToken, includeArchived: true)).ShouldContain(t => t.Id == added.Id && t.Archived);

        // a restored type comes back last, after any added meanwhile
        var other = await AddAsync(superAdmin.AccessToken, NewName());
        var restored = await OkAsync<ProjectTypeResponse>(Client.PostEmptyAsync($"/api/project-types/{added.Id}/restore", superAdmin.AccessToken));
        restored.Archived.ShouldBeFalse();
        restored.Position.ShouldBeGreaterThan(other.Position);

        // names stay unique whatever their case, archived ones included
        await (await Client.PostJsonAsync("/api/project-types", new { name = other.Name.ToUpperInvariant() }, superAdmin.AccessToken))
            .ShouldFailWithAsync(409, ErrorCodes.ProjectTypeTaken);
        await (await Client.PutJsonAsync($"/api/project-types/{added.Id}", new { name = "villa" }, superAdmin.AccessToken))
            .ShouldFailWithAsync(409, ErrorCodes.ProjectTypeTaken);
        (await (await Client.PostJsonAsync("/api/project-types", new { name = new string('x', 61) }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed)).Errors!.Keys.ShouldContain("name");

        (await Client.DeleteAsync($"/api/project-types/{added.Id}", superAdmin.AccessToken)).StatusCode.ShouldBe(System.Net.HttpStatusCode.NoContent);
        (await ListAsync(superAdmin.AccessToken, includeArchived: true)).ShouldNotContain(t => t.Id == added.Id);
        await (await Client.DeleteAsync($"/api/project-types/{added.Id}", superAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);

        (await _steps.ScalarAsync<int>(
            "SELECT COUNT(*) FROM activity_events WHERE kind = 'project_type_changed' AND subject_id = @id", ("@id", added.Id))).ShouldBe(5);
    }

    [Fact]
    public async Task The_order_lists_every_type_that_can_be_picked_once()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var second = await AddAsync(superAdmin.AccessToken, NewName());
        var archived = await AddAsync(superAdmin.AccessToken, NewName());
        await Client.PostEmptyAsync($"/api/project-types/{archived.Id}/archive", superAdmin.AccessToken);

        var active = (await ListAsync(superAdmin.AccessToken)).Select(t => t.Id).ToList();
        var reordered = active.Where(id => id != second.Id).Prepend(second.Id).ToList();
        var saved = await OkAsync<List<ProjectTypeResponse>>(Client.PutJsonAsync("/api/project-types/order", new { ids = reordered }, superAdmin.AccessToken));
        saved.Select(t => t.Id).Where(reordered.Contains).ShouldBe(reordered);
        saved.ShouldContain(t => t.Id == archived.Id && t.Archived);

        await (await Client.PutJsonAsync("/api/project-types/order", new { ids = reordered.Append(archived.Id) }, superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.ProjectTypeOrderStale);
        await (await Client.PutJsonAsync("/api/project-types/order", new { ids = reordered.Skip(1) }, superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.ProjectTypeOrderStale);
        (await ListAsync(superAdmin.AccessToken)).Select(t => t.Id).ShouldBe(reordered);
    }

    [Fact]
    public async Task Only_super_admins_edit_the_list_and_see_the_archived_ones()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var type = await AddAsync(superAdmin.AccessToken, NewName());

        foreach (var token in new[] { admin.AccessToken, employee.AccessToken })
        {
            await (await Client.PostJsonAsync("/api/project-types", new { name = NewName() }, token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PutJsonAsync($"/api/project-types/{type.Id}", new { name = NewName() }, token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PostEmptyAsync($"/api/project-types/{type.Id}/archive", token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PostEmptyAsync($"/api/project-types/{type.Id}/restore", token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PutJsonAsync("/api/project-types/order", new { ids = new[] { type.Id } }, token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.DeleteAsync($"/api/project-types/{type.Id}", token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.GetAsync("/api/project-types?includeArchived=true", token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        }
    }

    [Fact]
    public async Task An_archived_type_is_refused_on_a_new_project_but_kept_on_one_that_has_it_and_a_type_in_use_is_not_deleted()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var type = await AddAsync(superAdmin.AccessToken, NewName());
        var project = await CreateProjectAsync(superAdmin.AccessToken, type.Id);
        project.Type!.Id.ShouldBe(type.Id);
        project.Type.Name.ShouldBe(type.Name);

        await (await Client.DeleteAsync($"/api/project-types/{type.Id}", superAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.ProjectTypeInUse);
        (await ListAsync(superAdmin.AccessToken)).Single(t => t.Id == type.Id).InUse.ShouldBeTrue();
        await OkAsync<ProjectTypeResponse>(Client.PostEmptyAsync($"/api/project-types/{type.Id}/archive", superAdmin.AccessToken));

        // a new project can't pick it
        await (await Client.PostJsonAsync("/api/projects",
                new { title = "Refused", billingType = "internal", domainCode = DomainCodes.Design, projectTypeId = type.Id }, superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.ProjectTypeArchived);
        // nor can another project switch to it
        var other = await CreateProjectAsync(superAdmin.AccessToken, null);
        await (await Client.PutJsonAsync($"/api/projects/{other.Id}",
                new { title = other.Title, ownerId = other.Owner.Id, projectTypeId = type.Id }, superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.ProjectTypeArchived);
        // an unknown type is a bad request
        await (await Client.PostJsonAsync("/api/projects",
                new { title = "Unknown", billingType = "internal", domainCode = DomainCodes.Design, projectTypeId = 999_999_999 }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        // the project that has it keeps it, sent again or left out
        var kept = await OkAsync<ProjectResponse>(Client.PutJsonAsync($"/api/projects/{project.Id}",
            new { title = project.Title + " II", ownerId = project.Owner.Id, projectTypeId = type.Id }, superAdmin.AccessToken));
        kept.Type!.Id.ShouldBe(type.Id);
        kept = await OkAsync<ProjectResponse>(Client.PutJsonAsync($"/api/projects/{project.Id}",
            new { title = project.Title, ownerId = project.Owner.Id }, superAdmin.AccessToken));
        kept.Type!.Id.ShouldBe(type.Id);

        await (await Client.DeleteAsync($"/api/project-types/{type.Id}", superAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.ProjectTypeInUse);
    }
}
