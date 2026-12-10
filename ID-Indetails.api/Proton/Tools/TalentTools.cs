using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.Services.Talent.Abstraction;

namespace ID_Indetails.api.Proton.Tools;

public sealed record TalentJobsInput;

/// <param name="TakingApplications">Open and before its closing day: on the careers page now.</param>
/// <param name="Applied">How many applied; <paramref name="New"/> of them nobody has moved on yet.</param>
public sealed record TalentJobRow(
    long Id, string Title, string Place, string Status, bool TakingApplications, DateOnly? ClosesOn, string? HiringManager, int Applied, int New);

/// <param name="GeneralApplications">People who applied without a job, to work with the company.</param>
public sealed record TalentJobsList(IReadOnlyList<TalentJobRow> Jobs, int GeneralApplications, int NewGeneralApplications);

/// <summary>
/// The Talent area's job openings and how many applied to each. Nothing about any one person who applied: their
/// names, details and CVs stay on the Talent pages, where people make every hiring decision.
/// </summary>
public sealed class GetJobOpeningsTool(ITalentJobService jobs) : ProtonTool<TalentJobsInput>
{
    public override string Name => "get_job_openings";

    public override string Description =>
        "The Talent area's job openings: each one's id, title, place, status (draft, open or closed), whether it is on the careers " +
        "page now, its closing day, who is hiring for it, and how many applied (and how many are new); and how many applied " +
        "without a job. It never says who applied: open talent_applicants for that.";

    public override ProtonEndpoint Endpoint { get; } = ProtonEndpoint.Of<TalentController>(nameof(TalentController.Jobs));

    public override string? OnlyInDomain => DomainCodes.Talent;

    protected override async Task<ProtonToolOutput> RunAsync(TalentJobsInput input, ProtonToolContext context, CancellationToken cancellationToken)
    {
        var list = await jobs.ListAsync(cancellationToken);
        return new ProtonToolOutput(
            new TalentJobsList(
                list.Jobs.Select(j => new TalentJobRow(
                    j.Id, j.Title, $"{j.City}, {j.Country} ({SocialWords.Of(j.Workplace)})", SocialWords.Of(j.Status), j.TakingApplications,
                    j.ClosesOn, j.OwnerName, j.Applications, j.NewApplications)).ToList(),
                list.GeneralApplications,
                list.NewGeneralApplications),
            []);
    }
}
