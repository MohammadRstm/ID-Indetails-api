using ID_Indetails.api.Business.Website;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Website;
using ID_Indetails.api.DTO.Response.Website;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.RateLimiting;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Repositories.Files.Abstraction;
using ID_Indetails.api.Repositories.Website.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Email.Abstraction;
using ID_Indetails.api.Services.Email.Implementation;
using ID_Indetails.api.Services.Files.Abstraction;
using ID_Indetails.api.Services.Files.Implementation;
using ID_Indetails.api.Services.Geocoding.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using ID_Indetails.api.Services.Website.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Website.Implementation;

/// <summary>
/// The public website's reads: only published projects, and only what the website shows, never anything internal.
/// Its contact form emails the company's own address, else the fallback address of the settings.
/// </summary>
public sealed class PublicWebsiteService(
    IWebsiteRepository website,
    ICompanyRepository company,
    IFileRepository files,
    IPictureSizes sizes,
    IEmailSender emailSender,
    ISocialEnquiriesService enquiries,
    IPlaceDirectory directory,
    IOptions<EmailOptions> emailOptions,
    IOptions<WebsiteContactOptions> contactOptions,
    IClock clock,
    ILogger<PublicWebsiteService> logger) : IPublicWebsiteService
{
    private const string ProjectNotFound = "Project not found.";

    public async Task<IReadOnlyList<PublicWebsiteProject>> ProjectsAsync(CancellationToken cancellationToken = default)
    {
        var projects = await website.ProjectsAsync(publishedOnly: true, cancellationToken);
        var linked = await LinkedAsync(projects, cancellationToken);
        return projects.Select(p => Public(p, linked)).OfType<PublicWebsiteProject>().ToList();
    }

    public async Task<PublicWebsiteProject> ProjectAsync(string slug, CancellationToken cancellationToken = default)
    {
        var project = await website.PublishedProjectAsync(slug, cancellationToken) ?? throw new NotFoundException(ProjectNotFound);
        return Public(project, await LinkedAsync([project], cancellationToken)) ?? throw new NotFoundException(ProjectNotFound);
    }

    public async Task<IReadOnlyList<PublicWebsiteOffering>> ServicesAsync(CancellationToken cancellationToken = default)
        => (await website.ListAsync<WebsiteOffering>(cancellationToken: cancellationToken))
            .Select(s => new PublicWebsiteOffering(s.Id, s.Title, s.Description)).ToList();

    public async Task<IReadOnlyList<PublicWebsiteLocation>> LocationsAsync(CancellationToken cancellationToken = default)
        => (await website.ListAsync<WebsiteLocation>(cancellationToken: cancellationToken))
            .Select(l => new PublicWebsiteLocation(l.Id, l.City, l.Country, CodeOf(l.Country), l.Latitude, l.Longitude, l.Address, l.Phone)).ToList();

    public async Task<PublicWebsiteContact> ContactAsync(CancellationToken cancellationToken = default)
        => new((await company.GetSettingsAsync(cancellationToken: cancellationToken))?.ContactEmail);

    public async Task<IReadOnlyList<PublicWebsiteSocialLink>> SocialLinksAsync(CancellationToken cancellationToken = default)
        => (await website.ListAsync<WebsiteSocialLink>(cancellationToken: cancellationToken))
            .Select(l => new PublicWebsiteSocialLink(l.Id, l.Label, l.Url)).ToList();

    public async Task<PublicWebsiteSettings> SettingsAsync(CancellationToken cancellationToken = default)
    {
        var settings = await company.GetSettingsAsync(cancellationToken: cancellationToken);
        return new(
            settings?.WebsiteFaviconFileId is { } id ? PublicWebsitePaths.File(id) : null,
            settings?.WebsiteUnderConstructionSince is not null);
    }

    public async Task<FileContent> OpenFileAsync(long fileId, int? size = null, CancellationToken cancellationToken = default)
    {
        var file = await website.IsPublicFileAsync(fileId, cancellationToken) ? await files.GetAsync(fileId, cancellationToken) : null;
        // never the original: the website gets a re-encoded copy, the largest it shows at most, or nothing at all
        return (file is null ? null : await sizes.OpenCopyAsync(file, Math.Min(size ?? Pictures.MaxEdge, Pictures.MaxEdge), cancellationToken))
            ?? throw new NotFoundException("Picture not found.");
    }

    public async Task SendContactMessageAsync(WebsiteContactMessageRequest request, CancellationToken cancellationToken = default)
    {
        if (WebsiteContactRules.IsRobot(request.Website))
        {
            return;
        }

        var fallback = contactOptions.Value.FallbackAddress;
        var to = (await company.GetSettingsAsync(cancellationToken: cancellationToken))?.ContactEmail
            ?? (fallback.Length > 0 ? fallback : null)
            ?? throw new ServiceUnavailableException(ErrorCodes.WebsiteContactUnavailable, "Messages can't be sent right now. Please email us instead.");
        var message = new WebsiteContactMessage(
            request.Name.Trim(), request.Email.Trim(), string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(), request.Message.Trim(), clock.UtcNow);
        try
        {
            await emailSender.SendAsync(WebsiteEmails.ContactMessage(emailOptions.Value.ProductName, to, message), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "A website contact message couldn't be emailed.");
            throw new ServiceUnavailableException(
                ErrorCodes.EmailDeliveryFailed, "Your message couldn't be sent right now. Please try again in a few minutes.", exception);
        }

        // kept only once it was sent, and never at the visitor's cost: the company already has the email
        try
        {
            await enquiries.KeepAsync(message, request.Source, request.Medium, request.Campaign, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "A website contact message was emailed but couldn't be kept as an enquiry.");
        }
    }

    /// <summary>The country's ISO code; names are always ones of the lists, so it is found.</summary>
    private string CodeOf(string country) => directory.Country(country)?.Code ?? string.Empty;

    private Task<IReadOnlyDictionary<long, SystemProjectFacts>> LinkedAsync(IEnumerable<WebsiteProject> projects, CancellationToken cancellationToken)
        => website.SystemProjectsAsync(projects.Where(p => p.ProjectId is not null).Select(p => p.ProjectId!.Value).ToList(), cancellationToken);

    /// <summary>The project as the website reads it, or null when it lacks something the website needs.</summary>
    private PublicWebsiteProject? Public(WebsiteProject p, IReadOnlyDictionary<long, SystemProjectFacts> linked)
    {
        var (status, year) = WebsiteProjectService.Shown(p, p.ProjectId is { } id ? linked.GetValueOrDefault(id) : null);
        if (status is null || year is null || p.Country is null || p.Latitude is null || p.Longitude is null
            || p.Description is null || p.ThumbnailFileId is null || p.HeroFileId is null)
        {
            return null;
        }

        return new PublicWebsiteProject(
            p.Id,
            p.Slug,
            p.Title,
            WebsiteRules.TypeKey(p.Type),
            p.Type,
            WebsiteRules.PublicStatus(status.Value),
            p.Client ?? string.Empty,
            new PublicPlace(p.City, p.Country, CodeOf(p.Country), p.Latitude.Value, p.Longitude.Value, p.PositionApproximate),
            year.Value,
            p.Description,
            PublicWebsitePaths.File(p.ThumbnailFileId.Value),
            new PublicImage(PublicWebsitePaths.File(p.HeroFileId.Value), p.HeroAlt ?? p.Title),
            p.Images.Where(i => !i.Concept).OrderBy(i => i.Position)
                .Select(i => new PublicImage(PublicWebsitePaths.File(i.FileId), i.Alt))
                .ToList(),
            p.ConceptDescription,
            p.Images.Where(i => i.Concept).OrderBy(i => i.Position).Take(WebsiteRules.MaxConceptImages)
                .Select(i => new PublicImage(PublicWebsitePaths.File(i.FileId), i.Alt))
                .ToList(),
            p.ConveyorOrder is not null,
            p.ConveyorOrder);
    }
}
