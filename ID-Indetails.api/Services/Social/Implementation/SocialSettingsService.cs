using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Social.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Services.Social.Implementation;

public sealed class SocialSettingsService(
    ISocialRepository social,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IClock clock) : ISocialSettingsService
{
    public async Task<SocialSettingsResponse> GetAsync(CancellationToken cancellationToken = default)
        => ToResponse(await social.GetSettingsAsync(cancellationToken: cancellationToken));

    public async Task<SocialSettingsResponse> UpdateAsync(UpdateSocialSettingsRequest request, CancellationToken cancellationToken = default)
    {
        var settings = await social.GetSettingsAsync(forUpdate: true, cancellationToken);
        if (settings is null)
        {
            settings = new SocialSettings();
            social.AddSettings(settings);
        }

        settings.KeepOriginals = request.KeepOriginals;
        settings.RetentionDays = request.RetentionDays;
        settings.UpdatedAt = clock.UtcNow;
        settings.UpdatedById = currentUser.Id;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToResponse(settings);
    }

    private static SocialSettingsResponse ToResponse(SocialSettings? saved)
    {
        var settings = saved ?? new SocialSettings();
        return new SocialSettingsResponse(
            settings.KeepOriginals, settings.RetentionDays, SocialRules.MinRetentionDays, SocialRules.MaxRetentionDays, saved?.UpdatedAt);
    }
}
