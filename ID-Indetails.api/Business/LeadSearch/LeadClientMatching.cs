using System.Text.RegularExpressions;
using ID_Indetails.api.Business.Research;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.LeadSearch;

/// <summary>
/// What the client check knows of one client: its name and organisation as keys (<see cref="OrganisationNames.Key"/>),
/// the domains of its business email addresses, and the last eight digits of its phones. Nothing else of a client is read.
/// </summary>
public sealed record ClientIdentity(long Id, IReadOnlyList<string> NameKeys, IReadOnlyList<string> EmailDomains, IReadOnlyList<string> Phones);

public sealed record LeadClientMatchResult(long ClientId, LeadClientMatch Match);

/// <summary>
/// The "already a client" check, done inside Hourline only: nothing about a client is ever sent to a provider
/// (docs/lead-search.md, "Existing clients"). A lead is an existing client when its organisation has a client's name, its
/// page or business contact is on a client's email domain, or its contact phone ends in the same eight digits; it is a
/// possible client when one name holds every word of the other. Free mail domains (gmail.com and the like) never match.
/// </summary>
public static partial class LeadClientMatching
{
    public const int PhoneDigits = 8;

    private static readonly HashSet<string> FreeMailDomains = new(StringComparer.Ordinal)
    {
        "gmail.com", "googlemail.com", "hotmail.com", "hotmail.fr", "outlook.com", "outlook.fr", "live.com", "live.fr",
        "msn.com", "yahoo.com", "yahoo.fr", "ymail.com", "icloud.com", "me.com", "mac.com", "aol.com", "proton.me",
        "protonmail.com", "gmx.com", "gmx.net", "mail.com", "yandex.com", "zoho.com", "orange.fr", "wanadoo.fr",
    };

    public static ClientIdentity Identity(long id, string name, string? organisation, IEnumerable<string> emails, IEnumerable<string> phones)
        => new(
            id,
            new[] { OrganisationNames.Key(name), OrganisationNames.Key(organisation) }.Where(k => k.Length > 0).Distinct().ToList(),
            emails.Select(EmailDomain).Where(d => d.Length > 0 && !FreeMailDomains.Contains(d)).Distinct().ToList(),
            phones.Select(LastDigits).Where(p => p.Length == PhoneDigits).Distinct().ToList());

    public static LeadClientMatchResult? Match(string? organisation, string pageUrl, string? businessContact, IEnumerable<ClientIdentity> clients)
    {
        var name = OrganisationNames.Key(organisation);
        var hosts = new[] { ResearchUrls.Host(pageUrl) }
            .Concat(ContactDomains(businessContact))
            .Where(h => h.Length > 0)
            .ToList();
        var phones = PhoneNumberRegex().Matches(businessContact ?? "")
            .Select(m => LastDigits(m.Value))
            .Where(p => p.Length == PhoneDigits)
            .ToList();

        LeadClientMatchResult? possible = null;
        foreach (var client in clients.OrderBy(c => c.Id))
        {
            if ((name.Length > 0 && client.NameKeys.Contains(name))
                || client.EmailDomains.Any(domain => hosts.Any(host => ResearchUrls.IsOnSite(host, domain)))
                || phones.Any(client.Phones.Contains))
            {
                return new LeadClientMatchResult(client.Id, LeadClientMatch.Existing);
            }

            if (possible is null && name.Length > 0
                && client.NameKeys.Any(key => OrganisationNames.ContainsWords(name, key) || OrganisationNames.ContainsWords(key, name)))
            {
                possible = new LeadClientMatchResult(client.Id, LeadClientMatch.Possible);
            }
        }

        return possible;
    }

    private static IEnumerable<string> ContactDomains(string? contact)
    {
        if (string.IsNullOrWhiteSpace(contact)) yield break;
        foreach (Match email in EmailRegex().Matches(contact))
        {
            var domain = EmailDomain(email.Value);
            if (!FreeMailDomains.Contains(domain)) yield return domain;
        }

        foreach (var word in contact.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (ResearchUrls.IsWebAddress(word)) yield return ResearchUrls.Host(word);
        }
    }

    private static string EmailDomain(string email)
    {
        var at = email.LastIndexOf('@');
        return at < 0 ? "" : email[(at + 1)..].Trim().TrimEnd('.').ToLowerInvariant();
    }

    private static string LastDigits(string text)
    {
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        return digits.Length >= PhoneDigits ? digits[^PhoneDigits..] : "";
    }

    [GeneratedRegex(@"[^\s@<>()]+@[^\s@<>()]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"\+?[\d][\d\s().-]{6,}\d")]
    private static partial Regex PhoneNumberRegex();
}
