using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Constants;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class WorkTypeRulesTests
{
    [Fact]
    public void Only_a_type_no_site_ever_had_can_be_deleted()
    {
        WorkTypeRules.CheckDeletable(inUse: false).ShouldBeNull();
        WorkTypeRules.CheckDeletable(inUse: true)!.Code.ShouldBe(ErrorCodes.WorkTypeInUse);
    }

    [Fact]
    public void A_new_type_goes_last()
    {
        WorkTypeRules.NextPosition([]).ShouldBe(1);
        WorkTypeRules.NextPosition([3, 9, 1]).ShouldBe(10);
    }

    [Fact]
    public void An_archived_type_is_only_for_the_sites_that_have_it()
    {
        WorkTypeRules.CheckPickable(exists: true, archived: false, alreadyHasIt: false, "items[0].workTypeId").ShouldBeNull();
        WorkTypeRules.CheckPickable(exists: true, archived: true, alreadyHasIt: true, "items[0].workTypeId").ShouldBeNull();
        WorkTypeRules.CheckPickable(exists: true, archived: true, alreadyHasIt: false, "items[0].workTypeId")!.Code.ShouldBe(ErrorCodes.WorkTypeArchived);

        var missing = WorkTypeRules.CheckPickable(exists: false, archived: false, alreadyHasIt: false, "items[0].workTypeId")!;
        missing.Kind.ShouldBe(DenialKind.Validation);
        missing.Field.ShouldBe("items[0].workTypeId");
    }

    [Fact]
    public void A_new_order_lists_every_type_that_can_be_picked_once()
    {
        WorkTypeRules.CheckOrder([1, 2, 3], [3, 1, 2]).ShouldBeNull();
        foreach (var order in new long[][] { [1, 2], [1, 2, 3, 4], [1, 1, 2], [1, 2, 9] })
        {
            WorkTypeRules.CheckOrder([1, 2, 3], order)!.Code.ShouldBe(ErrorCodes.WorkTypeOrderStale);
        }
    }
}
