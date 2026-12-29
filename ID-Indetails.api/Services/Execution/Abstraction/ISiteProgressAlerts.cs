using ID_Indetails.api.Models;

namespace ID_Indetails.api.Services.Execution.Abstraction;

/// <summary>
/// What the lead of an Execution site is told of its progress: whoever holds <c>site_progress:manage</c>, and the site's
/// owner. Percentages, dates and who said them, never how long anyone worked.
/// </summary>
public interface ISiteProgressAlerts
{
    /// <summary>Stages the warnings of every active site (<see cref="Business.Execution.SiteWarningRules"/>), each once; the caller saves them.</summary>
    Task RunAsync(CancellationToken cancellationToken = default);

    /// <summary>Stages the news that an item, loaded with its type, is less far along than it was. Nothing when it isn't.</summary>
    /// <param name="reason">Why it was corrected; null when hours logged, changed, deleted or refused did it.</param>
    Task LoweredAsync(
        Project site, ProjectWorkItem item, byte previousPct, string? reason, long actorId, CancellationToken cancellationToken = default);
}
