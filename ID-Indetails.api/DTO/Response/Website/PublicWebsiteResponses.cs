using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Website;

// What the public website reads (docs/website.md). The shapes are the website's own; picture addresses are paths on
// this API (/api/public/website/files/{id}).

public sealed record PublicImage(string Src, string Alt);

/// <param name="City">Null when the project is placed in its country alone.</param>
/// <param name="CountryCode">ISO 3166-1 alpha-2, upper case ("LB").</param>
/// <param name="Approximate">The point was picked near the city or a town of the country, as no coordinates were given.</param>
public sealed record PublicPlace(string? City, string Country, string CountryCode, decimal Lat, decimal Lng, bool Approximate);

/// <param name="Type">The key the site filters by, like a page address ("villa", "beach-house").</param>
/// <param name="TypeLabel">The type as shown ("Villa", "Beach house").</param>
/// <param name="Status">"in-progress" or "completed".</param>
/// <param name="Client">Empty when the website names no client.</param>
/// <param name="Thumbnail">The portrait picture's address.</param>
public sealed record PublicWebsiteProject(
    long Id,
    string Slug,
    string Title,
    string Type,
    string TypeLabel,
    string Status,
    string Client,
    PublicPlace Location,
    int Year,
    string Description,
    string Thumbnail,
    PublicImage Hero,
    IReadOnlyList<PublicImage> Gallery,
    string? ConceptDescription,
    IReadOnlyList<PublicImage> ConceptImages,
    bool ShowInConveyor,
    int? ConveyorOrder);

public sealed record PublicWebsiteOffering(long Id, string Title, string Description);

public sealed record PublicWebsiteLocation(long Id, string City, string Country, string CountryCode, decimal Lat, decimal Lng, string Address, string Phone);

/// <param name="Email">Null until the company sets one.</param>
public sealed record PublicWebsiteContact(string? Email);

public sealed record PublicWebsiteSocialLink(long Id, string Label, string Url);

/// <param name="FaviconUrl">Null until a favicon is chosen.</param>
/// <param name="UnderConstruction">The website shows only its construction page, Contact and Privacy.</param>
public sealed record PublicWebsiteSettings(string? FaviconUrl, bool UnderConstruction);

/// <summary>A job's pay, a month's, when the job shows it: a range, or only its bottom or top.</summary>
public sealed record PublicJobPay(decimal? Min, decimal? Max, string Currency);

/// <param name="CountryCode">ISO 3166-1 alpha-2, upper case ("LB").</param>
/// <param name="ClosesOn">The last day it takes applications; null when it has none.</param>
/// <param name="OpenedAt">When it was posted (JobPosting's datePosted).</param>
public sealed record PublicJobSummary(
    string Slug,
    string Title,
    string City,
    string Country,
    string CountryCode,
    JobWorkplace Workplace,
    JobContractType ContractType,
    PublicJobPay? Pay,
    DateOnly? ClosesOn,
    DateTime OpenedAt);

/// <param name="Portfolio">Whether the form asks for a portfolio link.</param>
public sealed record PublicJob(
    PublicJobSummary Summary,
    string Description,
    IReadOnlyList<string> MustHave,
    IReadOnlyList<string> NiceToHave,
    JobPortfolioRule Portfolio);

/// <summary>The careers page: every job taking applications, newest first. The general form is always there.</summary>
public sealed record PublicCareers(IReadOnlyList<PublicJobSummary> Jobs);

/// <summary>A page of the website as crawlers read it, which the website's server puts into the app's page.</summary>
/// <param name="Status">200, 404 for an address that is no page, 503 while the website is under construction.</param>
/// <param name="Head">The tags for the page's head: title, description, canonical address, link previews, schema.org data.</param>
/// <param name="Body">The page's text and links as HTML, for crawlers and browsers without scripts.</param>
public sealed record PublicWebsitePage(int Status, string Head, string Body);
