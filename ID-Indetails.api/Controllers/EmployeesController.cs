using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Employees;
using ID_Indetails.api.DTO.Request.Files;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Employees;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Services.Employees.Abstraction;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// People management. Only people in a domain the caller can see are reachable; super admins
/// only for callers who see both domains. Everyone else reads as 404.
/// </summary>
[ApiController]
[Route("api/employees")]
public sealed class EmployeesController(IEmployeeService employeeService, ISignInEmailService signInEmail) : ControllerBase
{
    /// <summary>People list with search, filters and paging. Deactivated people only when asked for.</summary>
    [HttpGet]
    [HasPermission(PermissionCodes.EmployeeView)]
    public Task<PagedResponse<EmployeeSummaryResponse>> List([FromQuery] EmployeeListQuery query, CancellationToken cancellationToken)
        => employeeService.ListAsync(query, cancellationToken);

    /// <summary>A profile. Includes the current pay for callers with financial or pay access.</summary>
    [HttpGet("{userId:long}")]
    [HasPermission(PermissionCodes.EmployeeView)]
    public Task<EmployeeResponse> Get(long userId, CancellationToken cancellationToken)
        => employeeService.GetAsync(userId, cancellationToken);

    /// <summary>Replaces name, phone, position and team.</summary>
    [HttpPut("{userId:long}")]
    [HasPermission(PermissionCodes.EmployeeManage)]
    public Task<EmployeeResponse> Update(long userId, UpdateEmployeeRequest request, CancellationToken cancellationToken)
        => employeeService.UpdateAsync(userId, request, cancellationToken);

    /// <summary>Blocks sign-in and ends every session, and their employment on their last working day. History is kept.</summary>
    [HttpPost("{userId:long}/deactivate")]
    [HasPermission(PermissionCodes.EmployeeManage)]
    public Task<EmployeeResponse> Deactivate(
        long userId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DeactivateEmployeeRequest? request,
        CancellationToken cancellationToken)
        => employeeService.DeactivateAsync(userId, request, cancellationToken);

    /// <summary>Adds a support staff member (a cleaner, a driver): no account, a fixed salary. Super admins only.</summary>
    [HttpPost("support-staff")]
    [HasPermission(PermissionCodes.EmployeeInvite)]
    [HasPermission(PermissionCodes.EmployeePayManage)]
    public async Task<ActionResult<EmployeeResponse>> AddSupportStaff(AddSupportStaffRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await employeeService.AddSupportStaffAsync(request, cancellationToken));

    /// <summary>Active again, or invited again if they never signed up. Someone who worked here starts a new period of employment.</summary>
    [HttpPost("{userId:long}/reactivate")]
    [HasPermission(PermissionCodes.EmployeeManage)]
    public Task<EmployeeResponse> Reactivate(
        long userId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReactivateEmployeeRequest? request,
        CancellationToken cancellationToken)
        => employeeService.ReactivateAsync(userId, request, cancellationToken);

    /// <summary>Signs them out everywhere at once and blocks their sign-in until it is restored.</summary>
    [HttpPost("{userId:long}/sessions/end")]
    [HasPermission(PermissionCodes.SessionManage)]
    public Task<EmployeeResponse> EndSessions(long userId, CancellationToken cancellationToken)
        => employeeService.EndSessionsAsync(userId, cancellationToken);

    /// <summary>Lets them sign in again after their sessions were ended.</summary>
    [HttpPost("{userId:long}/sessions/restore")]
    [HasPermission(PermissionCodes.SessionManage)]
    public Task<EmployeeResponse> RestoreSignIn(long userId, CancellationToken cancellationToken)
        => employeeService.RestoreSignInAsync(userId, cancellationToken);

    /// <summary>Their profile photo, from the caller's upload.</summary>
    [HttpPut("{userId:long}/photo")]
    [HasPermission(PermissionCodes.EmployeeManage)]
    public Task<EmployeeResponse> SetPhoto(long userId, AttachFileRequest request, CancellationToken cancellationToken)
        => employeeService.SetPhotoAsync(userId, request, cancellationToken);

    [HttpDelete("{userId:long}/photo")]
    [HasPermission(PermissionCodes.EmployeeManage)]
    public Task<EmployeeResponse> RemovePhoto(long userId, CancellationToken cancellationToken)
        => employeeService.RemovePhotoAsync(userId, cancellationToken);

    /// <summary>A new sign-in address. Ends their sessions; someone invited gets a new invitation there.</summary>
    [HttpPut("{userId:long}/email")]
    [HasPermission(PermissionCodes.EmployeeChangeEmail)]
    [EnableRateLimiting(RateLimitPolicies.Email)]
    public Task<EmployeeResponse> ChangeEmail(long userId, ChangeEmailRequest request, CancellationToken cancellationToken)
        => signInEmail.ChangeAsync(userId, request, cancellationToken);

    /// <summary>Changes the role and clears personal permission changes.</summary>
    [HttpPut("{userId:long}/role")]
    [HasPermission(PermissionCodes.EmployeeManage)]
    public Task<EmployeeResponse> ChangeRole(long userId, ChangeRoleRequest request, CancellationToken cancellationToken)
        => employeeService.ChangeRoleAsync(userId, request, cancellationToken);

    /// <summary>Moves someone to the other domain and clears personal permission changes.</summary>
    [HttpPut("{userId:long}/domain")]
    [HasPermission(PermissionCodes.EmployeeManage)]
    public Task<EmployeeResponse> Move(long userId, MoveEmployeeRequest request, CancellationToken cancellationToken)
        => employeeService.MoveAsync(userId, request, cancellationToken);

    /// <summary>Whether a Design employee also works in Execution. Only for callers who see both businesses.</summary>
    [HttpPut("{userId:long}/hybrid")]
    [HasPermission(PermissionCodes.EmployeeManage)]
    public Task<EmployeeResponse> SetHybrid(long userId, SetHybridRequest request, CancellationToken cancellationToken)
        => employeeService.SetHybridAsync(userId, request, cancellationToken);

    /// <summary>Pay history, newest first.</summary>
    [HttpGet("{userId:long}/pay")]
    [HasPermission(PermissionCodes.EmployeePayManage)]
    public Task<IReadOnlyList<PayResponse>> GetPay(long userId, CancellationToken cancellationToken)
        => employeeService.GetPayHistoryAsync(userId, cancellationToken);

    /// <summary>
    /// A pay change, from today or any earlier day: it replaces every active entry from its day onward (kept, marked
    /// superseded). A change of currency starts on the 1st (422 <c>pay_currency_change_not_first</c>).
    /// </summary>
    [HttpPost("{userId:long}/pay")]
    [HasPermission(PermissionCodes.EmployeePayManage)]
    public async Task<ActionResult<PayResponse>> ChangePay(long userId, ChangePayRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created, await employeeService.ChangePayAsync(userId, request, cancellationToken));

    /// <summary>
    /// What a pay change would do, without making it: each month's salary and advance repayment before and after, and,
    /// for callers with financial:view, the labour and profit of the projects it re-prices. The same request as a change.
    /// </summary>
    [HttpPost("{userId:long}/pay/preview")]
    [HasPermission(PermissionCodes.EmployeePayManage)]
    public Task<PayPreviewResponse> PreviewPay(long userId, ChangePayRequest request, CancellationToken cancellationToken)
        => employeeService.PreviewPayAsync(userId, request, cancellationToken);
}
