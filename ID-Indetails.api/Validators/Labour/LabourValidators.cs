using FluentValidation;
using ID_Indetails.api.Business.Labour;
using ID_Indetails.api.DTO.Request.Labour;
using ID_Indetails.api.Validators.Clients;
using ID_Indetails.api.Validators.Common;

namespace ID_Indetails.api.Validators.Labour;

internal static class LabourRuleExtensions
{
    public const int MaxWorkers = 10_000;

    public static IRuleBuilderOptions<T, int> Workers<T>(this IRuleBuilder<T, int> rule)
        => rule.InclusiveBetween(0, MaxWorkers).WithMessage($"Workers must be between 0 and {MaxWorkers}.");
}

public sealed class SubmitLabourWeekRequestValidator : AbstractValidator<SubmitLabourWeekRequest>
{
    public SubmitLabourWeekRequestValidator()
    {
        RuleFor(x => x.Days)
            .Must(days => days is { Count: >= 1 and <= LabourRules.DaysPerWeek })
            .When(x => x.LumpSum is null)
            .WithMessage($"Report 1 to {LabourRules.DaysPerWeek} days, Monday to Saturday.");
        RuleFor(x => x.Days)
            .Must(days => days is not { Count: > 0 })
            .When(x => x.LumpSum is not null)
            .WithMessage("Report the week day by day or as one sum, not both.");
        RuleFor(x => x.LumpSum).Amount("The week's total");
        RuleForEach(x => x.Days).ChildRules(day =>
        {
            day.RuleFor(d => d.Workers).Workers();
            day.RuleFor(d => d.DailyPay).Amount("Daily pay")
                .Must((d, pay) => d.Workers * pay <= MoneyRules.MaxAmount).WithMessage("Workers × daily pay is too large.");
        });
        RuleFor(x => x.Note).ClientText("Note", 500);
        RuleFor(x => x.ExpectedVersion).MaximumLength(32).WithMessage("The expected version is too long.");
    }
}

public sealed class SetLabourDefaultsRequestValidator : AbstractValidator<SetLabourDefaultsRequest>
{
    public SetLabourDefaultsRequestValidator()
    {
        RuleFor(x => x.Workers).Workers();
        RuleFor(x => x.DailyPay).Amount("Daily pay");
    }
}
