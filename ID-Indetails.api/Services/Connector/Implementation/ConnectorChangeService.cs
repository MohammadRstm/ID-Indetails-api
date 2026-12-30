using System.Security.Claims;
using FluentValidation;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Proton;
using ID_Indetails.api.DTO.Response.Connector;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Proton.Actions;
using ID_Indetails.api.Repositories.Proton.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Connector.Abstraction;

namespace ID_Indetails.api.Services.Connector.Implementation;

public sealed class ConnectorChangeService(
    IProtonActionRepository actions, ProtonActionService confirmations, ConnectorLinks links, IClock clock) : IConnectorChangeService
{
    public async Task<ConnectorChangeResponse> GetAsync(long userId, Guid actionId, CancellationToken cancellationToken = default)
        => Describe(await OwnAsync(userId, actionId, cancellationToken));

    public async Task<ConnectorChangeResponse> DecideAsync(
        ClaimsPrincipal caller, long userId, Guid actionId, bool confirm, CancellationToken cancellationToken = default)
    {
        var action = await OwnAsync(userId, actionId, cancellationToken);
        var request = new DecideProtonActionRequest { ConversationId = action.ConversationId };
        try
        {
            var outcome = confirm
                ? await confirmations.ConfirmAsync(caller, userId, actionId, request, cancellationToken)
                : await confirmations.CancelAsync(userId, actionId, request, cancellationToken);
            return Describe(action) with
            {
                Status = outcome.Status,
                Message = outcome.Message,
                Link = outcome.UiCommands is [var opens, ..] ? links.To(opens) : null,
            };
        }
        catch (Exception exception) when (exception is AppException or ValidationException)
        {
            // refused, tried and failed, or already decided: the card says which, as the change now stands
            var after = await OwnAsync(userId, actionId, CancellationToken.None);
            return Describe(after) with { Message = ProtonActionService.FailureOf(exception).Message };
        }
    }

    private async Task<ProtonAction> OwnAsync(long userId, Guid actionId, CancellationToken cancellationToken)
        => await actions.FindAsync(actionId, cancellationToken) is { } action
            && action.UserId == userId && ConnectorApps.Of(action.Model) is not null
                ? action
                : throw new NotFoundException(ErrorCodes.ProtonActionNotFound, "Change not found.");

    private ConnectorChangeResponse Describe(ProtonAction action)
    {
        var preview = ProtonActionService.Preview(action)
            ?? throw new InvalidOperationException($"Action {action.PublicId} has no card.");
        // a waiting change past its time reads as expired, as a confirmation would find it
        var status = action.Status == ProtonActionStatus.Pending && action.ExpiresAt <= clock.UtcNow ? ProtonActionStatus.Expired : action.Status;
        return new ConnectorChangeResponse(
            action.PublicId,
            ConnectorApps.NameOf(ConnectorApps.Of(action.Model)!.Value),
            preview.Title,
            [.. preview.Changes.Select(c => new ConnectorChangeLine(c.Label, c.Before, c.After))],
            preview.Note,
            preview.Reach,
            preview.Phrase,
            preview.Irreversible,
            status,
            MessageOf(status, action.ErrorMessage),
            status == ProtonActionStatus.Pending ? links.ToChange(action.PublicId) : null);
    }

    private static string? MessageOf(ProtonActionStatus status, string? error) => status switch
    {
        ProtonActionStatus.Pending => null,
        ProtonActionStatus.Executing => "This is being carried out.",
        ProtonActionStatus.Succeeded => "Done.",
        ProtonActionStatus.Cancelled => "Cancelled. Nothing was changed.",
        ProtonActionStatus.Superseded => "A newer version of this change replaced it. Nothing was changed by this one.",
        ProtonActionStatus.Failed => error ?? "It failed, and nothing was changed.",
        _ => "This expired before it was confirmed. Nothing was changed.",
    };
}
