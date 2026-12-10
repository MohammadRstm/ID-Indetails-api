namespace ID_Indetails.api.Models;

/// <summary>
/// Money put into the company's cash, or taken out of it, that is neither income nor a cost: an owner bringing money
/// in, a transfer out. Always with a reason.
/// </summary>
public class CompanyCashAdjustment
{
    public long Id { get; set; }

    public DateOnly Day { get; set; }

    /// <summary>USD: above zero put in, below zero taken out.</summary>
    public decimal Amount { get; set; }

    public string Reason { get; set; } = string.Empty;

    public long CreatedById { get; set; }

    public DateTime CreatedAt { get; set; }
}
