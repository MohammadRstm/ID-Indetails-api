using FluentValidation;
using ID_Indetails.api.DTO.Request.Demo;

namespace ID_Indetails.api.Validators.Demo;

public sealed class DemoAccessRequestValidator : AbstractValidator<DemoAccessRequest>
{
    public DemoAccessRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage("Type the access code.")
            .MaximumLength(200).WithMessage("That isn't the access code.");
    }
}
