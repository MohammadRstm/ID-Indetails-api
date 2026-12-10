using FluentValidation;
using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Business.Website;
using ID_Indetails.api.DTO.Request.Talent;
using ID_Indetails.api.Validators.Common;
using ID_Indetails.api.Validators.Website;

namespace ID_Indetails.api.Validators.Talent;

internal static class TalentText
{
    public static IRuleBuilderOptions<T, string?> Currency<T>(this IRuleBuilder<T, string?> rule)
        => rule.Must(c => c is null || (c.Length == 3 && c.All(char.IsAsciiLetterUpper))).WithMessage("The currency must be a three-letter code, like USD.");

    public static IRuleBuilderOptions<T, string?> Phone<T>(this IRuleBuilder<T, string?> rule)
        => rule.Must(p => string.IsNullOrWhiteSpace(p) || WebsiteContactRules.IsPhone(p.Trim()))
            .WithMessage("Enter a phone number of at least 6 digits, using only digits, spaces, ( ) . - and a leading +.");

    public static IRuleBuilderOptions<T, string> Name<T>(this IRuleBuilder<T, string> rule)
        => rule.Required("The name", TalentRules.MaxNameLength)
            .Must(n => n is null || !n.Any(char.IsControl)).WithMessage("The name can't contain line breaks or control characters.");

    public static IRuleBuilderOptions<T, IFormFile?> Cv<T>(this IRuleBuilder<T, IFormFile?> rule)
        => rule.NotNull().WithMessage("Attach a CV.")
            .Must(f => f is null || f.Length > 0).WithMessage("The CV is empty.")
            .Must(f => f is null || f.Length <= TalentRules.MaxCvBytes).WithMessage($"A CV can be at most {TalentRules.MaxCvBytes / 1024 / 1024} MB.");

    public static bool IsWebLink(string value)
        => !value.Any(char.IsWhiteSpace) && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && uri.Host.Contains('.');
}

public sealed class JobPositionRequestValidator : AbstractValidator<JobPositionRequest>
{
    public JobPositionRequestValidator()
    {
        // the title goes into emails' subjects too: one line, no control characters
        RuleFor(x => x.Title).Required("The title", TalentRules.MaxTitleLength)
            .Must(t => t is null || WebsiteRules.SlugOf(t).Length > 0).WithMessage("The title needs a letter or a digit.")
            .Must(OneLine).WithMessage("The title is one line.");
        RuleFor(x => x.City).Required("The city", TalentRules.MaxPlaceLength).Must(OneLine).WithMessage("The city is one line.");
        RuleFor(x => x.Country).Required("The country", TalentRules.MaxPlaceLength).Must(OneLine).WithMessage("The country is one line.");
        RuleFor(x => x.Workplace).IsInEnum();
        RuleFor(x => x.ContractType).IsInEnum();
        RuleFor(x => x.Portfolio).IsInEnum();
        RuleFor(x => x.Description)
            .Must(d => !string.IsNullOrWhiteSpace(d)).WithMessage("Describe the job.")
            .Must(d => d is null || d.Trim().Length is >= TalentRules.MinDescriptionLength and <= TalentRules.MaxDescriptionLength)
            .WithMessage($"A description must be {TalentRules.MinDescriptionLength} to {TalentRules.MaxDescriptionLength} characters.");
        RuleFor(x => x.PayMin).InclusiveBetween(0, TalentRules.MaxPay).When(x => x.PayMin is not null)
            .WithMessage("The pay must be zero or more, and not absurdly large.");
        RuleFor(x => x.PayMax).InclusiveBetween(0, TalentRules.MaxPay).When(x => x.PayMax is not null)
            .WithMessage("The pay must be zero or more, and not absurdly large.");
        RuleFor(x => x.PayMax).Must((r, max) => max >= r.PayMin).When(x => x.PayMin is not null && x.PayMax is not null)
            .WithMessage("The top of the pay range can't be below its bottom.");
        RuleFor(x => x.PayCurrency).Currency();
        RuleFor(x => x.PayCurrency).NotEmpty().When(x => x.PayMin is not null || x.PayMax is not null).WithMessage("Choose the pay's currency.");
        RuleFor(x => x.PayShown).Equal(false).When(x => x.PayMin is null && x.PayMax is null).WithMessage("There is no pay to show.");
        RuleFor(x => x.Requirements).Must(r => r.Count <= TalentRules.MaxRequirements)
            .WithMessage($"A job has at most {TalentRules.MaxRequirements} requirements.");
        RuleForEach(x => x.Requirements).ChildRules(r => r.RuleFor(q => q.Text)
            .Must(t => !string.IsNullOrWhiteSpace(t) && t.Trim().Length is >= TalentRules.MinRequirementLength and <= TalentRules.MaxRequirementLength)
            .WithMessage($"Each requirement must be {TalentRules.MinRequirementLength} to {TalentRules.MaxRequirementLength} characters.")
            .Must(OneLine).WithMessage("Each requirement is one line."));
    }

    private static bool OneLine(string? text) => text is null || !text.Any(char.IsControl);
}

public sealed class ApplicationStatusRequestValidator : AbstractValidator<ApplicationStatusRequest>
{
    public ApplicationStatusRequestValidator() => RuleFor(x => x.Status).IsInEnum();
}

public sealed class ApplicationNoteRequestValidator : AbstractValidator<ApplicationNoteRequest>
{
    public ApplicationNoteRequestValidator()
        => RuleFor(x => x.Note).Optional("The note", TalentRules.MaxNoteLength);
}

public sealed class CareerApplicationFormValidator : AbstractValidator<CareerApplicationForm>
{
    public CareerApplicationFormValidator()
    {
        RuleFor(x => x.Job).Must(j => string.IsNullOrEmpty(j) || WebsiteRules.IsSlug(j)).WithMessage("That job isn't one of ours.");
        RuleFor(x => x.Name).Name();
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Phone).Phone();
        RuleFor(x => x.City).Optional("The city", TalentRules.MaxPlaceLength);
        RuleFor(x => x.Country).Optional("The country", TalentRules.MaxPlaceLength);
        RuleFor(x => x.EarliestStart).ThisCentury("The start date");
        RuleFor(x => x.ExpectedPay).InclusiveBetween(0, TalentRules.MaxPay).When(x => x.ExpectedPay is not null)
            .WithMessage("The expected pay must be zero or more, and not absurdly large.");
        RuleFor(x => x.ExpectedPayCurrency).Currency();
        RuleFor(x => x.ExpectedPayCurrency).NotEmpty().When(x => x.ExpectedPay is not null).WithMessage("Choose the currency of the pay you expect.");
        RuleFor(x => x.ExpectedPay).NotNull().When(x => !string.IsNullOrEmpty(x.ExpectedPayCurrency)).WithMessage("Enter the pay you expect, or no currency.");
        RuleFor(x => x.RightToWork).IsInEnum();
        RuleFor(x => x.PortfolioUrl)
            .Must(u => string.IsNullOrWhiteSpace(u) || (u.Trim().Length <= TalentRules.MaxUrlLength && TalentText.IsWebLink(u.Trim())))
            .WithMessage("The portfolio link must be a full web address (https://…).");
        RuleFor(x => x.HeardFrom).Optional("How you heard of us", TalentRules.MaxHeardFromLength);
        RuleFor(x => x.Source).Must(s => string.IsNullOrEmpty(s) || TalentRules.IsSource(s)).WithMessage("The source isn't valid.");
        RuleFor(x => x.Consent).Equal(true).WithMessage("Agree to the privacy notice to apply.");
        RuleFor(x => x.PrivacyNoticeVersion).Required("The privacy notice's version", TalentRules.MaxNoticeVersionLength);
        RuleFor(x => x.Cv).Cv();
    }
}

public sealed class StaffApplicationFormValidator : AbstractValidator<StaffApplicationForm>
{
    public StaffApplicationFormValidator()
    {
        RuleFor(x => x.Name).Name();
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Phone).Phone();
        RuleFor(x => x.City).Optional("The city", TalentRules.MaxPlaceLength);
        RuleFor(x => x.Country).Optional("The country", TalentRules.MaxPlaceLength);
        RuleFor(x => x.HeardFrom).Optional("Where they came from", TalentRules.MaxHeardFromLength);
        RuleFor(x => x.Cv).Cv();
    }
}
