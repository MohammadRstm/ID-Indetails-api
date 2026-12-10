using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Employees;
using ID_Indetails.api.Business.TimeOff;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using Shouldly;
using Target = ID_Indetails.api.Business.Employees.EmployeeRules.Target;

namespace ID_Indetails.UnitTests.Business;

public class SupportStaffRulesTests
{
    private static readonly UserAccess SuperAdmin = new(
        1, RoleCodes.SuperAdmin, null,
        [PermissionCodes.EmployeeManage, PermissionCodes.EmployeeInviteSuperAdmin, PermissionCodes.SessionManage], false, DomainCodes.All);

    private static readonly Target Staff = new(20, RoleCodes.Staff, null, UserStatus.Active);

    [Fact]
    public void Support_staff_hold_nothing_and_see_no_business_whatever_an_override_says()
    {
        var access = EffectivePermissions.Resolve(
            20, RoleCodes.Staff, null,
            [new(PermissionCodes.ProjectView, DomainCodes.Design)],
            [new(PermissionCodes.ProjectView, DomainCodes.Design)],
            [new(PermissionCodes.ProjectView, PermissionEffect.Grant)]);

        access.Permissions.ShouldBeEmpty();
        access.VisibleDomains.ShouldBeEmpty();
    }

    [Fact]
    public void Support_staff_keep_their_role_and_have_no_sign_in_email_or_business_to_change()
    {
        EmployeeRules.CheckRoleChange(SuperAdmin, Staff, RoleCodes.Employee, DomainCodes.Design, 2).Denial!.Code.ShouldBe(ErrorCodes.SupportStaffHaveNoAccount);
        EmployeeRules.CheckRoleChange(SuperAdmin, new Target(21, RoleCodes.Employee, DomainCodes.Design, UserStatus.Active), RoleCodes.Staff, null, 2)
            .Denial!.Code.ShouldBe(ErrorCodes.SupportStaffHaveNoAccount);
        EmployeeRules.CheckEndSessions(SuperAdmin, Staff, alreadyEnded: false)!.Code.ShouldBe(ErrorCodes.SupportStaffHaveNoAccount);
        EmployeeRules.CheckRestoreSignIn(SuperAdmin, Staff, ended: true)!.Code.ShouldBe(ErrorCodes.SupportStaffHaveNoAccount);
        EmployeeRules.CheckEmailChange(SuperAdmin, Staff)!.Code.ShouldBe(ErrorCodes.SupportStaffHaveNoAccount);
        EmployeeRules.CheckMove(SuperAdmin, Staff, DomainCodes.Execution)!.Code.ShouldBe(ErrorCodes.SupportStaffHaveNoAccount);
    }

    [Fact]
    public void They_start_any_day_already_past_or_up_to_a_month_ahead()
    {
        var today = new DateOnly(2027, 3, 10);
        EmployeeRules.CheckSupportStaffStart(new DateOnly(2026, 1, 1), today).ShouldBeNull();
        EmployeeRules.CheckSupportStaffStart(today.AddMonths(1), today).ShouldBeNull();
        EmployeeRules.CheckSupportStaffStart(today.AddMonths(1).AddDays(1), today).ShouldNotBeNull();
    }

    [Fact]
    public void Their_time_off_is_recorded_from_the_first_of_this_month_never_twice_and_only_while_they_work_here()
    {
        var today = new DateOnly(2027, 3, 10);
        TimeOffRules.CheckRecorded(new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 2), today, true, true, false).ShouldBeNull();
        TimeOffRules.CheckRecorded(new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 2), today, true, true, false)!.Field.ShouldBe("firstDay");
        TimeOffRules.CheckRecorded(new DateOnly(2027, 3, 12), new DateOnly(2027, 3, 11), today, true, true, false)!.Field.ShouldBe("lastDay");
        TimeOffRules.CheckRecorded(new DateOnly(2027, 3, 12), new DateOnly(2027, 3, 12), today, true, false, false)!.Code.ShouldBe(ErrorCodes.TimeOffNoWorkingDay);
        TimeOffRules.CheckRecorded(new DateOnly(2027, 3, 12), new DateOnly(2027, 3, 12), today, true, true, true)!.Code.ShouldBe(ErrorCodes.TimeOffOverlaps);
        TimeOffRules.CheckRecorded(new DateOnly(2027, 3, 12), new DateOnly(2027, 3, 12), today, false, true, false)!.Code.ShouldBe(ErrorCodes.UserDeactivated);
    }
}
