using ID_Indetails.api.Business.Reports;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;

namespace ID_Indetails.api.Services.Reports.Implementation;

/// <summary>A client project the reports count earnings for: its business and its agreed value now.</summary>
public sealed record EarningProject(long ProjectId, string Domain, decimal Value);

/// <summary>What progress earned over one span of days, in all and by business.</summary>
public sealed record SpanEarnings(DateOnly From, DateOnly To, decimal Earned, IReadOnlyDictionary<string, decimal> ByDomain);

/// <summary>
/// What client projects' progress earned over spans of days (<see cref="MonthlyReportRules.Earned"/>), from their
/// progress changes, read once. The monthly and annual reports share it.
/// </summary>
public sealed class ProgressEarnings(IActivityEventRepository activity, IClock clock)
{
    public async Task<IReadOnlyList<SpanEarnings>> ForAsync(
        IReadOnlyList<EarningProject> projects, IReadOnlyList<(DateOnly From, DateOnly To)> spans, CancellationToken cancellationToken = default)
    {
        if (spans.Count == 0)
        {
            return [];
        }

        if (projects.Count == 0)
        {
            return spans.Select(s => new SpanEarnings(s.From, s.To, 0, new Dictionary<string, decimal>())).ToList();
        }

        var until = clock.CompanyDayStartUtc(spans.Max(s => s.To).AddDays(1));
        var points = (await activity.ProgressAsync(projects.Select(p => p.ProjectId).ToList(), until, cancellationToken))
            .ToLookup(p => p.ProjectId, p => (p.At, p.Percent));
        return spans.Select(span =>
        {
            var from = clock.CompanyDayStartUtc(span.From);
            var to = clock.CompanyDayStartUtc(span.To.AddDays(1));
            var byDomain = projects
                .GroupBy(p => p.Domain)
                .ToDictionary(g => g.Key, g => g.Sum(p =>
                {
                    var mine = points[p.ProjectId].ToList();
                    return MonthlyReportRules.Earned(p.Value, MonthlyReportRules.ProgressAt(mine, from), MonthlyReportRules.ProgressAt(mine, to));
                }));
            return new SpanEarnings(span.From, span.To, byDomain.Values.Sum(), byDomain);
        }).ToList();
    }
}
