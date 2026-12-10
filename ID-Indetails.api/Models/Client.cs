using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// A customer of one domain. Clients never sign in. A client with projects can only be
/// archived, never deleted, so project history keeps its client.
/// </summary>
public class Client
{
    public long Id { get; set; }

    public string DomainCode { get; set; } = string.Empty;

    /// <summary>Contact person.</summary>
    public string Name { get; set; } = string.Empty;

    public string? Organisation { get; set; }

    /// <summary>Free label such as Client, Key account, Retainer.</summary>
    public string? Label { get; set; }

    public string? Note { get; set; }

    /// <summary>Where the client lives: an ISO 3166-1 alpha-2 code in capitals (LB, FR, CI). Optional.</summary>
    public string? CountryCode { get; set; }

    /// <summary>How the client found the company, when known. Set to a lead ad when a lead is linked to the client.</summary>
    public ClientSource? Source { get; set; }

    public DateTime? ArchivedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public long? CreatedById { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public Domain Domain { get; set; } = null!;

    public ICollection<ClientContact> Contacts { get; set; } = new List<ClientContact>();

    public ICollection<Project> Projects { get; set; } = new List<Project>();
}
