namespace ID_Indetails.api.Models;

/// <summary>One bullet of a job's requirements, a must-have or a nice-to-have, in order.</summary>
public class JobRequirement
{
    public long Id { get; set; }

    public long JobPositionId { get; set; }

    public string Text { get; set; } = string.Empty;

    /// <summary>A must-have; otherwise a nice-to-have.</summary>
    public bool MustHave { get; set; }

    /// <summary>1 first.</summary>
    public int Position { get; set; }
}
