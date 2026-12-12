using FluentValidation;
using ID_Indetails.api.Business.LeadSearch;
using ID_Indetails.api.DTO.Request.LeadSearch;

namespace ID_Indetails.api.Validators.LeadSearch;

public sealed class LeadsQueryValidator : AbstractValidator<LeadsQuery>
{
    public LeadsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Pages start at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithMessage("A page holds 1 to 100 leads.");
        RuleFor(x => x.Market).Must(m => LeadSearchValidation.IsMarketCode(m!)).WithMessage("A market is a two-letter country code.")
            .When(x => x.Market is not null);
        RuleFor(x => x.Language).Must(l => LeadSearchValidation.IsLanguage(l!)).WithMessage("Choose ar, fr or en.")
            .When(x => x.Language is not null);
        RuleFor(x => x.Label).IsInEnum().WithMessage("Choose a label.").When(x => x.Label is not null);
        RuleFor(x => x.Status).IsInEnum().WithMessage("Choose a status.").When(x => x.Status is not null);
    }
}

public sealed class LeadSearchRunsQueryValidator : AbstractValidator<LeadSearchRunsQuery>
{
    public LeadSearchRunsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Pages start at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithMessage("A page holds 1 to 100 searches.");
    }
}

public sealed class UpdateLeadRequestValidator : AbstractValidator<UpdateLeadRequest>
{
    public UpdateLeadRequestValidator()
    {
        RuleFor(x => x.Status).IsInEnum().WithMessage("Choose a status.").When(x => x.Status is not null);
        RuleFor(x => x.Note).MaximumLength(LeadSearchRules.MaxNoteLength)
            .WithMessage($"A note can be at most {LeadSearchRules.MaxNoteLength} characters.");
        RuleFor(x => x).Must(x => x.Status is not null || x.Note is not null).WithMessage("Change the status or the note.");
    }
}

public sealed class LeadMarketRequestValidator : AbstractValidator<LeadMarketRequest>
{
    public LeadMarketRequestValidator()
    {
        RuleFor(x => x.Code).Must(LeadSearchValidation.IsMarketCode).WithMessage("A market is a two-letter country code, such as LB.");
        RuleFor(x => x.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Name the market.")
            .MaximumLength(LeadObjectiveRules.MaxMarketNameLength)
            .WithMessage($"A market's name can be at most {LeadObjectiveRules.MaxMarketNameLength} characters.");
        RuleFor(x => x.Languages)
            .NotEmpty().WithMessage("Choose at least one language for the market.")
            .Must(l => l.All(LeadSearchValidation.IsLanguage)).WithMessage("A market's languages are ar, fr and en.");
    }
}

public sealed class UpdateLeadSearchSettingsRequestValidator : AbstractValidator<UpdateLeadSearchSettingsRequest>
{
    public UpdateLeadSearchSettingsRequestValidator()
    {
        RuleFor(x => x.Description)
            .Must(d => !string.IsNullOrWhiteSpace(d)).WithMessage("Say what the company does.")
            .MaximumLength(LeadSearchRules.MaxDescriptionLength)
            .WithMessage($"The description can be at most {LeadSearchRules.MaxDescriptionLength} characters.");

        RuleFor(x => x.Services).Must(LeadSearchValidation.IsList).WithMessage(LeadSearchValidation.ListMessage);
        RuleFor(x => x.ProjectTypes).Must(LeadSearchValidation.IsList).WithMessage(LeadSearchValidation.ListMessage);
        RuleFor(x => x.IdealClients).Must(LeadSearchValidation.IsList).WithMessage(LeadSearchValidation.ListMessage);
        RuleFor(x => x.Exclusions).Must(LeadSearchValidation.IsList).WithMessage(LeadSearchValidation.ListMessage);
        RuleFor(x => x.Signals).Must(LeadSearchValidation.IsList).WithMessage(LeadSearchValidation.ListMessage);

        RuleFor(x => x.Markets)
            .NotEmpty().WithMessage("Keep at least one market.")
            .Must(m => m.Count <= LeadObjectiveRules.MaxMarkets).WithMessage($"Keep at most {LeadObjectiveRules.MaxMarkets} markets.")
            .Must(m => m.Select(x => x.Code.Trim().ToUpperInvariant()).Distinct().Count() == m.Count).WithMessage("Each market appears once.");
        RuleForEach(x => x.Markets).SetValidator(new LeadMarketRequestValidator());

        RuleFor(x => x.PagesToCheck)
            .InclusiveBetween(LeadSearchRules.MinPagesToCheck, LeadSearchRules.MaxPagesToCheck)
            .WithMessage($"A search checks {LeadSearchRules.MinPagesToCheck} to {LeadSearchRules.MaxPagesToCheck} pages.");
    }
}

public sealed class LeadObjectiveRequestValidator : AbstractValidator<LeadObjectiveRequest>
{
    public LeadObjectiveRequestValidator()
    {
        RuleFor(x => x.Code)
            .Must(c => LeadSearchValidation.ObjectiveCode().IsMatch(c.Trim().ToUpperInvariant()))
            .WithMessage($"A code is up to {LeadSearchRules.MaxObjectiveCodeLength} letters, digits and dashes, such as EN-02.");
        RuleFor(x => x.Market).Must(LeadSearchValidation.IsMarketCode).WithMessage("A market is a two-letter country code, such as LB.");
        RuleFor(x => x.Language).Must(LeadSearchValidation.IsLanguage).WithMessage("Choose ar, fr or en.");
        RuleFor(x => x.City).MaximumLength(LeadSearchRules.MaxCityLength)
            .WithMessage($"A city can be at most {LeadSearchRules.MaxCityLength} characters.");
        RuleFor(x => x.Category)
            .Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage("Give the objective a category.")
            .MaximumLength(LeadSearchRules.MaxCategoryLength)
            .WithMessage($"A category can be at most {LeadSearchRules.MaxCategoryLength} characters.");
        RuleFor(x => x.Window).IsInEnum().WithMessage("Choose signals or tenders.");
        RuleFor(x => x.Intent).IsInEnum().WithMessage("Choose an intent.");
        RuleFor(x => x.Brief)
            .Must(b => !string.IsNullOrWhiteSpace(b)).WithMessage("Say what the objective looks for.")
            .MaximumLength(LeadSearchRules.MaxBriefLength)
            .WithMessage($"A brief can be at most {LeadSearchRules.MaxBriefLength} characters.");
        RuleFor(x => x.Queries)
            .Must(q => q.Any(x => !string.IsNullOrWhiteSpace(x))).WithMessage("Give at least one query.")
            .Must(q => q.Count <= LeadObjectiveRules.MaxQueries).WithMessage($"Give at most {LeadObjectiveRules.MaxQueries} queries.");
        RuleForEach(x => x.Queries).MaximumLength(LeadObjectiveRules.MaxQueryLength)
            .WithMessage($"A query can be at most {LeadObjectiveRules.MaxQueryLength} characters.");
    }
}

public sealed class DraftLeadObjectivesRequestValidator : AbstractValidator<DraftLeadObjectivesRequest>
{
    public DraftLeadObjectivesRequestValidator()
    {
        RuleFor(x => x).Must(x => string.IsNullOrWhiteSpace(x.Market) == string.IsNullOrWhiteSpace(x.Language))
            .WithMessage("Give a market and a language, or neither to draft for the gaps.");
        RuleFor(x => x.Market!).Must(LeadSearchValidation.IsMarketCode).When(x => !string.IsNullOrWhiteSpace(x.Market))
            .WithMessage("A market is a two-letter country code, such as LB.");
        RuleFor(x => x.Language!).Must(LeadSearchValidation.IsLanguage).When(x => !string.IsNullOrWhiteSpace(x.Language))
            .WithMessage("Choose ar, fr or en.");
        RuleFor(x => x.Count).InclusiveBetween(1, LeadObjectiveDraftRules.MaxForPair).When(x => !string.IsNullOrWhiteSpace(x.Market))
            .WithMessage($"Ask for 1 to {LeadObjectiveDraftRules.MaxForPair} drafts.");
    }
}

internal static partial class LeadSearchValidation
{
    public static readonly string ListMessage =
        $"Keep each list to {LeadObjectiveRules.MaxListItems} items of at most {LeadSearchRules.MaxListItemLength} characters.";

    public static bool IsMarketCode(string code) => MarketCode().IsMatch(code.Trim().ToUpperInvariant());

    public static bool IsLanguage(string language) => LeadObjectiveRules.Languages.Contains(language.Trim().ToLowerInvariant());

    public static bool IsList(IReadOnlyList<string> items)
        => items.Count <= LeadObjectiveRules.MaxListItems && items.All(i => i.Trim().Length <= LeadSearchRules.MaxListItemLength);

    [System.Text.RegularExpressions.GeneratedRegex("^[A-Z]{2}$")]
    private static partial System.Text.RegularExpressions.Regex MarketCode();

    [System.Text.RegularExpressions.GeneratedRegex("^[A-Z0-9-]{1,10}$")]
    public static partial System.Text.RegularExpressions.Regex ObjectiveCode();
}
