using ID_Indetails.api.Business.Social;

namespace ID_Indetails.api.Services.Social.Abstraction;

/// <summary>
/// Meta's Graph API, as the Social media area uses it. A call Meta refuses (a wrong ID, a token it no longer accepts)
/// throws <see cref="MetaRefusedException"/>; one that can't be made, times out or meets a failing or limiting Meta
/// throws <c>ServiceUnavailableException</c> (<c>social_unavailable</c>). The tests use a fake and never call Meta.
/// </summary>
public interface IMetaClient
{
    /// <summary>What Meta says about the configured access token: whether it still works, what it may do, when it ends.</summary>
    Task<MetaToken> InspectTokenAsync(CancellationToken cancellationToken = default);

    /// <summary>The configured Facebook Page, with the Instagram account linked to it.</summary>
    Task<MetaPage> GetPageAsync(CancellationToken cancellationToken = default);

    /// <summary>How much of Instagram's daily publishing allowance is used.</summary>
    Task<MetaQuota> GetInstagramQuotaAsync(string instagramAccountId, CancellationToken cancellationToken = default);
}

/// <summary>Meta answered a call with a refusal. The message is Meta's own, for the log only.</summary>
public sealed class MetaRefusedException(int status, int? code, string message) : Exception(message)
{
    public int Status { get; } = status;

    /// <summary>Meta's own error code, such as 190 for a token it no longer accepts.</summary>
    public int? Code { get; } = code;
}
