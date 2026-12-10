namespace ID_Indetails.api.Business.LeadSearch;

/// <summary>The limits on what Lead Search stores (docs/lead-search.md).</summary>
public static class LeadSearchRules
{
    public const int MaxDescriptionLength = 1000;
    public const int MaxListItemLength = 200;
    public const int MinPagesToCheck = 1;
    public const int MaxPagesToCheck = 100;

    public const int MaxObjectiveCodeLength = 10;
    public const int MaxCategoryLength = 60;
    public const int MaxCityLength = 80;
    public const int MaxBriefLength = 1000;
    public const int MaxLanguageLength = 8;

    public const int MaxOrganisationLength = 200;
    public const int MaxLabelReasonLength = 1000;
    public const int MaxNoteLength = 2000;
    public const int MaxEvidenceFieldLength = 40;
}
