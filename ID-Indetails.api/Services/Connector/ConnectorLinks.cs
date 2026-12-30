using System.Text.Json;
using System.Text.Json.Serialization;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Proton.Ui;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Connector;

/// <summary>
/// The links the connector gives in place of moving the person's screen. One holds a page's name and ids and nothing
/// else, and the web app opens it as it opens what Proton opens, for whoever is signed in there.
/// </summary>
public sealed class ConnectorLinks(IOptions<FrontendOptions> frontend)
{
    // as the API writes a ProtonUiCommand, so the web app reads the link back into one
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    /// <summary>The link to one record.</summary>
    public string To(ProtonRef record) => To(ProtonUiCommand.Open(record));

    /// <summary>The link that opens what Proton would open. Its label, and anything it would fill in, stay out.</summary>
    public string To(ProtonUiCommand command)
    {
        var plain = command with { Label = string.Empty, Fill = null, Theme = null, Sounds = null, Spot = null, Row = null };
        var parts = JsonSerializer.SerializeToElement(plain, Json).EnumerateObject()
            .Where(p => p.Name != "label")
            .Select(p => KeyValuePair.Create(p.Name, (string?)p.Value.ToString()));
        return frontend.Value.OpenUrl(QueryHelpers.AddQueryString(string.Empty, parts).TrimStart('?'));
    }

    /// <summary>The page in Hourline with the same card, for when the chat can't show it.</summary>
    public string ToChange(Guid actionId) => frontend.Value.ConnectorChangeUrl(actionId);
}
