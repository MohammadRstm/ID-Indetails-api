namespace ID_Indetails.api.DTO.Request.Boa;

/// <summary>A BOA row as typed: its day and what happened. Saving replaces every field.</summary>
public sealed record SaveBoaEntryRequest
{
    public DateOnly Date { get; init; }

    public string? Receipts { get; init; }

    public string? Submissions { get; init; }

    public string? Minutes { get; init; }

    public string? ClientComments { get; init; }

    public bool OutsideScope { get; init; }
}

/// <summary>The days a download covers, both included; left out, from the first row or to the last.</summary>
public sealed record BoaExportQuery
{
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }
}
