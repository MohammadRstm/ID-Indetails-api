using ID_Indetails.api.Business.Finance;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class ProjectPricesTests
{
    [Fact]
    public void The_average_and_how_far_prices_usually_sit_from_it()
        => ProjectPrices.Of([2_000m, 4_000m, 4_000m, 4_000m, 5_000m, 5_000m, 7_000m, 9_000m])
            .ShouldBe(new ProjectPrices.Stats(5_000m, 2_000m, 3_000m, 7_000m));

    [Fact]
    public void The_usual_range_never_goes_below_zero()
    {
        var stats = ProjectPrices.Of([100m, 100m, 100m, 10_000m]);
        stats.Deviation!.Value.ShouldBeGreaterThan(stats.Average!.Value);
        stats.UsualFrom.ShouldBe(0m);
    }

    [Fact]
    public void One_price_has_no_deviation_and_none_has_no_average()
    {
        ProjectPrices.Of([1_500m]).ShouldBe(new ProjectPrices.Stats(1_500m, null, null, null));
        ProjectPrices.Of([]).ShouldBe(new ProjectPrices.Stats(null, null, null, null));
    }
}
