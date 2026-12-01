namespace ID_Indetails.api.DTO.Request.Projects;

/// <summary>A project's progress set by hand, 0–100; null puts it back to following its requirements.</summary>
public sealed record SetProjectProgressRequest
{
    public int? ProgressPct { get; init; }
}
