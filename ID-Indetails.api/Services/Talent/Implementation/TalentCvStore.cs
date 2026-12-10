using ID_Indetails.api.Business.Files;
using ID_Indetails.api.Business.Talent;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Talent;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.ContentStore.Abstraction;

namespace ID_Indetails.api.Services.Talent.Implementation;

/// <summary>A CV kept in the content store: its key, its safe name, what it really is, and its size.</summary>
public sealed record StoredCv(string Key, string Name, string Type, long Size);

/// <summary>
/// CVs in the content store (R2 in production), under generated keys. What a file is comes from its first bytes, never
/// its name or the type the browser claims; links to read one last five minutes and are handed out only after the
/// caller's access is checked.
/// </summary>
public sealed class TalentCvStore(IContentStore store, IClock clock, ILogger<TalentCvStore> logger)
{
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(5);

    /// <summary>Checks the file and keeps it. The caller deletes it again if what it belongs to isn't saved.</summary>
    public async Task<StoredCv> SaveAsync(IFormFile file, CancellationToken cancellationToken)
    {
        TalentRules.CheckCvSize(file.Length).ThrowIfDenied();
        using var content = new MemoryStream();
        await using (var source = file.OpenReadStream())
        {
            await source.CopyToAsync(content, cancellationToken);
        }

        // the length the browser announced is checked again on what actually arrived
        TalentRules.CheckCvSize(content.Length).ThrowIfDenied();
        var header = content.GetBuffer().AsSpan(0, (int)Math.Min(content.Length, FileRules.DocumentHeaderLength));
        var detected = TalentRules.DetectCv(file.FileName, header)
            ?? throw new BusinessRuleException(ErrorCodes.FileTypeNotAllowed, TalentRules.CvRefused);

        var key = TalentRules.CvKeyPrefix + Guid.NewGuid().ToString("N");
        content.Position = 0;
        await store.PutAsync(key, content, detected.MimeType, cancellationToken);
        return new StoredCv(key, FileRules.SafeName(file.FileName, detected.Extension), detected.MimeType, content.Length);
    }

    /// <summary>A copy of an application's CV under a new key, for another application of the same person.</summary>
    public async Task<StoredCv> CopyAsync(JobApplication from, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream();
        if (!await store.DownloadAsync(from.CvKey, content, cancellationToken))
        {
            throw new NotFoundException("This applicant's CV is missing.");
        }

        var key = TalentRules.CvKeyPrefix + Guid.NewGuid().ToString("N");
        content.Position = 0;
        await store.PutAsync(key, content, from.CvType, cancellationToken);
        return new StoredCv(key, from.CvName, from.CvType, from.CvSize);
    }

    public async Task<CvLinkResponse> LinkAsync(JobApplication application, CancellationToken cancellationToken)
    {
        var expiresAt = clock.UtcNow.Add(LinkLifetime);
        var url = await store.GetDownloadUrlAsync(
            application.CvKey, application.CvName, application.CvType, TalentRules.OpensInline(application.CvType), expiresAt, cancellationToken);
        return new CvLinkResponse(url, expiresAt);
    }

    /// <summary>Deletes CVs for good. A CV that is already gone is not an error; a store that fails throws, so nothing pointing at them is removed first.</summary>
    public async Task DeleteAsync(IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        foreach (var key in keys)
        {
            await store.DeleteAsync(key, cancellationToken);
        }
    }

    /// <summary>Deletes CVs nothing points at (one that was never saved, or that a new one replaced); a failure is only logged.</summary>
    public async Task ForgetAsync(IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        foreach (var key in keys)
        {
            try
            {
                await store.DeleteAsync(key, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "A CV couldn't be deleted from the content store.");
            }
        }
    }
}
