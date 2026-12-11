using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Repositories.MoneySummaries.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.MoneySummaries.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

public sealed class SocialOutcomesService(
    ISocialAnalyticsWorkspaceService workspace,
    ISocialOutcomesRepository outcomes,
    IMoneySummaryRepository moneySummaries,
    IMoneyRollupService moneyRollups,
    IPermissionService permissions,
    ICurrentUser currentUser,
    IClock clock) : ISocialOutcomesService
{
    public async Task<SocialOutcomesResponse> GetAsync(SocialAnalyticsQuery query, CancellationToken cancellationToken = default)
    {
        // the span and the posts that went out in it are the Content tab's, so the two always agree
        var content = await workspace.GetContentAsync(query, cancellationToken);
        var readAt = await outcomes.VisitsReadAtAsync(cancellationToken);
        var visits = await outcomes.VisitsAsync(content.From, content.To, cancellationToken);
        var enquiries = await outcomes.EnquiryTracesAsync(
            clock.CompanyDayStartUtc(content.From), clock.CompanyDayStartUtc(content.To.AddDays(1)), cancellationToken);

        var outcome = SocialOutcomeRules.Of(
            content.Posts.Select(p => new SocialOutcomeRules.PostOut(p.CampaignId, p.Figures?.Reach)).ToList(),
            visits.Select(v => new SocialOutcomeRules.Visit(v.Source, v.Campaign, v.Sessions, v.Visitors, v.ContactSends)).ToList(),
            enquiries.Select(e => new SocialOutcomeRules.Enquiry(e.Source, e.Campaign, e.ClientId)).ToList(),
            query.Platform);

        var names = await outcomes.CampaignNamesAsync(
            outcome.Lines.Where(l => l.CampaignId is not null).Select(l => l.CampaignId!.Value).ToList(), cancellationToken);
        var actor = await permissions.GetAccessAsync(currentUser.Id, cancellationToken);
        var seesRevenue = actor.Has(PermissionCodes.FinancialView);
        var revenue = seesRevenue
            ? await RevenueAsync(actor, outcome.Lines.SelectMany(l => l.Clients).Distinct().ToList(), cancellationToken)
            : null;

        SocialOutcomeLineResponse Line(long? campaignId, string? name, bool bio, int posts, long? reach, int sessions, int visitors, int sends, int count, IReadOnlyCollection<long> clients)
            => new(
                campaignId, name, bio, posts, reach,
                readAt is null ? null : sessions, readAt is null ? null : visitors, readAt is null ? null : sends,
                count, clients.Count, revenue is null ? null : clients.Sum(c => revenue.GetValueOrDefault(c)));

        var lines = outcome.Lines
            .Select(l => Line(
                l.CampaignId, l.CampaignId is { } id ? names.GetValueOrDefault(id) : null, l.CampaignId is null,
                l.PostsOut, l.PostReach, l.Sessions, l.Visitors, l.ContactSends, l.Enquiries, l.Clients))
            .ToList();
        var read = outcome.Lines.Where(l => l.PostReach is not null).ToList();
        var total = Line(
            null, null, false, outcome.Lines.Sum(l => l.PostsOut), read.Count > 0 ? read.Sum(l => l.PostReach!.Value) : null,
            outcome.Lines.Sum(l => l.Sessions), outcome.Lines.Sum(l => l.Visitors), outcome.Lines.Sum(l => l.ContactSends),
            // a client two links brought is one client, counted once in the total
            outcome.Lines.Sum(l => l.Enquiries), outcome.Lines.SelectMany(l => l.Clients).Distinct().ToList());

        return new SocialOutcomesResponse(
            content.From, content.To, readAt, seesRevenue, lines, total, outcome.Untraced, outcome.UntracedClients.Count);
    }

    /// <summary>Each client's agreed revenue across the projects the caller can see, from the shared money roll-up.</summary>
    private async Task<IReadOnlyDictionary<long, decimal>> RevenueAsync(UserAccess actor, IReadOnlyCollection<long> clientIds, CancellationToken cancellationToken)
    {
        if (clientIds.Count == 0)
        {
            return new Dictionary<long, decimal>();
        }

        var projects = (await moneySummaries.ClientProjectsAsync(clientIds, cancellationToken)).Where(p => actor.CanSee(p.DomainCode)).ToList();
        var rollup = await moneyRollups.LoadAsync(projects, cancellationToken);
        return projects.GroupBy(p => p.ClientId!.Value).ToDictionary(g => g.Key, g => rollup.ClientMoney(g.ToList()).Revenue);
    }
}
