using ID_Indetails.api.Authorization;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Documents.Abstraction;
using ID_Indetails.api.Services.Email.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Makes the permission letter and emails it (docs/social-media.md, "The permission letter"). Everything on it is
/// typed by whoever sends it: nothing is read from the company's clients or projects, so someone who doesn't see
/// those can still write one. Nothing is kept of it, and no post waits for its answer.
/// </summary>
public sealed class SocialPermissionLetterService(
    IDocumentService documents,
    IEmailSender emailSender,
    ICurrentUser currentUser,
    IClock clock,
    ILogger<SocialPermissionLetterService> logger) : ISocialPermissionLetterService
{
    public async Task<PdfFile> PdfAsync(SocialPermissionLetterRequest letter, CancellationToken cancellationToken = default)
        => SocialPermissionLetter.Render(letter, await documents.LetterheadAsync(cancellationToken), currentUser.FullName, clock.CompanyToday);

    public async Task SendAsync(SendSocialPermissionLetterRequest request, CancellationToken cancellationToken = default)
    {
        var head = await documents.LetterheadAsync(cancellationToken);
        var pdf = SocialPermissionLetter.Render(request.Letter, head, currentUser.FullName, clock.CompanyToday);
        try
        {
            await emailSender.SendAsync(
                SocialPermissionLetter.Email(request.To.Trim(), request.Letter, request.Message, head, currentUser.FullName, pdf), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not email a permission letter.");
            throw new ServiceUnavailableException(ErrorCodes.EmailDeliveryFailed, "The letter could not be emailed. Please try again.", ex);
        }
    }
}
