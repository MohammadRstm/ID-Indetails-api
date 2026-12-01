using System.Globalization;
using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.Constants;
using Shouldly;
using Candidate = ID_Indetails.api.Business.Projects.ProjectDepartmentRules.Candidate;

namespace ID_Indetails.UnitTests.Business;

public class ProjectDepartmentRulesTests
{
    private static readonly Candidate Architecture = new(1, "Architecture", DomainCodes.Design);
    private static readonly Candidate Structure = new(2, "Structure", DomainCodes.Design);
    private static readonly Candidate SiteOperations = new(9, "Site Operations", DomainCodes.Execution);

    [Theory]
    [InlineData(1, new[] { "1" })]
    [InlineData(2, new[] { "0.5", "0.5" })]
    [InlineData(3, new[] { "0.3334", "0.3333", "0.3333" })]
    [InlineData(4, new[] { "0.25", "0.25", "0.25", "0.25" })]
    [InlineData(6, new[] { "0.1667", "0.1667", "0.1667", "0.1667", "0.1666", "0.1666" })]
    public void Equal_shares_add_up_to_exactly_one(int count, string[] expected)
    {
        var shares = ProjectDepartmentRules.EqualShares(count);

        shares.ShouldBe(expected.Select(e => decimal.Parse(e, CultureInfo.InvariantCulture)).ToList());
        shares.Sum().ShouldBe(1m);
    }

    [Fact]
    public void Departments_are_Design_ones_chosen_once_and_may_be_left_out()
    {
        ProjectDepartmentRules.CheckChosen(DomainCodes.Design, [1, 2], [Architecture, Structure]).ShouldBeNull();
        // none: the project works as before departments
        ProjectDepartmentRules.CheckChosen(DomainCodes.Design, [], []).ShouldBeNull();
        ProjectDepartmentRules.CheckChosen(DomainCodes.Execution, [], []).ShouldBeNull();

        ProjectDepartmentRules.CheckChosen(DomainCodes.Design, [1, 1], [Architecture])!.Message.ShouldBe("Choose each department once.");
        ProjectDepartmentRules.CheckChosen(DomainCodes.Design, [1, 9], [Architecture, SiteOperations])!.Field.ShouldBe("departmentIds");
        ProjectDepartmentRules.CheckChosen(DomainCodes.Design, [1, 5], [Architecture])!.Message.ShouldBe("Choose departments of Design.");
        ProjectDepartmentRules.CheckChosen(DomainCodes.Execution, [9], [SiteOperations])!.Message.ShouldBe("Only Design projects have departments.");
    }

    [Fact]
    public void Shares_go_to_each_department_once_and_add_up_to_100_percent()
    {
        ProjectDepartmentRules.CheckShares([1, 2], [(1, 0.6m), (2, 0.4m)]).ShouldBeNull();
        ProjectDepartmentRules.CheckShares([1, 2], [(1, 1m), (2, 0m)]).ShouldBeNull();

        ProjectDepartmentRules.CheckShares([1, 2], [(1, 0.6m), (2, 0.3m)])!.Message.ShouldBe("The shares must add up to 100%.");
        ProjectDepartmentRules.CheckShares([1, 2], [(1, 1m)])!.Field.ShouldBe("shares");
        ProjectDepartmentRules.CheckShares([1, 2], [(1, 0.5m), (3, 0.5m)])!.Field.ShouldBe("shares");
        ProjectDepartmentRules.CheckShares([1, 2], [(1, 0.5m), (1, 0.5m)])!.Field.ShouldBe("shares");
        ProjectDepartmentRules.CheckShares([1, 2], [(1, 1.2m), (2, -0.2m)])!.Message.ShouldContain("between 0% and 100%");
        ProjectDepartmentRules.CheckShares([1, 2], [(1, 0.33335m), (2, 0.66665m)])!.Message.ShouldContain("two decimal places");
    }

    [Fact]
    public void A_department_with_hours_stays_on_the_project()
    {
        ProjectDepartmentRules.CheckHours([]).ShouldBeNull();
        ProjectDepartmentRules.CheckHours(["Structure"])!.ShouldSatisfyAllConditions(
            d => d.Code.ShouldBe(ErrorCodes.DepartmentHasHours),
            d => d.Message.ShouldBe("Structure has hours logged on this project, so it can't be taken off it."));
        ProjectDepartmentRules.CheckHours(["Interior", "MEP", "Structure"])!.Message
            .ShouldBe("Interior, MEP and Structure have hours logged on this project, so they can't be taken off it.");
    }

    [Fact]
    public void A_department_an_applied_variation_order_pays_is_asked_where_its_money_goes()
    {
        ProjectDepartmentRules.CheckVariationOrders([]).ShouldBeNull();
        ProjectDepartmentRules.CheckVariationOrders([new("Interior", ["VO-2026-002"])])!.ShouldSatisfyAllConditions(
            d => d.Code.ShouldBe(ErrorCodes.DepartmentHasVariationOrders),
            d => d.Message.ShouldBe("Interior has money from variation order VO-2026-002 on this project. Choose which departments staying get it."));
        ProjectDepartmentRules.CheckVariationOrders([new("Interior", ["VO-2026-002"]), new("Architecture", ["VO-2026-002", "VO-2026-005"])])!.Message
            .ShouldStartWith("Interior and Architecture have money from variation orders VO-2026-002 and VO-2026-005 on this project.");
    }

    [Fact]
    public void A_variation_order_s_money_goes_to_departments_staying_to_the_cent_adding_up_to_what_was_moved()
    {
        var toMove = new List<ProjectDepartmentRules.VoMoneyToMove> { new(7, "VO-2026-002", 3333m) };
        long[] staying = [12, 14];
        ProjectDepartmentRules.VoMoneyMove Move(params (long, decimal)[] amounts) => new(7, amounts);

        ProjectDepartmentRules.CheckVoMoves([], staying, []).ShouldBeNull();
        ProjectDepartmentRules.CheckVoMoves(toMove, staying, [Move((12, 1666.5m), (14, 1666.5m))]).ShouldBeNull();
        ProjectDepartmentRules.CheckVoMoves(toMove, staying, [Move((12, 3333m))]).ShouldBeNull();
        ProjectDepartmentRules.CheckVoMoves(toMove, staying, [])!.Field.ShouldBe("voMoney");
        ProjectDepartmentRules.CheckVoMoves([], staying, [Move((12, 1m))])!.Message.ShouldBe("No variation order money moves with this change.");
        ProjectDepartmentRules.CheckVoMoves(toMove, staying, [Move((13, 3333m))])!.Message.ShouldContain("departments staying");
        ProjectDepartmentRules.CheckVoMoves(toMove, staying, [Move((12, 1000m), (12, 2333m))])!.Message.ShouldContain("each once");
        ProjectDepartmentRules.CheckVoMoves(toMove, staying, [Move((12, 1666.505m), (14, 1666.495m))])!.Message.ShouldContain("to the cent");
        ProjectDepartmentRules.CheckVoMoves(toMove, staying, [Move((12, 1000m))])!.Message.ShouldBe("VO-2026-002's amounts must add up to $3,333.00.");
        ProjectDepartmentRules.CheckVoMoves(toMove, staying, [Move((12, 3333m)), Move((14, 0m))])!.Message.ShouldBe("Say once where the money of each variation order goes.");
    }

    [Fact]
    public void Every_department_on_a_project_makes_it_a_full_file()
    {
        ProjectDepartmentRules.IsFullFile([1, 2, 3], [1, 2, 3]).ShouldBeTrue();
        ProjectDepartmentRules.IsFullFile([1, 2], [1, 2, 3]).ShouldBeFalse();
        // one department is just that department
        ProjectDepartmentRules.IsFullFile([1], [1]).ShouldBeFalse();
    }

    [Fact]
    public void Only_the_projects_departments_log_on_it_and_a_project_with_none_takes_anyone()
    {
        ProjectDepartmentRules.MayLog([1, 2], 1).ShouldBeTrue();
        ProjectDepartmentRules.MayLog([1, 2], 3).ShouldBeFalse();
        ProjectDepartmentRules.MayLog([1, 2], null).ShouldBeFalse();
        ProjectDepartmentRules.MayLog([], null).ShouldBeTrue();
        ProjectDepartmentRules.MayLog([], 3).ShouldBeTrue();
    }
}
