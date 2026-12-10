namespace ID_Indetails.api.Models;

/// <summary>
/// The company profile every Lead Search is given, and how many pages a search checks. One row (a CHECK pins
/// <see cref="Id"/> to 1). The profile says what the company offers and where; it never holds client names, money,
/// contacts or the company's own name, since it is sent to the providers.
/// </summary>
public class LeadSearchSettings
{
    public const byte SingletonId = 1;

    public const int DefaultPagesToCheck = 50;

    public byte Id { get; set; } = SingletonId;

    public string Description { get; set; } = string.Empty;

    /// <summary>JSON list of the services the company offers.</summary>
    public string Services { get; set; } = "[]";

    /// <summary>JSON list of the kinds of project it takes on.</summary>
    public string ProjectTypes { get; set; } = "[]";

    /// <summary>JSON list of its markets: a country code, a name and the languages searched there.</summary>
    public string Markets { get; set; } = "[]";

    /// <summary>JSON list of the clients it is looking for.</summary>
    public string IdealClients { get; set; } = "[]";

    /// <summary>JSON list of what to leave out.</summary>
    public string Exclusions { get; set; } = "[]";

    /// <summary>JSON list of what counts as a sign of work.</summary>
    public string Signals { get; set; } = "[]";

    public int PagesToCheck { get; set; } = DefaultPagesToCheck;

    public DateTime UpdatedAt { get; set; }

    public long? UpdatedById { get; set; }
}
