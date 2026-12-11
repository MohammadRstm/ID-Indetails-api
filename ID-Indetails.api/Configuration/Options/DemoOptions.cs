namespace ID_Indetails.api.Configuration.Options;

/// <summary>
/// The public demo server (docs/demo.md): the same app with a lead's demo data. Off everywhere but on the demo server,
/// whose .env alone turns it on. Validated in <c>AddDemo</c>.
/// </summary>
public sealed class DemoOptions
{
    public const string SectionName = "Demo";

    public const string DefaultDatabaseName = "id_indetails_demo";

    public bool Enabled { get; init; }

    /// <summary>The only database the demo may run on, so the switch can never be turned on against real data.</summary>
    public string DatabaseName { get; init; } = DefaultDatabaseName;

    /// <summary>
    /// The first access code (at least 12 characters, e.g. openssl rand -hex 12). Once "Forgot the code" has issued a new
    /// one, the code kept in <see cref="StatePath"/> wins.
    /// </summary>
    public string AccessCode { get; init; } = string.Empty;

    /// <summary>How long a browser that entered the code keeps access.</summary>
    public int AccessDays { get; init; } = 30;

    /// <summary>
    /// The demo's own state, shared with the reset container: the access code and the reset's request and progress. On its
    /// own volume, so a reset never touches it.
    /// </summary>
    public string StatePath { get; init; } = "App_Data/demo-state";

    /// <summary>The one real email the demo sends: a new access code to the owner, through its own SMTP account.</summary>
    public DemoAccessMailOptions AccessCodeMail { get; init; } = new();
}

/// <summary>Where "Forgot the code" sends a new code. All mail but this stays in Mailpit.</summary>
public sealed class DemoAccessMailOptions
{
    /// <summary>The owner's address. A server setting only: never in the repository.</summary>
    public string ToAddress { get; init; } = string.Empty;

    public string Host { get; init; } = string.Empty;

    public int Port { get; init; } = 587;

    public bool UseStartTls { get; init; } = true;

    public string? Username { get; init; }

    public string? Password { get; init; }

    public string FromAddress { get; init; } = string.Empty;

    /// <summary>Whether a new code can be sent at all.</summary>
    public bool Configured => ToAddress.Length > 0 && Host.Length > 0 && FromAddress.Length > 0;
}
