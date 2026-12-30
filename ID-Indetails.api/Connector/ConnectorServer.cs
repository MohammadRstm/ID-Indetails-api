using ID_Indetails.api.Authorization;
using ID_Indetails.api.Configuration.Options;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ID_Indetails.api.Connector;

/// <summary>The MCP server Claude and ChatGPT talk to: one address, one list of tools and one card, for both.</summary>
public static class ConnectorServer
{
    public static IServiceCollection AddConnectorServer(this IServiceCollection services)
    {
        services.AddScoped<ConnectorTools>();
        services.AddSingleton<ConnectorDatasets>();
        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "hourline", Title = "Hourline", Version = "1.0.0" };
                options.ServerInstructions = ConnectorCard.Asset("instructions.md");
            })
            .WithHttpTransport()
            .WithListToolsHandler(async (context, cancellationToken) => new ListToolsResult
            {
                Tools = [.. await ToolsOf(context.Services).ListAsync(ConnectorCaller.Of(context.User), cancellationToken)],
            })
            .WithCallToolHandler(async (context, cancellationToken) => await ToolsOf(context.Services)
                .CallAsync(ConnectorCaller.Of(context.User), context.Params!.Name, context.Params.Arguments, cancellationToken))
            .WithListResourcesHandler((_, _) => ValueTask.FromResult(new ListResourcesResult { Resources = [ConnectorCard.Resource] }))
            .WithReadResourceHandler((context, _) => context.Params!.Uri == ConnectorCard.Uri
                ? ValueTask.FromResult(new ReadResourceResult { Contents = [ConnectorCard.Page()] })
                : throw new McpException("There is no such resource."));
        return services;
    }

    /// <summary>Nothing answers at the connector's address unless it is switched on for this server.</summary>
    public static void MapConnector(this WebApplication app)
    {
        if (app.Configuration.GetValue<bool>($"{ConnectorOptions.SectionName}:{nameof(ConnectorOptions.Enabled)}"))
        {
            app.MapMcp(ConnectorOptions.Path).RequireAuthorization(AuthorizationPolicies.Connector);
        }
    }

    private static ConnectorTools ToolsOf(IServiceProvider? services) => services!.GetRequiredService<ConnectorTools>();
}
