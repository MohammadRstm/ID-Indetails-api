using System.Text.Json;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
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

/// <summary>
/// Sends posts to their platforms (docs/social-media.md, "Publishing"). Posting twice is the mistake that can't be
/// taken back, so:
/// <list type="bullet">
/// <item>a target is claimed before it is sent, so two runs never send the same one;</item>
/// <item>each step the platform answers is saved at once (<see cref="Steps"/>), so a restart carries on from it;</item>
/// <item>before the one step that makes the post visible, that fact is saved first. If no answer comes back to it, the
/// target is never sent again on its own: Instagram is asked whether it went out, and for Facebook, which can't say,
/// it becomes <see cref="SocialTargetStatus.Unknown"/> for a person to settle.</item>
/// </list>
/// A refusal from the platform fails the target with what it said. A platform that can't be reached before that last
/// step is tried again later, a few times.
/// </summary>
public sealed class SocialPublisher(
    ISocialPostRepository posts,
    IMetaClient meta,
    IContentStore store,
    SocialRenderer renderer,
    SocialNotifier notifier,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<MetaOptions> metaOptions,
    IOptions<SocialPublishingOptions> options,
    ILogger<SocialPublisher> logger) : ISocialPublisher
{
    private const string UnknownNote =
        "No answer came back when this was sent, so it may or may not be out. Look at the page, then say whether it is there.";

    private const string MissedNote = "Hourline wasn't running at its time, so it wasn't sent. Send it again, or set a new time.";

    /// <summary>How long to wait before each new try when the platform can't be reached.</summary>
    private static readonly TimeSpan[] Waits = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)];

    /// <summary>How many times Instagram is asked whether it has finished preparing a post, a minute apart.</summary>
    private const int MaxPreparingChecks = 10;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What the platform has answered so far for one target.</summary>
    private sealed class Steps
    {
        /// <summary>Facebook's id of each picture uploaded, by post picture.</summary>
        public Dictionary<long, string> Photos { get; set; } = [];

        /// <summary>Instagram's container of each carousel picture, by post picture.</summary>
        public Dictionary<long, string> Children { get; set; } = [];

        /// <summary>Instagram's container of the whole post.</summary>
        public string? Container { get; set; }

        public int PreparingChecks { get; set; }

        /// <summary>Set, and saved, just before the step that makes the post visible is sent.</summary>
        public bool LastStepSent { get; set; }
    }

    /// <summary>Stops a target with words to show: something of ours is missing, so trying again wouldn't help.</summary>
    private sealed class Stopped(string message) : Exception(message);

    private string? _pageToken;
    private bool _changed;

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        if (!metaOptions.Value.Enabled || !store.IsAvailable)
        {
            return 0;
        }

        var now = clock.UtcNow;
        var handled = 0;
        foreach (var due in await posts.DueAsync(now, cancellationToken))
        {
            var late = SocialPostFlow.IsLate(due.ScheduledAt, now, options.Value.LateAfterMinutes);
            if (!await posts.StartAsync(due.Id, late ? SocialPostStatus.Failed : SocialPostStatus.Publishing, now, cancellationToken))
            {
                // someone took it back or changed its time a moment ago
                continue;
            }

            _changed = true;
            if (late)
            {
                await MissAsync(due.Id, cancellationToken);
                handled++;
            }
        }

        foreach (var id in await posts.StaleTargetsAsync(now.AddMinutes(-options.Value.StaleAfterMinutes), cancellationToken))
        {
            if (await posts.GetTargetAsync(id, cancellationToken) is { Status: SocialTargetStatus.Publishing } cutOff)
            {
                await RecoverAsync(cutOff, cancellationToken);
                handled++;
            }
        }

        while (await posts.NextTargetAsync(clock.UtcNow, cancellationToken) is { } id)
        {
            var target = await posts.GetTargetAsync(id, cancellationToken);
            if (target is null || !await posts.ClaimTargetAsync(id, clock.UtcNow, cancellationToken))
            {
                // another run took it; the next look finds what is left
                break;
            }

            target.Status = SocialTargetStatus.Publishing;
            target.PublishingStartedAt = clock.UtcNow;
            await SendAsync(target, cancellationToken);
            handled++;
        }

        if (_changed || handled > 0)
        {
            // the area's open pages load their posts again
            await notifier.ChangedAsync(cancellationToken);
        }

        return handled;
    }

    /// <summary>A post found too long after its time: none of it is sent, and its people are told.</summary>
    private async Task MissAsync(long postId, CancellationToken cancellationToken)
    {
        await posts.MissTargetsAsync(postId, MissedNote, cancellationToken);
        if (await posts.GetAsync(postId, cancellationToken: cancellationToken) is { } missed)
        {
            logger.LogWarning("Post {PostId} was found too long after its time ({ScheduledAt:u}) and wasn't sent.", postId, missed.ScheduledAt);
            await notifier.MissedAsync(missed, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task SendAsync(SocialPostTarget target, CancellationToken cancellationToken)
    {
        var steps = Read(target);
        try
        {
            var post = target.Post;
            var shape = SocialPostRules.ShapeOf(target.Placement);
            var pictures = new List<(SocialPostMedia Media, string Url)>();
            foreach (var media in post.Media.OrderBy(m => m.Position))
            {
                var render = await renderer.EnsureAsync(media, shape, cancellationToken)
                    ?? throw new Stopped($"{media.Asset.Name} is no longer in storage, so the post couldn't be made ready.");
                pictures.Add((media, await LinkAsync(render, cancellationToken)));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            var caption = SocialPostRules.CaptionOf(post.Caption, target.Caption);
            if (target.Account.Platform == SocialPlatform.Facebook)
            {
                await FacebookAsync(target, steps, caption, pictures, cancellationToken);
            }
            else
            {
                await InstagramAsync(target, steps, caption, pictures, cancellationToken);
            }
        }
        catch (Stopped stopped)
        {
            Fail(target, stopped.Message);
        }
        catch (MetaRefusedException refused)
        {
            logger.LogWarning("Meta refused target {TargetId} of post {PostId}: {Message}", target.Id, target.PostId, refused.Message);
            Fail(target, $"The platform refused it: {refused.UserMessage ?? refused.Message}");
        }
        catch (ServiceUnavailableException) when (!cancellationToken.IsCancellationRequested)
        {
            if (steps.LastStepSent)
            {
                await SettleAsync(target, steps, cancellationToken);
            }
            else
            {
                TryLater(target);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // a fault of ours must not leave the target to be picked up and fail the same way for ever
            logger.LogError(exception, "Target {TargetId} of post {PostId} couldn't be sent.", target.Id, target.PostId);
            if (steps.LastStepSent)
            {
                target.Status = SocialTargetStatus.Unknown;
                target.ErrorMessage = UnknownNote;
            }
            else
            {
                Fail(target, "Something went wrong while this was made ready. It can be sent again.");
            }
        }

        await FinishAsync(target, steps, cancellationToken);
    }

    /// <summary>A target a restart cut off: carried on from what was saved, unless its last step had been sent.</summary>
    private async Task RecoverAsync(SocialPostTarget target, CancellationToken cancellationToken)
    {
        var steps = Read(target);
        if (steps.LastStepSent)
        {
            await SettleAsync(target, steps, cancellationToken);
        }
        else
        {
            target.Status = SocialTargetStatus.Pending;
        }

        await FinishAsync(target, steps, cancellationToken);
    }

    private async Task FacebookAsync(
        SocialPostTarget target, Steps steps, string caption, List<(SocialPostMedia Media, string Url)> pictures, CancellationToken cancellationToken)
    {
        var pageToken = _pageToken ??= await meta.GetPageTokenAsync(cancellationToken);
        string postId;
        if (target.Placement == SocialPlacement.Feed && pictures.Count == 1)
        {
            // one picture is a post of its own, made in one step
            var (media, url) = pictures[0];
            await LastStepAsync(target, steps, cancellationToken);
            var photo = await meta.AddPagePhotoAsync(pageToken, new MetaPagePhotoRequest(url, caption, media.AltText, Published: true), cancellationToken);
            postId = photo.PostId ?? photo.Id;
        }
        else
        {
            foreach (var (media, url) in pictures.Where(p => !steps.Photos.ContainsKey(p.Media.Id)))
            {
                var photo = await meta.AddPagePhotoAsync(pageToken, new MetaPagePhotoRequest(url, null, media.AltText, Published: false), cancellationToken);
                steps.Photos[media.Id] = photo.Id;
                await SaveAsync(target, steps, cancellationToken);
            }

            var photoIds = pictures.Select(p => steps.Photos[p.Media.Id]).ToList();
            await LastStepAsync(target, steps, cancellationToken);
            postId = target.Placement == SocialPlacement.Story
                ? await meta.AddPagePhotoStoryAsync(pageToken, photoIds[0], cancellationToken)
                : await meta.AddPagePostAsync(pageToken, caption, photoIds, cancellationToken);
        }

        await PublishedAsync(target, postId, cancellationToken);
        target.Permalink = await LinkOrNullAsync(() => meta.GetPagePostLinkAsync(pageToken, postId, cancellationToken));
    }

    private async Task InstagramAsync(
        SocialPostTarget target, Steps steps, string caption, List<(SocialPostMedia Media, string Url)> pictures, CancellationToken cancellationToken)
    {
        var account = target.Account.ExternalId;
        var quota = await meta.GetInstagramQuotaAsync(account, cancellationToken);
        if (quota.Total > 0 && quota.Used >= quota.Total)
        {
            Postpone(target, TimeSpan.FromHours(1), "Instagram's allowance of posts for 24 hours is used up. Hourline tries again in an hour.");
            return;
        }

        if (steps.Container is null)
        {
            if (target.Placement == SocialPlacement.Story)
            {
                steps.Container = await meta.AddInstagramContainerAsync(account, new MetaContainerRequest(pictures[0].Url, Story: true), cancellationToken);
            }
            else if (pictures.Count == 1)
            {
                steps.Container = await meta.AddInstagramContainerAsync(
                    account, new MetaContainerRequest(pictures[0].Url, caption, pictures[0].Media.AltText), cancellationToken);
            }
            else
            {
                foreach (var (media, url) in pictures.Where(p => !steps.Children.ContainsKey(p.Media.Id)))
                {
                    steps.Children[media.Id] = await meta.AddInstagramContainerAsync(
                        account, new MetaContainerRequest(url, AltText: media.AltText, CarouselItem: true), cancellationToken);
                    await SaveAsync(target, steps, cancellationToken);
                }

                steps.Container = await meta.AddInstagramContainerAsync(
                    account, new MetaContainerRequest(null, caption, Children: pictures.Select(p => steps.Children[p.Media.Id]).ToList()), cancellationToken);
            }

            await SaveAsync(target, steps, cancellationToken);
        }

        switch (await meta.GetInstagramContainerStatusAsync(steps.Container, cancellationToken))
        {
            case "FINISHED":
                await LastStepAsync(target, steps, cancellationToken);
                var mediaId = await meta.PublishInstagramContainerAsync(account, steps.Container, cancellationToken);
                await PublishedAsync(target, mediaId, cancellationToken);
                target.Permalink = await LinkOrNullAsync(() => meta.GetInstagramMediaLinkAsync(mediaId, cancellationToken));
                break;
            case "PUBLISHED":
                await PublishedAsync(target, null, cancellationToken);
                break;
            case "IN_PROGRESS" when steps.PreparingChecks < MaxPreparingChecks:
                steps.PreparingChecks++;
                Postpone(target, TimeSpan.FromMinutes(1), null);
                break;
            case var status:
                // what Instagram prepared is of no use any more: a new try starts from the pictures again
                steps.Container = null;
                steps.Children.Clear();
                steps.PreparingChecks = 0;
                throw new Stopped(status == "IN_PROGRESS"
                    ? "Instagram didn't finish preparing the post. Try sending it again."
                    : "Instagram couldn't prepare the post from its pictures. Try sending it again.");
        }
    }

    /// <summary>
    /// The last step was sent and nothing came back. Instagram can say what became of it; Facebook can't, so a person
    /// has to.
    /// </summary>
    private async Task SettleAsync(SocialPostTarget target, Steps steps, CancellationToken cancellationToken)
    {
        if (target.Account.Platform == SocialPlatform.Instagram && steps.Container is not null)
        {
            try
            {
                var status = await meta.GetInstagramContainerStatusAsync(steps.Container, cancellationToken);
                if (status == "PUBLISHED")
                {
                    await PublishedAsync(target, null, cancellationToken);
                    return;
                }

                if (status == "FINISHED")
                {
                    // it never went out: the step can safely be sent again
                    steps.LastStepSent = false;
                    TryLater(target);
                    return;
                }
            }
            catch (Exception exception) when (exception is ServiceUnavailableException or MetaRefusedException)
            {
                // still no word: a person settles it
            }
        }

        target.Status = SocialTargetStatus.Unknown;
        target.ErrorMessage = UnknownNote;
    }

    /// <summary>Saves that the step that makes the post visible is about to be sent, before sending it.</summary>
    private Task LastStepAsync(SocialPostTarget target, Steps steps, CancellationToken cancellationToken)
    {
        steps.LastStepSent = true;
        return SaveAsync(target, steps, cancellationToken);
    }

    /// <summary>The platform has it: saved at once, before anything else can fail.</summary>
    private async Task PublishedAsync(SocialPostTarget target, string? externalId, CancellationToken cancellationToken)
    {
        target.Status = SocialTargetStatus.Published;
        target.ExternalId = externalId;
        target.PublishedAt = clock.UtcNow;
        target.ErrorMessage = null;
        target.NextAttemptAt = null;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private void Fail(SocialPostTarget target, string message)
    {
        target.Status = SocialTargetStatus.Failed;
        target.ErrorMessage = message.Length <= 500 ? message : message[..500];
        target.NextAttemptAt = null;
    }

    /// <summary>The platform couldn't be reached before anything visible was sent: another try later, a few times.</summary>
    private void TryLater(SocialPostTarget target)
    {
        target.Attempts++;
        if (target.Attempts >= options.Value.MaxAttempts)
        {
            Fail(target, $"The platform couldn't be reached after {target.Attempts} tries. Try sending it again later.");
            return;
        }

        Postpone(target, Waits[Math.Min(target.Attempts, Waits.Length) - 1], "The platform couldn't be reached. Hourline is trying again.");
    }

    private void Postpone(SocialPostTarget target, TimeSpan wait, string? note)
    {
        target.Status = SocialTargetStatus.Pending;
        target.NextAttemptAt = clock.UtcNow + wait;
        target.ErrorMessage = note;
    }

    /// <summary>Saves where the target stands, and the post's own status once every target has finished.</summary>
    private async Task FinishAsync(SocialPostTarget target, Steps steps, CancellationToken cancellationToken)
    {
        target.Progress = JsonSerializer.Serialize(steps, Json);
        var post = target.Post;
        var status = SocialPostRules.StatusOf(post.Targets.Select(t => t.Status).ToList());
        if (status != SocialPostStatus.Publishing)
        {
            post.Status = status;
            post.PublishedAt = clock.UtcNow;
            // its last place has finished: its people hear how it went
            await notifier.FinishedAsync(post, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private Task SaveAsync(SocialPostTarget target, Steps steps, CancellationToken cancellationToken)
    {
        target.Progress = JsonSerializer.Serialize(steps, Json);
        return unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static Steps Read(SocialPostTarget target)
        => string.IsNullOrEmpty(target.Progress) ? new Steps() : JsonSerializer.Deserialize<Steps>(target.Progress, Json) ?? new Steps();

    /// <summary>A link the platform downloads the picture from: the store's, made whole when the store's start with "/".</summary>
    private async Task<string> LinkAsync(SocialRender render, CancellationToken cancellationToken)
    {
        var url = await store.GetDownloadUrlAsync(
            render.StorageKey, "picture.jpg", SocialRenderer.ContentType, inline: true,
            clock.UtcNow.AddMinutes(options.Value.MediaLinkMinutes), cancellationToken);
        if (!url.StartsWith('/'))
        {
            return url;
        }

        return options.Value.PublicBaseUrl is { Length: > 0 } publicBase
            ? publicBase.TrimEnd('/') + url
            : throw new Stopped(
                "The platforms can't download pictures from this server's file storage. Set a public address for it (Social:Publishing:PublicBaseUrl).");
    }

    /// <summary>A post's address is nice to have: failing to read it never undoes a post that is out.</summary>
    private async Task<string?> LinkOrNullAsync(Func<Task<string?>> ask)
    {
        try
        {
            return await ask();
        }
        catch (Exception exception) when (exception is ServiceUnavailableException or MetaRefusedException)
        {
            logger.LogWarning("A published post's address couldn't be read: {Reason}.", exception.GetType().Name);
            return null;
        }
    }
}
