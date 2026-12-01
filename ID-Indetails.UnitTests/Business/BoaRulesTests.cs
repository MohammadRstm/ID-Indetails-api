using ID_Indetails.api.Business.Boa;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Boa;
using ID_Indetails.api.Validators.Boa;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class BoaRulesTests
{
    [Fact]
    public void The_BOA_is_kept_on_Design_projects_only()
    {
        BoaRules.CheckDesign(DomainCodes.Design).ShouldBeNull();
        BoaRules.CheckDesign(DomainCodes.Execution)!.Code.ShouldBe(ErrorCodes.NotForThisDomain);
    }

    [Fact]
    public void A_row_says_something_in_at_least_one_of_its_texts()
    {
        BoaRules.HasContent(null, " ", "", null).ShouldBeFalse();
        BoaRules.HasContent(null, null, null, "Approved").ShouldBeTrue();
        BoaRules.Clean("  Revision 2  ").ShouldBe("Revision 2");
        BoaRules.Clean("   ").ShouldBeNull();
    }

    [Fact]
    public void A_download_covers_the_days_asked_for_both_included()
    {
        var day = new DateOnly(2026, 3, 23);
        BoaRules.InPeriod(day, null, null).ShouldBeTrue();
        BoaRules.InPeriod(day, day, day).ShouldBeTrue();
        BoaRules.InPeriod(day, day.AddDays(1), null).ShouldBeFalse();
        BoaRules.InPeriod(day, null, day.AddDays(-1)).ShouldBeFalse();
    }

    [Fact]
    public void A_saved_row_needs_a_date_this_century_and_texts_of_up_to_4000_characters()
    {
        var validator = new SaveBoaEntryRequestValidator();
        var ok = new SaveBoaEntryRequest { Date = new DateOnly(2026, 3, 23), Receipts = "A request" };

        validator.Validate(ok).IsValid.ShouldBeTrue();
        validator.Validate(ok with { Receipts = null }).Errors.Select(e => e.PropertyName).ShouldBe(["receipts"]);
        validator.Validate(ok with { Minutes = new string('x', BoaRules.MaxText + 1) }).Errors.Select(e => e.PropertyName).ShouldBe(["Minutes"]);
        validator.Validate(ok with { Date = new DateOnly(1999, 1, 1) }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void A_download_period_ends_on_or_after_it_starts()
    {
        var validator = new BoaExportQueryValidator();
        validator.Validate(new BoaExportQuery()).IsValid.ShouldBeTrue();
        validator.Validate(new BoaExportQuery { From = new DateOnly(2026, 3, 1), To = new DateOnly(2026, 3, 1) }).IsValid.ShouldBeTrue();
        validator.Validate(new BoaExportQuery { From = new DateOnly(2026, 3, 2), To = new DateOnly(2026, 3, 1) }).IsValid.ShouldBeFalse();
    }
}
