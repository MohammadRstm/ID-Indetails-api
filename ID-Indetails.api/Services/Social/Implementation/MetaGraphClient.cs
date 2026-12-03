using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Calls Meta's Graph API with the server's access token. The token travels in the Authorization header and every call
/// carries an <c>appsecret_proof</c>, so a leaked token alone is refused by Meta once the app requires the proof. Only
/// the status and Meta's own error are logged, never a token, a secret or an address with one in it.
/// </summary>
public sealed class MetaGraphClient(HttpClient http, IOptions<MetaOptions> options, ILogger<MetaGraphClient> logger) : IMetaClient
{
    private const string Host = "https://graph.facebook.com";

    /// <summary>Meta's codes for "too many calls": the app's, the user's, the Page's and a custom limit.</summary>
    private static readonly int[] LimitCodes = [4, 17, 32, 613];

    private MetaOptions Settings => options.Value;

    public async Task<MetaToken> InspectTokenAsync(CancellationToken cancellationToken = default)
    {
        // asked as the app itself, which may inspect any token made for it
        using var json = await GetAsync(
            $"debug_token?input_token={Uri.EscapeDataString(Settings.AccessToken)}", $"{Settings.AppId}|{Settings.AppSecret}", cancellationToken);
        if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            return new MetaToken(false, [], null);
        }

        var valid = data.TryGetProperty("is_valid", out var isValid) && isValid.ValueKind == JsonValueKind.True;
        var scopes = data.TryGetProperty("scopes", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()!).ToList()
            : [];
        // 0 means it never expires
        var expires = data.TryGetProperty("expires_at", out var at) && at.TryGetInt64(out var seconds) && seconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : (DateTime?)null;
        return new MetaToken(valid, scopes, expires);
    }

    public async Task<MetaPage> GetPageAsync(CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync(
            $"{Settings.PageId}?fields=id,name,access_token,instagram_business_account{{id,username}}&appsecret_proof={Proof()}",
            Settings.AccessToken,
            cancellationToken);
        var root = json.RootElement;
        var instagram = root.TryGetProperty("instagram_business_account", out var linked) && Text(linked, "id") is { } instagramId
            ? new MetaInstagramAccount(instagramId, Text(linked, "username"))
            : null;
        // the Page's own token is only asked for to learn that it can be had; it is never kept
        return new MetaPage(Text(root, "id") ?? Settings.PageId, Text(root, "name") ?? "Facebook Page", Text(root, "access_token") is not null, instagram);
    }

    public async Task<MetaQuota> GetInstagramQuotaAsync(string instagramAccountId, CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync(
            $"{Uri.EscapeDataString(instagramAccountId)}/content_publishing_limit?fields=quota_usage,config&appsecret_proof={Proof()}",
            Settings.AccessToken,
            cancellationToken);
        var first = json.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0
            ? data[0]
            : default;
        var used = first.ValueKind == JsonValueKind.Object && first.TryGetProperty("quota_usage", out var usage) && usage.TryGetInt32(out var u) ? u : 0;
        var total = first.ValueKind == JsonValueKind.Object && first.TryGetProperty("config", out var config)
            && config.TryGetProperty("quota_total", out var quota) && quota.TryGetInt32(out var t) ? t : 0;
        return new MetaQuota(used, total);
    }

    /// <summary>HMAC-SHA256 of the access token under the app secret, as Meta's "app secret proof" asks.</summary>
    private string Proof()
        => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Settings.AppSecret), Encoding.UTF8.GetBytes(Settings.AccessToken)));

    private async Task<JsonDocument> GetAsync(string pathAndQuery, string bearer, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{Host}/{Settings.GraphVersion}/{pathAndQuery}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            using var response = await http.SendAsync(request, cancellationToken);
            var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return json;
            }

            using (json)
            {
                throw Refused((int)response.StatusCode, json.RootElement);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Meta couldn't be reached or gave an answer that isn't JSON: {Reason}.", exception.GetType().Name);
            throw new ServiceUnavailableException(ErrorCodes.SocialUnavailable, SocialRules.UnavailableMessage, exception);
        }
    }

    /// <summary>A failing or limiting Meta is "unavailable"; anything else is a refusal for the caller to explain.</summary>
    private Exception Refused(int status, JsonElement body)
    {
        var error = body.ValueKind == JsonValueKind.Object && body.TryGetProperty("error", out var found) ? found : default;
        var code = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var number) && number.TryGetInt32(out var value) ? value : (int?)null;
        var message = Text(error, "message") ?? "No message.";
        logger.LogWarning(
            "Meta answered {Status} (code {Code}, type {Type}, trace {Trace}): {Message}",
            status, code, Text(error, "type"), Text(error, "fbtrace_id"), message);
        return status >= 500 || status == 429 || (code is { } known && LimitCodes.Contains(known))
            ? new ServiceUnavailableException(ErrorCodes.SocialUnavailable, SocialRules.UnavailableMessage)
            : new MetaRefusedException(status, code, message);
    }

    private static string? Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
