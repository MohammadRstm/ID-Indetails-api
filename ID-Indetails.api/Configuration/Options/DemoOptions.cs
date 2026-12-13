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
}
