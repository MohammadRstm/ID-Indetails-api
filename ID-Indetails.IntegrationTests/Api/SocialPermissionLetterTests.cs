using System.Text;
using ID_Indetails.api.Constants;
using Shouldly;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// The letter that asks a client whether their project may be shown on the company's social media
/// (docs/social-media.md, "The permission letter"): a PDF to download, or an email with it attached.
/// </summary>
public class SocialPermissionLetterTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Pdf = "/api/social/permission-letter/pdf";
    private const string Send = "/api/social/permission-letter/send";

    private readonly AuthTestSteps _steps = new(api);

    private HttpClient Client => _steps.Client;

    private static object Letter(string project = "Villa Rizk") => new
    {
        clientName = "The Rizk family",
        projectTitle = project,
        whatIsShared = "photographs of the finished house and a short description of its design",
        platforms = new[] { "facebook", "instagram" },
        credit = "the Rizk family",
        replyBy = "2027-01-15",
    };

    [Fact]
    public async Task The_letter_is_a_pdf_named_after_the_project()
    {
        var (superAdmin, staff) = await new SocialTestSteps(api, _steps).PeopleAsync();

        var response = await Client.PostJsonAsync(Pdf, Letter("Villa Rizk / Phase 2"), staff.AccessToken);

        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        response.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("permission-to-share-villa-rizk-phase-2.pdf");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Encoding.ASCII.GetString(bytes, 0, 5).ShouldBe("%PDF-");
        bytes.Length.ShouldBeGreaterThan(2000);
        // whoever publishes writes one too
        (await Client.PostJsonAsync(Pdf, Letter(), superAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
    }

    [Fact]
    public async Task The_letter_is_emailed_to_the_client_with_the_pdf_attached()
    {
        var (_, staff) = await new SocialTestSteps(api, _steps).PeopleAsync();
        var to = AuthTestSteps.NewEmail("client");

        var response = await Client.PostJsonAsync(Send, new { letter = Letter(), to = $"  {to}  ", message = "It was a pleasure working on your home." }, staff.AccessToken);

        ((int)response.StatusCode).ShouldBe(204, await response.Content.ReadAsStringAsync());
        var email = api.Emails.LastTo(to);
        email.Subject.ShouldBe("May we share Villa Rizk on our social media?");
        email.ToName.ShouldBe("The Rizk family");
        email.TextBody.ShouldContain("It was a pleasure working on your home.");
        email.TextBody.ShouldContain("would like to show Villa Rizk on our Facebook page and our Instagram account");
        email.TextBody.ShouldContain("You are free to say no");
        email.HtmlBody.ShouldContain("How we would name you: the Rizk family.");
        var attachment = email.Attachments.ShouldNotBeNull().ShouldHaveSingleItem();
        (attachment.FileName, attachment.MimeType).ShouldBe(("permission-to-share-villa-rizk.pdf", "application/pdf"));
        Encoding.ASCII.GetString(attachment.Content, 0, 5).ShouldBe("%PDF-");
        api.Emails.CountTo(to).ShouldBe(1);
    }

    [Fact]
    public async Task What_the_letter_says_is_checked_and_only_those_who_draft_write_one()
    {
        var social = new SocialTestSteps(api, _steps);
        var (superAdmin, staff) = await social.PeopleAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var to = AuthTestSteps.NewEmail("client");

        var empty = await (await Client.PostJsonAsync(Pdf, new { clientName = " ", projectTitle = "", whatIsShared = "", platforms = Array.Empty<string>() }, staff.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        empty.Errors!.Keys.ShouldBe(["clientName", "projectTitle", "whatIsShared", "platforms"], ignoreOrder: true);
        await (await Client.PostJsonAsync(Send, new { letter = Letter(), to = "not an address" }, staff.AccessToken)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        await (await Client.PostJsonAsync(Send, new { letter = Letter(), to, message = new string('x', 1001) }, staff.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        api.Emails.CountTo(to).ShouldBe(0);

        await (await Client.PostJsonAsync(Pdf, Letter())).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        await (await Client.PostJsonAsync(Pdf, Letter(), designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        // seeing the area isn't writing to its clients
        var grant = await Client.PutJsonAsync(
            $"/api/users/{designAdmin.User.Id}/permissions",
            new { changes = new[] { new { code = PermissionCodes.SocialView, action = "grant", reason = "Integration test" } } },
            superAdmin.AccessToken);
        grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());
        await (await Client.PostJsonAsync(Send, new { letter = Letter(), to }, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        api.Emails.CountTo(to).ShouldBe(0);
    }
}
