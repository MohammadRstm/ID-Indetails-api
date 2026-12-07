namespace ID_Indetails.api.Business.Social;

/// <summary>The limits of a campaign and of what is brought in for one (docs/social-media.md, "Campaigns"). Pure.</summary>
public static class SocialCampaignRules
{
    public const int MaxNameLength = 150;

    public const int MaxBriefLength = 4000;

    /// <summary>The most posts one plan may hold: a few weeks' worth, never a flood of drafts.</summary>
    public const int MaxPlannedPosts = 12;

    /// <summary>The most project pictures brought into the library at once.</summary>
    public const int MaxProjectPictures = 30;

    /// <summary>How many website projects without a campaign the ideas list offers.</summary>
    public const int IdeaProjects = 8;

    /// <summary>How far ahead the ideas list looks for company holidays.</summary>
    public const int IdeaHolidayDays = 45;

    /// <summary>A campaign's posts by where they stand, as its row in the list counts them.</summary>
    public sealed record PostCounts(int Total, int Drafts, int Waiting, int Out);
}
