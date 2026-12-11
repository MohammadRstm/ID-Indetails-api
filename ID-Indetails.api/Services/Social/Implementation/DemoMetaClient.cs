using System.Collections.Concurrent;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// The demo server only (Demo:Enabled, docs/demo.md): Meta as if the company's Facebook Page, Instagram account and ad
/// account were really connected. Nothing leaves the server. Publishing answers with made-up ids and links; figures carry
/// on from the last ones stored, a little higher each day, so the Analytics and Ads pages move the way a real account does.
/// The Page and the account are named after the company, so each lead sees its own name.
/// </summary>
public sealed class DemoMetaClient(IdIndetailsDbContext db, IOptions<MetaOptions> options) : IMetaClient
{
    public const string InstagramId = "17841400000000077";

    private static readonly string[] Permissions =
    [
        "pages_show_list", "pages_read_engagement", "pages_manage_posts", "read_insights", "instagram_basic", "instagram_content_publish",
        "instagram_manage_insights", "business_management", "ads_read", "ads_management", "leads_retrieval",
    ];

    private static readonly MetaTargetingOption[] Places =
    [
        new("LB", "Lebanon", "country", "LB"), new("2235301", "Beirut", "city", "LB"), new("AE", "United Arab Emirates", "country", "AE"),
        new("2232587", "Dubai", "city", "AE"), new("SA", "Saudi Arabia", "country", "SA"), new("2241318", "Riyadh", "city", "SA"),
        new("QA", "Qatar", "country", "QA"), new("FR", "France", "country", "FR"), new("GB", "United Kingdom", "country", "GB"),
    ];

    private static readonly MetaTargetingOption[] Interests =
    [
        new("6003107902433", "Architecture", "interest", null), new("6003384248805", "Interior design", "interest", null),
        new("6003397425735", "Real estate", "interest", null), new("6003346592981", "Luxury goods", "interest", null),
        new("6003012317397", "Construction", "interest", null), new("6002868910910", "Home improvement", "interest", null),
    ];

    private static readonly (string Name, string Phone)[] LeadPeople =
    [
        ("Rami Haddad", "+961 3 412 778"), ("Lara Khoury", "+961 70 225 914"), ("Omar Saab", "+971 50 318 4471"),
        ("Maya Nassar", "+961 71 904 362"), ("Karim Aoun", "+966 55 207 1189"), ("Nour Fares", "+961 76 553 120"),
    ];

    /// <summary>Statuses set through the app (pause, resume, stop), by campaign, ad set or ad id, until the server restarts.</summary>
    private static readonly ConcurrentDictionary<string, string> Statuses = new();

    private static long _next = DateTime.UtcNow.Ticks / 10_000;

    private string PageId => options.Value.PageId;

    private static string NewId() => Interlocked.Increment(ref _next).ToString();

    public Task<MetaToken> InspectTokenAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(new MetaToken(true, Permissions, null));

    public async Task<MetaPage> GetPageAsync(CancellationToken cancellationToken = default)
    {
        var name = await CompanyNameAsync(cancellationToken);
        return new MetaPage(PageId, name, true, new MetaInstagramAccount(InstagramId, UsernameOf(name)));
    }

    public Task<MetaQuota> GetInstagramQuotaAsync(string instagramAccountId, CancellationToken cancellationToken = default)
        => Task.FromResult(new MetaQuota(3, 100));

    public Task<string> GetPageTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult("demo-page-token");

    public Task<MetaPagePhoto> AddPagePhotoAsync(string pageToken, MetaPagePhotoRequest request, CancellationToken cancellationToken = default)
    {
        var id = NewId();
        return Task.FromResult(new MetaPagePhoto(id, request.Published ? $"{PageId}_{id}" : null));
    }

    public Task<string> AddPagePostAsync(string pageToken, string message, IReadOnlyList<string> photoIds, CancellationToken cancellationToken = default)
        => Task.FromResult($"{PageId}_{NewId()}");

    public Task<string> AddPagePhotoStoryAsync(string pageToken, string photoId, CancellationToken cancellationToken = default)
        => Task.FromResult($"{PageId}_{NewId()}");

    public Task<string?> GetPagePostLinkAsync(string pageToken, string postId, CancellationToken cancellationToken = default)
        => Task.FromResult<string?>($"https://www.facebook.com/{postId.Replace('_', '/')}");

    public Task<string> StartPageVideoAsync(string pageToken, bool story, CancellationToken cancellationToken = default) => Task.FromResult(NewId());

    public Task UploadPageVideoAsync(string pageToken, string videoId, string fileUrl, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<string> FinishPageVideoAsync(string pageToken, string videoId, bool story, string? description, CancellationToken cancellationToken = default)
        => Task.FromResult(videoId);

    public Task<string?> GetPageVideoLinkAsync(string pageToken, string videoId, CancellationToken cancellationToken = default)
        => Task.FromResult<string?>($"https://www.facebook.com/reel/{videoId}");

    public Task<string> AddInstagramContainerAsync(string instagramAccountId, MetaContainerRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(NewId());

    public Task<string> GetInstagramContainerStatusAsync(string containerId, CancellationToken cancellationToken = default) => Task.FromResult("FINISHED");

    public Task<string> PublishInstagramContainerAsync(string instagramAccountId, string containerId, CancellationToken cancellationToken = default)
        => Task.FromResult(NewId());

    public Task<string?> GetInstagramMediaLinkAsync(string mediaId, CancellationToken cancellationToken = default)
        => Task.FromResult<string?>($"https://www.instagram.com/p/{ShortCode(mediaId)}/");

    public Task<MetaPostFigures> GetPagePostFiguresAsync(string pageToken, string postId, SocialItemFormat format, CancellationToken cancellationToken = default)
        => PostFiguresAsync(postId, instagram: false, cancellationToken);

    public Task<MetaPostFigures> GetInstagramMediaFiguresAsync(string mediaId, SocialItemFormat format, CancellationToken cancellationToken = default)
        => PostFiguresAsync(mediaId, instagram: true, cancellationToken);

    /// <summary>The account's day split by kind of content or by followers, and its audience by place and by age and gender.</summary>
    public Task<IReadOnlyList<MetaPart>> GetInstagramPartsAsync(
        string instagramAccountId, string metric, string breakdown, string query, CancellationToken cancellationToken = default)
    {
        var scale = 1_000 + Seed($"{metric}{DateTime.UtcNow:yyyyMMdd}") % 900;
        IReadOnlyList<MetaPart> parts = breakdown switch
        {
            "media_product_type" => Split(scale, ("REEL", 52), ("FEED", 31), ("STORY", 17)),
            "follow_type" => Split(scale, ("NON_FOLLOWER", 63), ("FOLLOWER", 37)),
            "country" => Split(scale, ("LB", 41), ("AE", 17), ("SA", 12), ("FR", 7), ("GB", 6), ("US", 5), ("QA", 4)),
            "city" => Split(scale, ("Beirut, Lebanon", 33), ("Dubai, United Arab Emirates", 13), ("Riyadh, Saudi Arabia", 9),
                ("Jounieh, Lebanon", 6), ("Paris, France", 5), ("London, England", 4)),
            "age,gender" => Split(scale, ("25-34.F", 21), ("25-34.M", 19), ("35-44.F", 14), ("35-44.M", 15), ("18-24.F", 8),
                ("18-24.M", 7), ("45-54.F", 6), ("45-54.M", 6), ("55-64.F", 2), ("55-64.M", 2)),
            _ => [],
        };
        return Task.FromResult(parts);
    }

    /// <summary>The Page's followers by country or city.</summary>
    public Task<IReadOnlyList<MetaPart>> GetPagePartsAsync(string pageToken, string metric, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<MetaPart> parts = metric switch
        {
            "page_follows_country" => Split(8_400, ("LB", 48), ("AE", 14), ("SA", 9), ("FR", 6), ("US", 5), ("CA", 4)),
            "page_follows_city" => Split(8_400, ("Beirut, Lebanon", 37), ("Dubai, United Arab Emirates", 11), ("Jounieh, Lebanon", 7),
                ("Riyadh, Saudi Arabia", 6), ("Paris, France", 4)),
            _ => [],
        };
        return Task.FromResult(parts);
    }

    /// <summary>Every figure is given: the demo's accounts are as connected as can be.</summary>
    public Task<SocialMetricAnswer> AskMetricAsync(string objectId, SocialMetricProbe probe, string? pageToken = null, CancellationToken cancellationToken = default)
        => Task.FromResult(new SocialMetricAnswer(SocialMetricStatus.Answers));

    private static IReadOnlyList<MetaPart> Split(long total, params (string Key, int Share)[] shares)
        => shares.Select(s => new MetaPart(s.Key, total * s.Share / 100)).ToList();

    public Task<MetaAccountFigures> GetPageFiguresAsync(string pageToken, CancellationToken cancellationToken = default)
        => AccountFiguresAsync(PageId, 8_400, cancellationToken);

    public Task<MetaAccountFigures> GetInstagramAccountFiguresAsync(string instagramAccountId, CancellationToken cancellationToken = default)
        => AccountFiguresAsync(instagramAccountId, 21_600, cancellationToken);

    public Task<MetaAdAccount> GetAdAccountAsync(string accountPath, CancellationToken cancellationToken = default)
        => Task.FromResult(new MetaAdAccount(accountPath, "USD", true));

    /// <summary>The campaigns the app made: running unless they were paused or stopped in it.</summary>
    public async Task<IReadOnlyList<MetaAdCampaign>> ListAdCampaignsAsync(string accountPath, CancellationToken cancellationToken = default)
    {
        var campaigns = await db.SocialAdCampaigns.AsNoTracking()
            .Where(c => c.ExternalId != null && c.Step == SocialAdStep.Live)
            .Select(c => new { c.ExternalId, c.Name, c.MetaStatus, c.DailyBudget, c.TotalBudget, c.StartsAt, c.EndsAt })
            .ToListAsync(cancellationToken);
        return campaigns
            .Select(c => new MetaAdCampaign(c.ExternalId!, c.Name, null, Statuses.GetValueOrDefault(c.ExternalId!, c.MetaStatus ?? "ACTIVE"),
                c.DailyBudget, c.TotalBudget, c.StartsAt, c.EndsAt))
            .ToList();
    }

    /// <summary>A day's spend near its budget, and results that suit the campaign's goal; nothing on days it wasn't running.</summary>
    public async Task<IReadOnlyList<MetaAdDay>> GetAdCampaignDaysAsync(string campaignId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var campaign = await db.SocialAdCampaigns.AsNoTracking().FirstOrDefaultAsync(c => c.ExternalId == campaignId, cancellationToken);
        if (campaign is null || Statuses.GetValueOrDefault(campaignId) is "PAUSED" or "ARCHIVED" or "DELETED")
        {
            return [];
        }

        var start = DateOnly.FromDateTime(campaign.StartsAt ?? campaign.CreatedAt);
        var end = campaign.EndsAt is { } e ? DateOnly.FromDateTime(e) : to;
        var length = Math.Max(1, end.DayNumber - start.DayNumber + 1);
        var budget = campaign.DailyBudget ?? (campaign.TotalBudget ?? 10m) / length;
        var days = new List<MetaAdDay>();
        for (var day = from < start ? start : from; day <= to && day <= end; day = day.AddDays(1))
        {
            var r = new Random((int)(Seed($"{campaignId}{day:O}") % int.MaxValue));
            var spend = Math.Round(budget * (decimal)(0.86 + r.NextDouble() * 0.13), 2);
            var reach = (long)(spend * (decimal)(140 + r.Next(0, 90)));
            var impressions = (long)(reach * (1.3 + r.NextDouble() * 0.4));
            var clicks = (long)(impressions * (0.009 + r.NextDouble() * 0.008));
            long? messages = campaign.Goal == SocialAdGoal.Messages ? Math.Max(1, clicks / 6) : null;
            long? leads = campaign.Goal == SocialAdGoal.Leads ? Math.Max(0, clicks / 9) : null;
            days.Add(new MetaAdDay(day, spend, reach, impressions, clicks, messages, leads));
        }

        return days;
    }

    /// <summary>Each made-up day of the campaign split by platform, placement, age and gender, or country, in fixed shares.</summary>
    public async Task<IReadOnlyList<MetaAdPart>> GetAdCampaignPartsAsync(
        string campaignId, string breakdowns, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        (string Key, int Share)[] shares = breakdowns switch
        {
            "publisher_platform" => [("instagram", 64), ("facebook", 36)],
            "publisher_platform,platform_position" => [("instagram.feed", 34), ("instagram.instagram_reels", 22), ("instagram.instagram_stories", 8),
                ("facebook.feed", 27), ("facebook.facebook_reels", 9)],
            "age,gender" => [("25-34.female", 24), ("25-34.male", 21), ("35-44.female", 17), ("35-44.male", 16), ("45-54.female", 8),
                ("45-54.male", 8), ("18-24.female", 3), ("18-24.male", 3)],
            "country" => [("LB", 58), ("AE", 18), ("SA", 12), ("QA", 7), ("KW", 5)],
            _ => [],
        };
        var days = await GetAdCampaignDaysAsync(campaignId, from, to, cancellationToken);
        return days
            .SelectMany(d => shares.Select(s => new MetaAdPart(d.Day, s.Key, Math.Round(d.Spend * s.Share / 100m, 2),
                d.Reach * s.Share / 100, d.Impressions * s.Share / 100, d.Clicks * s.Share / 100, d.Messages * s.Share / 100, d.Leads * s.Share / 100)))
            .ToList();
    }

    public Task<string> CreateAdCampaignAsync(string accountPath, MetaCampaignRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(NewId());

    public Task<string> CreateAdSetAsync(string accountPath, MetaAdSetRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(NewId());

    public Task<string> CreateAdAsync(string accountPath, MetaAdRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(NewId());

    public Task SetAdStatusAsync(string objectId, string status, CancellationToken cancellationToken = default)
    {
        Statuses[objectId] = status;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MetaTargetingOption>> SearchAdTargetingAsync(string kind, string query, CancellationToken cancellationToken = default)
    {
        var options = kind == "interest" ? Interests : Places;
        return Task.FromResult<IReadOnlyList<MetaTargetingOption>>(
            options.Where(o => o.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList());
    }

    public Task<IReadOnlyList<MetaLeadForm>> ListLeadFormsAsync(string pageToken, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<MetaLeadForm>>([new("900000000000001", "Book a consultation", true), new("900000000000002", "Project enquiry", true)]);

    /// <summary>About one made-up enquiry a day for each Leads campaign running on the form, after <paramref name="since"/>.</summary>
    public async Task<IReadOnlyList<MetaLead>> ListLeadsAsync(string pageToken, string formId, DateTime since, CancellationToken cancellationToken = default)
    {
        var campaigns = await db.SocialAdCampaigns.AsNoTracking()
            .Where(c => c.ExternalId != null && c.Goal == SocialAdGoal.Leads && c.LeadFormId == formId && c.Step == SocialAdStep.Live)
            .Select(c => new { c.ExternalId, c.StartsAt, c.CreatedAt, c.EndsAt })
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var leads = new List<MetaLead>();
        foreach (var campaign in campaigns.Where(c => Statuses.GetValueOrDefault(c.ExternalId!) is not ("PAUSED" or "ARCHIVED" or "DELETED")))
        {
            var from = new[] { since, campaign.StartsAt ?? campaign.CreatedAt }.Max();
            var until = campaign.EndsAt is { } end && end < now ? end : now;
            for (var day = from.Date; day <= until.Date; day = day.AddDays(1))
            {
                var seed = Seed($"{campaign.ExternalId}{day:O}");
                var sentAt = day.AddHours(9 + seed % 10).AddMinutes(seed % 60);
                if (seed % 4 == 0 || sentAt <= since || sentAt > until)
                {
                    continue;
                }

                var person = LeadPeople[(int)(seed % LeadPeople.Length)];
                var email = $"{person.Name.Split(' ')[0].ToLowerInvariant()}.{person.Name.Split(' ')[1].ToLowerInvariant()}@example.com";
                leads.Add(new MetaLead($"lead_{campaign.ExternalId}_{day:yyyyMMdd}", sentAt, campaign.ExternalId, formId,
                [
                    new("full_name", person.Name), new("phone_number", person.Phone), new("email", email),
                    new("What would you like to build?", seed % 2 == 0 ? "A family villa" : "An apartment renovation"),
                ]));
            }
        }

        return leads;
    }

    /// <summary>A post's figures: the last stored a little higher, or a fresh post's first day.</summary>
    private async Task<MetaPostFigures> PostFiguresAsync(string externalId, bool instagram, CancellationToken cancellationToken)
    {
        var last = await db.SocialPostMetrics.AsNoTracking()
            .Where(m => db.SocialPublishedItems.Any(i => i.Id == m.ItemId && i.ExternalId == externalId))
            .OrderByDescending(m => m.Day)
            .FirstOrDefaultAsync(cancellationToken);
        var seed = Seed(externalId);
        if (last is null)
        {
            var reach = (instagram ? 900 : 500) + seed % 1_400;
            return new MetaPostFigures(reach, reach * 2 + seed % 300, reach / 12 + seed % 40, 3 + seed % 18, seed % 9, instagram ? 4 + seed % 25 : null);
        }

        var grow = 1.01 + seed % 3 / 100.0;
        return new MetaPostFigures(Up(last.Reach, grow), Up(last.Views, grow), Up(last.Likes, grow), Up(last.Comments, 1.01), Up(last.Shares, 1.01), Up(last.Saves, grow));
    }

    /// <summary>An account's figures: its followers a few more than last read, and a day's reach around its usual.</summary>
    private async Task<MetaAccountFigures> AccountFiguresAsync(string externalId, long followersIfNew, CancellationToken cancellationToken)
    {
        var last = await db.SocialAccountMetrics.AsNoTracking()
            .Where(m => db.SocialAccounts.Any(a => a.Id == m.AccountId && a.ExternalId == externalId))
            .OrderByDescending(m => m.Day)
            .FirstOrDefaultAsync(cancellationToken);
        var followers = (last?.Followers ?? followersIfNew) + 6 + DateTime.UtcNow.DayOfYear % 11;
        var reach = (last?.Reach ?? followersIfNew / 3) * (95 + DateTime.UtcNow.Day % 12) / 100;
        return new MetaAccountFigures(followers, reach, reach * 2);
    }

    private async Task<string> CompanyNameAsync(CancellationToken cancellationToken)
    {
        var name = await db.CompanySettings.AsNoTracking().Select(s => s.Name).FirstOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(name) ? "Our studio" : name;
    }

    /// <summary>An Instagram-like handle from the company's name: letters and digits, lower case.</summary>
    private static string UsernameOf(string name)
    {
        var handle = new string(name.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
        return handle.Length > 0 ? handle[..Math.Min(handle.Length, 30)] : "studio";
    }

    private static long? Up(long? value, double factor) => value is { } v ? (long)Math.Ceiling(v * factor) : null;

    private static long Seed(string id) => Math.Abs((long)id.Aggregate(17, (h, c) => unchecked(h * 31 + c)));

    private static string ShortCode(string id)
    {
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-";
        var n = (ulong)Seed(id) * 2654435761UL;
        var code = new char[11];
        for (var i = 0; i < code.Length; i++, n /= 64)
        {
            code[i] = letters[(int)(n % 64)];
        }

        return new string(code);
    }
}
