using FluentValidation;
using ID_Indetails.api.Business.Reports;
using ID_Indetails.api.DTO.Request.Company;

namespace ID_Indetails.api.Validators.Company;

public sealed class SetCashOpeningRequestValidator : AbstractValidator<SetCashOpeningRequest>
{
    public SetCashOpeningRequestValidator()
    {
        RuleFor(x => x.Amount).InclusiveBetween(-1_000_000_000m, 1_000_000_000m).WithMessage("Enter a real amount.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Say why.")
            .MaximumLength(CompanyCashRules.ReasonMaxLength).WithMessage($"Keep the reason to {CompanyCashRules.ReasonMaxLength} characters.");
    }
}

public sealed class AddCashAdjustmentRequestValidator : AbstractValidator<AddCashAdjustmentRequest>
{
    public AddCashAdjustmentRequestValidator()
    {
        RuleFor(x => x.Day).Must(d => d != default).WithMessage("Choose the day.");
        RuleFor(x => x.Amount).NotEqual(0).WithMessage("Enter the amount put in or taken out.")
            .InclusiveBetween(-1_000_000_000m, 1_000_000_000m).WithMessage("Enter a real amount.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Say why.")
            .MaximumLength(CompanyCashRules.ReasonMaxLength).WithMessage($"Keep the reason to {CompanyCashRules.ReasonMaxLength} characters.");
    }
}
