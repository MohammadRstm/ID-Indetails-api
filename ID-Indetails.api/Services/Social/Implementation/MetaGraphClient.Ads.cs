using System.Globalization;
using System.Text.Json;
using ID_Indetails.api.Business.Social;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Meta's Marketing API: the ad account's campaigns and figures, boosts made paused step by step, and the Page's
/// instant forms and leads. Ad calls are made with the server's token, as the Instagram calls are; leads with the Page's.
/// Budgets cross as Meta's cents of the account's currency. The field names follow Meta's docs for v27; they are
/// checked against a real ad account before the first real boost (docs/social-media.md, "Ads").
/// </summary>
public sealed partial class MetaGraphClient
{
    private const int CampaignsPerPage = 200;
    private const int LeadsPerPage = 100;

    public async Task<MetaAdAccount> GetAdAccountAsync(string accountPath, CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync(
            $"{Uri.EscapeDataString(accountPath)}?fields=id,currency,account_status&appsecret_proof={Proof()}", Settings.AccessToken, cancellationToken);
        var root = json.RootElement;
        // 1 is an active account; anything else (disabled, unsettled, closed...) can't run ads
        return new MetaAdAccount(Text(root, "id") ?? accountPath, Text(root, "currency") ?? "USD", Number(root, "account_status") == 1);
    }

    public async Task<IReadOnlyList<MetaAdCampaign>> ListAdCampaignsAsync(string accountPath, CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync(
            $"{Uri.EscapeDataString(accountPath)}/campaigns?fields=id,name,objective,effective_status,daily_budget,lifetime_budget,start_time,stop_time"
            + $"&limit={CampaignsPerPage}&appsecret_proof={Proof()}",
            Settings.AccessToken,
            cancellationToken);
        return Items(json.RootElement)
            .Where(c => Text(c, "id") is not null)
            .Select(c => new MetaAdCampaign(
                Text(c, "id")!, Text(c, "name") ?? "Campaign", Text(c, "objective"), Text(c, "effective_status"),
                Cents(c, "daily_budget"), Cents(c, "lifetime_budget"), Time(c, "start_time"), Time(c, "stop_time")))
            .ToList();
    }

    public async Task<IReadOnlyList<MetaAdDay>> GetAdCampaignDaysAsync(string campaignId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var range = Uri.EscapeDataString(JsonSerializer.Serialize(new { since = from.ToString("yyyy-MM-dd"), until = to.ToString("yyyy-MM-dd") }));
        using var json = await GetAsync(
            $"{Uri.EscapeDataString(campaignId)}/insights?fields=spend,reach,impressions,clicks,actions&time_increment=1&time_range={range}"
            + $"&appsecret_proof={Proof()}",
            Settings.AccessToken,
            cancellationToken);
        var days = new List<MetaAdDay>();
        foreach (var row in Items(json.RootElement))
        {
            if (!DateOnly.TryParseExact(Text(row, "date_start"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                continue;
            }

            days.Add(new MetaAdDay(
                day, Decimal(row, "spend") ?? 0, Whole(row, "reach"), Whole(row, "impressions"), Whole(row, "clicks"),
                Action(row, "onsite_conversion.messaging_conversation_started_7d"),
                Action(row, "lead") ?? Action(row, "onsite_conversion.lead_grouped")));
        }

        return days;
    }

    public async Task<IReadOnlyList<MetaAdPart>> GetAdCampaignPartsAsync(
        string campaignId, string breakdowns, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var range = Uri.EscapeDataString(JsonSerializer.Serialize(new { since = from.ToString("yyyy-MM-dd"), until = to.ToString("yyyy-MM-dd") }));
        using var json = await GetAsync(
            $"{Uri.EscapeDataString(campaignId)}/insights?fields=spend,reach,impressions,clicks,actions&time_increment=1&time_range={range}"
            + $"&breakdowns={Uri.EscapeDataString(breakdowns)}&limit=500&appsecret_proof={Proof()}",
            Settings.AccessToken,
            cancellationToken);
        var names = breakdowns.Split(',');
        var parts = new List<MetaAdPart>();
        foreach (var row in Items(json.RootElement))
        {
            var key = string.Join('.', names.Select(n => Text(row, n)).Where(v => !string.IsNullOrWhiteSpace(v)));
            if (key.Length == 0
                || !DateOnly.TryParseExact(Text(row, "date_start"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                continue;
            }

            parts.Add(new MetaAdPart(
                day, key, Decimal(row, "spend") ?? 0, Whole(row, "reach"), Whole(row, "impressions"), Whole(row, "clicks"),
                Action(row, "onsite_conversion.messaging_conversation_started_7d"),
                Action(row, "lead") ?? Action(row, "onsite_conversion.lead_grouped")));
        }

        return parts;
    }

    public async Task<string> CreateAdCampaignAsync(string accountPath, MetaCampaignRequest request, CancellationToken cancellationToken = default)
    {
        using var json = await PostAsync(
            $"{Uri.EscapeDataString(accountPath)}/campaigns",
            Settings.AccessToken,
            new Dictionary<string, string?>
            {
                ["name"] = request.Name,
                ["objective"] = request.Objective,
                ["status"] = "PAUSED",
                ["buying_type"] = "AUCTION",
                ["special_ad_categories"] = JsonSerializer.Serialize(request.Housing ? new[] { "HOUSING" } : []),
            },
            cancellationToken);
        return Required(json.RootElement, "id");
    }

    public async Task<string> CreateAdSetAsync(string accountPath, MetaAdSetRequest request, CancellationToken cancellationToken = default)
    {
        using var json = await PostAsync(
            $"{Uri.EscapeDataString(accountPath)}/adsets",
            Settings.AccessToken,
            new Dictionary<string, string?>
            {
                ["name"] = request.Name,
                ["campaign_id"] = request.CampaignId,
                ["optimization_goal"] = request.OptimizationGoal,
                ["billing_event"] = "IMPRESSIONS",
                ["bid_strategy"] = "LOWEST_COST_WITHOUT_CAP",
                ["destination_type"] = request.DestinationType,
                ["daily_budget"] = ToCents(request.DailyBudget),
                ["lifetime_budget"] = ToCents(request.TotalBudget),
                ["start_time"] = request.StartTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ["end_time"] = request.EndTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ["targeting"] = request.Targeting,
                ["promoted_object"] = JsonSerializer.Serialize(new { page_id = request.PageId }),
                ["status"] = "PAUSED",
            },
            cancellationToken);
        return Required(json.RootElement, "id");
    }

    public async Task<string> CreateAdAsync(string accountPath, MetaAdRequest request, CancellationToken cancellationToken = default)
    {
        object creative = request switch
        {
            { LeadFormId: { } form, PagePostId: { } post } => new
            {
                object_story_id = post,
                call_to_action = new { type = "SIGN_UP", value = new { lead_gen_form_id = form } },
            },
            { PagePostId: { } post } => new { object_story_id = post },
            { InstagramMediaId: { } media } => new { source_instagram_media_id = media, object_id = request.PageId },
            _ => throw new ArgumentException("An ad needs a Facebook post or an Instagram media.", nameof(request)),
        };
        using var json = await PostAsync(
            $"{Uri.EscapeDataString(accountPath)}/ads",
            Settings.AccessToken,
            new Dictionary<string, string?>
            {
                ["name"] = request.Name,
                ["adset_id"] = request.AdSetId,
                ["creative"] = JsonSerializer.Serialize(creative),
                ["status"] = "PAUSED",
            },
            cancellationToken);
        return Required(json.RootElement, "id");
    }

    public async Task SetAdStatusAsync(string objectId, string status, CancellationToken cancellationToken = default)
    {
        using var json = await PostAsync(
            Uri.EscapeDataString(objectId), Settings.AccessToken, new Dictionary<string, string?> { ["status"] = status }, cancellationToken);
    }

    public async Task<IReadOnlyList<MetaTargetingOption>> SearchAdTargetingAsync(string kind, string query, CancellationToken cancellationToken = default)
    {
        var q = Uri.EscapeDataString(query);
        var path = kind == "interest"
            ? $"search?type=adinterest&q={q}&limit=15"
            : $"search?type=adgeolocation&location_types={Uri.EscapeDataString("[\"country\",\"city\"]")}&q={q}&limit=15";
        using var json = await GetAsync($"{path}&appsecret_proof={Proof()}", Settings.AccessToken, cancellationToken);
        return Items(json.RootElement)
            .Select(o => kind == "interest"
                ? new MetaTargetingOption(Text(o, "id") ?? string.Empty, Text(o, "name") ?? string.Empty, "interest", null)
                : new MetaTargetingOption(Text(o, "key") ?? string.Empty, Text(o, "name") ?? string.Empty, Text(o, "type") ?? "city", Text(o, "country_code")))
            .Where(o => o.Key.Length > 0)
            .ToList();
    }

    public async Task<IReadOnlyList<MetaLeadForm>> ListLeadFormsAsync(string pageToken, CancellationToken cancellationToken = default)
    {
        using var json = await GetAsync($"{Settings.PageId}/leadgen_forms?fields=id,name,status&limit=100&appsecret_proof={Proof(pageToken)}", pageToken, cancellationToken);
        return Items(json.RootElement)
            .Where(f => Text(f, "id") is not null)
            .Select(f => new MetaLeadForm(Text(f, "id")!, Text(f, "name") ?? "Form", Text(f, "status") == "ACTIVE"))
            .ToList();
    }

    public async Task<IReadOnlyList<MetaLead>> ListLeadsAsync(string pageToken, string formId, DateTime since, CancellationToken cancellationToken = default)
    {
        var filter = Uri.EscapeDataString(JsonSerializer.Serialize(new[]
        {
            new { field = "time_created", @operator = "GREATER_THAN", value = new DateTimeOffset(since, TimeSpan.Zero).ToUnixTimeSeconds() },
        }));
        using var json = await GetAsync(
            $"{Uri.EscapeDataString(formId)}/leads?fields=id,created_time,campaign_id,field_data&filtering={filter}&limit={LeadsPerPage}"
            + $"&appsecret_proof={Proof(pageToken)}",
            pageToken,
            cancellationToken);
        return Items(json.RootElement)
            .Where(l => Text(l, "id") is not null)
            .Select(l => new MetaLead(
                Text(l, "id")!,
                Time(l, "created_time") ?? DateTime.UtcNow,
                Text(l, "campaign_id"),
                formId,
                l.TryGetProperty("field_data", out var fields) && fields.ValueKind == JsonValueKind.Array
                    ? fields.EnumerateArray()
                        .Select(f => new SocialLeadAnswer(
                            Text(f, "name") ?? string.Empty,
                            f.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array
                                ? string.Join(", ", values.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()))
                                : string.Empty))
                        .Where(a => a.Question.Length > 0)
                        .ToList()
                    : []))
            .ToList();
    }

    private static IEnumerable<JsonElement> Items(JsonElement root)
        => root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array ? data.EnumerateArray() : [];

    /// <summary>Meta gives counts and money as strings in ads answers.</summary>
    private static decimal? Decimal(JsonElement element, string name)
        => Text(element, name) is { } text && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value
            : element.TryGetProperty(name, out var number) && number.ValueKind == JsonValueKind.Number ? number.GetDecimal() : null;

    private static long? Whole(JsonElement element, string name) => Decimal(element, name) is { } value ? (long)value : null;

    private static decimal? Cents(JsonElement element, string name) => Decimal(element, name) is { } cents and > 0 ? cents / 100m : null;

    private static string? ToCents(decimal? amount) => amount is { } value ? ((long)Math.Round(value * 100m)).ToString(CultureInfo.InvariantCulture) : null;

    private static DateTime? Time(JsonElement element, string name)
        => Text(element, name) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at.UtcDateTime : null;

    /// <summary>How many of one action an insights row counts (chats started, leads).</summary>
    private static long? Action(JsonElement row, string type)
        => row.TryGetProperty("actions", out var actions) && actions.ValueKind == JsonValueKind.Array
            ? actions.EnumerateArray().Where(a => Text(a, "action_type") == type).Select(a => Whole(a, "value")).FirstOrDefault()
            : null;
}
