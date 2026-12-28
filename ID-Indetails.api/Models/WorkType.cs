namespace ID_Indetails.api.Models;

/// <summary>
/// A kind of work on Execution sites ("Electrical work", "Paint"), from one list the Execution admins edit in Settings.
/// A site picks the ones it needs (<see cref="ProjectWorkItem"/>). An archived type can't be picked any more but stays on
/// the sites that already have it.
/// </summary>
public class WorkType
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Where it is in the list, first to last.</summary>
    public int Position { get; set; }

    public DateTime? ArchivedAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
