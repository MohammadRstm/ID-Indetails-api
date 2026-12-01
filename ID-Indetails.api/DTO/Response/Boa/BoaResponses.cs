namespace ID_Indetails.api.DTO.Response.Boa;

/// <param name="UpdatedBy">Who last saved it, by name; null for a row nobody changed since it was added by someone gone.</param>
public sealed record BoaEntryResponse(
    long Id,
    DateOnly Date,
    string? Receipts,
    string? Submissions,
    string? Minutes,
    string? ClientComments,
    bool OutsideScope,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    string? UpdatedBy);

/// <summary>A project's BOA, its rows by day (oldest first), with a count of what they hold.</summary>
public sealed record BoaResponse(
    IReadOnlyList<BoaEntryResponse> Entries,
    int Receipts,
    int Submissions,
    int Meetings,
    int OutsideScope);
