namespace ID_Indetails.api.Models;

/// <summary>
/// A kind of project ("Villa", "Apartment", "Interior"), from one company-wide list that super admins edit in Settings.
/// A project may carry one. An archived type can't be picked any more but stays on the projects that already carry it.
/// </summary>
public class ProjectType
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Where it is in the list, first to last.</summary>
    public int Position { get; set; }

    public DateTime? ArchivedAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
