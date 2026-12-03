namespace ID_Indetails.api.Models;

/// <summary>
/// A run of posts about one thing, usually a project: a name, a short brief of what the posts are to say, and the
/// project they are about. Its posts are ordinary posts that point at it; nothing of a campaign goes out by itself.
/// </summary>
public class SocialCampaign
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>What the posts are to say and to whom, in a few lines.</summary>
    public string? Brief { get; set; }

    /// <summary>The website project it is about, if any. Its content is public.</summary>
    public long? WebsiteProjectId { get; set; }

    /// <summary>The system project it is about, if any. Shown only to people who can see that project's domain.</summary>
    public long? ProjectId { get; set; }

    /// <summary>Whether Proton planned it.</summary>
    public bool ByProton { get; set; }

    public long CreatedById { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
