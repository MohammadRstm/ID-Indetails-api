namespace ID_Indetails.api.Models;

/// <summary>
/// A company holiday (2 December 2026): a name and the days it covers, which need not follow each other. Each of its
/// days is a paid day off for everyone whose schedule has it as a working day: nothing is expected, the pay is the
/// company's, and hours logged on it wait for a super admin's approval.
/// </summary>
public class CompanyHoliday
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public long? CreatedById { get; set; }

    public List<CompanyHolidayDay> Days { get; set; } = [];
}

/// <summary>A day of a <see cref="CompanyHoliday"/>. A day belongs to one holiday at most.</summary>
public class CompanyHolidayDay
{
    public long Id { get; set; }

    public long HolidayId { get; set; }

    public DateOnly Day { get; set; }

    /// <summary>
    /// When the holiday starts that day, in minutes after midnight (company time): from then on it is a paid holiday,
    /// before it a normal working day. Null: the whole day.
    /// </summary>
    public short? StartMinute { get; set; }

    public CompanyHoliday Holiday { get; set; } = null!;
}
