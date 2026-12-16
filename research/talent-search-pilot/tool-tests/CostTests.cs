using Shouldly;

namespace TalentSearchPilot.Tests;

public class CostTests
{
    [Fact]
    public void An_opus_call_is_priced_from_its_tokens_and_searches()
    {
        Pricing.Claude("claude-opus-5-5", input: 40_000, output: 2_000, searches: 4).ShouldBe(0.24m);
    }

    [Fact]
    public void Sonnet_and_haiku_use_their_own_prices()
    {
        Pricing.Claude("claude-sonnet-5-5", 1_000_000, 1_000_000).ShouldBe(12m);
        Pricing.Claude("claude-haiku-5-5", 1_000_000, 1_000_000).ShouldBe(0.60m);
    }

    [Fact]
    public void An_unknown_model_is_refused_rather_than_priced_at_zero()
    {
        Should.Throw<InvalidOperationException>(() => Pricing.Claude("claude-unknown", 1, 1));
    }

    [Fact]
    public void A_call_that_could_pass_the_cap_is_refused_before_it_is_sent()
    {
        var ledger = new CostLedger(null, cap: 1.0m);
        using (var hold = ledger.Reserve(0.6m)) hold.Commit(0.5m, "search", "X");

        Should.Throw<CapReachedException>(() => ledger.Reserve(0.6m));
        ledger.Spent.ShouldBe(0.5m);
    }

    [Fact]
    public void Held_room_counts_until_released()
    {
        var ledger = new CostLedger(null, cap: 1.0m);
        var first = ledger.Reserve(0.7m);

        Should.Throw<CapReachedException>(() => ledger.Reserve(0.4m));
        first.Dispose();
        ledger.Reserve(0.4m).Dispose();
    }

    [Fact]
    public void The_ledger_is_read_back_so_the_cap_holds_across_commands()
    {
        var path = Path.Combine(Path.GetTempPath(), $"talent-ledger-{Guid.NewGuid():N}.csv");
        try
        {
            var first = new CostLedger(path, cap: 1.0m);
            using (var hold = first.Reserve(0.9m)) hold.Commit(0.8m, "search", "A, with a comma");

            var second = new CostLedger(path, cap: 1.0m);
            second.Spent.ShouldBe(0.8m);
            Should.Throw<CapReachedException>(() => second.Reserve(0.3m));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
