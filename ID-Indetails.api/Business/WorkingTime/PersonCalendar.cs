namespace ID_Indetails.api.Business.WorkingTime;

/// <summary>A day's working hours; <see cref="Required"/> is the span minus the paid break.</summary>
/// <param name="BreakCounts">
/// From <see cref="WorkWeek.BreakCountsFrom"/> the break counts in a person's hours: a day expects its whole span, the
/// break taken is added to what they worked, and time inside the hours past the required ones is the break worked,
/// not overtime. Before, a day expected its required hours and the time past them inside the hours was overtime.
/// </param>
public sealed record WorkHours(int Start, int End, int Break, bool BreakCounts = false)
{
    public int Required => WorkWeek.RequiredMinutes(Start, End, Break);

    /// <summary>The part of the span not required: the paid break (0 on days of 6 hours or less).</summary>
    public int PaidBreak => End - Start - Required;

    public int Span => End - Start;

    /// <summary>The day's hours in a person's month: the whole span once the break counts, its required hours before.</summary>
    public int Expected => BreakCounts ? Span : Required;

    /// <summary>The minutes inside the hours that are normal work; any more inside them is overtime.</summary>
    public int InHours => BreakCounts ? Span : Required;

    /// <summary>
    /// The minutes of the break taken on a day with this much normal work, which its projects carry: the whole break
    /// once the required hours are in, less any of it worked (a full 9 to 5 logged takes none); on a day short of
    /// them, that part of it (5 of 7 required hours, 5/7 of the break).
    /// </summary>
    public int BreakTaken(int normal)
        => normal <= 0 || PaidBreak <= 0 ? 0
            : normal >= Required ? Math.Max(0, PaidBreak - (normal - Required))
            : (int)Math.Round(PaidBreak * (decimal)normal / Required, MidpointRounding.AwayFromZero);

    /// <summary>The paid break no project carries: the rest of the break of a day short of its required hours, a company cost.</summary>
    public int BreakUnshared(int normal)
        => normal <= 0 ? 0 : Math.Max(0, PaidBreak - BreakTaken(normal) - Math.Max(0, normal - Required));
}

/// <summary>
/// One person's working days over time: their own schedule where they have one, otherwise the
/// company week, each taken from the version in force on the day. The break and the overtime
/// multiplier always come from the company policy.
/// </summary>
public sealed class PersonCalendar
{
    /// <param name="OvertimeThresholdHours">A salary's overtime is paid only past this many hours a month; 0 pays all of it.</param>
    public sealed record Policy(
        DateOnly EffectiveFrom, byte WorkDays, int Start, int End, int Break, decimal OvertimeMultiplier, int OvertimeThresholdHours = 0);

    public sealed record Schedule(DateOnly EffectiveFrom, bool FollowsDefault, IReadOnlyDictionary<int, (int Start, int End)> Days);

    private readonly List<Policy> _policies;
    private readonly List<Schedule> _schedules;
    private readonly IReadOnlyDictionary<DateOnly, string> _holidays;
    private readonly IReadOnlyDictionary<DateOnly, int> _starts;

    /// <param name="holidays">The company holidays, each day with its holiday's name.</param>
    /// <param name="starts">
    /// The holiday days that start at an hour (minutes after midnight): a working day until then, a paid holiday from
    /// then on. Any other holiday day is the whole day.
    /// </param>
    public PersonCalendar(
        IEnumerable<Policy> policies,
        IEnumerable<Schedule> schedules,
        IReadOnlyDictionary<DateOnly, string>? holidays = null,
        IReadOnlyDictionary<DateOnly, int>? starts = null)
    {
        _policies = policies.OrderBy(p => p.EffectiveFrom).ToList();
        _schedules = schedules.OrderBy(s => s.EffectiveFrom).ToList();
        _holidays = holidays ?? new Dictionary<DateOnly, string>();
        _starts = (starts ?? new Dictionary<DateOnly, int>()).Where(s => _holidays.ContainsKey(s.Key)).ToDictionary(s => s.Key, s => s.Value);
        Holidays = _holidays.Keys.Where(d => !_starts.ContainsKey(d)).ToHashSet();
    }

    /// <summary>Every whole-day company holiday, working day or not (a day starting at an hour is <see cref="HolidayStartOn"/>).</summary>
    public IReadOnlySet<DateOnly> Holidays { get; }

    /// <summary>The minute a holiday starts on <paramref name="day"/> when it starts at an hour; null otherwise.</summary>
    public int? HolidayStartOn(DateOnly day) => _starts.TryGetValue(day, out var start) ? start : null;

    public Policy PolicyOn(DateOnly day) => _policies.LastOrDefault(p => p.EffectiveFrom <= day) ?? _policies[0];

    /// <summary>The name of the company holiday on <paramref name="day"/>, if it is one.</summary>
    public string? HolidayOn(DateOnly day) => _holidays.GetValueOrDefault(day);

    /// <summary>
    /// The hours expected of them that day: their scheduled hours, or null on a day off or a whole-day company holiday;
    /// on a holiday that starts at an hour, their hours until then. Pay keeps <see cref="HoursOn"/>, so a holiday is
    /// still paid and the month's hourly rate doesn't change.
    /// </summary>
    public WorkHours? WorkingHoursOn(DateOnly day)
        => !_holidays.ContainsKey(day) ? HoursOn(day)
            : HolidayStartOn(day) is { } start ? Before(HoursOn(day), start)
            : null;

    /// <summary>
    /// The hours a day's ledger expects: as <see cref="HoursOn"/>, except on a holiday that starts at an hour, whose hours
    /// end then (null when it starts before their day). A whole-day holiday keeps its hours: it is excused as a day.
    /// </summary>
    public WorkHours? ExpectedHoursOn(DateOnly day)
        => HolidayStartOn(day) is { } start ? Before(HoursOn(day), start) : HoursOn(day);

    /// <summary>
    /// The paid holiday minutes of a day that starts at an hour: the part of their schedule from then on, which nobody
    /// expects and the company pays (0 on any other day, or when their day ends before it starts).
    /// </summary>
    public int HolidayMinutesOn(DateOnly day)
        => HolidayStartOn(day) is { } start && HoursOn(day) is { } hours ? hours.Span - (Before(hours, start)?.Span ?? 0) : 0;

    /// <summary>
    /// The expected minutes a holiday starting at an hour takes off the day, which count as paid for the overtime
    /// threshold: the day's expected hours less those before it starts.
    /// </summary>
    public int HolidayExpectedOn(DateOnly day)
        => HolidayStartOn(day) is { } start && HoursOn(day) is { } hours ? hours.Expected - (Before(hours, start)?.Expected ?? 0) : 0;

    /// <summary>A day's hours cut short when a holiday starts: none if it starts before them, all of them if after.</summary>
    private static WorkHours? Before(WorkHours? hours, int start)
        => hours is null || start <= hours.Start ? null
            : start >= hours.End ? hours
            : hours with { End = start };

    /// <returns>The hours scheduled that day, holiday or not, or null on a day off.</returns>
    public WorkHours? HoursOn(DateOnly day)
    {
        var policy = PolicyOn(day);
        var weekday = (int)day.DayOfWeek;
        var schedule = _schedules.LastOrDefault(s => s.EffectiveFrom <= day);

        var counts = day >= WorkWeek.BreakCountsFrom;

        if (schedule is { FollowsDefault: false })
        {
            return schedule.Days.TryGetValue(weekday, out var own) ? new WorkHours(own.Start, own.End, policy.Break, counts) : null;
        }

        return (policy.WorkDays & (1 << weekday)) != 0 ? new WorkHours(policy.Start, policy.End, policy.Break, counts) : null;
    }
}
