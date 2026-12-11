using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// Whether the platform gives Hourline one figure, as of the last time it was asked (docs/social-media.md, "What the
/// platforms give"). One row for each figure of each level; a new check replaces it.
/// </summary>
public class SocialMetricCheck
{
    public long Id { get; set; }

    public SocialMetricLevel Level { get; set; }

    /// <summary>The platform's own name of the figure.</summary>
    public string Metric { get; set; } = string.Empty;

    public SocialMetricStatus Status { get; set; }

    /// <summary>The platform's reason when it refused, or why nothing was asked.</summary>
    public string? Note { get; set; }

    public DateTime CheckedAt { get; set; }
}
