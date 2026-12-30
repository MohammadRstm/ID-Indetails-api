using Microsoft.AspNetCore.Hosting;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// The API with Hourline open to Claude and ChatGPT, every kind of change switched on for Proton, and Proton's own chat off:
/// the connector asks no model anything, so it needs no key of ours.
/// </summary>
public class ConnectorApiFactory : ApiFactory
{
    public const string ClaudeId = "hourline-claude";
    public const string ClaudeSecret = "claude-test-secret-that-is-long-enough-0123456789";
    public const string ChatGptId = "hourline-chatgpt";
    public const string ChatGptSecret = "chatgpt-test-secret-that-is-long-enough-0123456789";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Connector:Enabled", "true");
        builder.UseSetting("Connector:PublicUrl", "https://localhost");
        builder.UseSetting("Connector:Claude:ClientId", ClaudeId);
        builder.UseSetting("Connector:Claude:ClientSecret", ClaudeSecret);
        builder.UseSetting("Connector:ChatGpt:ClientId", ChatGptId);
        builder.UseSetting("Connector:ChatGpt:ClientSecret", ChatGptSecret);
        builder.UseSetting("RateLimiting:ConnectorPermitsPerMinute", "10000");
        builder.UseSetting("RateLimiting:RefreshPermitsPerMinute", "10000");
        builder.UseSetting("Proton:Actions:MaxConfirmedActionsPerHour", "500");
        foreach (var family in new[] { "Lifecycle", "Deletes", "Access", "CompanyRules", "PayRules", "Money", "Messaging", "Website", "Social" })
        {
            builder.UseSetting($"Proton:Actions:{family}", "true");
        }
    }
}
