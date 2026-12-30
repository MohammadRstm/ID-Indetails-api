using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Connector;
using ID_Indetails.api.DTO.Response.Connector;
using ID_Indetails.api.Services.Connector.Abstraction;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ID_Indetails.api.Controllers;

/// <summary>
/// The signed-in person's side of the connector (docs/connector.md): letting Claude or ChatGPT connect, the apps they
/// connected, and a change that waits for their Confirm when the chat couldn't show its card. Only ever their own.
/// </summary>
[ApiController]
[Route("api/connector")]
[Authorize]
public sealed class ConnectorController(
    IConnectorSignInService signIn, IConnectorChangeService changes, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>The app asking to connect, to name on the page.</summary>
    [HttpGet("app")]
    [HasPermission(PermissionCodes.ConnectorUse)]
    public ConnectorAppResponse App([FromQuery] string clientId) => signIn.DescribeApp(clientId);

    /// <summary>The person's yes or no to an app; answers with where their browser goes next.</summary>
    [HttpPost("answer")]
    [HasPermission(PermissionCodes.ConnectorUse)]
    public ConnectorAnswerResponse Answer(AllowConnectorAppRequest request) => signIn.Answer(currentUser.Id, request);

    /// <summary>Their connected apps. Open to anyone signed in, so someone who lost the permission still sees and ends them.</summary>
    [HttpGet("connections")]
    public Task<IReadOnlyList<ConnectorConnectionResponse>> Connections(CancellationToken cancellationToken)
        => signIn.ListAsync(currentUser.Id, cancellationToken);

    /// <summary>Ends one of them: the app's next call is refused.</summary>
    [HttpDelete("connections/{id:guid}")]
    public async Task<IActionResult> EndConnection(Guid id, CancellationToken cancellationToken)
    {
        await signIn.EndAsync(currentUser.Id, id, cancellationToken);
        return NoContent();
    }

    /// <summary>One change they asked for in Claude or ChatGPT, as its card in the chat shows it.</summary>
    [HttpGet("changes/{id:guid}")]
    [HasPermission(PermissionCodes.ConnectorUse)]
    public Task<ConnectorChangeResponse> Change(Guid id, CancellationToken cancellationToken)
        => changes.GetAsync(currentUser.Id, id, cancellationToken);

    /// <summary>Confirms it here in place of the chat. Answers with how it now stands, whatever that is.</summary>
    [HttpPost("changes/{id:guid}/confirm")]
    [HasPermission(PermissionCodes.ConnectorUse)]
    public Task<ConnectorChangeResponse> ConfirmChange(Guid id, CancellationToken cancellationToken)
        => changes.DecideAsync(User, currentUser.Id, id, confirm: true, cancellationToken);

    [HttpPost("changes/{id:guid}/cancel")]
    [HasPermission(PermissionCodes.ConnectorUse)]
    public Task<ConnectorChangeResponse> CancelChange(Guid id, CancellationToken cancellationToken)
        => changes.DecideAsync(User, currentUser.Id, id, confirm: false, cancellationToken);
}
