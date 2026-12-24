using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Business.WorkEntries;

/// <summary>
/// Refusing logged time (24 December 2026): a super admin refuses any part of a person's logs on a day, or whole logs.
/// <list type="bullet">
/// <item>Refused time counts nowhere. Every piece kept or refused is at least as long as the shortest log.</item>
/// <item>Only in a month still open to changes, like any other change to logged work, and never one's own hours.</item>
/// <item>Refused time can't be logged again until a super admin opens it, even where overlapping entries are allowed.</item>
/// <item>Undoing a refusal brings the time back, unless it has been logged again since.</item>
/// </list>
/// </summary>
public static class RefusalRules
{
    public const int MaxReasonLength = 500;

    public sealed record Stretch(DateTime Start, DateTime End)
    {
        public double Minutes => (End - Start).TotalMinutes;
    }

    /// <summary>A log cut in two: what still counts and what doesn't, each in time order.</summary>
    public sealed record Cut(IReadOnlyList<Stretch> Kept, IReadOnlyList<Stretch> Refused);

    public static RuleDenial? CheckPerson(long actorId, long loggerId)
        => actorId == loggerId
            ? RuleDenial.Forbidden(ErrorCodes.OwnHoursRefusal, "Someone else has to refuse your hours, or undo a refusal of them.")
            : null;

    /// <summary>Whether the log is still as the super admin saw it, and the parts lie inside it without overlapping.</summary>
    public static RuleDenial? CheckParts(Stretch log, Stretch seen, IReadOnlyList<Stretch> parts)
    {
        if (log != seen)
        {
            return HoursChanged();
        }

        var ordered = parts.OrderBy(p => p.Start).ToList();
        if (ordered.Count == 0 || ordered.Any(p => p.End <= p.Start || p.Start < log.Start || p.End > log.End)
            || ordered.Zip(ordered.Skip(1)).Any(p => p.Second.Start < p.First.End))
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "logs", "Pick parts inside the log that don't overlap each other.");
        }

        var cut = Split(log, ordered);
        return cut.Kept.Concat(cut.Refused).Any(p => p.Minutes < WorkEntryRules.MinMinutes)
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "logs", $"Each part kept or refused must be at least {WorkEntryRules.MinMinutes} minutes.")
            : null;
    }

    public static RuleDenial HoursChanged()
        => RuleDenial.BusinessRule(ErrorCodes.HoursChanged, "These hours changed since you opened them. Look at the day again.");

    /// <summary>Cuts a log at the refused parts (<see cref="CheckParts"/> passed); parts that touch are one.</summary>
    public static Cut Split(Stretch log, IEnumerable<Stretch> parts)
    {
        var refused = new List<Stretch>();
        foreach (var part in parts.OrderBy(p => p.Start))
        {
            if (refused.Count > 0 && refused[^1].End == part.Start)
            {
                refused[^1] = refused[^1] with { End = part.End };
            }
            else
            {
                refused.Add(part);
            }
        }

        var kept = new List<Stretch>();
        var from = log.Start;
        foreach (var part in refused)
        {
            if (part.Start > from)
            {
                kept.Add(new Stretch(from, part.Start));
            }

            from = part.End;
        }

        if (from < log.End)
        {
            kept.Add(new Stretch(from, log.End));
        }

        return new Cut(kept, refused);
    }

    /// <summary>New or moved work against the person's refused time that is still blocked.</summary>
    public static RuleDenial? CheckRefusedTime(IEnumerable<WorkEntryRules.Span> changed, IReadOnlyList<Stretch> blocked)
        => changed.Any(c => blocked.Any(b => b.Start < c.End && b.End > c.Start))
            ? RuleDenial.BusinessRule(ErrorCodes.HoursRefused, "Some of that time was refused. A super admin has to open it before it can be logged again.")
            : null;

    public static RuleDenial? CheckRestore(bool refused)
        => refused
            ? RuleDenial.BusinessRule(ErrorCodes.HoursRefused, "These hours were refused, so they can't be restored.")
            : null;

    public static RuleDenial? CheckOneDay(IReadOnlyCollection<DateOnly> days)
        => days.Count > 1
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "logs", "Refuse the hours of one day at a time.")
            : null;

    public static RuleDenial? CheckUndo(bool loggedAgain)
        => loggedAgain
            ? RuleDenial.BusinessRule(ErrorCodes.RefusedTimeLoggedAgain, "That time has been logged again since, so the refusal can't be undone.")
            : null;
}
