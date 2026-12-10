namespace ID_Indetails.api.Business.Research;

/// <summary>
/// Quotes kept as evidence (docs/research.md, "Quotes"). A quote is at most <see cref="MaxWords"/> words and
/// <see cref="MaxLength"/> characters, cut with an ellipsis beyond that. It is on a page when every part of it (parts are
/// split at an ellipsis) appears in the page's text once both are folded, so spacing, punctuation, case and Arabic letter
/// forms don't matter.
/// </summary>
public static class QuoteRules
{
    public const int MaxWords = 25;

    /// <summary>A quote's longest stored form, in characters, in case one "word" is a long run of text.</summary>
    public const int MaxLength = 500;

    private static readonly string[] Ellipses = ["…", "..."];

    public static string Shorten(string? quote)
    {
        var words = (quote ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var shortened = words.Length <= MaxWords
            ? string.Join(" ", words)
            : string.Join(" ", words.Take(MaxWords)) + " …";
        return shortened.Length <= MaxLength ? shortened : shortened[..(MaxLength - 2)] + " …";
    }

    public static bool IsOnPage(string? quote, string? pageText)
    {
        var page = TextFolding.Fold(pageText);
        if (page.Length == 0) return false;
        var parts = (quote ?? "")
            .Split(Ellipses, StringSplitOptions.RemoveEmptyEntries)
            .Select(TextFolding.Fold)
            .Where(p => p.Length > 0)
            .ToList();
        return parts.Count > 0 && parts.All(p => $" {page} ".Contains($" {p} ", StringComparison.Ordinal));
    }
}
