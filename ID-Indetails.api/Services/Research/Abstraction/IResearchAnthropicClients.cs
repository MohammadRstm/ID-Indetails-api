using Anthropic;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Services.Research.Abstraction;

/// <summary>An Anthropic client per research service, each with that service's own key. The tests replace it.</summary>
public interface IResearchAnthropicClients
{
    /// <summary>Whether the service has a key.</summary>
    bool IsConfigured(ResearchService service);

    IAnthropicClient For(ResearchService service);
}
