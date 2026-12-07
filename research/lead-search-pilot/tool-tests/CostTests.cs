using Shouldly;

namespace LeadSearchPilot.Tests;

public class CostTests
{
    private static CapSettings Caps() => new() { TotalUsd = 1.0m, AnthropicUsd = 0.6m, ExaUsd = 0.6m, MaxFailureRate = 0.3, MinCallsBeforeFailureCheck = 10 };

    [Fact]
    public void An_opus_call_is_priced_from_its_tokens_and_searches()
    {
        // The plan's unit for approach A: 40,000 tokens in, 2,000 out, 5 searches.
        Pricing.Claude("claude-opus-5-5", input: 40_000, output: 2_000, searches: 5).ShouldBe(0.25m);
    }

    [Fact]
    public void Cache_reads_cost_a_tenth_and_cache_writes_a_quarter_more()
    {
        Pricing.Claude("claude-opus-5-5", 0, 0, cacheRead: 10_000).ShouldBe(0.004m);
        Pricing.Claude("claude-opus-5-5", 0, 0, cacheWrite: 10_000).ShouldBe(0.05m);
    }

    [Fact]
    public void Haiku_and_sonnet_use_their_own_prices()
    {
        Pricing.Claude("claude-haiku-5-5", 1_000_000, 1_000_000).ShouldBe(0.60m);
        Pricing.Claude("claude-sonnet-5-5", 1_000_000, 1_000_000).ShouldBe(12m);
    }

    [Fact]
    public void A_model_without_a_price_is_refused()
    {
        Should.Throw<InvalidOperationException>(() => Pricing.Claude("claude-unknown", 1, 1));
    }

    [Fact]
    public void A_call_that_could_pass_its_providers_cap_is_refused_while_room_is_held()
    {
        var ledger = new CostLedger(null, Caps());
        using var first = ledger.Reserve(Provider.Anthropic, 0.5m);
        Should.Throw<CapReachedException>(() => ledger.Reserve(Provider.Anthropic, 0.2m));
    }

    [Fact]
    public void Disposing_a_hold_without_a_commit_releases_its_room()
    {
        var ledger = new CostLedger(null, Caps());
        ledger.Reserve(Provider.Anthropic, 0.5m).Dispose();
        using var next = ledger.Reserve(Provider.Anthropic, 0.5m);
        ledger.Spent(Provider.Anthropic).ShouldBe(0m);
    }

    [Fact]
    public void A_commit_records_the_actual_cost_not_the_estimate()
    {
        var ledger = new CostLedger(null, Caps());
        using (var hold = ledger.Reserve(Provider.Exa, 0.5m)) hold.Commit(0.12m, "B", "search", "EN-01");
        ledger.Spent(Provider.Exa).ShouldBe(0.12m);
        ledger.TotalSpent.ShouldBe(0.12m);
    }

    [Fact]
    public void A_started_call_with_no_cost_back_records_its_estimate()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ledger-{Guid.NewGuid():N}.csv");
        try
        {
            var ledger = new CostLedger(path, Caps());
            using (var hold = ledger.Reserve(Provider.Exa, 0.1m)) hold.CommitEstimateIfOpen("C", "agent", "AR-01", "polling failed");
            ledger.Spent(Provider.Exa).ShouldBe(0.1m);
            File.ReadAllLines(path)[1].ShouldContain(",yes,polling failed");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Recording_the_estimate_changes_nothing_once_the_actual_cost_is_in()
    {
        var ledger = new CostLedger(null, Caps());
        using (var hold = ledger.Reserve(Provider.Exa, 0.5m))
        {
            hold.Commit(0.1m, "D", "webset", "WS-1");
            hold.CommitEstimateIfOpen("D", "webset", "WS-1", "polling failed");
        }

        ledger.Spent(Provider.Exa).ShouldBe(0.1m);
    }

    [Fact]
    public void Approach_As_hold_per_trip_covers_its_worst_case()
    {
        // Four 12,000-token pages and the searches resent (about 80,000 tokens in) and the full 16,000 tokens out.
        Pricing.Claude("claude-opus-5-5", input: 80_000, output: 16_000, searches: 5).ShouldBeLessThanOrEqualTo(Estimates.ApproachATrip);
    }

    [Fact]
    public void The_overall_cap_counts_both_providers()
    {
        var ledger = new CostLedger(null, Caps());
        using (var hold = ledger.Reserve(Provider.Anthropic, 0.5m)) hold.Commit(0.5m, "A", "search", "AR-01");
        Should.Throw<CapReachedException>(() => ledger.Reserve(Provider.Exa, 0.55m));
        using var fits = ledger.Reserve(Provider.Exa, 0.45m);
    }

    [Fact]
    public void Spending_is_read_back_from_the_ledger_file_so_caps_hold_across_runs()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ledger-{Guid.NewGuid():N}.csv");
        try
        {
            var first = new CostLedger(path, Caps());
            using (var hold = first.Reserve(Provider.Anthropic, 0.3m)) hold.Commit(0.25m, "A", "search", "AR-01", note: "a, note \"quoted\"");
            using (var hold = first.Reserve(Provider.Exa, 0.3m)) hold.Commit(0.3m, "D", "webset", "WS-1", estimated: true);

            var second = new CostLedger(path, Caps());
            second.Spent(Provider.Anthropic).ShouldBe(0.25m);
            second.Spent(Provider.Exa).ShouldBe(0.3m);
            Should.Throw<CapReachedException>(() => second.Reserve(Provider.Exa, 0.31m));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_failure_guard_trips_only_after_enough_calls()
    {
        var guard = new FailureGuard(Caps());
        for (var i = 0; i < 4; i++) guard.Record(ok: false);
        guard.Tripped.ShouldBeFalse();
        for (var i = 0; i < 6; i++) guard.Record(ok: true);
        guard.Tripped.ShouldBeTrue(); // 4 of 10 is above 30%.

        var healthy = new FailureGuard(Caps());
        for (var i = 0; i < 3; i++) healthy.Record(ok: false);
        for (var i = 0; i < 7; i++) healthy.Record(ok: true);
        healthy.Tripped.ShouldBeFalse(); // 3 of 10 is not above 30%.
    }
}
