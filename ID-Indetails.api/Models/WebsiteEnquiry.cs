using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// A message sent through the public website's contact form, kept beside the email it also sends, with the tags of
/// the link the visitor arrived by. Personal data: deleted 12 months after it arrived unless it was linked to a client.
/// </summary>
public class WebsiteEnquiry
{
    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public string Message { get; set; } = string.Empty;

    /// <summary>The <c>utm_source</c> the visitor arrived with, when it was a plain tag.</summary>
    public string? Source { get; set; }

    public string? Medium { get; set; }

    /// <summary>The <c>utm_campaign</c>: <c>hl-bio</c> or <c>hl-c{id}</c> for Hourline's own links.</summary>
    public string? Campaign { get; set; }

    public DateTime ReceivedAt { get; set; }

    public SocialLeadStatus Status { get; set; }

    public string? Note { get; set; }

    public long? HandledById { get; set; }

    public DateTime? HandledAt { get; set; }

    /// <summary>The client the enquiry became.</summary>
    public long? ClientId { get; set; }
}
