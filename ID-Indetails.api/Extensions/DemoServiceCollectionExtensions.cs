using System.Reflection;
using ID_Indetails.api.Business.Demo;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.Services.Demo.Abstraction;
using ID_Indetails.api.Services.Demo.Implementation;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using MySqlConnector;

namespace ID_Indetails.api.Extensions;

public static class DemoServiceCollectionExtensions
{
    /// <summary>The demo server's own controllers: not part of the app at all unless Demo:Enabled is on.</summary>
    private static readonly Type[] DemoControllers = [typeof(DemoController)];

    /// <summary>Whether this API runs as the public demo server (docs/demo.md). Off unless the setting turns it on.</summary>
    public static bool DemoEnabled(this IConfiguration configuration)
        => configuration.GetSection(DemoOptions.SectionName).Get<DemoOptions>()?.Enabled ?? false;

    /// <summary>
    /// The demo switch, checked at start-up: on, it refuses to start unless the database is the demo's own. Off, the demo
    /// controllers are taken out of the app, so their addresses answer like ones that don't exist.
    /// </summary>
    public static IServiceCollection AddDemo(this IServiceCollection services, IConfiguration configuration)
    {
        var database = DatabaseName(configuration.GetConnectionString(DatabaseServiceCollectionExtensions.ConnectionStringName));
        services.AddOptions<DemoOptions>().BindConfiguration(DemoOptions.SectionName)
            .Validate(o => !o.Enabled || (o.DatabaseName.Length > 0 && string.Equals(database, o.DatabaseName, StringComparison.Ordinal)),
                $"Demo:Enabled is on, but the database is '{database}': the demo runs only on its own database (Demo:DatabaseName, '{DemoOptions.DefaultDatabaseName}' by default).")
            .Validate(o => !o.Enabled || DemoAccessRules.Normalize(o.AccessCode).Length >= DemoAccessRules.MinCodeLength,
                $"Demo:AccessCode must be at least {DemoAccessRules.MinCodeLength} characters when the demo is on (e.g. openssl rand -hex 12).")
            .Validate(o => o.AccessDays is >= 1 and <= 365, "Demo:AccessDays must be 1 to 365.")
            .ValidateOnStart();

        var enabled = configuration.DemoEnabled();
        if (enabled)
        {
            services.AddScoped<IDemoService, DemoService>();
            services.AddSingleton<IDemoAccessService, DemoAccessService>();
            services.AddSingleton<IDemoAccessMailer, SmtpDemoAccessMailer>();
        }

        services.AddMvcCore().ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new ControllerGate(enabled)));
        return services;
    }

    private static string? DatabaseName(string? connectionString)
        => string.IsNullOrWhiteSpace(connectionString) ? null : new MySqlConnectionStringBuilder(connectionString).Database;

    /// <summary>Runs after MVC has found the controllers: takes the demo ones out, or keeps them when the demo is on.</summary>
    private sealed class ControllerGate(bool enabled) : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            foreach (var controller in DemoControllers.Select(t => t.GetTypeInfo()))
            {
                feature.Controllers.Remove(controller);
                if (enabled)
                {
                    feature.Controllers.Add(controller);
                }
            }
        }
    }
}
