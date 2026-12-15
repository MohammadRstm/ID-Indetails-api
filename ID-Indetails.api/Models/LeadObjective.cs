using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// One thing Lead Search looks for: a kind of opportunity in one market and language, its brief and its search queries.
/// Objectives are switched off, never deleted, so the leads they found keep saying what found them; only a draft that
/// was never switched on may be discarded.
/// </summary>
public class LeadObjective
{
    public long Id { get; set; }

    /// <summary>A short stable code, such as <c>EN-02</c>.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>The market's two-letter country code.</summary>
    public string Market { get; set; } = string.Empty;

    /// <summary>The language searched in: <c>ar</c>, <c>fr</c> or <c>en</c>.</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>The queries are in Lebanese dialect rather than standard Arabic.</summary>
    public bool Dialect { get; set; }

    public string? City { get; set; }

    public string Category { get; set; } = string.Empty;

    public LeadObjectiveWindow Window { get; set; }

    /// <summary>The intent this objective expects to find.</summary>
    public LeadIntent Intent { get; set; }

    /// <summary>What to look for, in the objective's language: given to Claude, and Exa's first query.</summary>
    public string Brief { get; set; } = string.Empty;

    /// <summary>JSON list of the queries sent to Exa.</summary>
    public string Queries { get; set; } = "[]";

    public bool Active { get; set; } = true;

    /// <summary>Approach A (Claude searching the web) runs on it too.</summary>
    public bool HighValue { get; set; }

    /// <summary>Its wording hasn't been checked by a native speaker yet.</summary>
    public bool NeedsReview { get; set; }

    /// <summary>
    /// The drafting run that wrote it, while it waits as a draft: switched off, never run. Switching it on clears this and
    /// makes it an ordinary objective.
    /// </summary>
    public long? DraftedByRunId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
