using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.Proton.Tools;

namespace ID_Indetails.api.Proton.Ui.Targets;

/// <summary>
/// The Talent area: the company's job openings, shown on the website's careers page, and the people who applied. A
/// service, so nothing here carries a business. Only a person moves an application on.
/// </summary>
public static class TalentTargets
{
    public static readonly ProtonTargetArea Area = new(
        "Talent",
        "the company's job openings and who applied",
        new Dictionary<ProtonPage, ProtonPageSpec>
        {
            [ProtonPage.TalentJobs] = new("the job openings", "the jobs on the careers page (job_id for one)",
                ProtonEndpoint.Of<TalentController>(nameof(TalentController.Jobs)), DomainCodes.Talent, Company: true),
            [ProtonPage.TalentApplicants] = new("the people who applied", "where hiring decisions are made; job_id for one job's",
                ProtonEndpoint.Of<TalentController>(nameof(TalentController.Applications)), DomainCodes.Talent, Company: true),
            [ProtonPage.TalentStaff] = new("the Talent area's staff", "the Talent area's admins",
                ProtonEndpoint.Of<EmployeesController>(nameof(EmployeesController.List)), DomainCodes.Talent, Company: true),
            [ProtonPage.TalentSettings] = new("the Talent area's settings", "the Talent area's settings page",
                null, DomainCodes.Talent, Company: true),
        },
        new Dictionary<ProtonSurface, ProtonSurfaceSpec>
        {
            [ProtonSurface.NewTalentJob] = new("the new job form", "write a new job opening",
                ProtonEndpoint.OfWrite<TalentController>(nameof(TalentController.CreateJob)), OnlyIn: DomainCodes.Talent),
            [ProtonSurface.EditTalentJob] = new("the job's form", "change a job opening's text",
                ProtonEndpoint.OfWrite<TalentController>(nameof(TalentController.UpdateJob)), ProtonRefType.TalentJob, DomainCodes.Talent),
            [ProtonSurface.AddTalentApplicant] = new("the add applicant form", "add someone who applied by other means, with their CV",
                ProtonEndpoint.OfWrite<TalentController>(nameof(TalentController.AddApplication)), OnlyIn: DomainCodes.Talent),
            [ProtonSurface.InviteTalentStaff] = new("the Talent invite form", "invite an admin to the Talent area",
                ProtonEndpoint.OfWrite<InvitationsController>(nameof(InvitationsController.Create)), OnlyIn: DomainCodes.Talent, EmailsSomeone: true),
        },
        new Dictionary<ProtonRefType, ProtonRecordKind>
        {
            [ProtonRefType.TalentJob] = new("job opening", "one job opening with its applicants",
                ProtonEndpoint.Of<TalentController>(nameof(TalentController.Job)),
                ProtonEndpoint.Of<TalentController>(nameof(TalentController.Jobs)), Area: DomainCodes.Talent),
        });
}

/// <summary>Reads the Talent area's records for open_record and find, through their own services. None is read yet.</summary>
public sealed class TalentRecordReader : IProtonRecordReader
{
    public bool Reads(ProtonRefType type) => false;

    public Task<ProtonOpenable> ReadAsync(ProtonRefType type, long id, ProtonToolContext context, CancellationToken cancellationToken) =>
        throw new ArgumentOutOfRangeException(nameof(type), type, "Not read yet.");

    public Task<IReadOnlyList<FoundRecord>> SearchAsync(
        ProtonRefType type, string text, int max, ProtonToolContext context, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FoundRecord>>([]);
}

/// <summary>The item the Talent area's windows open on, checked as their pages check it. None is checked yet.</summary>
public sealed class TalentSurfaceRules : IProtonSurfaceRules
{
    public bool Checks(ProtonSurface surface) => false;

    public Task<long?> ItemAsync(OpenSurfaceInput input, ProtonRef? record, ProtonToolContext context, CancellationToken cancellationToken) =>
        Task.FromResult<long?>(null);
}
