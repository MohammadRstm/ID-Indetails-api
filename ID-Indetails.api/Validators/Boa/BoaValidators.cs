using FluentValidation;
using ID_Indetails.api.Business.Boa;
using ID_Indetails.api.DTO.Request.Boa;
using ID_Indetails.api.Validators.Clients;
using ID_Indetails.api.Validators.Common;

namespace ID_Indetails.api.Validators.Boa;

public sealed class SaveBoaEntryRequestValidator : AbstractValidator<SaveBoaEntryRequest>
{
    public SaveBoaEntryRequestValidator()
    {
        RuleFor(x => x.Date).ThisCentury("The date");
        RuleFor(x => x.Receipts).ClientText("Receipts", BoaRules.MaxText);
        RuleFor(x => x.Submissions).ClientText("Submissions", BoaRules.MaxText);
        RuleFor(x => x.Minutes).ClientText("Minutes of meetings", BoaRules.MaxText);
        RuleFor(x => x.ClientComments).ClientText("Client comments", BoaRules.MaxText);
        RuleFor(x => x).Must(x => BoaRules.HasContent(x.Receipts, x.Submissions, x.Minutes, x.ClientComments))
            .OverridePropertyName("receipts").WithMessage("Write at least one of receipts, submissions, minutes or client comments.");
    }
}

public sealed class BoaExportQueryValidator : AbstractValidator<BoaExportQuery>
{
    public BoaExportQueryValidator()
    {
        RuleFor(x => x.From).ThisCentury("From");
        RuleFor(x => x.To).ThisCentury("To");
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).When(x => x.From is not null && x.To is not null)
            .WithMessage("To can't be before from.");
    }
}
