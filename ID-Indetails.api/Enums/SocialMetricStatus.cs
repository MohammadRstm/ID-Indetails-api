namespace ID_Indetails.api.Enums;

/// <summary>What the platform did when Hourline asked it for one figure. Stored as snake_case.</summary>
public enum SocialMetricStatus
{
    /// <summary>It gave the figure.</summary>
    Answers,

    /// <summary>It took the question and gave nothing: too few followers or viewers, or nothing to count yet.</summary>
    Empty,

    /// <summary>It refused: a missing permission, or a figure it no longer has. The note carries its reason.</summary>
    Refused,

    /// <summary>Nothing of this kind has gone out lately, so there was nothing to ask about.</summary>
    NotAsked,
}
