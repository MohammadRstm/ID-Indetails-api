using ID_Indetails.api.Business.Clients;
using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Constants;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class ProjectTypeRulesTests
{
    [Fact]
    public void Only_a_type_no_project_carries_can_be_deleted()
    {
        ProjectTypeRules.CheckDeletable(inUse: false).ShouldBeNull();

        var used = ProjectTypeRules.CheckDeletable(inUse: true)!;
        used.Code.ShouldBe(ErrorCodes.ProjectTypeInUse);
        used.Kind.ShouldBe(DenialKind.BusinessRule);
    }

    [Fact]
    public void A_new_type_goes_last()
    {
        ProjectTypeRules.NextPosition([]).ShouldBe(1);
        ProjectTypeRules.NextPosition([1, 2, 9]).ShouldBe(10);
        ProjectTypeRules.NextPosition([3, 1]).ShouldBe(4);
    }

    [Fact]
    public void A_type_can_be_picked_when_it_exists_and_is_not_archived_unless_the_project_already_has_it()
    {
        ProjectTypeRules.CheckPickable(exists: true, archived: false, alreadyHasIt: false, "projectTypeId").ShouldBeNull();
        ProjectTypeRules.CheckPickable(exists: true, archived: true, alreadyHasIt: true, "projectTypeId").ShouldBeNull();

        var archived = ProjectTypeRules.CheckPickable(exists: true, archived: true, alreadyHasIt: false, "projectTypeId")!;
        archived.Code.ShouldBe(ErrorCodes.ProjectTypeArchived);
        archived.Kind.ShouldBe(DenialKind.BusinessRule);

        var missing = ProjectTypeRules.CheckPickable(exists: false, archived: false, alreadyHasIt: false, "projectTypeId")!;
        missing.Kind.ShouldBe(DenialKind.Validation);
        missing.Field.ShouldBe("projectTypeId");
    }

    [Fact]
    public void A_new_order_lists_every_type_that_can_be_picked_once()
    {
        ProjectTypeRules.CheckOrder([1, 2, 3], [3, 1, 2]).ShouldBeNull();
        ProjectTypeRules.CheckOrder([], []).ShouldBeNull();

        foreach (var order in new long[][] { [1, 2], [1, 2, 3, 4], [1, 1, 2], [1, 2, 9] })
        {
            ProjectTypeRules.CheckOrder([1, 2, 3], order)!.Code.ShouldBe(ErrorCodes.ProjectTypeOrderStale);
        }
    }

    [Theory]
    [InlineData("LB", "LB")]
    [InlineData(" fr ", "FR")]
    [InlineData("ci", "CI")]
    [InlineData("XX", null)]
    [InlineData("LBN", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_country_is_a_known_ISO_code_in_capitals(string? given, string? stored)
        => CountryCodes.Normalize(given).ShouldBe(stored);

    [Fact]
    public void Every_ISO_country_is_known()
        => CountryCodes.Count.ShouldBe(249);
}
