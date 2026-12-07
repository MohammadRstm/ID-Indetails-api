using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Repositories.Website.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Campaigns: a named run of posts about one thing, usually a project (docs/social-media.md, "Campaigns"). A campaign
/// may be about a website project, whose content is public, and about a system project, which is named only to people
/// who can see that project's domain.
/// </summary>
public sealed class SocialCampaignService(
    ISocialCampaignRepository campaigns,
    ISocialPostRepository posts,
    IWebsiteRepository website,
    IHolidayCalendar holidays,
    SocialPostViews views,
    SocialNotifier notifier,
    ICurrentUser currentUser,
    IPermissionService permissions,
    IUnitOfWork unitOfWork,
    IClock clock) : ISocialCampaignService
{
    private const string NotFound = "Campaign not found.";

    /// <summary>More campaigns than the company will plan in years; the list shows the newest.</summary>
    private const int MaxListed = 200;

    private const int MaxPosts = 100;

    private const int BriefStart = 200;

    public async Task<SocialCampaignsResponse> ListAsync(CancellationToken cancellationToken = default)
    {
        var found = await campaigns.ListAsync(MaxListed, cancellationToken);
        var counts = await campaigns.PostCountsAsync(found.Select(c => c.Id).ToList(), cancellationToken);
        var names = await posts.NamesAsync(found.Select(c => c.CreatedById).Distinct().ToList(), cancellationToken);
        var projects = await ProjectsAsync(found, cancellationToken);
        var items = found.Select(c =>
        {
            var count = counts.GetValueOrDefault(c.Id) ?? new SocialCampaignRules.PostCounts(0, 0, 0, 0);
            return new SocialCampaignSummaryResponse(
                c.Id,
                c.Name,
                c.Brief is { Length: > BriefStart } brief ? brief[..BriefStart] : c.Brief,
                projects.Website(c),
                projects.System(c),
                count.Total,
                count.Drafts,
                count.Waiting,
                count.Out,
                c.ByProton,
                names.TryGetValue(c.CreatedById, out var name) ? new PersonRefResponse(c.CreatedById, name) : null,
                c.CreatedAt,
                c.UpdatedAt);
        }).ToList();
        return new SocialCampaignsResponse(items, (await views.AccessAsync(cancellationToken)).Manage);
    }

    public async Task<SocialCampaignResponse> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var campaign = await campaigns.GetAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound);
        var names = await posts.NamesAsync([campaign.CreatedById], cancellationToken);
        var projects = await ProjectsAsync([campaign], cancellationToken);
        var listed = await views.ToResponseAsync(
            await campaigns.PostsAsync(id, MaxPosts, cancellationToken), 1, MaxPosts, 0, cancellationToken);
        return new SocialCampaignResponse(
            campaign.Id,
            campaign.Name,
            campaign.Brief,
            projects.Website(campaign),
            projects.System(campaign),
            campaign.ByProton,
            names.TryGetValue(campaign.CreatedById, out var name) ? new PersonRefResponse(campaign.CreatedById, name) : null,
            campaign.CreatedAt,
            campaign.UpdatedAt,
            listed.Items,
            listed.CanManage,
            listed.LinksExpireAt);
    }

    public async Task<SocialCampaignResponse> CreateAsync(SocialCampaignRequest request, bool byProton = false, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var campaign = new SocialCampaign { CreatedById = currentUser.Id, CreatedAt = now, ByProton = byProton };
        await ApplyAsync(campaign, request, now, cancellationToken);
        campaigns.Add(campaign);
        await notifier.ChangedAsync(cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetAsync(campaign.Id, cancellationToken);
    }

    public async Task<SocialCampaignResponse> UpdateAsync(long id, SocialCampaignRequest request, CancellationToken cancellationToken = default)
    {
        var campaign = await campaigns.GetAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        await ApplyAsync(campaign, request, clock.UtcNow, cancellationToken);
        await notifier.ChangedAsync(cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var campaign = await campaigns.GetAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        campaign.DeletedAt = clock.UtcNow;
        await notifier.ChangedAsync(cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        // its posts stay, as posts of no campaign
        await campaigns.ReleasePostsAsync(id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<SocialPostResponse> SetPostCampaignAsync(long postId, SetSocialPostCampaignRequest request, CancellationToken cancellationToken = default)
    {
        if (request.CampaignId is { } campaignId && await campaigns.GetAsync(campaignId, cancellationToken: cancellationToken) is null)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "campaignId", "That campaign no longer exists.");
        }

        if (!await campaigns.SetPostCampaignAsync(postId, request.CampaignId, cancellationToken))
        {
            throw new NotFoundException(SocialPostChanges.NotFound);
        }

        await notifier.ChangedAsync(cancellationToken);
        var post = await posts.GetAsync(postId, cancellationToken: cancellationToken) ?? throw new NotFoundException(SocialPostChanges.NotFound);
        return await views.ToResponseAsync(post, cancellationToken);
    }

    public async Task<SocialIdeasResponse> IdeasAsync(CancellationToken cancellationToken = default)
    {
        var planned = await campaigns.PlannedWebsiteProjectIdsAsync(cancellationToken);
        var projects = (await website.ProjectsAsync(publishedOnly: true, cancellationToken))
            .Where(p => !planned.Contains(p.Id))
            .Take(SocialCampaignRules.IdeaProjects)
            .Select(p => new SocialIdeaProjectResponse(p.Id, p.Title, p.Type, p.Year, SocialAssetService.WebsitePictureCount(p)))
            .ToList();
        var today = clock.CompanyToday;
        var until = today.AddDays(SocialCampaignRules.IdeaHolidayDays);
        var days = (await holidays.DaysAsync(cancellationToken))
            .Where(d => d.Key >= today && d.Key <= until)
            .OrderBy(d => d.Key)
            .Select(d => new SocialCalendarHolidayResponse(d.Key, d.Value))
            .ToList();
        return new SocialIdeasResponse(projects, days);
    }

    private async Task ApplyAsync(SocialCampaign campaign, SocialCampaignRequest request, DateTime now, CancellationToken cancellationToken)
    {
        if (request.WebsiteProjectId is { } websiteProjectId
            && (await website.ProjectsAsync(publishedOnly: false, cancellationToken)).All(p => p.Id != websiteProjectId))
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "websiteProjectId", "That website project no longer exists.");
        }

        // a system project is set, changed or taken off only by someone who can see it; for anyone else it stays as it was
        var projectId = request.ProjectId;
        if (projectId != campaign.ProjectId)
        {
            var access = await permissions.GetAccessAsync(currentUser.Id, cancellationToken);
            var involved = new[] { projectId, campaign.ProjectId }.Where(id => id is not null).Select(id => id!.Value).ToList();
            var facts = await website.SystemProjectsAsync(involved, cancellationToken);
            bool Sees(long id) => facts.GetValueOrDefault(id) is { } project && access.CanSee(project.DomainCode);
            if (campaign.ProjectId is { } current && !Sees(current))
            {
                projectId = current;
            }
            else if (projectId is { } wanted && !Sees(wanted))
            {
                throw new RequestValidationException(ErrorCodes.ValidationFailed, "projectId", "Choose a project you can open.");
            }
        }

        campaign.Name = request.Name.Trim();
        campaign.Brief = string.IsNullOrWhiteSpace(request.Brief) ? null : request.Brief.Trim();
        campaign.WebsiteProjectId = request.WebsiteProjectId;
        campaign.ProjectId = projectId;
        campaign.UpdatedAt = now;
    }

    /// <summary>The projects these campaigns are about, as the caller may see them.</summary>
    private async Task<CampaignProjects> ProjectsAsync(IReadOnlyCollection<SocialCampaign> found, CancellationToken cancellationToken)
    {
        var websiteProjects = found.Any(c => c.WebsiteProjectId is not null)
            ? (await website.ProjectsAsync(publishedOnly: false, cancellationToken))
                .ToDictionary(p => p.Id, p => new SocialCampaignProjectResponse(p.Id, p.Title, p.Published ? p.ThumbnailFileId ?? p.HeroFileId : null))
            : [];
        var systemIds = found.Where(c => c.ProjectId is not null).Select(c => c.ProjectId!.Value).Distinct().ToList();
        var access = await permissions.GetAccessAsync(currentUser.Id, cancellationToken);
        var system = systemIds.Count == 0 ? null : await website.SystemProjectsAsync(systemIds, cancellationToken);
        return new CampaignProjects(websiteProjects, system, access);
    }

    private sealed record CampaignProjects(
        IReadOnlyDictionary<long, SocialCampaignProjectResponse> WebsiteProjects, IReadOnlyDictionary<long, SystemProjectFacts>? SystemFacts, UserAccess Access)
    {
        public SocialCampaignProjectResponse? Website(SocialCampaign campaign)
            => campaign.WebsiteProjectId is { } id ? WebsiteProjects.GetValueOrDefault(id) : null;

        public SocialCampaignProjectResponse? System(SocialCampaign campaign)
            => campaign.ProjectId is { } id && SystemFacts?.GetValueOrDefault(id) is { } facts && Access.CanSee(facts.DomainCode)
                ? new SocialCampaignProjectResponse(id, facts.Title)
                : null;
    }
}
