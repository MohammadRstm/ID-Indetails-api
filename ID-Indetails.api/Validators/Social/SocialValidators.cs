using FluentValidation;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.DTO.Request.Social;

namespace ID_Indetails.api.Validators.Social;

public sealed class UpdateSocialSettingsRequestValidator : AbstractValidator<UpdateSocialSettingsRequest>
{
    public UpdateSocialSettingsRequestValidator()
    {
        RuleFor(x => x.RetentionDays)
            .InclusiveBetween(SocialRules.MinRetentionDays, SocialRules.MaxRetentionDays)
            .WithMessage($"Media can be kept from {SocialRules.MinRetentionDays} to {SocialRules.MaxRetentionDays} days.");
    }
}
