namespace ID_Indetails.api.Models;

/// <summary>
/// The company's cash at the start of a year, set by hand. A year without one starts at the previous year's closing
/// balance (<see cref="Business.Reports.CompanyCashRules"/>); setting one over it needs a reason, kept with it.
/// </summary>
public class CompanyCashOpening
{
    /// <summary>The calendar year, from <see cref="Business.Reports.CompanyCashRules.FirstYear"/>.</summary>
    public int Year { get; set; }

    /// <summary>USD; below zero when the company starts the year owing.</summary>
    public decimal Amount { get; set; }

    public string Reason { get; set; } = string.Empty;

    public long SetById { get; set; }

    public DateTime SetAt { get; set; }
}
