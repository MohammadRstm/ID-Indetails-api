using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Social.Implementation;

public sealed class SocialPostService(
    ISocialPostRepository posts,
    ISocialRepository social,
    IContentStore store,
    SocialPostViews views,
    SocialPublishSignal signal,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<MetaOptions> meta,
    IOptions<SocialPublishingOptions> publishing) : ISocialPostService
{
    private const string NotFound = "Post not found.";

    public async Task<SocialPostsResponse> ListAsync(SocialPostsQuery query, CancellationToken cancellationToken = default)
    {
        var from = query.From is { } first ? clock.CompanyDayStartUtc(first) : (DateTime?)null;
        var to = query.To is { } last ? clock.CompanyDayStartUtc(last.AddDays(1)) : (DateTime?)null;
        var (items, total) = await posts.ListAsync(new SocialPostFilter(query.Status, from, to, query.Page, query.PageSize), cancellationToken);
        return await views.ToResponseAsync(items, query.Page, query.PageSize, total, cancellationToken);
    }

    public async Task<SocialPostResponse> GetAsync(long id, CancellationToken cancellationToken = default)
        => await views.ToResponseAsync(await posts.GetAsync(id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound), cancellationToken);

    public async Task<SocialPostOptionsResponse> OptionsAsync(CancellationToken cancellationToken = default)
    {
        var accounts = await social.ListAccountsAsync(cancellationToken: cancellationToken);
        return new SocialPostOptionsResponse(
            meta.Value.Enabled,
            accounts.Where(a => a.Status != SocialAccountStatus.Disconnected)
                .Select(a => new SocialPostAccountResponse(a.Id, a.Platform, a.Name, a.Status, SocialPostRules.PlacementsOf(a.Platform)))
                .ToList(),
            new SocialPostLimitsResponse(
                SocialPostRules.InstagramCaptionLength,
                SocialPostRules.FacebookCaptionLength,
                SocialPostRules.InstagramHashtags,
                SocialPostRules.InstagramMentions,
                SocialPostRules.AltTextLength,
                publishing.Value.InstagramPictures,
                SocialPostRules.MaxMedia,
                SocialPostRules.PillarLength),
            await posts.PillarsAsync(cancellationToken));
    }

    public async Task<SocialPostResponse> CreateAsync(SocialPostRequest request, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var post = new SocialPost { Status = SocialPostStatus.Draft, CreatedById = currentUser.Id, CreatedAt = now };
        await ApplyAsync(post, request, now, cancellationToken);
        posts.Add(post);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetAsync(post.Id, cancellationToken);
    }

    public async Task<SocialPostResponse> UpdateAsync(long id, SocialPostRequest request, CancellationToken cancellationToken = default)
    {
        var post = await EditableAsync(id, cancellationToken);
        var gone = await ApplyAsync(post, request, clock.UtcNow, cancellationToken);
        if (post.Status == SocialPostStatus.Failed)
        {
            // nothing of it went out: it is a draft again, with every place still to send
            post.Status = SocialPostStatus.Draft;
            post.ScheduledAt = null;
            post.PublishedAt = null;
            foreach (var target in post.Targets)
            {
                Reset(target);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await SocialAssetService.DeleteObjectsAsync(store, gone, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var post = await EditableAsync(id, cancellationToken);
        var gone = post.Media.SelectMany(m => m.Renders).Select(r => r.StorageKey).ToList();
        foreach (var render in post.Media.SelectMany(m => m.Renders).ToList())
        {
            posts.Remove(render);
        }

        post.DeletedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await SocialAssetService.DeleteObjectsAsync(store, gone, cancellationToken);
    }

    public async Task<SocialPostResponse> PublishNowAsync(long id, CancellationToken cancellationToken = default)
    {
        var post = await EditableAsync(id, cancellationToken);
        RequireConnected();
        var checks = views.Check(post);
        if (checks.Problems.Count > 0)
        {
            throw new BusinessRuleException(ErrorCodes.SocialPostNotReady, $"This post can't go out yet. {string.Join(' ', checks.Problems)}");
        }

        var now = clock.UtcNow;
        post.Status = SocialPostStatus.Scheduled;
        post.ScheduledAt = now;
        post.PublishedAt = null;
        post.ApprovedById = currentUser.Id;
        post.ApprovedAt = now;
        foreach (var target in post.Targets)
        {
            Reset(target);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return await GetAsync(id, cancellationToken);
    }

    public async Task<SocialPostResponse> RetryAsync(long id, CancellationToken cancellationToken = default)
    {
        var post = await posts.GetAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        var failed = post.Targets.Where(t => t.Status is SocialTargetStatus.Failed or SocialTargetStatus.Missed).ToList();
        if (post.Status is not (SocialPostStatus.PartlyPublished or SocialPostStatus.Failed) || failed.Count == 0)
        {
            throw new BusinessRuleException(ErrorCodes.SocialPostLocked, "Nothing of this post is waiting to be sent again.");
        }

        RequireConnected();
        foreach (var target in failed)
        {
            Reset(target);
        }

        post.Status = SocialPostStatus.Publishing;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        signal.Wake();
        return await GetAsync(id, cancellationToken);
    }

    public async Task<SocialPostResponse> ResolveTargetAsync(
        long id, long targetId, ResolveSocialTargetRequest request, CancellationToken cancellationToken = default)
    {
        var post = await posts.GetAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        var target = post.Targets.SingleOrDefault(t => t.Id == targetId) ?? throw new NotFoundException(NotFound);
        if (target.Status != SocialTargetStatus.Unknown)
        {
            throw new BusinessRuleException(ErrorCodes.SocialPostLocked, "Hourline already knows what became of this one.");
        }

        var now = clock.UtcNow;
        if (request.Published)
        {
            target.Status = SocialTargetStatus.Published;
            target.PublishedAt = now;
            target.ErrorMessage = null;
        }
        else
        {
            target.Status = SocialTargetStatus.Failed;
            target.ErrorMessage = "It didn't reach the platform. It can be sent again.";
        }

        // its last step is settled either way, so a retry starts that step afresh
        target.Progress = null;
        post.Status = SocialPostRules.StatusOf(post.Targets.Select(t => t.Status).ToList());
        post.PublishedAt ??= now;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    /// <summary>A post nothing of which has reached a platform, to change, remove or send.</summary>
    private async Task<SocialPost> EditableAsync(long id, CancellationToken cancellationToken)
    {
        var post = await posts.GetAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        return SocialPostViews.IsEditable(post.Status)
            ? post
            : throw new BusinessRuleException(
                ErrorCodes.SocialPostLocked,
                post.Status is SocialPostStatus.Published or SocialPostStatus.PartlyPublished
                    ? "This post is already out, so it can't be changed or removed here."
                    : "This post is on its way out, so it can't be changed now.");
    }

    private void RequireConnected()
    {
        if (!meta.Value.Enabled)
        {
            throw new ServiceUnavailableException(ErrorCodes.SocialNotConfigured, SocialRules.NotConfiguredMessage);
        }
    }

    /// <summary>
    /// Writes the request into the post, keeping the pictures and places it already had (and what was made ready for
    /// them). Returns the storage keys of what was made ready for pictures taken out, to delete once this is saved.
    /// </summary>
    private async Task<IReadOnlyList<string>> ApplyAsync(SocialPost post, SocialPostRequest request, DateTime now, CancellationToken cancellationToken)
    {
        var assets = (await social.GetAssetsAsync(request.Media.Select(m => m.AssetId).ToList(), cancellationToken))
            .Where(a => a.DeletedAt is null).ToDictionary(a => a.Id);
        if (request.Media.FirstOrDefault(m => !assets.ContainsKey(m.AssetId)) is not null)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "media", "One of the pictures is no longer in the library.");
        }

        var accounts = (await social.ListAccountsAsync(cancellationToken: cancellationToken)).ToDictionary(a => a.Id);
        foreach (var target in request.Targets)
        {
            if (!accounts.TryGetValue(target.AccountId, out var account) || !SocialPostRules.PlacementsOf(account.Platform).Contains(target.Placement))
            {
                throw new RequestValidationException(ErrorCodes.ValidationFailed, "targets", "One of the places to post to isn't available.");
            }
        }

        post.Caption = request.Caption.Trim();
        post.Pillar = string.IsNullOrWhiteSpace(request.Pillar) ? null : request.Pillar.Trim();
        post.UpdatedAt = now;
        post.UpdatedById = currentUser.Id;

        var gone = new List<string>();
        foreach (var media in post.Media.Where(m => request.Media.All(r => r.AssetId != m.AssetId)).ToList())
        {
            gone.AddRange(media.Renders.Select(r => r.StorageKey));
            post.Media.Remove(media);
            posts.Remove(media);
        }

        for (var position = 0; position < request.Media.Count; position++)
        {
            var wanted = request.Media[position];
            var media = post.Media.SingleOrDefault(m => m.AssetId == wanted.AssetId);
            if (media is null)
            {
                media = new SocialPostMedia { AssetId = wanted.AssetId };
                post.Media.Add(media);
            }

            media.Position = position;
            media.AltText = string.IsNullOrWhiteSpace(wanted.AltText) ? null : wanted.AltText.Trim();
        }

        foreach (var target in post.Targets.Where(t => !request.Targets.Any(r => r.AccountId == t.AccountId && r.Placement == t.Placement)).ToList())
        {
            post.Targets.Remove(target);
            posts.Remove(target);
        }

        foreach (var wanted in request.Targets)
        {
            var target = post.Targets.SingleOrDefault(t => t.AccountId == wanted.AccountId && t.Placement == wanted.Placement);
            if (target is null)
            {
                target = new SocialPostTarget { AccountId = wanted.AccountId, Placement = wanted.Placement, Status = SocialTargetStatus.Pending };
                post.Targets.Add(target);
            }

            target.Caption = string.IsNullOrWhiteSpace(wanted.Caption) ? null : wanted.Caption.Trim();
        }

        return gone;
    }

    /// <summary>Makes a target one that has never been sent.</summary>
    private static void Reset(SocialPostTarget target)
    {
        target.Status = SocialTargetStatus.Pending;
        target.Progress = null;
        target.Attempts = 0;
        target.NextAttemptAt = null;
        target.ErrorMessage = null;
        target.PublishingStartedAt = null;
        target.ExternalId = null;
        target.Permalink = null;
        target.PublishedAt = null;
    }
}
