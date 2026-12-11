using FluentValidation;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.DTO.Request.Social;

namespace ID_Indetails.api.Validators.Social;

public sealed class SocialTaggedLinksQueryValidator : AbstractValidator<SocialTaggedLinksQuery>
{
    public SocialTaggedLinksQueryValidator()
    {
        RuleFor(x => x.CampaignId).GreaterThan(0).When(x => x.CampaignId is not null).WithMessage("Choose a campaign.");
        RuleFor(x => x.Path).Must(SocialLinkRules.IsPath)
            .WithMessage($"Give the page as a path on the website, like /projects, at most {SocialLinkRules.MaxPathLength} characters.");
    }
}
