using ID_Indetails.api.Business.Demo;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class DemoAccessRulesTests
{
    private const string Key = "a-signing-key-that-is-long-enough-for-tests-0123456789";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("k7qp-2mxd-9tra-hv4c")]
    [InlineData(" K7QP 2MXD 9TRA HV4C ")]
    [InlineData("K7QP2MXD9TRAHV4C")]
    public void A_code_matches_whatever_its_case_spaces_and_dashes(string typed)
        => DemoAccessRules.Matches(typed, DemoAccessRules.Hash("K7QP-2MXD-9TRA-HV4C")).ShouldBeTrue();

    [Fact]
    public void Another_code_or_none_never_matches()
    {
        DemoAccessRules.Matches("K7QP-2MXD-9TRA-HV4D", DemoAccessRules.Hash("K7QP-2MXD-9TRA-HV4C")).ShouldBeFalse();
        DemoAccessRules.Matches("K7QP-2MXD-9TRA-HV4C", null).ShouldBeFalse();
    }

    [Fact]
    public void A_new_code_is_four_groups_without_look_alike_characters()
    {
        var codes = Enumerable.Range(0, 50).Select(_ => DemoAccessRules.NewCode()).ToList();
        codes.ShouldAllBe(c => System.Text.RegularExpressions.Regex.IsMatch(c, "^[A-HJKMNP-Z2-9]{4}(-[A-HJKMNP-Z2-9]{4}){3}$"));
        codes.Distinct().Count().ShouldBe(50);
    }

    [Fact]
    public void A_token_holds_until_it_ends_and_only_for_its_code()
    {
        var hash = DemoAccessRules.Hash("the-first-code-123");
        var token = DemoAccessRules.Token(Now.AddDays(30), hash, Key);

        DemoAccessRules.ValidToken(token, Now, hash, Key).ShouldBeTrue();
        DemoAccessRules.ValidToken(token, Now.AddDays(31), hash, Key).ShouldBeFalse();
        DemoAccessRules.ValidToken(token, Now, DemoAccessRules.Hash("the-next-code-456"), Key).ShouldBeFalse();
        DemoAccessRules.ValidToken(token, Now, hash, Key + "x").ShouldBeFalse();
        DemoAccessRules.ValidToken(token, Now, null, Key).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("1999999999.deadbeef")]
    [InlineData("soon.ABCDEF")]
    public void A_made_up_token_is_refused(string? token)
        => DemoAccessRules.ValidToken(token, Now, DemoAccessRules.Hash("the-first-code-123"), Key).ShouldBeFalse();

    [Fact]
    public void A_token_with_a_later_end_written_in_is_refused()
    {
        var hash = DemoAccessRules.Hash("the-first-code-123");
        var token = DemoAccessRules.Token(Now.AddDays(1), hash, Key);
        var stretched = $"{Now.AddDays(365).ToUnixTimeSeconds()}.{token.Split('.')[1]}";
        DemoAccessRules.ValidToken(stretched, Now, hash, Key).ShouldBeFalse();
    }
}
