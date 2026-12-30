using FluentValidation;
using ID_Indetails.api.DTO.Request.Connector;

namespace ID_Indetails.api.Validators.Connector;

/// <summary>Shape only: whether the app and its address are right is ConnectorSignInRules' to say.</summary>
public sealed class AllowConnectorAppRequestValidator : AbstractValidator<AllowConnectorAppRequest>
{
    private const int MaxLength = 2_000;

    public AllowConnectorAppRequestValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty().WithMessage("The app is missing.").MaximumLength(MaxLength).WithMessage("The app is too long.");
        RuleFor(x => x.RedirectUri).NotEmpty().WithMessage("The app's address is missing.").MaximumLength(MaxLength).WithMessage("The app's address is too long.");
        RuleFor(x => x.ResponseType).MaximumLength(MaxLength).WithMessage("The response type is too long.");
        RuleFor(x => x.CodeChallenge).MaximumLength(MaxLength).WithMessage("The code challenge is too long.");
        RuleFor(x => x.CodeChallengeMethod).MaximumLength(MaxLength).WithMessage("The code challenge method is too long.");
        RuleFor(x => x.Resource).MaximumLength(MaxLength).WithMessage("The resource is too long.");
        RuleFor(x => x.State).MaximumLength(MaxLength).WithMessage("The state is too long.");
    }
}
