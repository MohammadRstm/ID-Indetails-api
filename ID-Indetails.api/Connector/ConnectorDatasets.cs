using ID_Indetails.api.Proton.Conversation;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Proton.Ui;
using Microsoft.Extensions.Caching.Memory;

namespace ID_Indetails.api.Connector;

/// <summary>
/// The last tables a connection's tools returned, so add_up totals them in code: each call to the connector stands alone,
/// where a chat with Proton holds its own. In memory only, for a short while, and never across a change of access.
/// </summary>
public sealed class ConnectorDatasets(IMemoryCache cache)
{
    /// <summary>The numbers a call may give its datasets, so two at the same time never share one.</summary>
    private const int NumbersPerCall = 20;

    private static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(30);

    private readonly Lock _gate = new();

    private sealed class Held
    {
        public int Next { get; set; } = 1;

        public List<ProtonHeldDataset> Sets { get; } = [];
    }

    /// <summary>Before a call: what the connection's earlier ones returned.</summary>
    public void Lend(ProtonToolSession session)
    {
        lock (_gate)
        {
            var held = Of(session);
            session.Context.Hold(held.Sets, held.Next);
            held.Next += NumbersPerCall;
        }
    }

    /// <summary>After it: what this one returned.</summary>
    public void Keep(ProtonToolSession session)
    {
        if (session.Context.NewDatasets.Count == 0)
        {
            return;
        }

        lock (_gate)
        {
            var sets = Of(session).Sets;
            sets.AddRange(session.Context.NewDatasets);
            sets.RemoveRange(0, Math.Max(0, sets.Count - ProtonConversation.MaxDatasets));
        }
    }

    private Held Of(ProtonToolSession session)
        => cache.GetOrCreate((nameof(ConnectorDatasets), session.Origin.ConversationId, ProtonToolbox.FingerprintOf(session.Access)), entry =>
        {
            entry.SlidingExpiration = KeptFor;
            return new Held();
        })!;
}
