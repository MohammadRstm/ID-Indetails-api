using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;

namespace ID_Indetails.api.Services.Execution.Implementation;

/// <summary>How a site's items stand today, by their dates and what was said of them: one answer for the site's page and its warnings.</summary>
internal static class SiteStanding
{
    /// <param name="said">What was said of the item, in the order it counts.</param>
    public static SiteWarningRules.Item Of(ProjectWorkItem item, IReadOnlyList<WorkItemReportRow> said, IClock clock)
    {
        // without a planned start, it counts from the first hours or progress on it
        var first = said.FirstOrDefault(r => r.Kind == WorkItemReportKind.Work || r.ProgressPct > 0);
        return new SiteWarningRules.Item(
            item.Id,
            item.ProgressPct,
            item.StartsOn ?? (first is null ? (DateOnly?)null : clock.ToCompanyDate(first.At)),
            item.Deadline,
            clock.ToCompanyDate(said.Count == 0 ? item.CreatedAt : said[^1].At));
    }

    /// <summary>What the site needs attention for; nothing unless it is active.</summary>
    /// <param name="live">The site's items, with their types.</param>
    public static IReadOnlyList<SiteWarningResponse> WarningsOf(
        Project site, IReadOnlyList<ProjectWorkItem> live, ILookup<long, WorkItemReportRow> said, IClock clock)
    {
        if (site.Status != ProjectStatus.Active)
        {
            return [];
        }

        var today = clock.CompanyToday;
        var byId = live.ToDictionary(i => i.Id);
        var standing = live.Select(i => Of(i, said[i.Id].ToList(), clock)).ToDictionary(i => i.Id);
        return SiteWarningRules.Of(site.ProgressPct, site.TargetDate, standing.Values.ToList(), today)
            .Select(w => w.ItemId is { } id
                ? new SiteWarningResponse(w.Kind, id, byId[id].WorkType.Name, w.Day, w.Days, byId[id].ProgressPct,
                    WorkItemRules.PlannedPct(standing[id].Start, standing[id].Deadline, today))
                : new SiteWarningResponse(w.Kind, null, null, w.Day, w.Days, site.ProgressPct, null))
            .ToList();
    }
}
