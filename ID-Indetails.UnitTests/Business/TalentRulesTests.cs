using System.Text;
using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class TalentRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n");
    private static readonly byte[] Docx = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x06, 0x00];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    private static readonly byte[] Text = Encoding.ASCII.GetBytes("Hello, I am a CV, honest.");

    [Fact]
    public void A_cv_is_what_its_first_bytes_say_whatever_it_is_called()
    {
        TalentRules.DetectCv("cv.pdf", Pdf)!.MimeType.ShouldBe("application/pdf");
        TalentRules.DetectCv("CV.DOCX", Docx)!.Extension.ShouldBe(".docx");
        // a picture of a CV is taken whatever its name
        TalentRules.DetectCv("scan.pdf", Png)!.MimeType.ShouldBe("image/png");

        TalentRules.DetectCv("cv.pdf", Text).ShouldBeNull();
        TalentRules.DetectCv("cv.docx", Pdf).ShouldBeNull();
        TalentRules.DetectCv("cv.txt", Text).ShouldBeNull();
        // other documents a project's files take are not CVs
        TalentRules.DetectCv("cv.xlsx", Docx).ShouldBeNull();
        TalentRules.DetectCv(null, Pdf).ShouldBeNull();
    }

    [Fact]
    public void A_cv_has_a_size_limit()
    {
        TalentRules.CheckCvSize(TalentRules.MaxCvBytes).ShouldBeNull();
        TalentRules.CheckCvSize(TalentRules.MaxCvBytes + 1)!.Code.ShouldBe(ErrorCodes.FileTooLarge);
    }

    [Fact]
    public void Pdfs_and_pictures_open_in_the_browser_and_word_files_download()
    {
        TalentRules.OpensInline("application/pdf").ShouldBeTrue();
        TalentRules.OpensInline("image/jpeg").ShouldBeTrue();
        TalentRules.OpensInline("application/vnd.openxmlformats-officedocument.wordprocessingml.document").ShouldBeFalse();
    }

    [Theory]
    [InlineData("Age between 25 and 35")]
    [InlineData("Under 30 years old")]
    [InlineData("Male candidates preferred")]
    [InlineData("Women only")]
    [InlineData("Must be married")]
    [InlineData("Lebanese nationals only")]
    [InlineData("Must be a Christian")]
    [InlineData("Nationality: Lebanese")]
    [InlineData("Good-looking and presentable")]
    [InlineData("Please attach a photo")]
    [InlineData("No disability")]
    public void A_requirement_about_who_someone_is_is_refused(string requirement)
    {
        TalentRules.ProtectedTrait(requirement).ShouldNotBeNull(requirement);
        TalentRules.CheckFair("Architect", [requirement])!.Code.ShouldBe(ErrorCodes.JobRequirementUnfair);
    }

    [Theory]
    [InlineData("5 years of experience in residential design")]
    [InlineData("Manages site teams and subcontractors")]
    [InlineData("Fluent in Arabic and English")]
    [InlineData("Right to work in Lebanon")]
    [InlineData("A portfolio of built work")]
    [InlineData("Knows Revit and AutoCAD")]
    [InlineData("Message us on WhatsApp")]
    public void A_requirement_about_what_someone_can_do_passes(string requirement)
    {
        TalentRules.ProtectedTrait(requirement).ShouldBeNull(requirement);
        TalentRules.CheckFair("Site engineer", [requirement]).ShouldBeNull();
    }

    [Fact]
    public void The_title_is_checked_too()
        => TalentRules.CheckFair("Young female receptionist", ["Organised"])!.Code.ShouldBe(ErrorCodes.JobRequirementUnfair);

    [Fact]
    public void A_job_takes_applications_while_open_up_to_and_including_its_closing_day()
    {
        TalentRules.IsOpen(JobPositionStatus.Open, null, Today).ShouldBeTrue();
        TalentRules.IsOpen(JobPositionStatus.Open, Today, Today).ShouldBeTrue();
        TalentRules.IsOpen(JobPositionStatus.Open, Today.AddDays(-1), Today).ShouldBeFalse();
        TalentRules.IsOpen(JobPositionStatus.Draft, null, Today).ShouldBeFalse();
        TalentRules.IsOpen(JobPositionStatus.Closed, Today.AddDays(5), Today).ShouldBeFalse();
    }

    [Fact]
    public void A_job_opens_with_a_must_have_and_a_closing_day_still_ahead()
    {
        TalentRules.CheckCanOpen(1, null, Today).ShouldBeNull();
        TalentRules.CheckCanOpen(1, Today, Today).ShouldBeNull();
        TalentRules.CheckCanOpen(0, null, Today)!.Code.ShouldBe(ErrorCodes.JobNotReady);
        TalentRules.CheckCanOpen(2, Today.AddDays(-1), Today)!.Code.ShouldBe(ErrorCodes.JobNotReady);
    }

    [Fact]
    public void An_applicant_is_told_only_that_they_were_not_selected_and_only_once()
    {
        TalentRules.CheckCanTell(JobApplicationStatus.NotSelected, null).ShouldBeNull();
        TalentRules.CheckCanTell(JobApplicationStatus.NotSelected, DateTime.UtcNow)!.Code.ShouldBe(ErrorCodes.ApplicantNotTold);
        TalentRules.CheckCanTell(JobApplicationStatus.Hired, null)!.Code.ShouldBe(ErrorCodes.ApplicantNotTold);
        TalentRules.CheckCanTell(JobApplicationStatus.Interview, null)!.Code.ShouldBe(ErrorCodes.ApplicantNotTold);
    }

    private static readonly DateTime Submitted = new(2026, 3, 15, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Closed = new(2026, 5, 1, 21, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Someone_who_applied_to_an_open_job_is_kept_while_it_is_open()
        => TalentRules.DeleteAfter([new TalentRules.Kept(false, true, null, Submitted, false)]).ShouldBeNull();

    [Fact]
    public void Someone_who_applied_to_a_closed_job_is_kept_six_months_from_its_closing_or_twelve_with_their_agreement()
    {
        TalentRules.DeleteAfter([new TalentRules.Kept(false, false, Closed, Submitted, false)]).ShouldBe(new DateOnly(2026, 11, 1));
        TalentRules.DeleteAfter([new TalentRules.Kept(false, false, Closed, Submitted, true)]).ShouldBe(new DateOnly(2027, 5, 1));
    }

    [Fact]
    public void A_general_application_is_kept_from_the_day_it_was_sent()
    {
        TalentRules.DeleteAfter([new TalentRules.Kept(true, false, null, Submitted, false)]).ShouldBe(new DateOnly(2026, 9, 15));
        TalentRules.DeleteAfter([new TalentRules.Kept(true, false, null, Submitted, true)]).ShouldBe(new DateOnly(2027, 3, 15));
    }

    [Fact]
    public void A_person_is_kept_as_long_as_their_longest_kept_application()
    {
        TalentRules.DeleteAfter(
        [
            new TalentRules.Kept(true, false, null, Submitted, false),
            new TalentRules.Kept(false, false, Closed, Submitted, true),
        ]).ShouldBe(new DateOnly(2027, 5, 1));
        TalentRules.DeleteAfter(
        [
            new TalentRules.Kept(true, false, null, Submitted, false),
            new TalentRules.Kept(false, true, null, Submitted, false),
        ]).ShouldBeNull();
    }

    [Fact]
    public void Emails_are_one_person_whatever_their_case_and_spaces()
        => TalentRules.NormalizeEmail("  Rima.K@Example.COM ").ShouldBe("rima.k@example.com");

    [Theory]
    [InlineData("linkedin", true)]
    [InlineData("job-board_2", true)]
    [InlineData("LinkedIn", false)]
    [InlineData("a b", false)]
    [InlineData("<script>", false)]
    public void A_source_is_a_plain_tag(string source, bool valid) => TalentRules.IsSource(source).ShouldBe(valid);
}
