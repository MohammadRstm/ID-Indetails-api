using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Request.Company;

public sealed record UpdateCompanySettingsRequest
{
    public string Name { get; init; } = string.Empty;

    /// <summary>For the letterhead of invoices, quotes and BOQs; empty clears it.</summary>
    public string? Address { get; init; }

    /// <summary>A web address such as indetails.com; empty clears it.</summary>
    public string? Website { get; init; }

    /// <summary>0 = Sunday, 1 = Monday.</summary>
    public byte WeekStart { get; init; } = 1;

    public bool Use24HourTime { get; init; }

    /// <summary>USD or LBP.</summary>
    public string DefaultCurrency { get; init; } = "USD";
}

/// <summary>A new company working week, from <see cref="EffectiveFrom"/> (today when empty).</summary>
/// <summary>One of Proton's switches: reading project files (which sends them to Anthropic), or suggesting replies.</summary>
public sealed record CompanyProtonSwitchRequest
{
    public bool Enabled { get; init; }
}

/// <summary>The look of the app: its colours and Proton's orb.</summary>
public sealed record CompanyBrandingRequest
{
    public BrandTheme Theme { get; init; } = BrandTheme.Default;

    public OrbStyle OrbStyle { get; init; } = OrbStyle.Colour;
}

/// <summary>The company's own email address; empty clears it.</summary>
public sealed record CompanyContactEmailRequest
{
    public string? Email { get; init; }
}

public sealed record SetWorkingTimeRequest
{
    public DateOnly? EffectiveFrom { get; init; }

    /// <summary>Weekdays, 0 = Sunday … 6 = Saturday.</summary>
    public IReadOnlyList<int> WorkDays { get; init; } = [];

    /// <summary>Minutes after midnight, e.g. 540 = 09:00.</summary>
    public int StartMinute { get; init; }

    public int EndMinute { get; init; }

    public int BreakMinutes { get; init; }

    public decimal OvertimeMultiplier { get; init; } = 1m;

    /// <summary>
    /// A salary's overtime is paid only past this many hours a month (or the month's expected hours, if more); 0 pays all
    /// of it. Left out, it stays as it is in the working time in force on <see cref="EffectiveFrom"/>.
    /// </summary>
    public int? OvertimeThresholdHours { get; init; }
}

/// <summary>A person's own working week from <see cref="EffectiveFrom"/>, or back to the company week.</summary>
public sealed record SetScheduleRequest
{
    public DateOnly? EffectiveFrom { get; init; }

    public bool FollowsDefault { get; init; }

    /// <summary>Working days only; a weekday not listed is a day off. Empty when following the default.</summary>
    public IReadOnlyList<ScheduleDayRequest> Days { get; init; } = [];
}

public sealed record ScheduleDayRequest(int Weekday, int StartMinute, int EndMinute);

public sealed record ScheduleListQuery
{
    public string? Domain { get; init; }

    /// <summary>Matches name, position and team.</summary>
    public string? Search { get; init; }
}

public sealed record CreateOverheadRequest
{
    public string Name { get; init; } = string.Empty;

    /// <summary>Its category (<c>GET /api/company/overhead/groups</c>).</summary>
    public long GroupId { get; init; }

    public string Currency { get; init; } = "USD";

    /// <summary>Per month.</summary>
    public decimal Amount { get; init; }

    /// <summary>First month charged (any day in it); this month when empty. Never a past month.</summary>
    public DateOnly? StartMonth { get; init; }
}

public sealed record UpdateOverheadRequest
{
    public string Name { get; init; } = string.Empty;

    public long GroupId { get; init; }
}

/// <summary>A cost paid once, on a day of this month up to today.</summary>
public sealed record SaveOneOffExpenseRequest
{
    public string Name { get; init; } = string.Empty;

    /// <summary>Its category (<c>GET /api/company/overhead/groups</c>).</summary>
    public long GroupId { get; init; }

    public string Currency { get; init; } = "USD";

    public decimal Amount { get; init; }

    /// <summary>The day it was spent.</summary>
    public DateOnly SpentOn { get; init; }
}

/// <summary>A category of company expenses: its name.</summary>
public sealed record OverheadGroupRequest
{
    public string Name { get; init; } = string.Empty;
}

public sealed record ChangeOverheadAmountRequest
{
    public decimal Amount { get; init; }

    /// <summary>First month at the new amount (any day in it); this month when empty.</summary>
    public DateOnly? FromMonth { get; init; }
}

public sealed record ChangeOverheadCurrencyRequest
{
    public string Currency { get; init; } = string.Empty;

    /// <summary>The monthly amount in the new currency.</summary>
    public decimal Amount { get; init; }

    /// <summary>First month in the new currency (any day in it); this month when empty.</summary>
    public DateOnly? FromMonth { get; init; }
}

/// <summary>An account label: its name.</summary>
public sealed record AccountLabelRequest
{
    public string Name { get; init; } = string.Empty;
}

/// <summary>The labels that can be picked, in their new order: every one of them, once.</summary>
public sealed record AccountLabelOrderRequest
{
    public IReadOnlyList<long> Ids { get; init; } = [];
}

/// <summary>A project type: its name.</summary>
public sealed record ProjectTypeRequest
{
    public string Name { get; init; } = string.Empty;
}

/// <summary>The project types that can be picked, in their new order: every one of them, once.</summary>
public sealed record ProjectTypeOrderRequest
{
    public IReadOnlyList<long> Ids { get; init; } = [];
}

/// <summary>A company holiday: its name and the days it covers, which need not follow each other.</summary>
public sealed record SaveHolidayRequest
{
    public string Name { get; init; } = string.Empty;

    public IReadOnlyList<DateOnly> Days { get; init; } = [];

    /// <summary>The days among <see cref="Days"/> that start at an hour: minutes after midnight, on the quarter hour.</summary>
    public IReadOnlyList<HolidayStartRequest>? Starts { get; init; }
}

public sealed record HolidayStartRequest(DateOnly Day, int Minute);
