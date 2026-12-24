using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;

namespace ID_Indetails.api.Business.Boa;

/// <summary>What a CPM (Construction Progress Monitoring, first named BOA, as the code, <c>boa:manage</c> and the paths still are) may hold. It is Design's: the record of a design project's exchanges with its client.</summary>
public static class BoaRules
{
    public const int MaxText = 4000;

    public static RuleDenial? CheckDesign(string domain)
        => domain == DomainCodes.Design
            ? null
            : RuleDenial.BusinessRule(ErrorCodes.NotForThisDomain, "The CPM is kept on Design projects.");

    /// <summary>A row says something: at least one of its texts.</summary>
    public static bool HasContent(string? receipts, string? submissions, string? minutes, string? clientComments)
        => new[] { receipts, submissions, minutes, clientComments }.Any(t => !string.IsNullOrWhiteSpace(t));

    /// <summary>Text as kept: trimmed, and nothing when it is empty.</summary>
    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>The rows a download covers: the days asked for, both included.</summary>
    public static bool InPeriod(DateOnly day, DateOnly? from, DateOnly? to) => (from is null || day >= from) && (to is null || day <= to);
}
