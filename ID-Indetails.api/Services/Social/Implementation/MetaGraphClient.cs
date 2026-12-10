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
public sealed partial class MetaGraphClient(HttpClient http, IOptions<MetaOptions> options, ILogger<MetaGraphClient> logger) : IMetaClient
{
    private const string Host = "https://graph.facebook.com";

    /// <summary>Where Facebook takes a video's file. Written here, never read from an answer: the Page's token is sent to it.</summary>
    private const string UploadHost = "https://rupload.facebook.com";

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

    public async Task<string> GetPageTokenAsync(CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync($"{Settings.PageId}?fields=access_token&appsecret_proof={Proof()}", Settings.AccessToken, cancellationToken);
        return Text(json.RootElement, "access_token")
            ?? throw new MetaRefusedException(403, null, "The Page's own access token wasn't returned: the token's user can't create content on the Page.");
    }

    public async Task<MetaPagePhoto> AddPagePhotoAsync(string pageToken, MetaPagePhotoRequest request, CancellationToken cancellationToken = default)
    {
        var form = new Dictionary<string, string?>
        {
            ["url"] = request.Url,
            ["caption"] = request.Caption,
            ["alt_text_custom"] = request.AltText,
            ["published"] = request.Published ? "true" : "false",
            // held for a day, then dropped by Meta if nothing used it
            ["temporary"] = request.Published ? null : "true",
        };
        using var json = await PostAsync($"{Settings.PageId}/photos", pageToken, form, cancellationToken);
        return new MetaPagePhoto(Required(json.RootElement, "id"), Text(json.RootElement, "post_id"));
    }

    public async Task<string> AddPagePostAsync(string pageToken, string message, IReadOnlyList<string> photoIds, CancellationToken cancellationToken = default)
    {
        var form = new Dictionary<string, string?> { ["message"] = message.Length == 0 ? null : message };
        for (var i = 0; i < photoIds.Count; i++)
        {
            form[$"attached_media[{i}]"] = JsonSerializer.Serialize(new Dictionary<string, string> { ["media_fbid"] = photoIds[i] });
        }

        using var json = await PostAsync($"{Settings.PageId}/feed", pageToken, form, cancellationToken);
        return Required(json.RootElement, "id");
    }

    public async Task<string> AddPagePhotoStoryAsync(string pageToken, string photoId, CancellationToken cancellationToken = default)
    {
        using var json = await PostAsync(
            $"{Settings.PageId}/photo_stories", pageToken, new Dictionary<string, string?> { ["photo_id"] = photoId }, cancellationToken);
        return Required(json.RootElement, "post_id");
    }

    public async Task<string?> GetPagePostLinkAsync(string pageToken, string postId, CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync($"{Uri.EscapeDataString(postId)}?fields=permalink_url&appsecret_proof={Proof(pageToken)}", pageToken, cancellationToken);
        return Text(json.RootElement, "permalink_url");
    }

    public async Task<string> StartPageVideoAsync(string pageToken, bool story, CancellationToken cancellationToken = default)
    {
        using var json = await PostAsync(
            $"{Settings.PageId}/{VideoEdge(story)}", pageToken, new Dictionary<string, string?> { ["upload_phase"] = "start" }, cancellationToken);
        return Required(json.RootElement, "video_id");
    }

    public async Task UploadPageVideoAsync(string pageToken, string videoId, string fileUrl, CancellationToken cancellationToken = default)
    {
        using var json = await SendAsync(
            () =>
            {
                var request = new HttpRequestMessage(HttpMethod.Post, $"{UploadHost}/video-upload/{Settings.GraphVersion}/{Uri.EscapeDataString(videoId)}");
                request.Headers.TryAddWithoutValidation("file_url", fileUrl);
                return request;
            },
            pageToken,
            cancellationToken,
            scheme: "OAuth",
            timeout: TimeSpan.FromSeconds(Settings.UploadTimeoutSeconds));
        if (!json.RootElement.TryGetProperty("success", out var taken) || taken.ValueKind != JsonValueKind.True)
        {
            throw new MetaRefusedException(200, null, "Facebook didn't take the video's file.");
        }
    }

    public async Task<string> FinishPageVideoAsync(string pageToken, string videoId, bool story, string? description, CancellationToken cancellationToken = default)
    {
        var form = new Dictionary<string, string?>
        {
            ["upload_phase"] = "finish",
            ["video_id"] = videoId,
            ["video_state"] = story ? null : "PUBLISHED",
            ["description"] = story || string.IsNullOrEmpty(description) ? null : description,
        };
        using var json = await PostAsync($"{Settings.PageId}/{VideoEdge(story)}", pageToken, form, cancellationToken);
        return Text(json.RootElement, "post_id") ?? videoId;
    }

    public async Task<string?> GetPageVideoLinkAsync(string pageToken, string videoId, CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync($"{Uri.EscapeDataString(videoId)}?fields=permalink_url&appsecret_proof={Proof(pageToken)}", pageToken, cancellationToken);
        // Facebook gives a video's address without its host
        return Text(json.RootElement, "permalink_url") is { } link ? link.StartsWith('/') ? "https://www.facebook.com" + link : link : null;
    }

    private static string VideoEdge(bool story) => story ? "video_stories" : "video_reels";

    public async Task<string> AddInstagramContainerAsync(string instagramAccountId, MetaContainerRequest request, CancellationToken cancellationToken = default)
    {
        var form = new Dictionary<string, string?>
        {
            ["image_url"] = request.ImageUrl,
            ["video_url"] = request.VideoUrl,
            ["caption"] = string.IsNullOrEmpty(request.Caption) ? null : request.Caption,
            ["alt_text"] = request.AltText,
            ["is_carousel_item"] = request.CarouselItem ? "true" : null,
            ["media_type"] = request.Reel ? "REELS" : request.Story ? "STORIES" : request.Children is null ? null : "CAROUSEL",
            ["children"] = request.Children is null ? null : string.Join(',', request.Children),
            ["thumb_offset"] = request.ThumbOffsetMs?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            // a reel also shows among the account's posts, as one made in the app does
            ["share_to_feed"] = request.Reel ? "true" : null,
        };
        using var json = await PostAsync($"{Uri.EscapeDataString(instagramAccountId)}/media", Settings.AccessToken, form, cancellationToken);
        return Required(json.RootElement, "id");
    }

    public async Task<string> GetInstagramContainerStatusAsync(string containerId, CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync($"{Uri.EscapeDataString(containerId)}?fields=status_code&appsecret_proof={Proof()}", Settings.AccessToken, cancellationToken);
        return Text(json.RootElement, "status_code") ?? "ERROR";
    }

    public async Task<string> PublishInstagramContainerAsync(string instagramAccountId, string containerId, CancellationToken cancellationToken = default)
    {
        using var json = await PostAsync(
            $"{Uri.EscapeDataString(instagramAccountId)}/media_publish", Settings.AccessToken,
            new Dictionary<string, string?> { ["creation_id"] = containerId }, cancellationToken);
        return Required(json.RootElement, "id");
    }

    public async Task<string?> GetInstagramMediaLinkAsync(string mediaId, CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync($"{Uri.EscapeDataString(mediaId)}?fields=permalink&appsecret_proof={Proof()}", Settings.AccessToken, cancellationToken);
        return Text(json.RootElement, "permalink");
    }

    public async Task<MetaPostFigures> GetPagePostFiguresAsync(string pageToken, string postId, CancellationToken cancellationToken = default)
    {
        var id = Uri.EscapeDataString(postId);
        var proof = Proof(pageToken);
        using var json = await GetAsync(
            $"{id}?fields=shares,comments.summary(true).limit(0),reactions.summary(true).limit(0)&appsecret_proof={proof}", pageToken, cancellationToken);
        var insights = await InsightsAsync($"{id}/insights?metric=post_impressions_unique,post_media_view&appsecret_proof={proof}", pageToken, cancellationToken);
        return new MetaPostFigures(
            Of(insights, "post_impressions_unique"), Of(insights, "post_media_view"),
            Number(json.RootElement, "reactions", "summary", "total_count"), Number(json.RootElement, "comments", "summary", "total_count"),
            Number(json.RootElement, "shares", "count"), null);
    }

    public async Task<MetaPostFigures> GetInstagramMediaFiguresAsync(string mediaId, bool story, CancellationToken cancellationToken = default)
    {
        var id = Uri.EscapeDataString(mediaId);
        using var json = await GetAsync($"{id}?fields=like_count,comments_count&appsecret_proof={Proof()}", Settings.AccessToken, cancellationToken);
        var insights = await InsightsAsync(
            $"{id}/insights?metric={(story ? "reach,views" : "reach,views,saved,shares")}&appsecret_proof={Proof()}", Settings.AccessToken, cancellationToken);
        return new MetaPostFigures(
            Of(insights, "reach"), Of(insights, "views"), Number(json.RootElement, "like_count"), Number(json.RootElement, "comments_count"),
            Of(insights, "shares"), Of(insights, "saved"));
    }

    public async Task<MetaAccountFigures> GetPageFiguresAsync(string pageToken, CancellationToken cancellationToken = default)
    {
        var proof = Proof(pageToken);
        using var json = await GetAsync($"{Settings.PageId}?fields=followers_count,fan_count&appsecret_proof={proof}", pageToken, cancellationToken);
        var insights = await InsightsAsync($"{Settings.PageId}/insights?metric=page_impressions_unique&period=day&appsecret_proof={proof}", pageToken, cancellationToken);
        return new MetaAccountFigures(
            Number(json.RootElement, "followers_count") ?? Number(json.RootElement, "fan_count"), Of(insights, "page_impressions_unique"), null);
    }

    public async Task<MetaAccountFigures> GetInstagramAccountFiguresAsync(string instagramAccountId, CancellationToken cancellationToken = default)
    {
        var id = Uri.EscapeDataString(instagramAccountId);
        using var json = await GetAsync($"{id}?fields=followers_count&appsecret_proof={Proof()}", Settings.AccessToken, cancellationToken);
        var insights = await InsightsAsync($"{id}/insights?metric=reach&period=day&appsecret_proof={Proof()}", Settings.AccessToken, cancellationToken);
        return new MetaAccountFigures(Number(json.RootElement, "followers_count"), Of(insights, "reach"), null);
    }

    /// <summary>
    /// The figures of an insights answer, by metric: each metric's total, or its latest value. Meta renames and retires
    /// metrics between versions, so a refusal here means "no such figure", not a failure: what else was read still counts.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, long>> InsightsAsync(string pathAndQuery, string bearer, CancellationToken cancellationToken)
    {
        var figures = new Dictionary<string, long>(StringComparer.Ordinal);
        try
        {
            using var json = await GetAsync(pathAndQuery, bearer, cancellationToken);
            if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                return figures;
            }

            foreach (var metric in data.EnumerateArray())
            {
                var value = Number(metric, "total_value", "value")
                    ?? (metric.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array && values.GetArrayLength() > 0
                        ? Number(values[values.GetArrayLength() - 1], "value")
                        : null);
                if (Text(metric, "name") is { } name && value is { } known)
                {
                    figures[name] = known;
                }
            }
        }
        catch (MetaRefusedException refused)
        {
            logger.LogInformation("Meta gave no insights ({Status}, code {Code}).", refused.Status, refused.Code);
        }

        return figures;
    }

    private static long? Of(IReadOnlyDictionary<string, long> figures, string metric) => figures.TryGetValue(metric, out var value) ? value : null;

    /// <summary>A whole number at the end of a path of properties; null when any step is missing or it isn't one.</summary>
    private static long? Number(JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return null;
            }
        }

        return element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var number) ? number : null;
    }

    /// <summary>HMAC-SHA256 of an access token under the app secret, as Meta's "app secret proof" asks: the configured token's unless another is given.</summary>
    private string Proof(string? token = null)
        => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Settings.AppSecret), Encoding.UTF8.GetBytes(token ?? Settings.AccessToken)));

    private static string Required(JsonElement answer, string name)
        => Text(answer, name) ?? throw new MetaRefusedException(200, null, $"Meta's answer had no {name}.");

    private Task<JsonDocument> GetAsync(string pathAndQuery, string bearer, CancellationToken cancellationToken)
        => SendAsync(() => new HttpRequestMessage(HttpMethod.Get, $"{Host}/{Settings.GraphVersion}/{pathAndQuery}"), bearer, cancellationToken);

    /// <summary>A form post made with <paramref name="token"/>; fields left null aren't sent.</summary>
    private Task<JsonDocument> PostAsync(string path, string token, IReadOnlyDictionary<string, string?> form, CancellationToken cancellationToken)
        => SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, $"{Host}/{Settings.GraphVersion}/{path}")
            {
                Content = new FormUrlEncodedContent(form
                    .Where(field => field.Value is not null)
                    .Select(field => new KeyValuePair<string, string>(field.Key, field.Value!))
                    .Append(new("appsecret_proof", Proof(token)))),
            },
            token,
            cancellationToken);

    /// <summary>One call, held to <paramref name="timeout"/> (the usual limit unless one is given: handing over a video takes longer).</summary>
    private async Task<JsonDocument> SendAsync(
        Func<HttpRequestMessage> build, string bearer, CancellationToken cancellationToken, string scheme = "Bearer", TimeSpan? timeout = null)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout ?? TimeSpan.FromSeconds(Settings.TimeoutSeconds));
        try
        {
            using var request = build();
            request.Headers.Authorization = new AuthenticationHeaderValue(scheme, bearer);
            using var response = await http.SendAsync(request, limit.Token);
            var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(limit.Token), cancellationToken: limit.Token);
            if (response.IsSuccessStatusCode)
            {
                return json;
            }

            using (json)
            {
                throw Refused((int)response.StatusCode, json.RootElement);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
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
            : new MetaRefusedException(status, code, message, Text(error, "error_user_msg"));
    }

    private static string? Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
