namespace ID_Indetails.api.Business.Research;

/// <summary>
/// Organisation names compared across spellings: folded (<see cref="TextFolding"/>), spelled-out initials joined
/// (s.a.l → sal), and legal forms such as SAL, SARL, LLC or شركة removed.
/// </summary>
public static class OrganisationNames
{
    private static readonly HashSet<string> LegalWords =
    [
        "sal", "sarl", "sarlu", "sa", "sas", "llc", "ltd", "limited", "inc", "co", "company", "plc", "gmbh", "wll", "fze",
        "fzc", "fzco", "fzllc", "est",
        "شمل", "شمم", "شمع", "ذمم", "شركه",
    ];

    public static string Key(string? name)
    {
        var tokens = TextFolding.Fold(name).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var joined = new List<string>();
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Length != 1)
            {
                joined.Add(tokens[i]);
                continue;
            }

            var run = tokens[i];
            while (i + 1 < tokens.Length && tokens[i + 1].Length == 1) run += tokens[++i];
            joined.Add(run);
        }

        return string.Join(" ", joined.Where(t => !LegalWords.Contains(t)));
    }

    /// <summary>
    /// Whether every word of <paramref name="part"/> is a word of <paramref name="whole"/> (both keys). A part of one short
    /// word (under five letters) never counts, so a common word alone doesn't make a match.
    /// </summary>
    public static bool ContainsWords(string whole, string part)
    {
        if (whole.Length == 0 || part.Length == 0) return false;
        var partWords = part.Split(' ');
        if (partWords.Length < 2 && part.Length < 5) return false;
        var wholeWords = whole.Split(' ').ToHashSet();
        return partWords.All(wholeWords.Contains);
    }
}
