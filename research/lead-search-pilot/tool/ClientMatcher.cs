using System.Globalization;
using System.Text;

namespace LeadSearchPilot;

public sealed record ClientEntry(string Name, string Organisation, string Domain, IReadOnlyList<string> Phones);

/// <summary>
/// The local "already a client" check. It reads data/clients.local.csv (name, organisation, domain, phones), which
/// stays on this computer: nothing here is ever sent to a model or a provider.
/// </summary>
public sealed class ClientMatcher(IReadOnlyList<ClientEntry> clients)
{
    public const string Client = "client";
    public const string Possible = "possible client";
    public const string NotClient = "not a client";

    private static readonly HashSet<string> LegalWords =
    [
        "sal", "sarl", "sarlu", "sa", "sas", "llc", "ltd", "limited", "inc", "co", "company", "plc", "gmbh", "wll", "fze", "fzc", "fzco", "fzllc", "est",
        "شمل", "شمم", "شمع", "ذمم", "شركه",
    ];

    public static ClientMatcher Load(string path) => new(Csv.Read(path).Select(row => new ClientEntry(
        row.GetValueOrDefault("name", ""),
        row.GetValueOrDefault("organisation", ""),
        row.GetValueOrDefault("domain", ""),
        row.GetValueOrDefault("phones", "").Split([';', '|', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        .ToList());

    public string Match(string organisation, string url, string contact)
    {
        var name = NormalizeName(organisation);
        var host = Urls.Host(url);
        var contactDomain = contact.Contains('@') ? contact[(contact.IndexOf('@') + 1)..].Trim().ToLowerInvariant() : "";
        var phone = LastDigits(contact);
        var possible = false;
        foreach (var client in clients)
        {
            var names = new[] { NormalizeName(client.Name), NormalizeName(client.Organisation) }.Where(n => n.Length > 0).ToList();
            if (name.Length > 0 && names.Contains(name)) return Client;

            var domain = NormalizeDomain(client.Domain);
            if (domain.Length > 0 && (SameSite(host, domain) || SameSite(contactDomain, domain))) return Client;

            if (phone.Length == 8 && client.Phones.Any(p => LastDigits(p) == phone)) return Client;

            if (name.Length > 0 && names.Any(n => Contains(name, n) || Contains(n, name))) possible = true;
        }

        return possible ? Possible : NotClient;
    }

    /// <summary>
    /// Lower case; accents and Arabic diacritics removed; Arabic letter forms unified (أ إ آ → ا, ة → ه, ى → ي);
    /// punctuation dropped; spelled-out initials joined (s.a.l → sal); legal suffixes removed.
    /// </summary>
    public static string NormalizeName(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var plain = new StringBuilder();
        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark) continue;
            if (c == 'ـ') continue;
            plain.Append(c switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' or 'ئ' => 'ي',
                'ؤ' => 'و',
                _ => char.IsLetterOrDigit(c) ? c : ' ',
            });
        }

        var tokens = plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var joined = new List<string>();
        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Length == 1)
            {
                var run = new StringBuilder(tokens[i]);
                while (i + 1 < tokens.Count && tokens[i + 1].Length == 1) run.Append(tokens[++i]);
                joined.Add(run.ToString());
            }
            else joined.Add(tokens[i]);
        }

        return string.Join(" ", joined.Where(t => !LegalWords.Contains(t)));
    }

    private static bool Contains(string whole, string part)
    {
        var partTokens = part.Split(' ');
        if (partTokens.Length < 2 && part.Length < 5) return false;
        var wholeTokens = whole.Split(' ').ToHashSet();
        return partTokens.All(wholeTokens.Contains);
    }

    private static string NormalizeDomain(string domain)
    {
        var d = domain.Trim().ToLowerInvariant();
        if (d.Contains("://")) d = Urls.Host(d);
        return d.StartsWith("www.", StringComparison.Ordinal) ? d[4..] : d.TrimEnd('/');
    }

    private static bool SameSite(string host, string domain) =>
        host.Length > 0 && (host == domain || host.EndsWith("." + domain, StringComparison.Ordinal));

    private static string LastDigits(string text)
    {
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        return digits.Length >= 8 ? digits[^8..] : "";
    }
}
