using FluentValidation;
using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.DTO.Request.WorkEntries;

namespace ID_Indetails.api.Validators.WorkEntries;

public sealed class RefusalPreviewRequestValidator : AbstractValidator<RefusalPreviewRequest>
{
    public const int MaxLogs = 50;
    public const int MaxParts = 50;

    public RefusalPreviewRequestValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0).WithMessage("Pick a person.");
        RuleFor(x => x.Logs)
            .NotEmpty().WithMessage("Pick the hours to refuse.")
            .Must(l => l.Count <= MaxLogs).WithMessage($"At most {MaxLogs} logs can be refused at once.")
            .Must(l => l.Select(x => x.EntryId).Distinct().Count() == l.Count).WithMessage("Each log can appear once.");
        RuleForEach(x => x.Logs).ChildRules(log =>
        {
            log.RuleFor(l => l.EntryId).GreaterThan(0).WithMessage("Entry id is required.");
            log.RuleFor(l => l).EntryTimes(l => l.StartedAt, l => l.EndedAt).OverridePropertyName("endedAt");
            log.RuleFor(l => l.Parts)
                .NotEmpty().WithMessage("Pick the part to refuse.")
                .Must(p => p.Count <= MaxParts).WithMessage($"At most {MaxParts} parts of a log can be refused at once.");
            log.RuleForEach(l => l.Parts).ChildRules(part =>
                part.RuleFor(p => p).EntryTimes(p => p.StartedAt, p => p.EndedAt).OverridePropertyName("endedAt"));
        });
    }
}

public sealed class RefuseHoursRequestValidator : AbstractValidator<RefuseHoursRequest>
{
    public RefuseHoursRequestValidator()
    {
        Include(new RefusalPreviewRequestValidator());
        RuleFor(x => x.Reason)
            .Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Say why these hours are refused.")
            .MaximumLength(RefusalRules.MaxReasonLength).WithMessage($"The reason can be at most {RefusalRules.MaxReasonLength} characters.");
    }
}

public sealed class OpenRefusedDayRequestValidator : AbstractValidator<OpenRefusedDayRequest>
{
    public OpenRefusedDayRequestValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0).WithMessage("Pick a person.");
        RuleFor(x => x.Day).NotEmpty().WithMessage("Pick a day.");
    }
}

public sealed class RefusalListQueryValidator : AbstractValidator<RefusalListQuery>
{
    public const int MaxDays = 366;

    public RefusalListQueryValidator()
    {
        RuleFor(x => x.From).NotEmpty().WithMessage("From is required.");
        RuleFor(x => x.To)
            .Must((q, to) => to >= q.From && to.DayNumber - q.From.DayNumber < MaxDays)
            .WithMessage($"The range must end on or after its start, and cover at most {MaxDays} days.");
    }
}
