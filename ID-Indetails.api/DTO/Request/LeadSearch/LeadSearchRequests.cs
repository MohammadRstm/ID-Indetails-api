using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Request.LeadSearch;

/// <summary>
/// What the leads list is narrowed to. Expired and dismissed leads are left out unless the filter asks for them or
/// <see cref="IncludeHidden"/> is set.
/// </summary>
public sealed record LeadsQuery
{
    /// <summary>A market's two-letter country code.</summary>
    public string? Market { get; init; }

    /// <summary>The language the lead was searched in: ar, fr or en.</summary>
    public string? Language { get; init; }

    public LeadLabel? Label { get; init; }

    public LeadStatus? Status { get; init; }

    /// <summary>Only leads whose deadline is before this day.</summary>
    public DateOnly? DeadlineBefore { get; init; }

    public bool IncludeHidden { get; init; }

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 50;
}

/// <summary>Shortlists or dismisses a lead, or changes its note. A field left out is unchanged; an empty note clears it.</summary>
public sealed record UpdateLeadRequest
{
    public LeadStatus? Status { get; init; }

    public string? Note { get; init; }
}

public sealed record LeadSearchRunsQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 20;
}

/// <summary>A market of the profile: a two-letter country code, its name, and the languages searched there.</summary>
public sealed record LeadMarketRequest
{
    public string Code { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    /// <summary>ar, fr or en.</summary>
    public IReadOnlyList<string> Languages { get; init; } = [];
}

/// <summary>
/// The profile every search is given, all of it each time. It is sent to the providers, so it must never name a client,
/// a contact, money or the company itself.
/// </summary>
public sealed record UpdateLeadSearchSettingsRequest
{
    public string Description { get; init; } = string.Empty;

    public IReadOnlyList<string> Services { get; init; } = [];

    public IReadOnlyList<string> ProjectTypes { get; init; } = [];

    public IReadOnlyList<LeadMarketRequest> Markets { get; init; } = [];

    public IReadOnlyList<string> IdealClients { get; init; } = [];

    public IReadOnlyList<string> Exclusions { get; init; } = [];

    public IReadOnlyList<string> Signals { get; init; } = [];

    /// <summary>How many pages a search checks, the best triage kept first.</summary>
    public int PagesToCheck { get; init; }
}

/// <summary>An objective, all of it each time. Objectives are switched off (<see cref="Active"/>), never deleted.</summary>
public sealed record LeadObjectiveRequest
{
    /// <summary>A short stable code, such as EN-02.</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>One of the profile's markets.</summary>
    public string Market { get; init; } = string.Empty;

    /// <summary>ar, fr or en.</summary>
    public string Language { get; init; } = string.Empty;

    /// <summary>The queries are in Lebanese dialect.</summary>
    public bool Dialect { get; init; }

    public string? City { get; init; }

    public string Category { get; init; } = string.Empty;

    public LeadObjectiveWindow Window { get; init; }

    public LeadIntent Intent { get; init; }

    /// <summary>What to look for, in the objective's language.</summary>
    public string Brief { get; init; } = string.Empty;

    /// <summary>The queries sent to Exa.</summary>
    public IReadOnlyList<string> Queries { get; init; } = [];

    public bool Active { get; init; } = true;

    /// <summary>Claude also searches the web for it, at about $0.45 a search.</summary>
    public bool HighValue { get; init; }

    public bool NeedsReview { get; init; }
}

/// <summary>
/// Asks Claude to draft objectives: for one of the profile's markets in one of its languages, <see cref="Count"/> at
/// most; or, with neither given, up to 12 where the objectives are thin. Drafts are added switched off, for review.
/// </summary>
public sealed record DraftLeadObjectivesRequest
{
    /// <summary>A market of the profile; with <see cref="Language"/>, or neither.</summary>
    public string? Market { get; init; }

    /// <summary>ar, fr or en, searched in <see cref="Market"/>.</summary>
    public string? Language { get; init; }

    /// <summary>The most drafts for the market and language, 1 to 5. Not used for the gaps.</summary>
    public int Count { get; init; } = 3;
}
