using System.Text;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>
/// The wording of the letter that asks a client whether their project may be shown on the company's social media
/// (docs/social-media.md, "The permission letter"). Pure: the same words go in the PDF and in the email.
/// </summary>
public static class SocialPermissionLetterRules
{
    public const int MaxClientNameLength = 150;

    public const int MaxProjectTitleLength = 200;

    public const int MaxSharedLength = 1000;

    public const int MaxCreditLength = 200;

    public const int MaxMessageLength = 1000;

    /// <summary>What the letter says, paragraph by paragraph.</summary>
    public static IReadOnlyList<string> Body(
        string companyName, string projectTitle, string whatIsShared, IReadOnlyCollection<SocialPlatform> platforms, string? credit, DateOnly? replyBy)
    {
        var paragraphs = new List<string>
        {
            $"{companyName} would like to show {projectTitle.Trim()} on {Places(platforms)}, and we are writing to ask whether you agree.",
            $"What we would share: {whatIsShared.Trim().TrimEnd('.')}.",
            string.IsNullOrWhiteSpace(credit)
                ? "We would not name you, and we would not say where the project is beyond its town or city, unless you tell us you would like us to."
                : $"How we would name you: {credit.Trim().TrimEnd('.')}.",
        };
        if (replyBy is { } by)
        {
            paragraphs.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"If you can, please let us know by {by:MMMM d, yyyy}."));
        }

        paragraphs.Add(
            "You are free to say no, and you can change your mind later: tell us at any time and we will take the posts down from our pages.");
        return paragraphs;
    }

    /// <summary>"our Facebook page", "our Instagram account", or both.</summary>
    public static string Places(IReadOnlyCollection<SocialPlatform> platforms)
    {
        var facebook = platforms.Contains(SocialPlatform.Facebook);
        var instagram = platforms.Contains(SocialPlatform.Instagram);
        return facebook && instagram ? "our Facebook page and our Instagram account"
            : instagram ? "our Instagram account"
            : facebook ? "our Facebook page"
            : "our social media";
    }

    /// <summary>A project's title as part of a file name: lowercase letters, digits and dashes, at most 60 characters.</summary>
    public static string Slug(string title)
    {
        var slug = new StringBuilder();
        foreach (var character in title.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                slug.Append(character);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var tidy = slug.ToString().Trim('-');
        return tidy.Length == 0 ? "project" : tidy.Length <= 60 ? tidy : tidy[..60].Trim('-');
    }
}
