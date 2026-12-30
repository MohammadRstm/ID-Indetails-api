using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using ID_Indetails.api.Proton.Tools;
using ModelContextProtocol.Protocol;

namespace ID_Indetails.api.Connector;

public enum ConnectorLinkList
{
    Records,
    Pages,
    Forms,
}

public sealed record GetLinkInput
{
    [Description("One record: a project, a client, an invoice, a meeting and so on.")]
    public OpenRecordInput? Record { get; init; }

    [Description("A page: a list, an overview, a report.")]
    public OpenPageInput? Page { get; init; }

    [Description("A form or a window the user fills in themselves.")]
    public OpenSurfaceInput? Form { get; init; }

    [Description("In place of the others: to be told every record, page or form there is a link to, and what each needs.")]
    public ConnectorLinkList? List { get; init; }
}

public sealed record WaitingChangeInput
{
    [Description("The action_id a result gave you.")]
    public required Guid ActionId { get; init; }
}

public enum ConnectorDecision
{
    Confirm,
    Cancel,
}

public sealed record ConfirmChangeInput
{
    public required Guid ActionId { get; init; }

    public string? Code { get; init; }

    public required ConnectorDecision Decision { get; init; }
}

public sealed record FindToolsInput
{
    [Description("A few words for what is needed, in English: \"invoice email\", \"time off\", \"site labour\".")]
    public required string Words { get; init; }
}

public sealed record RunToolInput
{
    [Description("The tool's name, from find_tools.")]
    public required string Name { get; init; }

    [Description("What that tool takes, as find_tools described it.")]
    public JsonElement? Input { get; init; }
}

/// <summary>The connector's own tools, beside Proton's.</summary>
public static class ConnectorOwnTools
{
    public const string GetStarted = "get_started";
    public const string GetLink = "get_link";
    public const string ShowConfirm = "show_confirm";
    public const string ChangeStatus = "change_status";
    public const string ConfirmChange = "confirm_change";
    public const string FindTools = "find_tools";
    public const string RunReading = "run_reading_tool";
    public const string RunEveryday = "run_everyday_change";
    public const string PrepareSensitive = "prepare_sensitive_change";

    /// <summary>Offered with every list.</summary>
    public static readonly IReadOnlyList<Tool> Always =
    [
        Define(GetStarted, "Get started",
            "Call this once at the start of a chat, before anything else here. It says who the user is and which businesses they see, the "
            + "company's date and time, the company's standing facts, and what each money figure means.",
            new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(), ["additionalProperties"] = false }, ConnectorToolKind.Reading),
        Define(GetLink, "Get a link",
            "A link that opens a record, a page or a form in Hourline, for the user to press: use it when they ask to open, see or go to something, and for "
            + "work only a person does there (pay, uploads, publishing). Give exactly one of record, page or form, or list to be told what there is.",
            LinkSchema(), ConnectorToolKind.Reading),
        Define(ShowConfirm, "Show the change to confirm",
            "Shows the card of a change that waits for the user's Confirm. Call it only when a result tells you to.",
            ProtonJson.SchemaOf(typeof(WaitingChangeInput)), ConnectorToolKind.Reading, ConnectorCard.ShownBy()),
        Define(ChangeStatus, "Change status", "What became of a change. For the card.",
            ProtonJson.SchemaOf(typeof(WaitingChangeInput)), ConnectorToolKind.Reading, ConnectorCard.OnlyForTheCard()),
        ConfirmTool(),
    ];

    /// <summary>Offered with the short list: how the rest of the tools are reached.</summary>
    public static readonly IReadOnlyList<Tool> WithShortList =
    [
        Define(FindTools, "Find a tool",
            "Finds more of Hourline's tools by words, with what each takes. Use it when no listed tool fits, before saying something can't be done.",
            ProtonJson.SchemaOf(typeof(FindToolsInput)), ConnectorToolKind.Reading),
        Define(RunReading, "Run a reading tool", "Runs a reading tool that find_tools found.", RunSchema(), ConnectorToolKind.Reading),
        Define(RunEveryday, "Make an everyday change",
            "Runs an everyday change that find_tools found: done at once, unless its ask_first is true.", RunSchema(), ConnectorToolKind.Everyday),
        Define(PrepareSensitive, "Prepare a sensitive change",
            "Prepares a sensitive change with a tool that find_tools found. Nothing changes until the user presses Confirm on the card.",
            RunSchema(), ConnectorToolKind.Sensitive, ConnectorCard.ShownBy()),
    ];

    private static Tool Define(string name, string title, string description, JsonObject schema, ConnectorToolKind kind, JsonObject? meta = null) => new()
    {
        Name = name,
        Title = title,
        Description = description,
        InputSchema = JsonSerializer.SerializeToElement(schema),
        Annotations = ConnectorCatalog.Hints(kind),
        Meta = meta,
    };

    private static Tool ConfirmTool()
    {
        var tool = Define(ConfirmChange, "Confirm the change", "Carries out or drops a waiting change. For the card's buttons.",
            ProtonJson.SchemaOf(typeof(ConfirmChangeInput)), ConnectorToolKind.Sensitive, ConnectorCard.OnlyForTheCard());
        tool.Annotations!.DestructiveHint = true;
        return tool;
    }

    /// <summary>Proton's own three ways to open something, without the parts of a page only its screen scrolls to.</summary>
    private static JsonObject LinkSchema()
    {
        var schema = ProtonJson.SchemaOf(typeof(GetLinkInput));
        foreach (var (_, way) in schema["properties"]!.AsObject())
        {
            if (way?["properties"] is JsonObject inputs)
            {
                inputs.Remove("spot");
                inputs.Remove("row_id");
            }
        }

        return schema;
    }

    private static JsonObject RunSchema()
    {
        var schema = ProtonJson.SchemaOf(typeof(RunToolInput));
        schema["properties"]!["input"] = new JsonObject { ["type"] = "object", ["description"] = "What that tool takes, as find_tools described it." };
        schema["required"] = new JsonArray("name", "input");
        return schema;
    }
}
