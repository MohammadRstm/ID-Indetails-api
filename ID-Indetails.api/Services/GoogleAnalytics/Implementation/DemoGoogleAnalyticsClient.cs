using ID_Indetails.api.Business.Website;
using ID_Indetails.api.Data;
using ID_Indetails.api.DTO.Response.Website;
using ID_Indetails.api.Services.GoogleAnalytics.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Services.GoogleAnalytics.Implementation;

/// <summary>
/// The demo server only (Demo:Enabled, docs/demo.md): made-up website visitors in place of Google Analytics, so the
/// Analytics page and Proton both have realistic figures without a Google connection. Seeded by the day, so a period
/// always gives the same numbers. It follows the website's published projects and the company's name: each region's
/// visitors prefer projects in their own region, and Europe and the Americas lean towards the most-viewed (flagship) ones.
/// </summary>
public sealed class DemoGoogleAnalyticsClient(IServiceScopeFactory scopes) : IGoogleAnalyticsClient
{
    private static readonly string[] Regions = ["Lebanon", "Gulf", "Europe", "Americas", "Rest of world"];

    private sealed record Country(string Code, string Name, int Share, int Region);

    private static readonly Country[] Countries =
    [
        new("LB", "Lebanon", 21, 0), new("AE", "United Arab Emirates", 15, 1), new("SA", "Saudi Arabia", 13, 1),
        new("ES", "Spain", 10, 2), new("US", "United States", 7, 3), new("GB", "United Kingdom", 6, 2),
        new("IE", "Ireland", 5, 2), new("FR", "France", 5, 2), new("QA", "Qatar", 3, 1), new("DE", "Germany", 3, 2),
        new("KW", "Kuwait", 2, 1), new("IT", "Italy", 2, 2), new("CA", "Canada", 2, 3), new("JO", "Jordan", 2, 4),
        new("EG", "Egypt", 2, 4), new("AU", "Australia", 1, 4), new("BR", "Brazil", 1, 3),
    ];

    private sealed record Project(string Title, string Path, int Region, double Weight);

    private sealed record Site(string Name, IReadOnlyList<Project> Projects);

    public async Task<GoogleAnalyticsReport> ReportAsync(AnalyticsPeriod period, CancellationToken cancellationToken = default)
    {
        var (name, projects) = await SiteAsync(cancellationToken);
        var current = Period(period.From, period.To);
        (AnalyticsCounts Counts, IReadOnlyList<AnalyticsDayCounts> Days)? previous =
            period.Compared ? Period(period.PreviousFrom!.Value, period.PreviousTo!.Value) : null;
        var r = new Random(Seed($"{period.From:O}{period.To:O}"));
        var c = current.Counts;
        var contactRequests = Math.Max(1, (long)Math.Round(c.Sessions * (0.0042 + r.NextDouble() * 0.0012)));

        // each region's visitors spread over the projects they prefer: their own region's three times as much, and
        // Europe and the Americas, who find the studio through the architecture press, lean towards the flagships
        var projectViews = (long)Math.Round(c.Views * 0.47);
        var regionShare = Regions.Select((_, j) => (double)Countries.Where(x => x.Region == j).Sum(x => x.Share)).ToArray();
        var regionViews = Split(projectViews, regionShare);
        var byRegion = Regions.Select((_, j) => Split(regionViews[j], projects.Select(p =>
        {
            var press = j is 2 or 3 ? Math.Pow(p.Weight, 1.6) : p.Weight;
            var home = p.Region == j ? 3 : p.Region == 1 && j == 0 ? 1.3 : 1;
            return press * home * (0.85 + r.NextDouble() * 0.3);
        }).ToArray())).ToArray();
        var projectTotals = projects.Select((_, i) => byRegion.Sum(col => col[i])).ToArray();

        var fixedPages = new (string Path, string Title, double Share, double Seconds)[]
        {
            ("/", name, 0.24, 52), ("/projects", $"Projects — {name}", 0.12, 74), ("/about", $"About — {name}", 0.08, 63),
            ("/contact", $"Contact — {name}", 0.05, 41),
        };
        var pages = fixedPages
            .Select(f =>
            {
                var views = (long)Math.Round(c.Views * f.Share);
                return new WebsiteAnalyticsPage(f.Path, f.Title, null, views, (long)(views * 0.62), f.Seconds * (0.9 + r.NextDouble() * 0.2), (long)(views * 2.2));
            })
            .Concat(projects.Select((p, i) => new WebsiteAnalyticsPage(p.Path, $"{p.Title} — {name}", null, projectTotals[i], (long)(projectTotals[i] * 0.71),
                70 + p.Weight * 9 + r.NextDouble() * 25, (long)(projectTotals[i] * 2.8))))
            .OrderByDescending(p => p.Views)
            .ToList();

        var countryVisitors = Split(c.Visitors, Countries.Select(x => x.Share * (0.9 + r.NextDouble() * 0.2)).ToArray());
        var countries = Countries.Select((x, i) => new WebsiteAnalyticsCountry(x.Code, x.Name, countryVisitors[i], (long)(countryVisitors[i] * 1.26)))
            .OrderByDescending(x => x.Visitors).ToList();

        var channelSessions = Split(c.Sessions, [41, 22, 19, 13, 3, 2]);
        string[] channelNames = ["Organic Search", "Direct", "Organic Social", "Referral", "Email", "Organic Video"];
        double[] channelRates = [0.66, 0.58, 0.49, 0.71, 0.74, 0.55];
        double[] channelKeys = [0.38, 0.27, 0.12, 0.18, 0.04, 0.01];
        var keyEvents = contactRequests + (long)(c.Sessions * 0.009);
        var channels = channelNames.Select((name, i) => new WebsiteAnalyticsChannel(name, channelSessions[i], (long)(channelSessions[i] * 0.8),
            channelRates[i], (long)(keyEvents * channelKeys[i]))).ToList();

        var sourceRows = new (string Source, string Medium, double Share, double Rate)[]
        {
            ("google", "organic", 38, 0.66), ("(direct)", "(none)", 22, 0.58), ("instagram.com", "referral", 11, 0.47),
            ("l.instagram.com", "referral", 6, 0.45), ("archdaily.com", "referral", 6, 0.74), ("linkedin.com", "referral", 4, 0.69),
            ("bing", "organic", 3, 0.62), ("dezeen.com", "referral", 3, 0.72), ("chatgpt.com", "referral", 2, 0.77),
            ("newsletter", "email", 3, 0.74), ("youtube.com", "referral", 2, 0.55),
        };
        var sourceSessions = Split(c.Sessions, sourceRows.Select(s => s.Share).ToArray());
        var sources = sourceRows.Select((s, i) => new WebsiteAnalyticsSource(s.Source, s.Medium, s.Medium == "email" ? "studio-update" : "(not set)",
            sourceSessions[i], (long)(sourceSessions[i] * 0.8), s.Rate, (long)(keyEvents * s.Share / 100))).ToList();

        var deviceVisitors = Split(c.Visitors, [58, 38, 4]);
        var devices = new List<WebsiteAnalyticsShare>
        {
            new("mobile", deviceVisitors[0], (long)(deviceVisitors[0] * 1.2)), new("desktop", deviceVisitors[1], (long)(deviceVisitors[1] * 1.32)),
            new("tablet", deviceVisitors[2], (long)(deviceVisitors[2] * 1.2)),
        };
        var visitorTypes = new List<WebsiteAnalyticsShare>
        {
            new("new", c.NewVisitors, (long)(c.NewVisitors * 1.1)), new("returning", c.Visitors - c.NewVisitors, (long)((c.Visitors - c.NewVisitors) * 1.9)),
        };

        var eventRows = new (string Name, long Count, bool Key)[]
        {
            ("page_view", c.Views, false), ("session_start", c.Sessions, false), ("user_engagement", (long)(c.Sessions * 0.92), false),
            ("scroll", (long)(c.Views * 0.34), false), ("first_visit", c.NewVisitors, false), ("click", (long)(c.Sessions * 0.031), true),
            (WebsiteAnalyticsRules.ContactRequestEvent, contactRequests, true), ("email_click", (long)(contactRequests * 1.9), true),
            ("phone_click", (long)(contactRequests * 1.1), true), ("contact_cta_click", (long)(contactRequests * 3.4), true),
            ("file_download", (long)(c.Sessions * 0.006), false),
        };
        var events = eventRows.Select(e => new WebsiteAnalyticsEvent(e.Name, e.Count, previous is null ? null : (long)(e.Count * (0.82 + r.NextDouble() * 0.12)),
            (long)(e.Count * 0.7), e.Key)).ToList();

        var regions = new WebsiteAnalyticsProjectRegions(Regions, projects
            .Select((p, i) => new WebsiteAnalyticsProjectRegionRow(p.Title, p.Path, byRegion.Select(col => col[i]).ToList(), projectTotals[i]))
            .OrderByDescending(row => row.Total).ToList());

        return new GoogleAnalyticsReport(
            c with { Events = (long)(c.Views * 2.6), KeyEvents = keyEvents }, previous?.Counts, current.Days, previous?.Days ?? [],
            channels, sources, pages, countries, devices, visitorTypes, events, Thresholded: false, TimeZone: null, ProjectRegions: regions);
    }

    /// <summary>No tagged visits: the demo's posts carry no campaign tags Google could have counted.</summary>
    public Task<IReadOnlyList<AnalyticsTaggedVisits>> TaggedVisitsAsync(
        DateOnly from, DateOnly to, string campaignPrefix, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AnalyticsTaggedVisits>>([]);

    public async Task<GoogleAnalyticsRealtime> RealtimeAsync(CancellationToken cancellationToken = default)
    {
        var (name, projects) = await SiteAsync(cancellationToken);
        var minute = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute;
        var r = new Random((int)(minute % int.MaxValue));
        var perMinute = Enumerable.Range(0, 30).Select(i => (long)Math.Max(0, Math.Round(2 + Math.Sin((minute + i) / 4.0) * 1.5 + r.NextDouble() * 3))).ToList();
        var visitorsNow = Math.Max(3, perMinute.TakeLast(5).Sum() - 2);
        var pages = projects.OrderByDescending(p => p.Weight * (0.6 + r.NextDouble())).Take(7)
            .Select((p, i) => new WebsiteRealtimePage($"{p.Title} — {name}", Math.Max(1, 6 - i + r.Next(0, 4)), Math.Max(1, 4 - Math.Min(i, 3) + r.Next(0, 3))))
            .Prepend(new WebsiteRealtimePage(name, 6 + r.Next(0, 6), 4 + r.Next(0, 4)))
            .OrderByDescending(p => p.Views).ToList();
        var countries = new List<WebsiteRealtimeCountry>
        {
            new("LB", "Lebanon", 3 + r.Next(0, 3)), new("AE", "United Arab Emirates", 2 + r.Next(0, 3)), new("SA", "Saudi Arabia", 1 + r.Next(0, 3)),
            new("ES", "Spain", 1 + r.Next(0, 2)), new("IE", "Ireland", 1), new("GB", "United Kingdom", 1),
        };
        return new GoogleAnalyticsRealtime(visitorsNow, perMinute, pages, countries);
    }

    /// <summary>A period's daily visitors and its totals (the same people come back on several days).</summary>
    private static (AnalyticsCounts Counts, IReadOnlyList<AnalyticsDayCounts> Days) Period(DateOnly from, DateOnly to)
    {
        var days = new List<AnalyticsDayCounts>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var visitors = VisitorsOn(day);
            var sessions = (long)Math.Round(visitors * 1.24);
            days.Add(new AnalyticsDayCounts(day, visitors, sessions, (long)Math.Round(sessions * 3.15)));
        }

        var r = new Random(Seed($"totals{from:O}{to:O}"));
        var totalVisitors = (long)Math.Round(days.Sum(d => d.Visitors) * 0.82);
        var totalSessions = days.Sum(d => d.Sessions);
        var counts = new AnalyticsCounts(
            Visitors: totalVisitors,
            NewVisitors: (long)(totalVisitors * 0.78),
            Sessions: totalSessions,
            EngagedSessions: (long)(totalSessions * (0.61 + r.NextDouble() * 0.05)),
            Views: days.Sum(d => d.Views),
            EngagementSeconds: totalVisitors * (96 + r.NextDouble() * 18),
            Events: (long)(days.Sum(d => d.Views) * 2.6),
            KeyEvents: (long)(totalSessions * 0.013));
        return (counts, days);
    }

    /// <summary>Weekdays busier than the weekend, a gentle climb over the year, an Instagram spike now and then.</summary>
    private static long VisitorsOn(DateOnly day)
    {
        var r = new Random(Seed(day.ToString("O")));
        double[] week = [0.86, 1.08, 1.12, 1.1, 1.04, 0.82, 0.74]; // Sunday … Saturday
        var growth = 1 + Math.Max(-0.4, (day.DayNumber - new DateOnly(2026, 1, 1).DayNumber) / 365.0) * 0.35;
        var spike = r.NextDouble() < 0.05 ? 1.6 + r.NextDouble() * 0.9 : 1;
        return (long)Math.Round(310 * week[(int)day.DayOfWeek] * growth * spike * (0.88 + r.NextDouble() * 0.24));
    }

    /// <summary>
    /// The company's name, and the website's published projects, each with its region and how much attention it draws: a
    /// steady share of its own, from its title, so a few stand out as the flagships.
    /// </summary>
    private async Task<Site> SiteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdIndetailsDbContext>();
        var name = await db.CompanySettings.AsNoTracking().Select(s => s.Name).FirstOrDefaultAsync(cancellationToken);
        var rows = await db.WebsiteProjects.AsNoTracking().Where(p => p.Published)
            .OrderBy(p => p.Id).Select(p => new { p.Title, p.Slug, p.Country }).ToListAsync(cancellationToken);
        var projects = rows
            .Select(p => new Project(p.Title, $"/projects/{p.Slug}", RegionOf(p.Country), 1.5 + (uint)Seed(p.Title) % 86 / 10.0))
            .ToList();
        return new Site(string.IsNullOrWhiteSpace(name) ? "Our studio" : name, projects);
    }

    private static int RegionOf(string? country)
    {
        var c = (country ?? string.Empty).ToLowerInvariant();
        if (c is "lb" || c.Contains("leban")) return 0;
        if (c is "sa" or "ae" or "qa" or "kw" or "bh" or "om" || c.Contains("saudi") || c.Contains("emirates") || c.Contains("qatar") || c.Contains("kuwait")) return 1;
        if (c is "es" or "ie" or "fr" or "de" or "it" or "gb" or "pt" or "nl" || c.Contains("spain") || c.Contains("ireland") || c.Contains("france")
            || c.Contains("germany") || c.Contains("italy") || c.Contains("kingdom")) return 2;
        if (c is "us" or "ca" or "br" or "mx" || c.Contains("united states") || c.Contains("canada") || c.Contains("brazil")) return 3;
        return 4;
    }

    private static long[] Split(long total, double[] weights)
    {
        var sum = weights.Sum();
        return weights.Select(w => sum > 0 ? (long)Math.Round(total * w / sum) : 0).ToArray();
    }

    private static int Seed(string text) => text.Aggregate(7, (h, ch) => unchecked(h * 31 + ch));
}
