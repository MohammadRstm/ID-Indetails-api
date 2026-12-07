using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>Meta for the tests: answers set by the test, calls counted, and switches to refuse or fail. Never the internet.</summary>
public sealed class FakeMeta : IMetaClient
{
    public static readonly IReadOnlyList<string> EveryPermission =
        ["pages_show_list", "pages_manage_posts", "pages_read_engagement", "instagram_basic", "instagram_content_publish"];

    public MetaToken Token { get; set; } = new(true, EveryPermission, null);

    public MetaPage Page { get; set; } = new("111", "ID InDetails", true, new MetaInstagramAccount("222", "idindetails"));

    public MetaQuota Quota { get; set; } = new(0, 50);

    /// <summary>Answers as Meta does when it fails or can't be reached.</summary>
    public bool Down { get; set; }

    /// <summary>Meta refuses the app's ID or secret.</summary>
    public bool RefusesApp { get; set; }

    /// <summary>Meta refuses to open the Page.</summary>
    public bool RefusesPage { get; set; }

    public int Calls { get; private set; }

    public void Reset()
    {
        Token = new(true, EveryPermission, null);
        Page = new("111", "ID InDetails", true, new MetaInstagramAccount("222", "idindetails"));
        Quota = new(0, 50);
        Down = false;
        RefusesApp = false;
        RefusesPage = false;
        Calls = 0;
    }

    public Task<MetaToken> InspectTokenAsync(CancellationToken cancellationToken = default)
        => Answer(RefusesApp, Token);

    public Task<MetaPage> GetPageAsync(CancellationToken cancellationToken = default)
        => Answer(RefusesPage, Page);

    public Task<MetaQuota> GetInstagramQuotaAsync(string instagramAccountId, CancellationToken cancellationToken = default)
        => Answer(false, Quota);

    private Task<T> Answer<T>(bool refused, T answer)
    {
        Calls++;
        return Down ? throw new ServiceUnavailableException(ErrorCodes.SocialUnavailable, SocialRules.UnavailableMessage)
            : refused ? throw new MetaRefusedException(400, 100, "Refused by the fake.")
            : Task.FromResult(answer);
    }
}
