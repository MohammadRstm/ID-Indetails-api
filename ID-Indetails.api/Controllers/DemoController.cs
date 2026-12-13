using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Demo;
using ID_Indetails.api.DTO.Response.Demo;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Services.Demo.Abstraction;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The demo server only (docs/demo.md). Without Demo:Enabled this controller isn't part of the app (see <c>AddDemo</c>):
/// its addresses answer like ones that don't exist, which is how the client knows it is not on the demo. Past the status
/// and the access code's own endpoints, everything here needs the access code (<c>DemoAccessMiddleware</c>), not a sign-in.
/// </summary>
[ApiController]
[Route("api/demo")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class DemoController(IDemoService demo, IDemoAccessService access) : ControllerBase
{
    /// <summary>That this is the demo server, and whether this browser has entered the access code.</summary>
    [HttpGet]
    public async Task<DemoStatusResponse> Status(CancellationToken cancellationToken)
        => new(Enabled: true, Access: await access.HasAccessAsync(DemoAccessCookie.Read(Request), cancellationToken));

    /// <summary>The access code: right, it sets the access cookie for <c>Demo:AccessDays</c>.</summary>
    [HttpPost("access")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    public async Task<DemoStatusResponse> Access(DemoAccessRequest request, CancellationToken cancellationToken)
    {
        var (token, expiresAt) = await access.EnterAsync(request.Code, cancellationToken);
        DemoAccessCookie.Write(Response, token, expiresAt);
        return new DemoStatusResponse(Enabled: true, Access: true);
    }

    /// <summary>"Forgot the code": a new one is emailed to the owner. The old one works until the new one is first used.</summary>
    [HttpPost("access/forgot")]
    [EnableRateLimiting(RateLimitPolicies.Demo)]
    public async Task<IActionResult> Forgot(CancellationToken cancellationToken)
    {
        await access.SendNewCodeAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>For the web server in front (Caddy's forward_auth on Mailpit's /mail): 204 with access, 401 without.</summary>
    [HttpGet("access/check")]
    public async Task<IActionResult> Check(CancellationToken cancellationToken)
        => await access.HasAccessAsync(DemoAccessCookie.Read(Request), cancellationToken)
            ? NoContent()
            : throw new UnauthenticatedException(ErrorCodes.DemoAccessRequired, "Enter the demo's access code first.");

    /// <summary>The lead's self-playing presentation (a JSON script), started from the sign-in page.</summary>
    [HttpGet("presentation")]
    public async Task<ContentResult> Presentation(CancellationToken cancellationToken)
        => Content(await demo.PresentationAsync(cancellationToken), "application/json");

    /// <summary>Where the last reset of the demo's data stands.</summary>
    [HttpGet("reset")]
    public Task<DemoResetResponse> ResetStatus(CancellationToken cancellationToken) => demo.ResetStatusAsync(cancellationToken);

    /// <summary>"Reset demo": puts back the lead's clean data and files; everyone is signed out when it is done.</summary>
    [HttpPost("reset")]
    [EnableRateLimiting(RateLimitPolicies.Demo)]
    public Task<DemoResetResponse> Reset(CancellationToken cancellationToken) => demo.RequestResetAsync(cancellationToken);
}
