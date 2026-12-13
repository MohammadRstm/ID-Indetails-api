using System.Security.Claims;
using System.Text.Json;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Proton.Agent;
using ID_Indetails.api.Proton.Tools;
using Microsoft.AspNetCore.Authorization;
using Moq;
using Shouldly;

namespace ID_Indetails.UnitTests.Proton;

public class ProtonCalculateAndWebTests
{
    private static readonly DateTime Now = new(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);

    private static async Task<JsonElement> CalculateAsync(string expression)
    {
        var context = new ProtonToolContext(
            new ClaimsPrincipal(), new UserAccess(1, RoleCodes.SuperAdmin, null, [], false, DomainCodes.All),
            Mock.Of<IAuthorizationService>(), Mock.Of<IServiceProvider>(), DateOnly.FromDateTime(Now), DayOfWeek.Monday);
        var output = await new CalculateTool().RunAsync(
            JsonSerializer.SerializeToElement(new { expression, label = "contract value per m²" }), context, CancellationToken.None);
        return JsonSerializer.SerializeToElement(output.Data, ProtonJson.Options);
    }

    private static async Task<decimal> ResultOf(string expression) => (await CalculateAsync(expression)).GetProperty("result").GetDecimal();

    /// <summary>The model never works a figure out in its head: the server does the arithmetic, in the usual order.</summary>
    [Fact]
    public async Task Calculate_works_out_arithmetic_in_the_usual_order()
    {
        (await ResultOf("2 + 3 * 4")).ShouldBe(14m);
        (await ResultOf("(1 + 2) * 3")).ShouldBe(9m);
        (await ResultOf("-3 + 5")).ShouldBe(2m);
        (await ResultOf("10 % 4")).ShouldBe(2m);
        (await ResultOf("2 ^ 3 ^ 2")).ShouldBe(512m);
        (await ResultOf("1,250,000 * 2")).ShouldBe(2_500_000m);
        (await ResultOf("max(2,7,3) + min(4, 1)")).ShouldBe(8m);
        (await ResultOf("round((1691417.66 / 5352803.57) * 100, 1)")).ShouldBe(31.6m);
        (await ResultOf("floor(2.7) + ceil(2.1) + abs(-1) + sqrt(16)")).ShouldBe(10m);
    }

    [Fact]
    public async Task Calculate_shows_back_what_it_worked_out_with_the_result_formatted()
    {
        var result = await CalculateAsync("5352803.57 / 25000");

        result.GetProperty("label").GetString().ShouldBe("contract value per m²");
        result.GetProperty("expression").GetString().ShouldBe("5352803.57 / 25000");
        result.GetProperty("formatted").GetString().ShouldBe("214.112143");
        (await CalculateAsync("2 ^ 10")).GetProperty("formatted").GetString().ShouldBe("1,024");
    }

    /// <summary>It parses arithmetic only: anything else is refused with a reason the model can act on, never run.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("1 / 0")]
    [InlineData("2 +")]
    [InlineData("(1 + 2")]
    [InlineData("foo(1)")]
    [InlineData("System.IO.File.Delete(1)")]
    [InlineData("sqrt(-4)")]
    public async Task Calculate_refuses_what_is_not_plain_arithmetic(string expression)
        => await Should.ThrowAsync<ProtonToolInputException>(CalculateAsync(expression));

    /// <summary>Web search is charged per 1,000 searches, so production keeps it off until Proton:Web:Enabled is set.</summary>
    [Fact]
    public void Web_search_and_fetch_are_off_by_default()
    {
        var options = new ProtonOptions();

        options.Web.Enabled.ShouldBeFalse();
        ProtonChatAgent.WebTools(options.Web).ShouldBeEmpty();
        options.Prices.WebSearchUsd.ShouldBe(0.01m);
    }

    [Fact]
    public void Switched_on_Proton_gets_web_search_and_fetch_with_their_limits()
    {
        var tools = ProtonChatAgent.WebTools(new ProtonWebOptions { Enabled = true, MaxSearchesPerQuestion = 4, MaxFetchesPerQuestion = 2 });

        tools.Count.ShouldBe(2);
        tools[0].TryPickWebSearchTool20250305(out var search).ShouldBeTrue();
        ((long)search!.MaxUses!).ShouldBe(4L);
        tools[1].TryPickWebFetchTool20250910(out var fetch).ShouldBeTrue();
        ((long)fetch!.MaxUses!).ShouldBe(2L);

        // no fetches leaves search alone
        var searchOnly = ProtonChatAgent.WebTools(new ProtonWebOptions { Enabled = true, MaxFetchesPerQuestion = 0 });
        searchOnly.Count.ShouldBe(1);
        searchOnly[0].TryPickWebSearchTool20250305(out _).ShouldBeTrue();
    }
}
