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
    /// The access code (at least 12 characters, e.g. openssl rand -hex 12), set in the server's .env only. Changing it signs
    /// out every browser that entered the old one.
    /// </summary>
    public string AccessCode { get; init; } = string.Empty;

    /// <summary>How long a browser that entered the code keeps access.</summary>
    public int AccessDays { get; init; } = 30;

    /// <summary>
    /// The demo's own state, shared with the reset container: the reset's request and progress. On its
    /// own volume, so a reset never touches it.
    /// </summary>
    public string StatePath { get; init; } = "App_Data/demo-state";
}
