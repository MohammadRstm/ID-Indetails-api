using System.ComponentModel.DataAnnotations;

namespace ID_Indetails.api.Configuration.Options;

/// <summary>How the platforms' figures are read into Hourline (docs/social-media.md, "Analytics").</summary>
public sealed class SocialAnalyticsOptions
{
    public const string SectionName = "Social:Analytics";

    /// <summary>The daily reading. The integration tests switch it off and read by hand.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>A post's figures are read for this many days after it went out; by then they have stopped moving.</summary>
    [Range(7, 366)]
    public int ReadDays { get; init; } = 90;
}
