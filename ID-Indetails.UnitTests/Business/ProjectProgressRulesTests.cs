using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Projects;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Validators.Projects;
using Shouldly;

namespace ID_Indetails.UnitTests.Business;

public class ProjectProgressRulesTests
{
    [Fact]
    public void Progress_is_set_by_hand_only_on_a_project_still_open_or_on_hold()
    {
        ProjectProgressRules.CheckSettable(DomainCodes.Design, ProjectStatus.Active).ShouldBeNull();
        ProjectProgressRules.CheckSettable(DomainCodes.Design, ProjectStatus.Hold).ShouldBeNull();
        ProjectProgressRules.CheckSettable(DomainCodes.Design, ProjectStatus.Completed)!.Code.ShouldBe(ErrorCodes.ProjectClosed);
        ProjectProgressRules.CheckSettable(DomainCodes.Design, ProjectStatus.Archived)!.Code.ShouldBe(ErrorCodes.ProjectClosed);
    }

    [Fact]
    public void A_site_s_progress_is_never_set_by_hand()
        => ProjectProgressRules.CheckSettable(DomainCodes.Execution, ProjectStatus.Active)!.Code.ShouldBe(ErrorCodes.NotForThisDomain);

    [Fact]
    public void Progress_set_by_hand_is_a_whole_percentage_or_none_for_automatic()
    {
        var validator = new SetProjectProgressRequestValidator();
        validator.Validate(new SetProjectProgressRequest { ProgressPct = null }).IsValid.ShouldBeTrue();
        validator.Validate(new SetProjectProgressRequest { ProgressPct = 0 }).IsValid.ShouldBeTrue();
        validator.Validate(new SetProjectProgressRequest { ProgressPct = 100 }).IsValid.ShouldBeTrue();
        validator.Validate(new SetProjectProgressRequest { ProgressPct = 101 }).IsValid.ShouldBeFalse();
        validator.Validate(new SetProjectProgressRequest { ProgressPct = -1 }).IsValid.ShouldBeFalse();
    }
}
