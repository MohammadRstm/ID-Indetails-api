namespace ID_Indetails.api.Enums;

/// <summary>What an ad campaign is for. Stored as snake_case.</summary>
public enum SocialAdGoal
{
    /// <summary>Shown to as many people as the budget reaches.</summary>
    Seen,

    /// <summary>People start a chat with the company on Messenger or Instagram.</summary>
    Messages,

    /// <summary>People fill in one of the Page's instant forms.</summary>
    Leads,

    /// <summary>Anything else, made in Ads Manager (visits to the website, followers...).</summary>
    Other,
}

/// <summary>Where an ad campaign stands, as Hourline reads it from Meta. Stored as snake_case.</summary>
public enum SocialAdStatus
{
    /// <summary>A boost being made: not every step of it is at Meta yet, and nothing is spent.</summary>
    SettingUp,

    /// <summary>At Meta, waiting for its review.</summary>
    InReview,

    Active,

    Paused,

    /// <summary>Its end date passed.</summary>
    Finished,

    /// <summary>Stopped for good (archived at Meta). It can't be started again.</summary>
    Stopped,

    /// <summary>Meta refused the ad.</summary>
    Rejected,

    /// <summary>A step of a boost was refused or couldn't be made; it can be tried again from where it stopped.</summary>
    Failed,
}

/// <summary>How far a boost made in Hourline got at Meta. Every step is made paused, so nothing spends before the last. Stored as snake_case.</summary>
public enum SocialAdStep
{
    None,
    Campaign,
    AdSet,
    Ad,

    /// <summary>The campaign was switched on: Meta reviews the ad and starts spending.</summary>
    Live,
}

/// <summary>Where a Messages ad sends people. Stored as snake_case.</summary>
public enum SocialAdChat
{
    Messenger,
    InstagramDirect,
}

/// <summary>Where a lead stands with the company. Stored as snake_case.</summary>
public enum SocialLeadStatus
{
    New,
    Contacted,
    BecameClient,
    NotInterested,
}
