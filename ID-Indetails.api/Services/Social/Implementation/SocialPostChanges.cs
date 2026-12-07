using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// What every change to a post shares, whether to its text and places or to one of its pictures: the lock, what the
/// change does to where the post stands, and the checks a waiting post must keep passing
/// (docs/social-media.md, "Approval and scheduling").
/// </summary>
public sealed class SocialPostChanges(
    ISocialPostRepository posts,
    SocialPostViews views,
    SocialNotifier notifier,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    public const string NotFound = "Post not found.";

    /// <summary>The post, locked for this transaction and whole, once its status allows <paramref name="action"/>.</summary>
    public async Task<SocialPost> LockedAsync(long id, SocialPostAction action, CancellationToken cancellationToken)
    {
        await posts.LockAsync(id, cancellationToken);
        var post = await posts.GetAsync(id, forUpdate: true, cancellationToken) ?? throw new NotFoundException(NotFound);
        SocialPostFlow.Check(post.Status, action).ThrowIfDenied();
        return post;
    }

    public void RequireReady(SocialPost post, string lead)
    {
        var checks = views.Check(post);
        if (checks.Problems.Count > 0)
        {
            throw new BusinessRuleException(ErrorCodes.SocialPostNotReady, $"{lead} {string.Join(' ', checks.Problems)}");
        }
    }

    /// <summary>The same check for scheduling through Proton: pictures still being prepared don't stop it (<see cref="SocialPostRules.BesidesPreparing"/>).</summary>
    public void RequireReadyBesidesPreparing(SocialPost post, string lead)
    {
        var problems = SocialPostRules.BesidesPreparing(views.Check(post).Problems);
        if (problems.Count > 0)
        {
            throw new BusinessRuleException(ErrorCodes.SocialPostNotReady, $"{lead} {string.Join(' ', problems)}");
        }
    }

    /// <summary>
    /// What a change to a post's content does to where it stands. A post that failed everywhere is a draft again; a
    /// scheduled one stays scheduled when whoever changed it publishes, and otherwise waits for approval again
    /// (returned as true, so whoever publishes is told once it is saved).
    /// </summary>
    public bool Changed(SocialPost post, bool publishes, DateTime now)
    {
        var before = post.Status;
        post.Status = SocialPostFlow.AfterChange(before, publishes);
        post.UpdatedAt = now;
        post.UpdatedById = currentUser.Id;
        if (before == SocialPostStatus.Failed)
        {
            // nothing of it went out: every place is still to send
            post.ScheduledAt = null;
            post.PublishedAt = null;
            ResetTargets(post);
            return false;
        }

        if (before != SocialPostStatus.Scheduled)
        {
            return false;
        }

        if (publishes)
        {
            // whoever publishes stands behind what it now says
            post.ApprovedById = currentUser.Id;
            post.ApprovedAt = now;
            return false;
        }

        post.SubmittedById = currentUser.Id;
        post.SubmittedAt = now;
        post.ApprovedById = null;
        post.ApprovedAt = null;
        return true;
    }

    /// <summary>
    /// Saves a change to a locked post. With <paramref name="mustStayReady"/>, a post that was waiting to go out is read
    /// again as saved and refused when it no longer passes the checks, which undoes the save with the transaction.
    /// </summary>
    public async Task SaveAsync(SocialPost post, SocialPostStatus before, bool waitsAgain, bool mustStayReady, CancellationToken cancellationToken)
    {
        await notifier.ChangedAsync(cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var check = mustStayReady && SocialPostFlow.MustStayReady(before);
        if (!check && !waitsAgain)
        {
            return;
        }

        // with the pictures and places it now has
        var saved = await posts.GetAsync(post.Id, cancellationToken: cancellationToken) ?? throw new NotFoundException(NotFound);
        if (check)
        {
            RequireReady(saved, "This post is waiting to go out, and it couldn't with this change. Move it back to drafts to keep working on it.");
        }

        if (waitsAgain)
        {
            await notifier.SubmittedAsync(saved, currentUser.Id, changed: true, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    public static void ResetTargets(SocialPost post)
    {
        foreach (var target in post.Targets)
        {
            Reset(target);
        }
    }

    /// <summary>Makes a target one that has never been sent.</summary>
    public static void Reset(SocialPostTarget target)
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
