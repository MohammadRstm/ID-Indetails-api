using FluentValidation;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Validators.Social;

public sealed class SocialAdsQueryValidator : AbstractValidator<SocialAdsQuery>
{
    public SocialAdsQueryValidator()
    {
        RuleFor(x => x.Goal).IsInEnum().WithMessage("Choose a goal.").When(x => x.Goal is not null);
        RuleFor(x => x.Status).IsInEnum().WithMessage("Choose a status.").When(x => x.Status is not null);
        RuleFor(x => x.Search).MaximumLength(SocialAdRules.MaxSearchLength).WithMessage($"Search for at most {SocialAdRules.MaxSearchLength} characters.");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From <= x.To).WithName("to").WithMessage("The last day comes before the first.");
    }
}

public sealed class BoostSocialPostRequestValidator : AbstractValidator<BoostSocialPostRequest>
{
    public BoostSocialPostRequestValidator()
    {
        RuleFor(x => x.TargetId).GreaterThan(0).WithMessage("Choose the post's place to boost.");
        RuleFor(x => x.Goal).IsInEnum().NotEqual(SocialAdGoal.Other).WithMessage("Choose what the boost is for: being seen, messages or leads.");
        RuleFor(x => x).Must(x => (x.DailyBudget is null) != (x.TotalBudget is null)).WithName("dailyBudget")
            .WithMessage("Give a daily budget or a total budget, not both.");
        RuleFor(x => x.DailyBudget).GreaterThan(0).LessThanOrEqualTo(SocialAdRules.MaxCap).When(x => x.DailyBudget is not null)
            .WithMessage("A daily budget is more than 0.");
        RuleFor(x => x.TotalBudget).GreaterThan(0).LessThanOrEqualTo(SocialAdRules.MaxCap).When(x => x.TotalBudget is not null)
            .WithMessage("A total budget is more than 0.");
        RuleFor(x => x.Days).InclusiveBetween(1, SocialAdRules.MaxDays).WithMessage($"A boost runs from 1 to {SocialAdRules.MaxDays} days.");
        RuleFor(x => x.Chat).IsInEnum().When(x => x.Chat is not null).WithMessage("Choose Messenger or Instagram.");
        RuleFor(x => x.LeadFormId).MaximumLength(40).Matches("^[0-9]+$").When(x => x.LeadFormId is not null).WithMessage("Choose one of the Page's forms.");
        RuleFor(x => x.Name).MaximumLength(SocialAdRules.MaxNameLength).WithMessage($"A name has at most {SocialAdRules.MaxNameLength} characters.");
        RuleFor(x => x.Audience).NotNull().WithMessage("Choose who sees the boost.");
        RuleFor(x => x.Audience.Places).NotEmpty().WithName("audience").WithMessage("Choose at least one country or city.")
            .Must(p => p.Count <= SocialAdRules.MaxPlaces).WithName("audience").WithMessage($"Choose at most {SocialAdRules.MaxPlaces} places.")
            .When(x => x.Audience is not null);
        RuleForEach(x => x.Audience.Places).ChildRules(place =>
        {
            place.RuleFor(p => p.Key).NotEmpty().MaximumLength(40).Matches("^[A-Za-z0-9]+$").WithMessage("Choose places from the list.");
            place.RuleFor(p => p.Name).NotEmpty().MaximumLength(200);
            place.RuleFor(p => p.Kind).IsInEnum();
            place.RuleFor(p => p.RadiusKm).InclusiveBetween(SocialAdRules.MinRadiusKm, SocialAdRules.MaxRadiusKm)
                .When(p => p.RadiusKm is not null)
                .WithMessage($"A radius is {SocialAdRules.MinRadiusKm} to {SocialAdRules.MaxRadiusKm} km.");
        }).When(x => x.Audience is not null);
        RuleFor(x => x.Audience.Interests).Must(i => i.Count <= SocialAdRules.MaxInterests).WithName("audience")
            .WithMessage($"Choose at most {SocialAdRules.MaxInterests} interests.").When(x => x.Audience is not null);
        RuleForEach(x => x.Audience.Interests).ChildRules(interest =>
        {
            interest.RuleFor(i => i.Id).NotEmpty().MaximumLength(40).Matches("^[0-9]+$").WithMessage("Choose interests from the list.");
            interest.RuleFor(i => i.Name).NotEmpty().MaximumLength(200);
        }).When(x => x.Audience is not null);
        RuleFor(x => x.Audience).Must(a => a.AgeMin >= SocialAdRules.MinAge && a.AgeMax <= SocialAdRules.MaxAge && a.AgeMin <= a.AgeMax)
            .WithMessage($"Ages run from {SocialAdRules.MinAge} to {SocialAdRules.MaxAge}.").When(x => x.Audience is not null);
        RuleFor(x => x.Audience).Must(a => a.Facebook || a.Instagram).WithMessage("Show it on Facebook, Instagram or both.").When(x => x.Audience is not null);
    }
}

public sealed class UpdateSocialAdCapsRequestValidator : AbstractValidator<UpdateSocialAdCapsRequest>
{
    public UpdateSocialAdCapsRequestValidator()
    {
        RuleFor(x => x.PerBoost).GreaterThan(0).LessThanOrEqualTo(SocialAdRules.MaxCap).When(x => x.PerBoost is not null)
            .WithMessage($"A cap is more than 0 and at most {SocialAdRules.MaxCap:N0}.");
        RuleFor(x => x.PerMonth).GreaterThan(0).LessThanOrEqualTo(SocialAdRules.MaxCap).When(x => x.PerMonth is not null)
            .WithMessage($"A cap is more than 0 and at most {SocialAdRules.MaxCap:N0}.");
        RuleFor(x => x).Must(x => x.PerBoost is null || x.PerMonth is null || x.PerBoost <= x.PerMonth).WithName("perBoost")
            .WithMessage("One boost's cap can't be more than the month's.");
    }
}

public sealed class SocialAdTargetingQueryValidator : AbstractValidator<SocialAdTargetingQuery>
{
    public SocialAdTargetingQueryValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Q).NotEmpty().MinimumLength(2).MaximumLength(SocialAdRules.MaxSearchLength).WithMessage("Type at least 2 letters.");
    }
}

public sealed class SocialLeadsQueryValidator : AbstractValidator<SocialLeadsQuery>
{
    public SocialLeadsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Pages start at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithMessage("A page holds 1 to 100 leads.");
        RuleFor(x => x.Status).IsInEnum().When(x => x.Status is not null).WithMessage("Choose a status.");
        RuleFor(x => x.Search).MaximumLength(SocialAdRules.MaxSearchLength).WithMessage($"Search for at most {SocialAdRules.MaxSearchLength} characters.");
    }
}

public sealed class UpdateSocialLeadRequestValidator : AbstractValidator<UpdateSocialLeadRequest>
{
    public UpdateSocialLeadRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum().WithMessage("Choose a status.");
        RuleFor(x => x.Note).MaximumLength(SocialAdRules.MaxNoteLength).WithMessage($"A note has at most {SocialAdRules.MaxNoteLength} characters.");
        RuleFor(x => x.ClientId).NotNull().GreaterThan(0).When(x => x.Status == SocialLeadStatus.BecameClient)
            .WithMessage("Choose the client the lead became.");
        RuleFor(x => x.ClientId).Null().When(x => x.Status != SocialLeadStatus.BecameClient)
            .WithMessage("A client is only linked when the lead became one.");
    }
}
