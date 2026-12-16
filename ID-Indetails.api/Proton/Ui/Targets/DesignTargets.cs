using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.Proton.Tools;

namespace ID_Indetails.api.Proton.Ui.Targets;

/// <summary>
/// Projects and the work on them: the pages both businesses have (the dashboard, projects, meetings, the workload),
/// Design's own (people, reports, activity, logged work) and a project's own windows.
/// </summary>
public static class DesignTargets
{
    public static readonly ProtonTargetArea Area = new(
        "Design and Execution",
        "the two businesses; Design only where it says",
        new Dictionary<ProtonPage, ProtonPageSpec>
        {
            [ProtonPage.Dashboard] = new("the dashboard", "the business's Overview page (the app titles it Overview): its figures and what needs a look; not company_overview",
                ProtonEndpoint.Of<DashboardController>(nameof(DashboardController.Get))),
            [ProtonPage.Projects] = new("projects", "the list of projects (sites in Execution); client_id for one client's",
                ProtonEndpoint.Of<ProjectsController>(nameof(ProjectsController.List))),
            [ProtonPage.People] = new("people", "Design's list of employees, not a report; one person is open_record person",
                ProtonEndpoint.Of<EmployeesController>(nameof(EmployeesController.List)), OnlyIn: DomainCodes.Design),
            [ProtonPage.Meetings] = new("meetings", "the business's meetings list",
                ProtonEndpoint.Of<MeetingsController>(nameof(MeetingsController.List))),
            [ProtonPage.Activity] = new("activity", "Design's feed of recent work and changes",
                ProtonEndpoint.Of<ActivityController>(nameof(ActivityController.List)), OnlyIn: DomainCodes.Design),
            [ProtonPage.Reports] = new("reports", "Design's work reports, optionally a tab",
                ProtonEndpoint.Of<ReportsController>(nameof(ReportsController.Work)), OnlyIn: DomainCodes.Design)
            {
                Tabs = new Dictionary<ProtonPageTab, ProtonEndpoint?>
                {
                    [ProtonPageTab.Overview] = null,
                    [ProtonPageTab.Projects] = null,
                    [ProtonPageTab.People] = null,
                    // each Design employee's hours (report:view)
                    [ProtonPageTab.Utilization] = ProtonEndpoint.Of<ReportsController>(nameof(ReportsController.Utilization)),
                    [ProtonPageTab.Money] = null,
                    [ProtonPageTab.Entries] = null,
                },
            },
            [ProtonPage.NotLogging] = new("who isn't logging", "Design employees who logged nothing this week",
                ProtonEndpoint.Of<ReportsController>(nameof(ReportsController.NotLogging)), OnlyIn: DomainCodes.Design),
            [ProtonPage.Workload] = new("the workload", "who is overloaded and who has room",
                ProtonEndpoint.Of<ReportsController>(nameof(ReportsController.Workload))),
            [ProtonPage.HandedOut] = new("the work you handed out", "the work the user handed out and where it stands",
                ProtonEndpoint.Of<MyWorkController>(nameof(MyWorkController.HandedOut))),
            // everyone's own Calendar in the two businesses (since 16 Dec 2026): the meetings they see and what Proton keeps track of for them
            [ProtonPage.Calendar] = new("your calendar", "the user's own month: meetings, holidays and what you keep track of; year and month",
                ProtonEndpoint.Of<MeetingsController>(nameof(MeetingsController.List))),
            // the person's own pages: their route decides who has them (employees)
            [ProtonPage.MyWork] = new("your work", "an employee's own logged work (Design), optionally one project's", null)
            {
                EmployeeOnly = true,
                TakesProject = true,
            },
            [ProtonPage.MyTimeOff] = new("your time off", "a Design employee's own time off, not everyone's",
                ProtonEndpoint.Of<MeTimeOffController>(nameof(MeTimeOffController.Mine)), OnlyIn: DomainCodes.Design) { EmployeeOnly = true },
            [ProtonPage.LogHours] = new("your Home page", "a Design employee's Home page, the Log hours page: log work, this week and open requirements; not the log_work form",
                ProtonEndpoint.Of<MyWorkController>(nameof(MyWorkController.Summary)), OnlyIn: DomainCodes.Design) { EmployeeOnly = true },
            [ProtonPage.Requirements] = new("your requirements", "requirements assigned to a Design employee, across projects; optionally one project's",
                ProtonEndpoint.Of<MyWorkController>(nameof(MyWorkController.Requirements)), OnlyIn: DomainCodes.Design)
            {
                EmployeeOnly = true,
                TakesProject = true,
            },
        },
        new Dictionary<ProtonSurface, ProtonSurfaceSpec>
        {
            [ProtonSurface.NewProject] = new("the new project form", "the new project form",
                ProtonEndpoint.OfWrite<ProjectsController>(nameof(ProjectsController.Create))),
            [ProtonSurface.EditProject] = new("the project's details form", "change a project's name, description, place or date; not read-only",
                ProtonEndpoint.OfWrite<ProjectsController>(nameof(ProjectsController.Update)), ProtonRefType.Project),
            [ProtonSurface.ProjectReport] = new("the project report", "a Design project's report options, printed as a PDF",
                ProtonEndpoint.Of<ProjectsController>(nameof(ProjectsController.Report)), ProtonRefType.Project, DomainCodes.Design),
            // a site records its costs in its expenses list, so only a Design project has this form
            [ProtonSurface.AddProjectExpense] = new("the add expense form", "add an expense to a Design project, not a site's",
                ProtonEndpoint.OfWrite<ExpensesController>(nameof(ExpensesController.Create)), ProtonRefType.Project, DomainCodes.Design),
            [ProtonSurface.NewMeeting] = new("the new meeting form", "the new meeting form, optionally on a project",
                ProtonEndpoint.OfWrite<MeetingsController>(nameof(MeetingsController.Create)), ProtonRefType.Project) { RecordOptional = true },
            [ProtonSurface.LogWork] = new("the log work form", "the form that logs the user's own hours (Design), optionally on a project, a day and overtime; not the Log hours page (log_hours)",
                ProtonEndpoint.OfWrite<WorkEntriesController>(nameof(WorkEntriesController.Create)), ProtonRefType.Project, DomainCodes.Design)
            {
                RecordOptional = true,
                TakesDay = true,
                Options = new HashSet<ProtonOpenOption> { ProtonOpenOption.Overtime },
            },
            [ProtonSurface.RequestTimeOff] = new("the time off request form", "ask for time off (a Design employee)",
                ProtonEndpoint.OfWrite<MeTimeOffController>(nameof(MeTimeOffController.Ask)), OnlyIn: DomainCodes.Design),
            [ProtonSurface.ProjectDepartments] = new("the project's departments", "which departments work on a Design client project",
                ProtonEndpoint.OfWrite<ProjectDepartmentsController>(nameof(ProjectDepartmentsController.Set)), ProtonRefType.Project, DomainCodes.Design),
            [ProtonSurface.DepartmentShares] = new("the departments' shares", "split a Design project's payment between its departments",
                ProtonEndpoint.OfWrite<ProjectDepartmentsController>(nameof(ProjectDepartmentsController.SetShares)), ProtonRefType.Project, DomainCodes.Design),
            [ProtonSurface.DepartmentsHistory] = new("the departments' history", "past changes of a Design project's departments and shares",
                ProtonEndpoint.Of<ProjectDepartmentsController>(nameof(ProjectDepartmentsController.History)), ProtonRefType.Project, DomainCodes.Design),
            [ProtonSurface.PlanHours] = new("the planned hours", "planned hours for each of a Design project's departments, not logged hours",
                ProtonEndpoint.OfWrite<ProjectDepartmentsController>(nameof(ProjectDepartmentsController.Set)), ProtonRefType.Project, DomainCodes.Design),
            [ProtonSurface.DepartmentCost] = new("the department's cost", "who logged one department's hours on a project and their cost (item_id: the team)",
                ProtonEndpoint.Of<ProjectDepartmentsController>(nameof(ProjectDepartmentsController.Get)), ProtonRefType.Project, DomainCodes.Design),
            [ProtonSurface.ProjectContributor] = new("their work on the project", "one person's work on a Design project, entry by entry (item_id: the person)",
                ProtonEndpoint.Of<WorkInsightsController>(nameof(WorkInsightsController.Contributor)), ProtonRefType.Project, DomainCodes.Design),
            [ProtonSurface.BoaEntry] = new("the BOA row", "add a row to a Design project's BOA, or change one (item_id)",
                ProtonEndpoint.OfWrite<BoaController>(nameof(BoaController.Add)), ProtonRefType.Project, DomainCodes.Design),
            // a project's own windows, each on its page
            [ProtonSurface.ProjectProgress] = new("the project's progress", "set a project's progress by hand",
                ProtonEndpoint.OfWrite<ProjectsController>(nameof(ProjectsController.SetProgress)), ProtonRefType.Project),
            [ProtonSurface.ProjectClient] = new("the project's client and type", "a Design project's client, and whether it is internal",
                ProtonEndpoint.OfWrite<ProjectsController>(nameof(ProjectsController.UpdateBilling)), ProtonRefType.Project, DomainCodes.Design),
            [ProtonSurface.ProjectAbout] = new("the project's details", "a project's details and photo, read-only; not the project page (open_record) and not edit_project", ProtonRecords.ProjectGet, ProtonRefType.Project),
            // a project's cost budget and its variation orders, on their own links
            [ProtonSurface.ProjectBudget] = new("the budget window", "set or revise a project's cost budget",
                ProtonEndpoint.OfWrite<ProjectBudgetsController>(nameof(ProjectBudgetsController.Set)), ProtonRefType.Project),
            [ProtonSurface.BudgetHistory] = new("the budget's history", "a project's cost budget versions, each with its reason",
                ProtonEndpoint.Of<ProjectBudgetsController>(nameof(ProjectBudgetsController.Get)), ProtonRefType.Project),
            [ProtonSurface.NewDesignVo] = new("the new variation order form", "a new variation order (VO) on a Design client project",
                ProtonEndpoint.OfWrite<DesignVosController>(nameof(DesignVosController.Create)), ProtonRefType.Project, DomainCodes.Design),
            [ProtonSurface.SendDesignVo] = new("the send variation order window", "email a Design variation order to the client (item_id)",
                ProtonEndpoint.OfWrite<DesignVosController>(nameof(DesignVosController.Email)), ProtonRefType.Project, DomainCodes.Design, EmailsSomeone: true),
        },
        new Dictionary<ProtonRefType, ProtonRecordKind>
        {
            [ProtonRefType.Project] = new("project", "a Design project or an Execution site, optionally on a tab (section) and part",
                ProtonRecords.ProjectGet, ProtonEndpoint.Of<ProjectsController>(nameof(ProjectsController.List))),
            [ProtonRefType.WorkEntry] = new("work entry", "one logged work entry with its comments",
                ProtonEndpoint.Of<WorkEntriesController>(nameof(WorkEntriesController.Get)), IdsFrom: "list_work_entries or list_my_work"),
            [ProtonRefType.Requirement] = new("requirement", "one requirement of a project",
                ProtonEndpoint.Of<RequirementsController>(nameof(RequirementsController.List)), IdsFrom: "get_project_requirements"),
            [ProtonRefType.Meeting] = new("meeting", "one meeting: its time, topic, people and notes",
                ProtonEndpoint.Of<MeetingsController>(nameof(MeetingsController.List)), IdsFrom: "list_meetings"),
            [ProtonRefType.DesignVo] = new("variation order", "one Design variation order with its lines and PDF",
                ProtonEndpoint.Of<DesignVosController>(nameof(DesignVosController.List)), IdsFrom: "list_design_vos"),
        });
}

/// <summary>Reads the Design business's records for open_record and find, through their own services. None is read yet.</summary>
public sealed class DesignRecordReader : IProtonRecordReader
{
    public bool Reads(ProtonRefType type) => false;

    public Task<ProtonOpenable> ReadAsync(ProtonRefType type, long id, ProtonToolContext context, CancellationToken cancellationToken) =>
        throw new ArgumentOutOfRangeException(nameof(type), type, "Not read yet.");

    public Task<IReadOnlyList<FoundRecord>> SearchAsync(
        ProtonRefType type, string text, int max, ProtonToolContext context, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FoundRecord>>([]);
}

/// <summary>The item the Design business's windows open on, checked as their pages check it. None is checked yet.</summary>
public sealed class DesignSurfaceRules : IProtonSurfaceRules
{
    public bool Checks(ProtonSurface surface) => false;

    public Task<long?> ItemAsync(OpenSurfaceInput input, ProtonRef? record, ProtonToolContext context, CancellationToken cancellationToken) =>
        Task.FromResult<long?>(null);
}
