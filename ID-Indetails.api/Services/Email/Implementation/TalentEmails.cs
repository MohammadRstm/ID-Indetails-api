using ID_Indetails.api.Services.Email.Abstraction;
using static ID_Indetails.api.Services.Email.Implementation.EmailLayout;

namespace ID_Indetails.api.Services.Email.Implementation;

/// <summary>
/// Emails to people who applied for a job. Every value they typed is HTML-encoded. Replying reaches the company's
/// contact address when it has one.
/// </summary>
public static class TalentEmails
{
    /// <param name="jobTitle">Null for a general application.</param>
    public static EmailMessage Received(string companyName, string toAddress, string name, string? jobTitle, string? replyTo)
    {
        var what = jobTitle is null ? "your application to work with us" : $"your application for {jobTitle}";
        var subject = jobTitle is null ? $"We received your application to {companyName}" : $"We received your application for {jobTitle}";
        var lines = new[]
        {
            $"Thank you, {name}. We received {what}.",
            "We read every application. If your experience fits what we need, we'll get in touch with you.",
            "You can ask us at any time to delete your details and your CV by replying to this email.",
        };
        var html = Title("Application received") + string.Concat(lines.Select(Paragraph)) + SignOff("Kind regards,", companyName);
        var text = string.Join("\n\n", lines) + $"\n\nKind regards,\n{companyName}\n";
        return Message(companyName, toAddress, name, subject, html, text, replyTo, "You applied through the careers page of our website.");
    }

    /// <param name="keptForOtherRoles">They agreed to their CV being kept for other roles.</param>
    public static EmailMessage NotSelected(string companyName, string toAddress, string name, string? jobTitle, bool keptForOtherRoles, string? replyTo)
    {
        var subject = jobTitle is null ? $"Your application to {companyName}" : $"Your application for {jobTitle}";
        var lines = new List<string>
        {
            $"Dear {name},",
            jobTitle is null
                ? "Thank you for your interest in working with us. We have decided not to take your application further at this time."
                : $"Thank you for applying for {jobTitle}. We have decided not to take your application further at this time.",
        };
        if (keptForOtherRoles)
        {
            lines.Add("As you agreed, we'll keep your CV in mind for other roles for the next 12 months, unless you ask us to delete it.");
        }

        lines.Add("We wish you every success.");
        var html = Title(subject) + string.Concat(lines.Select(Paragraph)) + SignOff("Kind regards,", companyName);
        var text = string.Join("\n\n", lines) + $"\n\nKind regards,\n{companyName}\n";
        return Message(companyName, toAddress, name, subject, html, text, replyTo, "You applied to work with us.");
    }

    private static EmailMessage Message(
        string companyName, string toAddress, string name, string subject, string html, string text, string? replyTo, string why)
        => Compose(toAddress, name, subject, Page(companyName, subject, html, why), text)
            with { ReplyToAddress = replyTo, ReplyToName = replyTo is null ? null : companyName };
}
