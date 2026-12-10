using System.Text.RegularExpressions;
using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Files;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Talent;

/// <summary>
/// The Talent area's rules (docs/talent.md):
/// <list type="bullet">
/// <item>A job takes applications only while open and on or before its closing day; opening needs a must-have requirement.</item>
/// <item>Requirements never name age, gender, marital status, religion, nationality, appearance, health or a photo.</item>
/// <item>A CV is a PDF, a Word file (.docx) or a JPEG or PNG picture of up to 10 MB, told by its first bytes.</item>
/// <item>An applicant is kept until 6 months after the last job they applied to closes (12 if they agreed to be kept
/// for other roles); a general application counts from when it was sent.</item>
/// </list>
/// </summary>
public static partial class TalentRules
{
    public const int MaxTitleLength = 120;
    public const int MaxPlaceLength = 100;
    public const int MinDescriptionLength = 20;
    public const int MaxDescriptionLength = 8000;
    public const int MaxRequirements = 30;
    public const int MinRequirementLength = 3;
    public const int MaxRequirementLength = 300;
    public const decimal MaxPay = 100_000_000m;

    public const int MaxNameLength = 120;
    public const int MaxEmailLength = 254;
    public const int MaxPhoneLength = 50;
    public const int MaxUrlLength = 500;
    public const int MaxHeardFromLength = 100;
    public const int MaxSourceLength = 50;
    public const int MaxNoticeVersionLength = 20;
    public const int MaxNoteLength = 4000;
    public const int MaxCvTypeLength = 100;

    /// <summary>The CV's stored name: the safe name and its extension.</summary>
    public const int MaxCvNameLength = FileRules.MaxNameLength + 10;

    public const long MaxCvBytes = 10 * 1024 * 1024;

    /// <summary>How many different applications one email address may send or update in a day.</summary>
    public const int MaxApplicationsPerDay = 10;

    public const int KeptMonths = 6;
    public const int KeptMonthsWithConsent = 12;

    /// <summary>Where CVs are kept in the content store.</summary>
    public const string CvKeyPrefix = "talent/cv/";

    /// <summary>The source of an application staff added or took from another one.</summary>
    public const string StaffSource = "staff";

    private static readonly string[] CvExtensions = [".pdf", ".docx"];

    /// <summary>What a CV really is: a PDF or .docx whose first bytes fit, or a JPEG or PNG picture; null for anything else.</summary>
    public static FileRules.Detected? DetectCv(string? fileName, ReadOnlySpan<byte> header)
    {
        if (FileRules.Detect(header) is { Kind: FileKind.Image, Extension: ".jpg" or ".png" } picture)
        {
            return picture;
        }

        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        return CvExtensions.Contains(extension) ? FileRules.DetectDocument(fileName, header) : null;
    }

    public const string CvRefused = "Send your CV as a PDF, a Word file (.docx) or a JPEG or PNG picture.";

    public static RuleDenial? CheckCvSize(long sizeBytes)
        => sizeBytes > MaxCvBytes
            ? RuleDenial.BusinessRule(ErrorCodes.FileTooLarge, $"A CV can be at most {MaxCvBytes / 1024 / 1024} MB.")
            : null;

    /// <summary>A PDF or a picture opens in the browser; a Word file downloads.</summary>
    public static bool OpensInline(string cvType) => cvType == "application/pdf" || cvType.StartsWith("image/", StringComparison.Ordinal);

    /// <summary>The words of <paramref name="text"/> that ask about who someone is rather than what they can do, or null.</summary>
    public static string? ProtectedTrait(string text)
        => Protected().Match(text) is { Success: true } match ? match.Value : null;

    /// <summary>The title and every requirement are free of <see cref="ProtectedTrait"/>.</summary>
    public static RuleDenial? CheckFair(string title, IEnumerable<string> requirements)
    {
        foreach (var text in requirements.Prepend(title))
        {
            if (ProtectedTrait(text) is { } words)
            {
                return RuleDenial.BusinessRule(
                    ErrorCodes.JobRequirementUnfair,
                    $"“{words}” in “{text}”: a job can't ask about age, gender, marital status, religion, nationality, appearance, " +
                    "health or a photo. Ask about the right to work in the country instead of nationality.");
            }
        }

        return null;
    }

    /// <summary>Whether the job takes applications today: open, and its closing day not passed.</summary>
    public static bool IsOpen(JobPositionStatus status, DateOnly? closesOn, DateOnly today)
        => status == JobPositionStatus.Open && (closesOn is null || closesOn >= today);

    /// <summary>Opening needs a must-have requirement (what an applicant is weighed against) and a closing day still ahead.</summary>
    public static RuleDenial? CheckCanOpen(int mustHaves, DateOnly? closesOn, DateOnly today)
    {
        if (mustHaves == 0)
        {
            return RuleDenial.BusinessRule(ErrorCodes.JobNotReady, "Add at least one must-have requirement before opening the job.");
        }

        return closesOn < today
            ? RuleDenial.BusinessRule(ErrorCodes.JobNotReady, "The closing day has passed. Choose a later one, or none, to open the job.")
            : null;
    }

    /// <summary>The applicant is only told they weren't selected when that is the status, and only once.</summary>
    public static RuleDenial? CheckCanTell(JobApplicationStatus status, DateTime? alreadyToldAt)
    {
        if (status != JobApplicationStatus.NotSelected)
        {
            return RuleDenial.BusinessRule(ErrorCodes.ApplicantNotTold, "An applicant is only emailed when they weren't selected.");
        }

        return alreadyToldAt is not null
            ? RuleDenial.BusinessRule(ErrorCodes.ApplicantNotTold, "This applicant was already told they weren't selected.")
            : null;
    }

    /// <summary>One application, as far as keeping it goes.</summary>
    /// <param name="JobOpen">The job it is for still takes applications (false for a general one).</param>
    /// <param name="JobClosedAt">When its job closed; null for a general application or a job that never closed.</param>
    public sealed record Kept(bool General, bool JobOpen, DateTime? JobClosedAt, DateTime SubmittedAt, bool KeepForFuture);

    /// <summary>
    /// The day after which an applicant is deleted: the latest of their applications' days, each 6 months (12 with
    /// consent) after its job closed or, for a general one, after it was sent. Null while one is for a job still open.
    /// </summary>
    public static DateOnly? DeleteAfter(IReadOnlyCollection<Kept> applications)
    {
        DateOnly? last = null;
        foreach (var application in applications)
        {
            DateTime? from = application.General ? application.SubmittedAt : application.JobOpen ? null : application.JobClosedAt ?? application.SubmittedAt;
            if (from is null)
            {
                return null;
            }

            var day = DateOnly.FromDateTime(from.Value).AddMonths(application.KeepForFuture ? KeptMonthsWithConsent : KeptMonths);
            last = last is null || day > last ? day : last;
        }

        return last;
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    /// <summary>The careers page's <c>?source=</c>: lowercase letters, digits, dashes and underscores.</summary>
    public static bool IsSource(string value) => value.Length <= MaxSourceLength && Source().IsMatch(value);

    private const string Religions = "christian|muslim|druze|sunni|shia|shiite|maronite|catholic|orthodox|jewish|hindu";

    private const string Nationalities =
        "lebanese|syrian|palestinian|ghanaian|liberian|sierra leonean|congolese|saudi|emirati|qatari|kuwaiti|egyptian|jordanian|iraqi|nigerian|" +
        "french|british|american|indian|filipino";

    [GeneratedRegex(
        @"\b(" +
        // age
        @"age|aged|ages|young|years? old|(under|below|younger than|older than|not older than|not over) \d{2}|date of birth|birth ?date|dob|" +
        // gender and marital status
        @"gender|sex|(fe)?males?|(wo)?men only|(must|should) be an? (man|woman)|marital|(un)?married|" +
        // religion and nationality, as a condition rather than a place someone knows
        @"religion|religious|nationality|nationals? only|citizens? only|" +
        @"(" + Religions + "|" + Nationalities + @")s? (only|nationals?|citizens?|passport holders?)|" +
        @"(must|should) be an? (" + Religions + "|" + Nationalities + @")|only (" + Religions + "|" + Nationalities + @")|" +
        // appearance, health and photos
        @"appearance|good[- ]looking|attractive|headshot|(attach|send|include) (a |your )?(photo|picture)|disabilit(y|ies)|pregnan(t|cy)" +
        @")\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Protected();

    [GeneratedRegex("^[a-z0-9_-]+$")]
    private static partial Regex Source();
}
