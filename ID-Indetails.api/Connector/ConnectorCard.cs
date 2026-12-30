using System.Reflection;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace ID_Indetails.api.Connector;

/// <summary>
/// The card a sensitive change waits on inside the chat (docs/connector.md, "The Confirm card"): one page both apps draw,
/// which talks to nothing but the app around it.
/// </summary>
public static class ConnectorCard
{
    /// <summary>The page's own address. The apps keep a copy of it, so a new version takes a new one.</summary>
    public const string Uri = "ui://hourline/confirm-v1.html";

    public const string MimeType = "text/html;profile=mcp-app";

    /// <summary>
    /// Where the card finds its confirm code: in the part of a result that is for the card and not for the AI. A second
    /// lock beside the confirm tool being hidden from the AI.
    /// </summary>
    public const string CodeKey = "hourline/confirm";

    private static readonly string Html = Asset("card.html");

    public static Resource Resource { get; } = new() { Uri = Uri, Name = "confirm-card", Title = "Confirm a change", MimeType = MimeType };

    public static TextResourceContents Page() => new()
    {
        Uri = Uri,
        MimeType = MimeType,
        Text = Html,
        Meta = new JsonObject { ["ui"] = new JsonObject { ["prefersBorder"] = false } },
    };

    /// <summary>On a tool whose result the card draws.</summary>
    public static JsonObject ShownBy() => new() { ["ui"] = new JsonObject { ["resourceUri"] = Uri } };

    /// <summary>On a tool only the card may call: the apps don't show it to their AI.</summary>
    public static JsonObject OnlyForTheCard() => new() { ["ui"] = new JsonObject { ["visibility"] = new JsonArray("app") } };

    /// <summary>A file from Connector/Assets, compiled into the assembly.</summary>
    public static string Asset(string file)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"ID_Indetails.api.Connector.{file}")
            ?? throw new InvalidOperationException($"Connector asset {file} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
