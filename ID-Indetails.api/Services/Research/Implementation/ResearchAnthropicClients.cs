using System.Collections.Concurrent;
using Anthropic;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Research.Abstraction;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Research.Implementation;

/// <summary>
/// One Anthropic client per research service, made on first use and kept for the app's life (each holds its own
/// connection pool). The SDK's own retry covers one transient failure; nothing about requests is logged.
/// </summary>
public sealed class ResearchAnthropicClients(IOptions<ResearchOptions> options) : IResearchAnthropicClients
{
    private readonly ConcurrentDictionary<ResearchService, IAnthropicClient> _clients = new();

    public bool IsConfigured(ResearchService service) => !string.IsNullOrWhiteSpace(options.Value.AnthropicKeyFor(service));

    public IAnthropicClient For(ResearchService service)
        => _clients.GetOrAdd(service, s => new AnthropicClient
        {
            ApiKey = options.Value.AnthropicKeyFor(s),
            MaxRetries = 1,
            Timeout = TimeSpan.FromSeconds(options.Value.ModelTimeoutSeconds),
        });
}
