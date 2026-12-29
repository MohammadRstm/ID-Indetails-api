using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Employees;
using ID_Indetails.api.DTO.Response.Permissions;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

public class EmployeeTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    private async Task<T> OkAsync<T>(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<T>();
    }

    private async Task<PagedResponse<EmployeeSummaryResponse>> SearchAsync(AuthResponse caller, string query)
        => await OkAsync<PagedResponse<EmployeeSummaryResponse>>(Client.GetAsync($"/api/employees?{query}", caller.AccessToken));

    [Fact]
    public async Task The_list_shows_only_people_of_the_callers_domains()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (designEmail, _, _) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var (siteEmail, _, _) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Execution);

        (await SearchAsync(designAdmin, $"search={designEmail}")).TotalCount.ShouldBe(1);
        (await SearchAsync(designAdmin, $"search={siteEmail}")).TotalCount.ShouldBe(0);
        (await SearchAsync(designAdmin, $"role={RoleCodes.SuperAdmin}")).TotalCount.ShouldBe(0);

        (await SearchAsync(superAdmin, $"search={siteEmail}")).Items.ShouldHaveSingleItem().Domain.ShouldBe(DomainCodes.Execution);
        (await SearchAsync(superAdmin, $"role={RoleCodes.SuperAdmin}&pageSize=100")).Items
            .ShouldContain(e => e.Id == superAdmin.User.Id);

        var page = await SearchAsync(superAdmin, "pageSize=2&page=1");
        page.Items.Count.ShouldBe(2);
        page.TotalCount.ShouldBeGreaterThanOrEqualTo(4);
    }

    [Fact]
    public async Task Employees_cannot_list_or_open_other_people()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);

        await (await Client.GetAsync("/api/employees", employee.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync($"/api/employees/{superAdmin.User.Id}", employee.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task People_of_another_domain_and_super_admins_read_as_not_found_for_a_domain_admin()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, siteWorker) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Execution);

        await (await Client.GetAsync($"/api/employees/{siteWorker.User.Id}", designAdmin.AccessToken))
            .ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await Client.GetAsync($"/api/employees/{superAdmin.User.Id}", designAdmin.AccessToken))
            .ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await Client.PostEmptyAsync($"/api/employees/{siteWorker.User.Id}/deactivate", designAdmin.AccessToken))
            .ShouldFailWithAsync(404, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Admin_edits_profile_fields_and_team_must_be_in_the_persons_domain()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var url = $"/api/employees/{employee.User.Id}";
        var interiors = await _steps.CreateTeamAsync(superAdmin, DomainCodes.Design, "Interiors");
        var siteOperations = await _steps.CreateTeamAsync(superAdmin, DomainCodes.Execution, "Site Operations");

        var updated = await OkAsync<EmployeeResponse>(Client.PutJsonAsync(url, new
        {
            firstName = "Maya", lastName = "Saab", phone = "+961 3 000 000", position = "Architect", teamId = interiors.Id,
        }, designAdmin.AccessToken));
        updated.Position.ShouldBe("Architect");
        updated.Team!.Name.ShouldBe(interiors.Name);

        await (await Client.PutJsonAsync(url, new { firstName = "Maya", lastName = "Saab", teamId = siteOperations.Id }, designAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.TeamNotInDomain);
        await (await Client.PutJsonAsync(url, new { firstName = "", lastName = "Saab" }, designAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task Deactivation_blocks_sign_in_and_reactivation_restores_it()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (email, password, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var url = $"/api/employees/{employee.User.Id}";

        var deactivated = await OkAsync<EmployeeResponse>(Client.PostEmptyAsync($"{url}/deactivate", designAdmin.AccessToken));
        deactivated.Status.ShouldBe(UserStatus.Deactivated);

        await (await Client.PostJsonAsync("/api/auth/login", new { email, password })).ShouldFailWithAsync(401, ErrorCodes.InvalidCredentials);
        await (await Client.GetAsync("/api/auth/me", employee.AccessToken)).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        (await _steps.ScalarAsync<long>(
            "SELECT COUNT(*) FROM refresh_tokens WHERE user_id = @id AND revoked_at IS NULL", ("@id", employee.User.Id))).ShouldBe(0);

        // Hidden from the list unless asked for.
        (await SearchAsync(designAdmin, $"search={email}")).TotalCount.ShouldBe(0);
        (await SearchAsync(designAdmin, $"search={email}&status=deactivated")).TotalCount.ShouldBe(1);

        await (await Client.PostEmptyAsync($"{url}/deactivate", designAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.UserAlreadyDeactivated);

        (await OkAsync<EmployeeResponse>(Client.PostEmptyAsync($"{url}/reactivate", designAdmin.AccessToken)))
            .Status.ShouldBe(UserStatus.Active);
        await (await Client.PostJsonAsync("/api/auth/login", new { email, password })).ShouldSignInAsync();
    }

    [Fact]
    public async Task Nobody_deactivates_themselves_and_admins_cannot_touch_super_admins()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);

        await (await Client.PostEmptyAsync($"/api/employees/{admin.User.Id}/deactivate", admin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.EmployeeChangeNotAllowed);

        // Even an admin who sees both domains needs the super admin invite permission.
        await OkAsync<UserPermissionsResponse>(Client.PutJsonAsync($"/api/users/{admin.User.Id}/permissions",
            new { changes = new[] { new { code = PermissionCodes.MaterialCreate, action = "grant" } } }, superAdmin.AccessToken));
        await (await Client.PostEmptyAsync($"/api/employees/{superAdmin.User.Id}/deactivate", admin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.EmployeeChangeNotAllowed);
    }

    [Fact]
    public async Task A_role_change_clears_personal_permission_changes_and_is_recorded()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var id = employee.User.Id;

        var joker = await OkAsync<UserPermissionsResponse>(Client.PutJsonAsync($"/api/users/{id}/permissions",
            new { changes = new[] { new { code = PermissionCodes.SalaryView, action = "grant" } } }, superAdmin.AccessToken));
        joker.IsJoker.ShouldBeTrue();

        // a promotion may come with a new job title
        var promoted = await OkAsync<EmployeeResponse>(Client.PutJsonAsync($"/api/employees/{id}/role",
            new { role = RoleCodes.Admin, position = " Studio lead " }, designAdmin.AccessToken));
        promoted.Role.ShouldBe(RoleCodes.Admin);
        promoted.Position.ShouldBe("Studio lead");
        promoted.Domain.ShouldBe(DomainCodes.Design);
        promoted.IsJoker.ShouldBeFalse();
        (await _steps.ScalarAsync<long>("SELECT COUNT(*) FROM user_permission_overrides WHERE user_id = @id", ("@id", id))).ShouldBe(0);
        (await _steps.ScalarAsync<long>(
            "SELECT COUNT(*) FROM activity_events WHERE kind = @k AND subject_id = @id", ("@k", ActivityEventKinds.RoleChanged), ("@id", id)))
            .ShouldBe(1);

        // Takes effect on the next request with the old token.
        var me = await OkAsync<CurrentUserResponse>(Client.GetAsync("/api/auth/me", employee.AccessToken));
        me.Role.ShouldBe(RoleCodes.Admin);
        me.Permissions.ShouldNotContain(PermissionCodes.SalaryView);

        await (await Client.PutJsonAsync($"/api/employees/{id}/role", new { role = RoleCodes.Admin }, designAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.RoleUnchanged);
    }

    [Fact]
    public async Task Only_holders_of_the_super_admin_invite_permission_make_or_unmake_super_admins()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var url = $"/api/employees/{employee.User.Id}/role";

        await (await Client.PutJsonAsync(url, new { role = RoleCodes.SuperAdmin }, designAdmin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.EmployeeChangeNotAllowed);

        var made = await OkAsync<EmployeeResponse>(Client.PutJsonAsync(url, new { role = RoleCodes.SuperAdmin }, superAdmin.AccessToken));
        made.Role.ShouldBe(RoleCodes.SuperAdmin);
        made.Domain.ShouldBeNull();

        await (await Client.PutJsonAsync(url, new { role = RoleCodes.Admin }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        var unmade = await OkAsync<EmployeeResponse>(Client.PutJsonAsync(url, new { role = RoleCodes.Admin, domainCode = DomainCodes.Execution }, superAdmin.AccessToken));
        unmade.Domain.ShouldBe(DomainCodes.Execution);
    }

    [Fact]
    public async Task Design_employees_and_admins_always_belong_to_a_department()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var department = await _steps.DesignDepartmentAsync();
        var salary = new { amount = 2000m, currency = "USD" };

        await (await Client.PostJsonAsync("/api/invitations",
                new { email = AuthTestSteps.NewEmail(), role = RoleCodes.Employee, domainCode = DomainCodes.Design }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.DepartmentRequired);
        await (await Client.PostJsonAsync("/api/invitations",
                new { email = AuthTestSteps.NewEmail(), role = RoleCodes.Admin, domainCode = DomainCodes.Design, pay = salary }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.DepartmentRequired);
        // Execution's people don't need one
        ((int)(await Client.PostJsonAsync("/api/invitations",
                new { email = AuthTestSteps.NewEmail(), role = RoleCodes.Employee, domainCode = DomainCodes.Execution }, superAdmin.AccessToken)).StatusCode)
            .ShouldBe(201);

        var (_, _, admin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        foreach (var person in new[] { admin, employee })
        {
            await (await Client.PutJsonAsync($"/api/employees/{person.User.Id}", new { firstName = "Test", lastName = "Member" }, superAdmin.AccessToken))
                .ShouldFailWithAsync(400, ErrorCodes.DepartmentRequired);
        }

        // someone joining Design's staff by a role change is given one with it
        var (_, _, other) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.SuperAdmin, null);
        var url = $"/api/employees/{other.User.Id}/role";
        await (await Client.PutJsonAsync(url, new { role = RoleCodes.Admin, domainCode = DomainCodes.Design }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.DepartmentRequired);
        var made = await OkAsync<EmployeeResponse>(Client.PutJsonAsync(url,
            new { role = RoleCodes.Admin, domainCode = DomainCodes.Design, teamId = department }, superAdmin.AccessToken));
        made.Team!.Id.ShouldBe(department);
    }

    [Fact]
    public async Task Moving_someone_to_the_other_domain_needs_both_domains_and_resets_their_team()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var url = $"/api/employees/{employee.User.Id}/domain";
        var interiors = await _steps.CreateTeamAsync(superAdmin, DomainCodes.Design, "Interiors");
        var siteOperations = await _steps.CreateTeamAsync(superAdmin, DomainCodes.Execution, "Site Operations");

        await (await Client.PutJsonAsync(url, new { domainCode = DomainCodes.Execution }, designAdmin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.EmployeeChangeNotAllowed);
        await (await Client.PutJsonAsync(url, new { domainCode = DomainCodes.Execution, teamId = interiors.Id }, superAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.TeamNotInDomain);

        var moved = await OkAsync<EmployeeResponse>(Client.PutJsonAsync(url,
            new { domainCode = DomainCodes.Execution, teamId = siteOperations.Id }, superAdmin.AccessToken));
        moved.Domain.ShouldBe(DomainCodes.Execution);
        moved.Team!.Name.ShouldBe(siteOperations.Name);

        // Now out of the design admin's reach.
        await (await Client.GetAsync($"/api/employees/{employee.User.Id}", designAdmin.AccessToken))
            .ShouldFailWithAsync(404, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task A_pay_change_dated_on_or_before_the_latest_replaces_what_follows()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, designAdmin) = await _steps.MoneyAdminAsync(superAdmin, DomainCodes.Design);
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var url = $"/api/employees/{employee.User.Id}/pay";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var first = await Client.PostJsonAsync(url,
            new { amount = 1000, currency = "usd", effectiveFrom = today.AddMonths(-3) }, designAdmin.AccessToken);
        ((int)first.StatusCode).ShouldBe(201, await first.Content.ReadAsStringAsync());
        (await first.ReadAsync<PayResponse>()).Amount.ShouldBe(1000m);

        // dated before the first: it replaces it, which is kept as superseded
        ((int)(await Client.PostJsonAsync(url, new { amount = 1200, effectiveFrom = today.AddMonths(-4) }, designAdmin.AccessToken)).StatusCode)
            .ShouldBe(201);
        await (await Client.PostJsonAsync(url, new { amount = 1200, effectiveFrom = today.AddDays(2) }, designAdmin.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.PayDateInFuture);
        await (await Client.PostJsonAsync($"/api/employees/{designAdmin.User.Id}/pay", new { amount = 5000 }, designAdmin.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.EmployeeChangeNotAllowed);

        ((int)(await Client.PostJsonAsync(url, new { amount = 1250, note = "A raise" }, designAdmin.AccessToken)).StatusCode)
            .ShouldBe(201);

        var history = await OkAsync<List<PayResponse>>(Client.GetAsync(url, designAdmin.AccessToken));
        history.Select(p => (p.Amount, Replaced: p.SupersededAt is not null)).ShouldBe([(1250m, false), (1000m, true), (1200m, false)]);

        var profile = await OkAsync<EmployeeResponse>(Client.GetAsync($"/api/employees/{employee.User.Id}", designAdmin.AccessToken));
        profile.CurrentPay!.Amount.ShouldBe(1250m);

        await (await Client.GetAsync(url, employee.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task A_salary_s_overtime_rate_is_the_salary_divided_by_184_unless_one_is_given()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var url = $"/api/employees/{employee.User.Id}/pay";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        foreach (var rate in new[] { 0m, -1m, 4232.01m })
        {
            await (await Client.PostJsonAsync(url, new { amount = 4232, overtimeRate = rate }, superAdmin.AccessToken))
                .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        }

        (await OkAsync<PayResponse>(Client.PostJsonAsync(url, new { amount = 4232, effectiveFrom = today.AddMonths(-3) }, superAdmin.AccessToken)))
            .OvertimeRate.ShouldBe(23m);
        (await OkAsync<PayResponse>(Client.PostJsonAsync(url, new { amount = 4232, overtimeRate = 25, effectiveFrom = today.AddMonths(-2) }, superAdmin.AccessToken)))
            .OvertimeRate.ShouldBe(25m);
        // a raise gets a new suggestion
        (await OkAsync<PayResponse>(Client.PostJsonAsync(url, new { amount = 5520, effectiveFrom = today.AddMonths(-1) }, superAdmin.AccessToken)))
            .OvertimeRate.ShouldBe(30m);
        (await OkAsync<PayResponse>(Client.PostJsonAsync(url, new { amount = 2300 }, superAdmin.AccessToken)))
            .OvertimeRate.ShouldBe(12.5m);

        var history = await OkAsync<List<PayResponse>>(Client.GetAsync(url, superAdmin.AccessToken));
        history.Select(p => p.OvertimeRate).ShouldBe([12.5m, 30m, 25m, 23m]);
        (await OkAsync<EmployeeResponse>(Client.GetAsync($"/api/employees/{employee.User.Id}", superAdmin.AccessToken)))
            .CurrentPay!.OvertimeRate.ShouldBe(12.5m);
    }

    [Fact]
    public async Task People_edit_their_own_name_and_phone()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Execution);

        var me = await OkAsync<CurrentUserResponse>(Client.PutJsonAsync("/api/me/profile",
            new { firstName = " Omar ", lastName = "Nassar", phone = "+961 71 111 111" }, employee.AccessToken));
        me.FirstName.ShouldBe("Omar");
        me.LastName.ShouldBe("Nassar");
        me.Phone.ShouldBe("+961 71 111 111");
        var session = await OkAsync<CurrentUserResponse>(Client.GetAsync("/api/auth/me", employee.AccessToken));
        session.Phone.ShouldBe("+961 71 111 111");
        // the day they accepted their invitation, as their employee record has it
        session.JoinedOn.ShouldNotBeNull();
        session.JoinedOn.ShouldBe(me.JoinedOn);

        await (await Client.PutJsonAsync("/api/me/profile", new { firstName = "", lastName = "Nassar" }, employee.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task A_design_employee_made_hybrid_works_in_execution_too_until_it_is_undone()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, siteAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Execution);
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var (email, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var site = await new ProjectTestSteps(_steps).CreateProjectAsync(superAdmin.AccessToken, DomainCodes.Execution);
        var id = employee.User.Id;
        var url = $"/api/employees/{id}/hybrid";

        // someone of one business can't choose, and Execution doesn't see them yet
        await (await Client.PutJsonAsync(url, new { isHybrid = true }, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.EmployeeChangeNotAllowed);
        await (await Client.PutJsonAsync(url, new { isHybrid = true }, siteAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await Client.GetAsync($"/api/projects/{site.Id}", employee.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);

        var hybrid = await OkAsync<EmployeeResponse>(Client.PutJsonAsync(url, new { isHybrid = true }, superAdmin.AccessToken));
        (hybrid.IsHybrid, hybrid.Domain, hybrid.IsJoker).ShouldBe((true, DomainCodes.Design, false));
        await (await Client.PutJsonAsync(url, new { isHybrid = true }, superAdmin.AccessToken)).ShouldFailWithAsync(422, ErrorCodes.HybridUnchanged);

        // both sides open to them on their next request, with the same token
        var me = await OkAsync<CurrentUserResponse>(Client.GetAsync("/api/auth/me", employee.AccessToken));
        me.IsHybrid.ShouldBeTrue();
        me.VisibleDomains.Order().ShouldBe([DomainCodes.Design, DomainCodes.Execution]);
        me.Permissions.ShouldContain(PermissionCodes.WorkEntryCreate);
        me.Permissions.ShouldContain(PermissionCodes.SiteLogCreate);
        (await Client.GetAsync($"/api/projects/{site.Id}", employee.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();

        // Execution finds them and puts them on a site, and Design keeps them
        (await SearchAsync(siteAdmin, $"domain=execution&search={email}")).Items.ShouldHaveSingleItem().IsHybrid.ShouldBeTrue();
        (await SearchAsync(designAdmin, $"domain=design&search={email}")).TotalCount.ShouldBe(1);
        (await Client.PutJsonAsync($"/api/projects/{site.Id}/staff", new { staffIds = new[] { id } }, siteAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        Task<long> OnSitesAsync() => _steps.ScalarAsync<long>("SELECT COUNT(*) FROM project_staff WHERE user_id = @u AND removed_at IS NULL", ("@u", id));
        (await OnSitesAsync()).ShouldBe(1);

        var alone = await OkAsync<EmployeeResponse>(Client.PutJsonAsync(url, new { isHybrid = false }, superAdmin.AccessToken));
        (alone.IsHybrid, alone.IsJoker).ShouldBe((false, false));
        (await OnSitesAsync()).ShouldBe(0);
        await (await Client.GetAsync($"/api/projects/{site.Id}", employee.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await Client.GetAsync($"/api/employees/{id}", siteAdmin.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);

        // both changes are on the activity, and they were told of each
        (await _steps.ScalarAsync<long>("SELECT COUNT(*) FROM activity_events WHERE kind = @k AND subject_id = @u",
            ("@k", ActivityEventKinds.EmployeeHybridChanged), ("@u", id))).ShouldBe(2);
        (await _steps.ScalarAsync<long>("SELECT COUNT(*) FROM notifications WHERE kind = @k AND recipient_id = @u",
            ("@k", NotificationKinds.HybridChanged), ("@u", id))).ShouldBe(2);
    }

    [Fact]
    public async Task Execution_sees_a_hybrid_without_their_pay_or_hours_and_does_not_change_their_account()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, siteMoney) = await _steps.MoneyAdminAsync(superAdmin, DomainCodes.Execution);
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var id = employee.User.Id;
        await OkAsync<PayResponse>(Client.PostJsonAsync($"/api/employees/{id}/pay", new { amount = 1840 }, superAdmin.AccessToken));
        await OkAsync<EmployeeResponse>(Client.PutJsonAsync($"/api/employees/{id}/hybrid", new { isHybrid = true }, superAdmin.AccessToken));

        var seen = await OkAsync<EmployeeResponse>(Client.GetAsync($"/api/employees/{id}", siteMoney.AccessToken));
        seen.IsHybrid.ShouldBeTrue();
        seen.CurrentPay.ShouldBeNull();
        (await OkAsync<EmployeeResponse>(Client.GetAsync($"/api/employees/{id}", superAdmin.AccessToken))).CurrentPay.ShouldNotBeNull();

        (await Client.GetAsync($"/api/employees/{id}/pay", siteMoney.AccessToken)).IsSuccessStatusCode.ShouldBeFalse();
        await (await Client.PutJsonAsync($"/api/employees/{id}/role", new { role = RoleCodes.Admin }, siteMoney.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.EmployeeChangeNotAllowed);
        await (await Client.PostEmptyAsync($"/api/employees/{id}/deactivate", siteMoney.AccessToken))
            .ShouldFailWithAsync(403, ErrorCodes.EmployeeChangeNotAllowed);
    }

    [Fact]
    public async Task Personal_changes_stay_when_someone_becomes_hybrid_and_a_new_role_or_a_move_ends_it()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, employee) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        var id = employee.User.Id;
        await OkAsync<UserPermissionsResponse>(Client.PutJsonAsync($"/api/users/{id}/permissions", new
        {
            changes = new object[]
            {
                new { code = PermissionCodes.SalaryView, action = "grant" },
                new { code = PermissionCodes.SiteLogCreate, action = "grant" },
            },
        }, superAdmin.AccessToken));

        // the site log is among an Execution employee's defaults, so only the other one is still a personal change
        await OkAsync<EmployeeResponse>(Client.PutJsonAsync($"/api/employees/{id}/hybrid", new { isHybrid = true }, superAdmin.AccessToken));
        var held = await OkAsync<UserPermissionsResponse>(Client.GetAsync($"/api/users/{id}/permissions", superAdmin.AccessToken));
        held.IsHybrid.ShouldBeTrue();
        held.Overrides.ShouldHaveSingleItem().Code.ShouldBe(PermissionCodes.SalaryView);
        held.RoleDefaults.ShouldContain(PermissionCodes.SiteLogCreate);

        (await OkAsync<EmployeeResponse>(Client.PutJsonAsync($"/api/employees/{id}/role", new { role = RoleCodes.Admin }, superAdmin.AccessToken)))
            .IsHybrid.ShouldBeFalse();
        await (await Client.PutJsonAsync($"/api/employees/{id}/hybrid", new { isHybrid = true }, superAdmin.AccessToken))
            .ShouldFailWithAsync(422, ErrorCodes.HybridNotAllowed);

        var (_, _, other) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Employee, DomainCodes.Design);
        await OkAsync<EmployeeResponse>(Client.PutJsonAsync($"/api/employees/{other.User.Id}/hybrid", new { isHybrid = true }, superAdmin.AccessToken));
        var moved = await OkAsync<EmployeeResponse>(Client.PutJsonAsync($"/api/employees/{other.User.Id}/domain",
            new { domainCode = DomainCodes.Execution }, superAdmin.AccessToken));
        (moved.Domain, moved.IsHybrid).ShouldBe((DomainCodes.Execution, false));
    }
}
