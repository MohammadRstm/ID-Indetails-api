using ID_Indetails.api.Business.Social;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Documents.Abstraction;
using ID_Indetails.api.Services.Documents.Implementation;
using ID_Indetails.api.Services.Email.Abstraction;
using MigraDoc.DocumentObjectModel;
using static ID_Indetails.api.Services.Email.Implementation.EmailLayout;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// The letter that asks a client whether their project may be shown on the company's social media
/// (docs/social-media.md, "The permission letter"): the PDF, and the email that carries it. It is a courtesy the
/// company may send; nothing in Hourline waits for its answer.
/// </summary>
public static class SocialPermissionLetter
{
    public static string FileName(SocialPermissionLetterRequest letter)
        => $"permission-to-share-{SocialPermissionLetterRules.Slug(letter.ProjectTitle)}.pdf";

    public static PdfFile Render(SocialPermissionLetterRequest letter, Letterhead head, string senderName, DateOnly date)
    {
        var (document, section) = PdfLayout.NewDocument(
            $"Permission to share {letter.ProjectTitle.Trim()}", $"{head.CompanyName} · Permission to share", forClient: true);
        PdfLayout.AddLetterhead(section, head, "Permission to share", PdfLayout.Date(date));
        PdfLayout.AddFacts(
            section,
            [new Fact("To", letter.ClientName.Trim())],
            [new Fact("Project", letter.ProjectTitle.Trim())]);

        foreach (var paragraph in Body(letter, head))
        {
            Spaced(section, paragraph);
        }

        PdfLayout.AddHeading(section, "Your answer");
        Spaced(section, "[  ]  Yes, you may share my project as described above.");
        Spaced(section, "[  ]  Yes, but please don't name me or say where the project is.");
        Spaced(section, "[  ]  No, please don't share it.");
        PdfLayout.AddFacts(
            section,
            [new Fact("Name", "______________________________")],
            [new Fact("Date", "________________")],
            [new Fact("Signature", "______________________________")]);

        PdfLayout.AddNote(section, $"With thanks, {senderName}, {head.CompanyName}.", spaceBeforePt: 18);
        return new PdfFile(PdfLayout.Render(document), FileName(letter));
    }

    public static EmailMessage Email(string to, SocialPermissionLetterRequest letter, string? message, Letterhead head, string senderName, PdfFile pdf)
    {
        var project = letter.ProjectTitle.Trim();
        var body = Body(letter, head);
        var note = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        var html = Paragraph($"Hello {letter.ClientName.Trim()},")
            + (note is null ? "" : Quote(note))
            + string.Concat(body.Select(Paragraph))
            + Paragraph("The letter is attached. You can answer by replying to this email, or by signing the letter and sending it back.")
            + SignOff("Kind regards,", senderName, head.CompanyName);
        var text = string.Join("\n\n", new[] { $"Hello {letter.ClientName.Trim()},", note }
            .Concat(body)
            .Append("The letter is attached. You can answer by replying to this email, or by signing the letter and sending it back.")
            .Append($"Kind regards,\n{senderName}\n{head.CompanyName}")
            .Where(part => part is not null));
        return Compose(
            to, letter.ClientName.Trim(), $"May we share {project} on our social media?",
            Page(head.CompanyName, $"We would like to show {project} on our social media, with your permission.", html, head.CompanyName, head.Address),
            text,
            [new EmailAttachment(pdf.FileName, "application/pdf", pdf.Content)]);
    }

    private static IReadOnlyList<string> Body(SocialPermissionLetterRequest letter, Letterhead head)
        => SocialPermissionLetterRules.Body(head.CompanyName, letter.ProjectTitle, letter.WhatIsShared, letter.Platforms, letter.Credit, letter.ReplyBy);

    private static void Spaced(Section section, string text)
    {
        PdfLayout.AddParagraph(section, text);
        section.LastParagraph!.Format.SpaceBefore = Unit.FromPoint(8);
    }
}
