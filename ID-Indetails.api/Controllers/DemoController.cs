using ID_Indetails.api.DTO.Response.Demo;
using ID_Indetails.api.Services.Demo.Abstraction;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The demo server only (docs/demo.md). Without Demo:Enabled this controller isn't part of the app (see <c>AddDemo</c>):
/// its addresses answer like ones that don't exist, which is how the client knows it is not on the demo.
/// </summary>
[ApiController]
[Route("api/demo")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class DemoController(IDemoService demo) : ControllerBase
{
    /// <summary>That this is the demo server, for the client's demo-only parts. No sign-in needed.</summary>
    [HttpGet]
    public DemoStatusResponse Status() => new(Enabled: true);

    /// <summary>The lead's self-playing presentation (a JSON script), started from the sign-in page. No sign-in needed.</summary>
    [HttpGet("presentation")]
    public async Task<ContentResult> Presentation(CancellationToken cancellationToken)
        => Content(await demo.PresentationAsync(cancellationToken), "application/json");
}
