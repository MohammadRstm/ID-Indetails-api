using ID_Indetails.api.Models;

namespace ID_Indetails.api.Repositories.Social.Abstraction;

/// <summary>What social media led to outside the platforms: the website visits its tagged links brought.</summary>
public interface ISocialOutcomesRepository
{
    /// <summary>Puts <paramref name="rows"/> in place of every stored visit of the days from..to. Saves nothing.</summary>
    Task ReplaceVisitsAsync(DateOnly from, DateOnly to, IReadOnlyList<SocialLinkVisit> rows, CancellationToken cancellationToken = default);

    /// <summary>The visits of the days from..to. Untracked.</summary>
    Task<IReadOnlyList<SocialLinkVisit>> VisitsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>When the visits were last read, or null when they never were.</summary>
    Task<DateTime?> VisitsReadAtAsync(CancellationToken cancellationToken = default);
}
