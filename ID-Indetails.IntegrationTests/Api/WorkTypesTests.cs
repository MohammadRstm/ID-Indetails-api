using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Execution;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>Execution's work types: read by everyone who sees Execution, edited by its admins and the super admins.</summary>
public class WorkTypesTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    private static string NewName() => "Work " + Guid.NewGuid().ToString("N")[..8];

    private static async Task<T> OkAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private Task<List<WorkTypeResponse>> ListAsync(string token, bool includeArchived = false)
        => OkAsync<List<WorkTypeResponse>>(Client.GetAsync($"/api/work-types?includeArchived={includeArchived.ToString().ToLowerInvariant()}", token));

    private Task<WorkTypeResponse> AddAsync(string token, string name)
        => OkAsync<WorkTypeResponse>(Client.PostJsonAsync("/api/work-types", new { name }, token));

    [Fact]
    public async Task The_list_has_the_owner_s_nine_types_in_order_for_whoever_sees_Execution()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, staff) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Execution);
        var (_, _, designer) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        List<string> seeded =
            ["HVAC", "Sanitary", "Electrical work", "Flooring tile", "Ceiling work", "Paint", "Wood work", "Glass and doors", "Furniture"];

        // the class's other tests may have put types of their own in between
        (await ListAsync(staff.AccessToken)).Select(t => t.Name).Where(seeded.Contains).ShouldBe(seeded);

        await (await Client.GetAsync("/api/work-types", designer.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await Client.GetAsync("/api/work-types")).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
    }

    [Fact]
    public async Task An_Execution_admin_adds_renames_archives_restores_orders_and_deletes_a_type()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Execution);
        var token = admin.AccessToken;
        var name = NewName();

        var added = await AddAsync(token, $"  {name}  ");
        added.ShouldSatisfyAllConditions(t => t.Name.ShouldBe(name), t => t.Archived.ShouldBeFalse(), t => t.InUse.ShouldBeFalse());
        (await ListAsync(token)).Last().Id.ShouldBe(added.Id);
        (await OkAsync<WorkTypeResponse>(Client.PutJsonAsync($"/api/work-types/{added.Id}", new { name = name + " II" }, token))).Name.ShouldBe(name + " II");
        await (await Client.PostJsonAsync("/api/work-types", new { name = "PAINT" }, token)).ShouldFailWithAsync(409, ErrorCodes.WorkTypeTaken);
        (await (await Client.PostJsonAsync("/api/work-types", new { name = " " }, token)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed))
            .Errors!.Keys.ShouldContain("name");

        (await OkAsync<WorkTypeResponse>(Client.PostEmptyAsync($"/api/work-types/{added.Id}/archive", token))).Archived.ShouldBeTrue();
        (await ListAsync(token)).ShouldNotContain(t => t.Id == added.Id);
        (await ListAsync(token, includeArchived: true)).ShouldContain(t => t.Id == added.Id && t.Archived);
        (await OkAsync<WorkTypeResponse>(Client.PostEmptyAsync($"/api/work-types/{added.Id}/restore", token))).Archived.ShouldBeFalse();

        var order = (await ListAsync(token)).Select(t => t.Id).Where(id => id != added.Id).Prepend(added.Id).ToList();
        await OkAsync<List<WorkTypeResponse>>(Client.PutJsonAsync("/api/work-types/order", new { ids = order }, token));
        (await ListAsync(token)).Select(t => t.Id).ShouldBe(order);
        await (await Client.PutJsonAsync("/api/work-types/order", new { ids = order.Skip(1) }, token)).ShouldFailWithAsync(422, ErrorCodes.WorkTypeOrderStale);
        // back to the end, so the seeded types keep their order for the other tests
        await OkAsync<List<WorkTypeResponse>>(Client.PutJsonAsync("/api/work-types/order", new { ids = order.Skip(1).Append(added.Id) }, token));

        (await Client.DeleteAsync($"/api/work-types/{added.Id}", token)).StatusCode.ShouldBe(System.Net.HttpStatusCode.NoContent);
        (await ListAsync(token, includeArchived: true)).ShouldNotContain(t => t.Id == added.Id);
    }

    [Fact]
    public async Task Site_staff_and_Design_s_admins_don_t_edit_the_list()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, staff) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Execution);
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var type = await AddAsync(superAdmin.AccessToken, NewName());

        foreach (var token in new[] { staff.AccessToken, designAdmin.AccessToken })
        {
            await (await Client.PostJsonAsync("/api/work-types", new { name = NewName() }, token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PutJsonAsync($"/api/work-types/{type.Id}", new { name = NewName() }, token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PostEmptyAsync($"/api/work-types/{type.Id}/archive", token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PostEmptyAsync($"/api/work-types/{type.Id}/restore", token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.PutJsonAsync("/api/work-types/order", new { ids = new[] { type.Id } }, token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
            await (await Client.DeleteAsync($"/api/work-types/{type.Id}", token)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        }

        await (await Client.GetAsync("/api/work-types?includeArchived=true", staff.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }
}
