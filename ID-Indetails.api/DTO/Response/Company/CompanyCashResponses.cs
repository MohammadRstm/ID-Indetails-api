namespace ID_Indetails.api.DTO.Response.Company;

public sealed record CompanyCashAdjustmentResponse(long Id, DateOnly Day, decimal Amount, string Reason, string By);

/// <summary>A year of the cash book as Settings shows it.</summary>
/// <param name="Opening">What the year starts with: the one set, else <paramref name="LastClosing"/>; null when neither exists.</param>
/// <param name="OpeningSet">Whether <paramref name="Opening"/> was set by hand.</param>
/// <param name="LastClosing">Last year's closing balance, which the year starts with unless one is set; null before the cash book's first year.</param>
/// <param name="FirstYear">The cash book's first year: no year before it can be chosen.</param>
public sealed record CompanyCashYearResponse(
    int Year,
    int FirstYear,
    decimal? Opening,
    bool OpeningSet,
    string? Reason,
    string? SetBy,
    DateTime? SetAt,
    decimal? LastClosing,
    IReadOnlyList<CompanyCashAdjustmentResponse> Adjustments);
