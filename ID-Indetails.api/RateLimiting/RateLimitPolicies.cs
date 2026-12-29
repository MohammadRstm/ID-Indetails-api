namespace ID_Indetails.api.RateLimiting;

/// <summary>Names of the rate-limit policies used with <c>[EnableRateLimiting]</c>.</summary>
public static class RateLimitPolicies
{
    /// <summary>Endpoints that take passwords or tokens: slows down guessing.</summary>
    public const string Auth = "auth";

    /// <summary>Session refreshes: per IP, roomier than <see cref="Auth"/>, since the refresh token itself is the secret.</summary>
    public const string Refresh = "refresh";

    /// <summary>A signed-in person's own password checks (change password or sign-in address): per user.</summary>
    public const string Credential = "credential";

    /// <summary>Requests that email an address the caller chooses (invoices, quotes, BOQs, invitations): per user.</summary>
    public const string Email = "email";

    /// <summary>The demo server's new access code and reset: per IP, per hour.</summary>
    public const string Demo = "demo";

    /// <summary>The developer-only setup endpoint.</summary>
    public const string Setup = "setup";

    /// <summary>Heavy exports (CSV): per signed-in user.</summary>
    public const string Export = "export";

    /// <summary>A document drawn again as it is typed: per signed-in user, with more room than an export.</summary>
    public const string Preview = "preview";

    /// <summary>File uploads: per signed-in user.</summary>
    public const string Upload = "upload";

    /// <summary>Messages to the developer, which send an email each: per signed-in person (staff or client), per hour.</summary>
    public const string BugReport = "bug-report";

    /// <summary>Questions to Proton, which call a paid model: per signed-in user.</summary>
    public const string Proton = "proton";

    /// <summary>A client's chat messages and comments, per portal account.</summary>
    public const string PortalWrite = "portal-write";

    /// <summary>The public website's contact form, which emails the company: per IP, per hour.</summary>
    public const string WebsiteContact = "website-contact";

    /// <summary>The careers page's applications, each a CV kept and an email sent: per IP, per hour. Roomier than the contact form, as many phones share one address.</summary>
    public const string CareersApplication = "careers-application";

    /// <summary>The Website area's analytics, each new period of which asks Google Analytics: per signed-in user.</summary>
    public const string WebsiteAnalytics = "website-analytics";
}

/// <summary>Where the public website's API lives: no sign-in, read-only apart from the contact form and job applications.</summary>
public static class PublicWebsitePaths
{
    public const string Prefix = "/api/public/website";

    /// <summary>The address a website picture is served at.</summary>
    public static string File(long fileId) => $"{Prefix}/files/{fileId}";
}
