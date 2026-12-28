namespace ID_Indetails.api.DTO.Request.Execution;

/// <summary>A work type: its name.</summary>
public sealed record WorkTypeRequest
{
    public string Name { get; init; } = string.Empty;
}

/// <summary>The work types that can be picked, in their new order: every one of them, once.</summary>
public sealed record WorkTypeOrderRequest
{
    public IReadOnlyList<long> Ids { get; init; } = [];
}

/// <summary>A site's work items, all of them: one left out is taken off the site, and what was reported on it is kept.</summary>
public sealed record SetSiteWorkItemsRequest
{
    /// <summary>The site's own deadline (its target date), which every item's falls on or before.</summary>
    public DateOnly? SiteDeadline { get; init; }

    public IReadOnlyList<SiteWorkItemRequest> Items { get; init; } = [];
}

public sealed record SiteWorkItemRequest
{
    public long WorkTypeId { get; init; }

    /// <summary>When it should start. Left out, it counts from the first progress on it.</summary>
    public DateOnly? StartsOn { get; init; }

    public DateOnly? Deadline { get; init; }

    /// <summary>Its part of the site, a fraction to four places (0.25 is 25%): for every item, or for none to share equally.</summary>
    public decimal? Weight { get; init; }

    /// <summary>How far along it is as it is put on the site, 0 to 100 (0 when left out). Not for one already on it.</summary>
    public int? ProgressPct { get; init; }
}

/// <summary>A correction of how far along one item is, and why.</summary>
public sealed record CorrectWorkItemRequest
{
    public int ProgressPct { get; init; }

    public string Reason { get; init; } = string.Empty;
}
