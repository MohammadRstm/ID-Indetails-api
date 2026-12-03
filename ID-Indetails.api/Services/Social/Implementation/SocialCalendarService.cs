using System.Globalization;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// The Social media calendar and the Instagram grid (docs/social-media.md, "The calendar"). Days are the company's:
/// the API says which day and time each post falls on, so no client works a time zone out.
/// </summary>
public sealed class SocialCalendarService(
    ISocialPostRepository posts,
    ISocialRepository social,
    IHolidayCalendar holidays,
    SocialPostViews views,
    SocialAssetViews assets,
    IClock clock) : ISocialCalendarService
{
    /// <summary>More posts than two months hold; a span that somehow has more shows its earliest.</summary>
    private const int MaxPosts = 500;

    /// <summary>Six rows of the grid, each way.</summary>
    private const int GridPosts = 18;

    private const int CaptionLength = 160;

    public async Task<SocialCalendarResponse> GetAsync(SocialCalendarQuery query, CancellationToken cancellationToken = default)
    {
        var (manage, publish) = await views.AccessAsync(cancellationToken);
        var expiresAt = assets.PreviewLinksExpireAt();
        var found = await posts.CalendarAsync(
            clock.CompanyDayStartUtc(query.From), clock.CompanyDayStartUtc(query.To.AddDays(1)), MaxPosts, cancellationToken);
        var items = new List<SocialCalendarPostResponse>(found.Count);
        foreach (var post in found)
        {
            var at = SocialPostFlow.CalendarTime(post.Status, post.ScheduledAt, post.PublishedAt)!.Value;
            // someone who publishes sets a new time; anyone else who drafts asks for one
            var canMove = (publish && SocialPostFlow.Allows(post.Status, SocialPostAction.Schedule))
                || (manage && SocialPostFlow.Allows(post.Status, SocialPostAction.Submit));
            items.Add(new SocialCalendarPostResponse(
                post.Id,
                post.Status,
                at,
                clock.ToCompanyDate(at),
                clock.ToCompanyTime(at).ToString("HH:mm", CultureInfo.InvariantCulture),
                Start(post),
                post.Pillar,
                post.Media.Count,
                await ThumbnailAsync(post, expiresAt, cancellationToken),
                post.Targets.OrderBy(t => t.Id).Select(t => new SocialPostTargetSummaryResponse(t.Account.Platform, t.Placement, t.Status)).ToList(),
                post.ByProton,
                canMove));
        }

        var days = (await holidays.DaysAsync(cancellationToken))
            .Where(d => d.Key >= query.From && d.Key <= query.To)
            .OrderBy(d => d.Key)
            .Select(d => new SocialCalendarHolidayResponse(d.Key, d.Value))
            .ToList();
        return new SocialCalendarResponse(query.From, query.To, items.OrderBy(i => i.At).ThenBy(i => i.Id).ToList(), days, manage, publish, expiresAt);
    }

    public async Task<SocialGridResponse> GridAsync(CancellationToken cancellationToken = default)
    {
        var expiresAt = assets.PreviewLinksExpireAt();
        var account = (await social.ListAccountsAsync(cancellationToken: cancellationToken))
            .FirstOrDefault(a => a.Platform == SocialPlatform.Instagram && a.Status != SocialAccountStatus.Disconnected);
        return new SocialGridResponse(
            account?.Name,
            await SquaresAsync(await posts.GridUpcomingAsync(GridPosts, cancellationToken), expiresAt, cancellationToken),
            await SquaresAsync(await posts.GridPublishedAsync(GridPosts, cancellationToken), expiresAt, cancellationToken),
            expiresAt);
    }

    private async Task<IReadOnlyList<SocialGridPostResponse>> SquaresAsync(
        IReadOnlyList<SocialPost> found, DateTime expiresAt, CancellationToken cancellationToken)
    {
        var squares = new List<SocialGridPostResponse>(found.Count);
        foreach (var post in found)
        {
            squares.Add(new SocialGridPostResponse(
                post.Id,
                post.Status,
                SocialPostFlow.CalendarTime(post.Status, post.ScheduledAt, post.PublishedAt) ?? post.UpdatedAt,
                Start(post),
                await ThumbnailAsync(post, expiresAt, cancellationToken)));
        }

        return squares;
    }

    private async Task<string?> ThumbnailAsync(SocialPost post, DateTime expiresAt, CancellationToken cancellationToken)
        => post.Media.OrderBy(m => m.Position).FirstOrDefault()?.Asset is { } first
            ? await assets.PreviewUrlAsync(first.ThumbKey, $"{first.Name}.webp", "image/webp", expiresAt, cancellationToken)
            : null;

    private static string Start(SocialPost post) => post.Caption.Length <= CaptionLength ? post.Caption : post.Caption[..CaptionLength];
}
