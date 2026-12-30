using System.Text.Json;
using System.Text.Json.Nodes;
using ID_Indetails.api.Proton.Actions;
using ID_Indetails.api.Proton.Tools;
using ModelContextProtocol.Protocol;

namespace ID_Indetails.api.Connector;

/// <summary>How a tool behaves from Claude or ChatGPT. Proton's own rules decide it, so there is no second list.</summary>
public enum ConnectorToolKind
{
    /// <summary>Changes nothing.</summary>
    Reading,

    /// <summary>Done straight away, as Proton does it with no card (<see cref="ProtonCoverage.MayRunWithoutCard"/>).</summary>
    Everyday,

    /// <summary>Waits until the person presses Confirm.</summary>
    Sensitive,
}

/// <summary>Which of Proton's tools Claude and ChatGPT are offered, and how each reads there.</summary>
public static class ConnectorCatalog
{
    /// <summary>The input an everyday change takes here in place of Proton's do_now: the card is the exception, not the default.</summary>
    public const string AskFirst = "ask_first";

    /// <summary>
    /// Proton's tools that only make sense beside its panel: they move its screen (get_link stands in for them), draw in
    /// its answer, answer its cards, keep its memory and follow-ups, or run only inside a "Plan with Proton" run.
    /// </summary>
    public static readonly IReadOnlySet<string> LeftOut = new HashSet<string>(StringComparer.Ordinal)
    {
        OpenPageTool.ToolName, OpenRecordTool.ToolName, OpenSurfaceTool.ToolName, "show_spot", "fill_form",
        "offer_choices", "suggest_replies", "present_data", "set_preference", "refresh_page", "confirm_action", "cancel_action",
        "save_to_memory", "forget_from_memory",
        "keep_follow_up", "change_follow_up", "close_follow_up", "list_follow_ups", "cancel_scheduled_change",
        "make_social_media",
    };

    /// <summary>The tools on the short list, for an app that loads every tool into every chat. The rest are found by words.</summary>
    public static readonly IReadOnlySet<string> MostUsed = new HashSet<string>(StringComparer.Ordinal)
    {
        "find", "calculate", "add_up", "get_attention", "get_my_notifications", "read_handed_out_work", "who_is_away",
        "list_projects", "get_project", "get_project_work", "get_project_requirements", "review_project", "get_project_financial_summary",
        "list_clients", "get_client", "list_people", "get_person", "list_my_work", "list_work_entries", "list_meetings",
        "get_site_summary", "list_boqs", "list_site_expenses", "list_site_logs",
        "get_company_overview", "get_domain_finance", "get_money_by_month", "get_billing_overview", "list_invoices", "list_payments", "read_pipeline",
        "propose_add_requirement", "propose_update_requirement", "propose_set_requirement_done", "propose_log_work",
        "propose_schedule_meeting", "propose_meeting_notes", "propose_update_project",
        "propose_send_message", "propose_record_payment", "propose_add_expense", "propose_add_site_expenses", "propose_create_invoice",
    };

    // Proton's words for its own panel, as they read in another app's chat. The longer ones come first.
    private static readonly (string Proton, string Here)[] Wording =
    [
        ("for add_up and present_data", "for add_up"),
        ("let the user pick with offer_choices", "ask the user which one they mean"),
        ("open_page notifications with notification_id opens what one is about, as clicking it would.",
            "For a link to what one is about, call get_link with page notifications and its notification_id."),
        ("To be shown the page (\"show me the work I handed out\"), open_page handed_out instead.",
            "For a link to the page itself, call get_link with page handed_out."),
        ("open talent_applicants for that", "give the user a link to the talent_applicants page for that (get_link)"),
        ("open the chat for the user instead", "give the user a link to the chat instead (get_link)"),
        ("open the company settings for", "give the user a link to the company settings for"),
        ("open their profile for", "give them a link to their profile for"),
        // over the longest description ChatGPT takes
        ("Read the project first (get_social_material for a website project) and look at its pictures when you can.",
            "Read the project (get_social_material) and look at its pictures first."),
        ("open_record", "get_link with record"),
        ("open_page", "get_link with page"),
        ("open_surface", "get_link with form"),
    ];

    private static readonly string[] CardWords =
    [
        " Nothing changes until the user confirms the card.",
        " Nothing changes until they confirm the card.",
        " Nothing is logged until they confirm the card.",
        " Nothing is saved until the user confirms the card.",
        "; nothing is asked until the user confirms the card",
    ];

    // where the change opens afterwards, and doing it later, are Proton's; whether it waits is asked the other way round
    private static readonly string[] ProtonsInputs = ["open_after", "stay_words", "do_now", "run_at"];

    public static bool IsOffered(IProtonTool tool) => !LeftOut.Contains(tool.Name);

    /// <summary>
    /// An input of Proton's own that a change was sent anyway; null when there is none. It is refused, never dropped: a
    /// card here says nothing of a later time, so a person could confirm one without knowing.
    /// </summary>
    public static string? NotTaken(IProtonTool tool, JsonObject input)
        => tool is IProtonActionTool ? ProtonsInputs.FirstOrDefault(input.ContainsKey) : null;

    public static ConnectorToolKind KindOf(IProtonTool tool) => tool switch
    {
        not IProtonActionTool => ConnectorToolKind.Reading,
        IProtonActionTool { RunsAtOnce: true } => ConnectorToolKind.Everyday,
        _ => ProtonCoverage.MayRunWithoutCard(tool.Name) ? ConnectorToolKind.Everyday : ConnectorToolKind.Sensitive,
    };

    /// <summary>Whether the AI may ask for a Confirm on it: every everyday change but the ones Proton always does at once.</summary>
    public static bool CanAskFirst(IProtonTool tool) => tool is IProtonActionTool { RunsAtOnce: false } && KindOf(tool) == ConnectorToolKind.Everyday;

    public static Tool Describe(IProtonTool tool)
    {
        var kind = KindOf(tool);
        var described = new Tool
        {
            Name = tool.Name,
            Title = TitleOf(tool.Name),
            Description = DescriptionOf(tool),
            InputSchema = JsonSerializer.SerializeToElement(SchemaOf(tool)),
            Annotations = Hints(kind),
        };
        if (kind == ConnectorToolKind.Sensitive)
        {
            described.Meta = ConnectorCard.ShownBy();
        }

        return described;
    }

    /// <summary>What the apps are told of a tool: honest about what changes something, since our own Confirm doesn't rest on it.</summary>
    public static ToolAnnotations Hints(ConnectorToolKind kind) => new()
    {
        ReadOnlyHint = kind == ConnectorToolKind.Reading,
        // a sensitive tool only prepares: the change itself is the card's confirm_change
        DestructiveHint = false,
        OpenWorldHint = false,
    };

    public static string DescriptionOf(IProtonTool tool)
    {
        var text = Reword(tool.Description);
        switch (KindOf(tool))
        {
            case ConnectorToolKind.Everyday:
                text = CardWords.Aggregate(text, (t, words) => t.Replace(words, string.Empty, StringComparison.Ordinal));
                // "Propose adding a requirement…": here it is done, not proposed
                return CanAskFirst(tool) ? $"{Capital(text, "Propose ")} Done at once, with nothing to confirm, unless {AskFirst} is true." : text;
            case ConnectorToolKind.Sensitive:
                return CardWords.Any(words => text.Contains(words, StringComparison.Ordinal))
                    ? text
                    : $"{text} Nothing changes until the user presses Confirm on the card.";
            default:
                return text;
        }
    }

    public static JsonObject SchemaOf(IProtonTool tool)
    {
        var schema = tool.InputSchema;
        if (schema["properties"] is JsonObject properties && tool is IProtonActionTool)
        {
            foreach (var name in ProtonsInputs)
            {
                properties.Remove(name);
            }

            if (CanAskFirst(tool))
            {
                properties[AskFirst] = new JsonObject
                {
                    ["type"] = new JsonArray("boolean", "null"),
                    ["description"] = "true when you had to guess any part of it, or when it reaches a client, someone's inbox or many "
                        + "records: it then waits for the user's Confirm. Leave out when they plainly asked for exactly this.",
                };
            }
        }

        RewordDescriptions(schema);
        return schema;
    }

    /// <summary>Text written for Proton's panel, as it reads in another app's chat.</summary>
    public static string Reword(string text)
        => Wording.Aggregate(text, (t, words) => t.Replace(words.Proton, words.Here, StringComparison.Ordinal));

    /// <summary>"propose_add_requirement" as a person reads it in the app: "Add requirement".</summary>
    public static string TitleOf(string name)
        => Capital(name.Replace("propose_", string.Empty, StringComparison.Ordinal).Replace('_', ' '), string.Empty);

    private static string Capital(string text, string without)
    {
        var rest = text.StartsWith(without, StringComparison.Ordinal) ? text[without.Length..] : text;
        return char.ToUpperInvariant(rest[0]) + rest[1..];
    }

    private static void RewordDescriptions(JsonNode? node)
    {
        if (node is JsonArray array)
        {
            foreach (var each in array)
            {
                RewordDescriptions(each);
            }
        }
        else if (node is JsonObject schema)
        {
            if (schema["description"] is JsonValue value && value.TryGetValue<string>(out var text))
            {
                schema["description"] = Reword(text);
            }

            foreach (var (_, child) in schema)
            {
                RewordDescriptions(child);
            }
        }
    }
}
