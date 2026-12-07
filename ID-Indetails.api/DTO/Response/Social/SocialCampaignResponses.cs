using ID_Indetails.api.DTO.Response.Common;

namespace ID_Indetails.api.DTO.Response.Social;

/// <summary>A project a campaign is about.</summary>
/// <param name="PictureFileId">
/// A website project's picture (its card, or else its main photo), served by the public website at
/// <c>/api/public/website/files/{id}</c> while the project is published; null for a system project, or a website project
/// without one.
/// </param>
public sealed record SocialCampaignProjectResponse(long Id, string Title, long? PictureFileId = null);

/// <summary>A campaign as the list shows it, with its posts counted by where they stand.</summary>
/// <param name="Brief">The start of its brief.</param>
/// <param name="Project">The system project it is about; null when there is none, or the caller can't see that project's domain.</param>
/// <param name="Waiting">Posts awaiting approval, scheduled or going out.</param>
/// <param name="Out">Posts that went out, in whole or in part.</param>
public sealed record SocialCampaignSummaryResponse(
    long Id,
    string Name,
    string? Brief,
    SocialCampaignProjectResponse? WebsiteProject,
    SocialCampaignProjectResponse? Project,
    int Posts,
    int Drafts,
    int Waiting,
    int Out,
    bool ByProton,
    PersonRefResponse? CreatedBy,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record SocialCampaignsResponse(IReadOnlyList<SocialCampaignSummaryResponse> Items, bool CanManage);

/// <summary>A campaign in full, with its posts in the order they go out (the ones with no time last).</summary>
public sealed record SocialCampaignResponse(
    long Id,
    string Name,
    string? Brief,
    SocialCampaignProjectResponse? WebsiteProject,
    SocialCampaignProjectResponse? Project,
    bool ByProton,
    PersonRefResponse? CreatedBy,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<SocialPostSummaryResponse> Posts,
    bool CanManage,
    DateTime LinksExpireAt);

/// <summary>A published website project nobody has planned posts for yet.</summary>
public sealed record SocialIdeaProjectResponse(long WebsiteProjectId, string Title, string Type, int? Year, int Pictures);

/// <summary>What could be posted about: projects on the website with no campaign yet, and the company holidays coming up.</summary>
public sealed record SocialIdeasResponse(IReadOnlyList<SocialIdeaProjectResponse> WebsiteProjects, IReadOnlyList<SocialCalendarHolidayResponse> Holidays);

/// <summary>A picture among a project's files that the library can take.</summary>
/// <param name="InLibrary">Already brought in.</param>
public sealed record ProjectPictureResponse(long ItemId, string Title, string FileName, long SizeBytes, string? PreviewUrl, bool InLibrary);

/// <summary>A project's pictures the library can take (JPEG, PNG and WebP).</summary>
/// <param name="Others">How many other files the project has that the library can't take as they are.</param>
public sealed record ProjectPicturesResponse(long ProjectId, IReadOnlyList<ProjectPictureResponse> Pictures, int Others);
