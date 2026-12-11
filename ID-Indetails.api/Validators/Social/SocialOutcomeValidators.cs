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

public sealed class SocialEnquiriesQueryValidator : AbstractValidator<SocialEnquiriesQuery>
{
    public SocialEnquiriesQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Pages start at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithMessage("A page holds 1 to 100 enquiries.");
        RuleFor(x => x.Status).IsInEnum().When(x => x.Status is not null).WithMessage("Choose a status.");
        RuleFor(x => x.Search).MaximumLength(SocialAdRules.MaxSearchLength).WithMessage($"Search for at most {SocialAdRules.MaxSearchLength} characters.");
    }
}

public sealed class UpdateSocialEnquiryRequestValidator : AbstractValidator<UpdateSocialEnquiryRequest>
{
    public UpdateSocialEnquiryRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum().WithMessage("Choose a status.");
        RuleFor(x => x.Note).MaximumLength(SocialAdRules.MaxNoteLength).WithMessage($"A note has at most {SocialAdRules.MaxNoteLength} characters.");
        RuleFor(x => x.ClientId).NotNull().GreaterThan(0).When(x => x.Status == ID_Indetails.api.Enums.SocialLeadStatus.BecameClient)
            .WithMessage("Choose the client the enquiry became.");
        RuleFor(x => x.ClientId).Null().When(x => x.Status != ID_Indetails.api.Enums.SocialLeadStatus.BecameClient)
            .WithMessage("A client is only linked when the enquiry became one.");
    }
}
