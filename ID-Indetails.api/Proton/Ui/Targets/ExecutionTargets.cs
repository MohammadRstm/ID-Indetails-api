using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.Proton.Tools;

namespace ID_Indetails.api.Proton.Ui.Targets;

/// <summary>Execution's own: construction sites' BOQs, pocket money, supervision and daily logs.</summary>
public static class ExecutionTargets
{
    public static readonly ProtonTargetArea Area = new(
        "Execution",
        "construction sites",
        new Dictionary<ProtonPage, ProtonPageSpec>
        {
            [ProtonPage.Pocket] = new("the pocket money", "the pocket money: money set aside from sites and paid back; optionally its transactions tab",
                ProtonEndpoint.Of<PocketController>(nameof(PocketController.Get)), OnlyIn: DomainCodes.Execution)
            {
                Tabs = new Dictionary<ProtonPageTab, ProtonEndpoint?> { [ProtonPageTab.Overview] = null, [ProtonPageTab.Transactions] = null },
            },
            [ProtonPage.SiteLogs] = new("the daily logs", "everyone's daily logs from the sites",
                ProtonEndpoint.Of<SiteLogsController>(nameof(SiteLogsController.List)), OnlyIn: DomainCodes.Execution),
            [ProtonPage.DailyLog] = new("your daily log", "a site staff member's own daily logs, to write one; not everyone's",
                ProtonEndpoint.Of<SiteLogsController>(nameof(SiteLogsController.Mine)), OnlyIn: DomainCodes.Execution) { EmployeeOnly = true },
            [ProtonPage.MySites] = new("your sites", "the sites a site staff member oversees, not the company's list",
                ProtonEndpoint.Of<SiteLogsController>(nameof(SiteLogsController.MySites)), OnlyIn: DomainCodes.Execution) { EmployeeOnly = true },
            [ProtonPage.BoqSites] = new("your BOQ sites", "a BOQ author's own list of sites, not a site's BOQs",
                ProtonEndpoint.Of<BoqSitesController>(nameof(BoqSitesController.List))),
        },
        new Dictionary<ProtonSurface, ProtonSurfaceSpec>
        {
            [ProtonSurface.SitePricing] = new("the site's supervision and TVA", "a site's supervision rate and TVA rate, not supervision taken",
                ProtonEndpoint.OfWrite<ProjectsController>(nameof(ProjectsController.UpdatePricing)), ProtonRefType.Project, DomainCodes.Execution),
            // an Execution client site's BOQs and pocket money: the windows open, the person decides
            [ProtonSurface.ViewBoq] = new("the BOQ", "one of a client site's BOQs or variation orders (VOs) in its editor, with its PDF (item_id from list_boqs)",
                ProtonEndpoint.Of<BoqsController>(nameof(BoqsController.Get)), ProtonRefType.Project, DomainCodes.Execution),
            [ProtonSurface.NewBoqDraft] = new("a new BOQ draft", "a new private BOQ draft on a site (an engineer's working copy)",
                ProtonEndpoint.OfWrite<BoqsController>(nameof(BoqsController.Create)), ProtonRefType.Project, DomainCodes.Execution),
            [ProtonSurface.NewClientBoq] = new("a new client BOQ", "a new BOQ for a site's client to agree; not a new client",
                ProtonEndpoint.OfWrite<BoqsController>(nameof(BoqsController.Create)), ProtonRefType.Project, DomainCodes.Execution),
            [ProtonSurface.NewSiteVo] = new("a new site variation order", "a new variation order (VO) changing a site's agreed price; not Design's",
                ProtonEndpoint.OfWrite<BoqsController>(nameof(BoqsController.Create)), ProtonRefType.Project, DomainCodes.Execution),
            [ProtonSurface.SendBoq] = new("the send BOQ window", "send a site's BOQ or VO to its client (item_id)",
                ProtonEndpoint.OfWrite<BoqsController>(nameof(BoqsController.Email)), ProtonRefType.Project, DomainCodes.Execution, EmailsSomeone: true),
            [ProtonSurface.ToPocket] = new("the move to pocket money form", "move some of a site's money into the pocket money, optionally its round-off",
                ProtonEndpoint.OfWrite<PocketController>(nameof(PocketController.Contribute)), ProtonRefType.Project, DomainCodes.Execution)
            {
                Options = new HashSet<ProtonOpenOption> { ProtonOpenOption.RoundOff },
            },
            [ProtonSurface.AskPocket] = new("the ask the pocket money form", "ask the pocket money for money for a site",
                ProtonEndpoint.OfWrite<PocketController>(nameof(PocketController.Ask)), ProtonRefType.Project, DomainCodes.Execution),
            [ProtonSurface.SupervisionTaken] = new("the supervision taken form", "the form that records money the company took of a client site's supervision fee; to see what was taken, open_record the site with section financials, part supervision",
                ProtonEndpoint.OfWrite<SupervisionWithdrawalsController>(nameof(SupervisionWithdrawalsController.Create)), ProtonRefType.Project, DomainCodes.Execution),
            // a site's records: its expenses sheet, a week of ground labour and who oversees it
            [ProtonSurface.NewSiteExpense] = new("the add expenses sheet", "add expenses to an Execution site, not a Design project's or the company's",
                ProtonEndpoint.OfWrite<SiteExpensesController>(nameof(SiteExpensesController.Add)), ProtonRefType.Project, DomainCodes.Execution),
            [ProtonSurface.LabourWeek] = new("the labour week", "one week of a site's ground labour (day: any day of it; none: this week)",
                ProtonEndpoint.Of<LabourController>(nameof(LabourController.GetWeek)), ProtonRefType.Project, DomainCodes.Execution) { TakesDay = true },
            [ProtonSurface.SiteStaff] = new("the site's staff", "who oversees one site, not the company's people",
                ProtonEndpoint.OfWrite<ProjectsController>(nameof(ProjectsController.UpdateStaff)), ProtonRefType.Project, DomainCodes.Execution),
        },
        new Dictionary<ProtonRefType, ProtonRecordKind>
        {
            [ProtonRefType.Boq] = new("BOQ", "one of a site's BOQs or variation orders, with its PDF",
                ProtonEndpoint.Of<BoqsController>(nameof(BoqsController.Get)), IdsFrom: "list_boqs") { Surface = ProtonSurface.ViewBoq },
        });
}

/// <summary>Reads the Execution business's records for open_record and find, through their own services. None is read yet.</summary>
public sealed class ExecutionRecordReader : IProtonRecordReader
{
    public bool Reads(ProtonRefType type) => false;

    public Task<ProtonOpenable> ReadAsync(ProtonRefType type, long id, ProtonToolContext context, CancellationToken cancellationToken) =>
        throw new ArgumentOutOfRangeException(nameof(type), type, "Not read yet.");

    public Task<IReadOnlyList<FoundRecord>> SearchAsync(
        ProtonRefType type, string text, int max, ProtonToolContext context, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FoundRecord>>([]);
}

/// <summary>The item the Execution business's windows open on, checked as their pages check it. None is checked yet.</summary>
public sealed class ExecutionSurfaceRules : IProtonSurfaceRules
{
    public bool Checks(ProtonSurface surface) => false;

    public Task<long?> ItemAsync(OpenSurfaceInput input, ProtonRef? record, ProtonToolContext context, CancellationToken cancellationToken) =>
        Task.FromResult<long?>(null);
}
