using ID_Indetails.api.DTO.Request.Talent;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Validators.Talent;
using Shouldly;

namespace ID_Indetails.UnitTests.Validators;

/// <summary>A job's title and place go into emails' subjects and onto the careers page: one line each, as its requirements.</summary>
public class TalentValidatorTests
{
    private static readonly JobPositionRequest Job = new()
    {
        Title = "Site engineer",
        City = "Beirut",
        Country = "LB",
        Workplace = JobWorkplace.OnSite,
        ContractType = JobContractType.FullTime,
        Description = "Runs a villa's site day to day with the foreman and the subcontractors.",
        Portfolio = JobPortfolioRule.NotAsked,
        Requirements = [new JobRequirementRequest { Text = "3 years on residential sites", MustHave = true }],
    };

    private static bool Valid(JobPositionRequest request) => new JobPositionRequestValidator().Validate(request).IsValid;

    [Fact]
    public void A_plain_job_is_accepted() => Valid(Job).ShouldBeTrue();

    [Fact]
    public void Line_breaks_and_control_characters_are_refused()
    {
        Valid(Job with { Title = "Site engineer\r\nBcc: someone@example.com" }).ShouldBeFalse();
        Valid(Job with { City = "Beirut\n" + "Tripoli" }).ShouldBeFalse();
        Valid(Job with { Country = "LB\t" }).ShouldBeFalse();
        Valid(Job with { Requirements = [new JobRequirementRequest { Text = "Revit\rAutoCAD", MustHave = true }] }).ShouldBeFalse();
    }

    [Fact]
    public void A_pay_needs_its_currency_and_only_a_pay_can_be_shown()
    {
        Valid(Job with { PayMin = 1000 }).ShouldBeFalse();
        Valid(Job with { PayMin = 1000, PayCurrency = "USD", PayShown = true }).ShouldBeTrue();
        Valid(Job with { PayMin = 2000, PayMax = 1000, PayCurrency = "USD" }).ShouldBeFalse();
        Valid(Job with { PayShown = true }).ShouldBeFalse();
    }
}
