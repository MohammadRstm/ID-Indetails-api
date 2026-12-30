using System.Security.Claims;
using ID_Indetails.api.DTO.Response.Connector;

namespace ID_Indetails.api.Services.Connector.Abstraction;

/// <summary>
/// The sensitive changes a person asked for in Claude or ChatGPT that wait for their Confirm. The card in the chat and
/// the page in Hourline both come here, and here it goes to the confirmation Proton's own button runs.
/// </summary>
public interface IConnectorChangeService
{
    /// <summary>One of the person's own changes. Anyone else's, or one from Proton's own chat, isn't found.</summary>
    Task<ConnectorChangeResponse> GetAsync(long userId, Guid actionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The person's answer. A change is carried out once at most: answering one that is already decided changes nothing and
    /// says what became of it. A change that couldn't be confirmed just now (an hourly limit) keeps waiting, and says why.
    /// </summary>
    Task<ConnectorChangeResponse> DecideAsync(
        ClaimsPrincipal caller, long userId, Guid actionId, bool confirm, CancellationToken cancellationToken = default);
}
