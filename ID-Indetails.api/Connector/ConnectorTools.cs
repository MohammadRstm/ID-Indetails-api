using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Connector;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Proton.Actions;
using ID_Indetails.api.Proton.Memory;
using ID_Indetails.api.Proton.Prompts;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Connector;
using ID_Indetails.api.Services.Connector.Abstraction;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;

namespace ID_Indetails.api.Connector;

/// <summary>
/// Hourline's tools as Claude and ChatGPT use them (docs/connector.md): Proton's own, offered to the same people and run
/// through the same toolbox, with its checks, its limits and its rule for what waits for a yes.
/// </summary>
public sealed class ConnectorTools(
    ProtonToolbox toolbox,
    IConnectorChangeService changes,
    IConnectorKeys keys,
    ConnectorLinks links,
    ConnectorDatasets datasets,
    ProtonCompanyFactsService companyFacts,
    IClock clock,
    IOptions<ConnectorOptions> connectorOptions,
    IOptions<ProtonOptions> protonOptions,
    IOptions<EmailOptions> email)
{
    /// <summary>Recorded with every change in place of a prompt's version: these words are the connector's.</summary>
    private const string Version = "connector-1";

    private const int MaxFound = 8;

    /// <summary>The tools this person may use, from this app.</summary>
    public async Task<IReadOnlyList<Tool>> ListAsync(ConnectorCaller caller, CancellationToken cancellationToken)
    {
        var offered = Offered(await OpenAsync(caller, cancellationToken));
        return AppOf(caller).AllTools
            ? [.. ConnectorOwnTools.Always, .. offered.Select(ConnectorCatalog.Describe)]
            :
            [
                .. ConnectorOwnTools.Always,
                .. ConnectorOwnTools.WithShortList,
                .. offered.Where(t => ConnectorCatalog.MostUsed.Contains(t.Name)).Select(ConnectorCatalog.Describe),
            ];
    }

    public async Task<CallToolResult> CallAsync(
        ConnectorCaller caller, string name, IDictionary<string, JsonElement>? arguments, CancellationToken cancellationToken)
    {
        var input = new JsonObject((arguments ?? new Dictionary<string, JsonElement>())
            .Select(a => KeyValuePair.Create(a.Key, JsonSerializer.SerializeToNode(a.Value))));
        try
        {
            return name switch
            {
                ConnectorOwnTools.GetStarted => await GetStartedAsync(caller, cancellationToken),
                ConnectorOwnTools.GetLink => await GetLinkAsync(caller, Read<GetLinkInput>(input), cancellationToken),
                ConnectorOwnTools.ShowConfirm => await ShowConfirmAsync(caller, Read<WaitingChangeInput>(input).ActionId, cancellationToken),
                ConnectorOwnTools.ChangeStatus => ConnectorResults.Status(await changes.GetAsync(caller.UserId, Read<WaitingChangeInput>(input).ActionId, cancellationToken)),
                ConnectorOwnTools.ConfirmChange => await ConfirmAsync(caller, Read<ConfirmChangeInput>(input), cancellationToken),
                ConnectorOwnTools.FindTools => await FindToolsAsync(caller, Read<FindToolsInput>(input).Words, cancellationToken),
                ConnectorOwnTools.RunReading => await RunFoundAsync(caller, ConnectorToolKind.Reading, Read<RunToolInput>(input), cancellationToken),
                ConnectorOwnTools.RunEveryday => await RunFoundAsync(caller, ConnectorToolKind.Everyday, Read<RunToolInput>(input), cancellationToken),
                ConnectorOwnTools.PrepareSensitive => await RunFoundAsync(caller, ConnectorToolKind.Sensitive, Read<RunToolInput>(input), cancellationToken),
                _ => await RunAsync(caller, name, input, null, cancellationToken),
            };
        }
        catch (ProtonToolInputException exception)
        {
            return ConnectorResults.Failed(exception.Message);
        }
        catch (NotFoundException exception)
        {
            return ConnectorResults.Failed(exception.Message);
        }
    }

    private async Task<ProtonToolSession> OpenAsync(ConnectorCaller caller, CancellationToken cancellationToken)
    {
        var origin = new ProtonOrigin(caller.ConnectionId, ConnectorApps.CodeOf(caller.App), Version);
        var session = await toolbox.OpenAsync(caller.Principal, caller.UserId, origin, cancellationToken);
        session.Context.Turn = ProtonTurnOrigin.Connector;
        return session;
    }

    /// <summary>The person's tools that make sense here, without the kinds of change switched off for Proton on this server.</summary>
    private IEnumerable<IProtonTool> Offered(ProtonToolSession session)
        => session.Tools.Where(t => ConnectorCatalog.IsOffered(t)
            && (t is not IProtonActionTool || (ProtonCoverage.FamilyOf(t.Name) is { } family && protonOptions.Value.Actions.IsOn(family))));

    /// <param name="only">The kind of tool a general one may run; null when the tool was called by its own name.</param>
    private async Task<CallToolResult> RunAsync(
        ConnectorCaller caller, string name, JsonObject input, ConnectorToolKind? only, CancellationToken cancellationToken)
    {
        var session = await OpenAsync(caller, cancellationToken);
        if (Offered(session).FirstOrDefault(t => t.Name == name) is not { } tool)
        {
            return ConnectorResults.Failed("There is no such tool, or this user isn't allowed to use it.");
        }

        var kind = ConnectorCatalog.KindOf(tool);
        if (only is not null && kind != only)
        {
            var what = kind switch
            {
                ConnectorToolKind.Reading => "a reading tool",
                ConnectorToolKind.Everyday => "an everyday change",
                _ => "a sensitive change",
            };
            return ConnectorResults.Failed($"{name} is {what}: run it as find_tools says.");
        }

        if (ConnectorCatalog.NotTaken(tool, input) is { } extra)
        {
            return ConnectorResults.Failed($"The tool takes no input called '{extra}'.");
        }

        if (ConnectorCatalog.CanAskFirst(tool))
        {
            input.Remove(ConnectorCatalog.AskFirst, out var asked);
            input["do_now"] = asked is null || asked.GetValueKind() != JsonValueKind.True;
        }

        datasets.Lend(session);
        var result = await session.RunAsync(name, JsonSerializer.SerializeToElement(input), cancellationToken);
        datasets.Keep(session);
        if (result.Status != ProtonToolStatus.Ok)
        {
            return ConnectorResults.Refused(result);
        }

        if (result.Pending is { } pending)
        {
            return kind == ConnectorToolKind.Sensitive
                ? await ShowConfirmAsync(caller, pending.Id, cancellationToken)
                : ConnectorResults.WaitsAfterAll(pending.Id);
        }

        return result.Decided is { } done
            ? ConnectorResults.Done(done.Message, done.Opens is { } opens ? links.To(opens) : null, session.Context.Heard)
            : ConnectorResults.Read(result, links);
    }

    /// <summary>The card, with the code its Confirm needs, unless this app confirms only in Hourline.</summary>
    private async Task<CallToolResult> ShowConfirmAsync(ConnectorCaller caller, Guid actionId, CancellationToken cancellationToken)
    {
        var change = await changes.GetAsync(caller.UserId, actionId, cancellationToken);
        return change.Status == ProtonActionStatus.Pending
            ? ConnectorResults.Waiting(change, AppOf(caller).ConfirmInChat ? keys.ConfirmCode(actionId, caller.UserId, caller.ConnectionId) : null)
            : ConnectorResults.Failed(change.Message ?? "This change isn't waiting any more.");
    }

    /// <summary>
    /// The card's buttons. Without the code, which only a card this connection was sent holds, nothing is confirmed, so an
    /// AI that finds this tool anyway can't answer for the person.
    /// </summary>
    private async Task<CallToolResult> ConfirmAsync(ConnectorCaller caller, ConfirmChangeInput input, CancellationToken cancellationToken)
    {
        var code = keys.ConfirmCode(input.ActionId, caller.UserId, caller.ConnectionId);
        if (!AppOf(caller).ConfirmInChat
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes(input.Code ?? string.Empty)))
        {
            return ConnectorResults.Failed("Only the user can answer this, on its card or in Hourline.");
        }

        return ConnectorResults.Status(await changes.DecideAsync(
            caller.Principal, caller.UserId, input.ActionId, input.Decision == ConnectorDecision.Confirm, cancellationToken));
    }

    private async Task<CallToolResult> RunFoundAsync(ConnectorCaller caller, ConnectorToolKind kind, RunToolInput asked, CancellationToken cancellationToken)
    {
        var input = asked.Input switch
        {
            { ValueKind: JsonValueKind.Object } given => JsonObject.Create(given)!,
            null or { ValueKind: JsonValueKind.Null } => [],
            _ => throw new ProtonToolInputException("input must be an object with what the tool takes."),
        };
        return await RunAsync(caller, asked.Name, input, kind, cancellationToken);
    }

    private async Task<CallToolResult> FindToolsAsync(ConnectorCaller caller, string words, CancellationToken cancellationToken)
    {
        var asked = words.Split([' ', ',', '_'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var found = Offered(await OpenAsync(caller, cancellationToken))
            .Select(tool => (Tool: tool, Score: asked.Sum(w => ScoreOf(tool, w))))
            .Where(t => t.Score > 0)
            .OrderByDescending(t => t.Score)
            .Take(MaxFound)
            .Select(t => new
            {
                name = t.Tool.Name,
                run_with = ConnectorCatalog.KindOf(t.Tool) switch
                {
                    ConnectorToolKind.Reading => ConnectorOwnTools.RunReading,
                    ConnectorToolKind.Everyday => ConnectorOwnTools.RunEveryday,
                    _ => ConnectorOwnTools.PrepareSensitive,
                },
                description = ConnectorCatalog.DescriptionOf(t.Tool),
                input = ConnectorCatalog.SchemaOf(t.Tool),
            })
            .ToList();
        return found.Count == 0
            ? ConnectorResults.Failed("No tool for that. Try other words, or give the user a link to where it is done in Hourline (get_link).")
            : ConnectorResults.Of(new { tools = found });

        // a word in a tool's name says more about it than one in its description
        static int ScoreOf(IProtonTool tool, string word)
            => tool.Name.Contains(word, StringComparison.OrdinalIgnoreCase) ? 3
                : tool.Description.Contains(word, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    /// <summary>
    /// A link to what Proton's open tools would open. They run as they are, so a record or a page this person can't open
    /// gives no link.
    /// </summary>
    private async Task<CallToolResult> GetLinkAsync(ConnectorCaller caller, GetLinkInput asked, CancellationToken cancellationToken)
    {
        var session = await OpenAsync(caller, cancellationToken);
        if (asked.List is { } list)
        {
            var lists = list switch
            {
                ConnectorLinkList.Records => OpenRecordTool.ToolName,
                ConnectorLinkList.Pages => OpenPageTool.ToolName,
                _ => OpenSurfaceTool.ToolName,
            };
            return session.Tools.FirstOrDefault(t => t.Name == lists) is { } tool
                ? ConnectorResults.Of(new { what_there_is = ConnectorCatalog.Reword(tool.Description) })
                : ConnectorResults.Failed("There is nothing to link to for this user.");
        }

        var ways = new (string Tool, object? Input)[]
        {
            (OpenRecordTool.ToolName, asked.Record), (OpenPageTool.ToolName, asked.Page), (OpenSurfaceTool.ToolName, asked.Form),
        }.Where(w => w.Input is not null).ToList();
        if (ways is not [var way])
        {
            throw new ProtonToolInputException("Give exactly one of record, page or form, or list to be told what there is.");
        }

        var result = await session.RunAsync(way.Tool, JsonSerializer.SerializeToElement(way.Input, way.Input!.GetType(), ProtonJson.Options), cancellationToken);
        return result switch
        {
            { Status: not ProtonToolStatus.Ok } => ConnectorResults.Refused(result),
            { UiCommand: { Navigates: true } opens } => ConnectorResults.Of(new { opens = opens.Label, link = links.To(opens) }),
            _ => ConnectorResults.Failed("There is no link to that."),
        };
    }

    /// <summary>What Proton is told with every question, for an app that asks once: who, where, when, and what the money figures mean.</summary>
    private async Task<CallToolResult> GetStartedAsync(ConnectorCaller caller, CancellationToken cancellationToken)
    {
        var access = (await OpenAsync(caller, cancellationToken)).Access;
        var now = clock.ToCompanyTime(clock.UtcNow);
        return ConnectorResults.Of(new
        {
            user = $"{caller.Principal.FindFirst(AuthClaimTypes.FirstName)?.Value} {caller.Principal.FindFirst(AuthClaimTypes.LastName)?.Value}".Trim(),
            role = access.Role.Replace('_', ' '),
            sees = access.VisibleDomains,
            today = now.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture),
            time_now = now.ToString("HH:mm", CultureInfo.InvariantCulture),
            time_zone = "The company's own: every day and time in Hourline is in it.",
            company_works_in = protonOptions.Value.Forecast.Country,
            company_facts = await companyFacts.NoteAsync(access, cancellationToken),
            money = access.Has(PermissionCodes.FinancialView) ? ConnectorCatalog.Reword(ProtonPrompts.MoneyFor(email.Value.ProductName)) : null,
        });
    }

    private ConnectorAppOptions AppOf(ConnectorCaller caller) => connectorOptions.Value.App(caller.App).Options;

    private static T Read<T>(JsonObject input)
    {
        try
        {
            return input.Deserialize<T>(ProtonJson.Options) ?? throw new ProtonToolInputException("The input is missing.");
        }
        catch (JsonException exception)
        {
            throw new ProtonToolInputException(ProtonJson.Problem(exception));
        }
    }
}
