using ID_Indetails.api.Controllers;
using ID_Indetails.api.Proton.Tools;

namespace ID_Indetails.api.Proton.Ui.Targets;

/// <summary>
/// The company area above the businesses (its overview, people, pay pages, reports and settings), clients, the
/// money pages and billing: invoices, payments and their documents.
/// </summary>
public static class CompanyTargets
{
    public static readonly ProtonTargetArea Area = new(
        "Company, clients and money",
        "the company area above the businesses, clients, financials and billing",
        new Dictionary<ProtonPage, ProtonPageSpec>
        {
            [ProtonPage.Clients] = new("clients", "the business's list of clients; one client is open_record client",
                ProtonEndpoint.Of<ClientsController>(nameof(ClientsController.List))),
            [ProtonPage.Financials] = new("financials", "a business's money, optionally a tab",
                ProtonEndpoint.Of<FinanceController>(nameof(FinanceController.Summary)))
            {
                Tabs = new Dictionary<ProtonPageTab, ProtonEndpoint?>
                {
                    [ProtonPageTab.Overview] = null,
                    [ProtonPageTab.Projects] = null,
                    [ProtonPageTab.Clients] = null,
                    [ProtonPageTab.Billing] = null,
                    [ProtonPageTab.Costs] = null,
                    // the domain's Financial Intelligence (financial:view, as the page)
                    [ProtonPageTab.Insights] = ProtonEndpoint.Of<FinanceInsightsController>(nameof(FinanceInsightsController.Risks)),
                },
                // the billing tab can show the overdue invoices only
                Options = new HashSet<ProtonOpenOption> { ProtonOpenOption.Overdue },
            },
            [ProtonPage.CompanyOverview] = new("the company overview", "the company area's overview, above the businesses, for those who see the company; a business's own Overview page is dashboard; its other tabs are open_surface company_overview_tab",
                ProtonEndpoint.Of<CompanyOverviewController>(nameof(CompanyOverviewController.Get)), Company: true),
            [ProtonPage.CompanyExpenses] = new("company expenses", "the company's own expenses (overhead), not a project's",
                ProtonEndpoint.Of<OverheadController>(nameof(OverheadController.Get)), Company: true),
            // the figures on these never reach Proton: it only opens them
            [ProtonPage.Schedules] = new("schedules", "everyone's working week",
                ProtonEndpoint.Of<SchedulesController>(nameof(SchedulesController.List)), Company: true),
            [ProtonPage.Salaries] = new("salaries", "everyone's pay by month, year (annual) or the advances tab (you never read it); year and month",
                ProtonEndpoint.Of<SalariesController>(nameof(SalariesController.List)), Company: true)
            {
                Tabs = new Dictionary<ProtonPageTab, ProtonEndpoint?>
                {
                    [ProtonPageTab.Monthly] = null,
                    [ProtonPageTab.Annual] = null,
                    [ProtonPageTab.Advances] = ProtonEndpoint.Of<SalaryAdvancesController>(nameof(SalaryAdvancesController.List)),
                },
            },
            [ProtonPage.ProjectPay] = new("project pay", "the pay that goes to each project (you never read it)",
                ProtonEndpoint.Of<ProjectPayController>(nameof(ProjectPayController.Get)), Company: true),
            [ProtonPage.ProtonBudget] = new("Proton's budget", "what you cost and your monthly budget",
                ProtonEndpoint.Of<ProtonController>(nameof(ProtonController.Budget)), Company: true),
            [ProtonPage.HiggsfieldBudget] = new("Higgsfield's spending", "what AI media for social posts costs, and its monthly cap",
                ProtonEndpoint.Of<SocialGenerationsController>(nameof(SocialGenerationsController.Budget)), Company: true),
            // the app's company settings route needs the company overview's permission
            [ProtonPage.CompanySettings] = new("company settings", "the company area's settings page, for those who see the company; one section is open_surface settings_section",
                ProtonEndpoint.Of<CompanyOverviewController>(nameof(CompanyOverviewController.Get)), Company: true),
            [ProtonPage.TimeOff] = new("time off", "everyone's time off requests, for those who decide them",
                ProtonEndpoint.Of<TimeOffController>(nameof(TimeOffController.List)), Company: true),
            [ProtonPage.CompanyReports] = new("the company's reports", "the monthly or annual reports (tab), as PDFs; year and month",
                ProtonEndpoint.Of<CompanyReportsController>(nameof(CompanyReportsController.Monthly)), Company: true)
            {
                Tabs = new Dictionary<ProtonPageTab, ProtonEndpoint?> { [ProtonPageTab.Monthly] = null, [ProtonPageTab.Annual] = null },
            },
            [ProtonPage.CompanyCalendar] = new("the company calendar", "a year of Design hours, holidays and time off; year, month or day",
                ProtonEndpoint.Of<CompanyCalendarController>(nameof(CompanyCalendarController.Year)), Company: true),
            [ProtonPage.MyAdvances] = new("your salary advances", "the user's own salary advances, not the company's (you never read them)", null)
            {
                Everywhere = true,
            },
        },
        new Dictionary<ProtonSurface, ProtonSurfaceSpec>
        {
            [ProtonSurface.NewClient] = new("the new client form", "the new client form",
                ProtonEndpoint.OfWrite<ClientsController>(nameof(ClientsController.Create))),
            [ProtonSurface.EditClient] = new("the client's details form", "a client's details form, to edit them",
                ProtonEndpoint.OfWrite<ClientsController>(nameof(ClientsController.Update)), ProtonRefType.Client),
            [ProtonSurface.InvitePerson] = new("the invite form", "invite someone to the app",
                ProtonEndpoint.OfWrite<InvitationsController>(nameof(InvitationsController.Create)), EmailsSomeone: true),
            [ProtonSurface.AddCompanyExpense] = new("the add company expense form", "add a company expense (overhead)",
                ProtonEndpoint.OfWrite<OverheadController>(nameof(OverheadController.Create)), Company: true),
            [ProtonSurface.CompanyOverviewTab] = new("the company overview", "a company overview tab (tab): people, teams, meetings, forecast, pipeline",
                ProtonEndpoint.Of<CompanyOverviewController>(nameof(CompanyOverviewController.Get)), Company: true),
            // staff read the holidays on their own Calendar page; the company calendar is where they are set
            [ProtonSurface.Holidays] = new("the company calendar", "the company calendar, where holidays are set",
                ProtonEndpoint.Of<CompanyCalendarController>(nameof(CompanyCalendarController.Year)), Company: true),
            // the customer payment window saves through the payment endpoint (financial:write), not the billing one
            [ProtonSurface.ProjectPaymentTerms] = new("the project's payment", "the app's Customer payment window: what the client pays on a Design client project; not payment_history",
                ProtonEndpoint.OfWrite<ProjectsController>(nameof(ProjectsController.UpdatePayment)), ProtonRefType.Project, Constants.DomainCodes.Design),
            [ProtonSurface.NewInvoice] = new("a new invoice", "a new invoice on a project",
                ProtonEndpoint.OfWrite<InvoicesController>(nameof(InvoicesController.Create)), ProtonRefType.Project),
            [ProtonSurface.RecordPayment] = new("the record payment form", "record a client payment, optionally for one invoice (item_id)",
                ProtonEndpoint.OfWrite<PaymentsController>(nameof(PaymentsController.Record)), ProtonRefType.Project),
            [ProtonSurface.PaymentHistory] = new("the payment's history", "the history of every change to what a client pays on a project; not the Customer payment window (project_payment_terms)",
                ProtonEndpoint.Of<ProjectsController>(nameof(ProjectsController.PaymentChanges)), ProtonRefType.Project),
            [ProtonSurface.BlockedChange] = new("the blocked change", "a change the profit floor held, waiting for a decision (item_id)",
                ProtonEndpoint.Of<BlockedChangesController>(nameof(BlockedChangesController.Get)), ProtonRefType.Project),
            // a project's invoices and payments: sending an invoice, a plan of them or a receipt emails the client
            [ProtonSurface.ViewInvoice] = new("the invoice", "one invoice with its PDF (item_id)",
                ProtonEndpoint.Of<InvoicesController>(nameof(InvoicesController.Get)), ProtonRefType.Project),
            [ProtonSurface.SendInvoice] = new("the send invoice window", "email an invoice to the client (item_id)",
                ProtonEndpoint.OfWrite<InvoicesController>(nameof(InvoicesController.Email)), ProtonRefType.Project, EmailsSomeone: true),
            [ProtonSurface.AutoInvoice] = new("Auto invoice", "a plan of invoices issued and emailed on their days",
                ProtonEndpoint.OfWrite<InvoicesController>(nameof(InvoicesController.CreatePlan)), ProtonRefType.Project, EmailsSomeone: true),
            [ProtonSurface.ViewReceipt] = new("the payment's receipt", "a payment's receipt PDF, to download or email (item_id)",
                ProtonEndpoint.Of<PaymentsController>(nameof(PaymentsController.Receipt)), ProtonRefType.Project, EmailsSomeone: true),
            [ProtonSurface.EditInvoice] = new("the draft invoice", "change a draft invoice not sent yet (item_id)",
                ProtonEndpoint.OfWrite<InvoicesController>(nameof(InvoicesController.Update)), ProtonRefType.Project),
            // people and pay in the company area: the windows open, Proton never reads the pay in them
            [ProtonSurface.AddSupportStaff] = new("the add support staff form", "add a cleaner or driver: support staff with a fixed salary and no account",
                ProtonEndpoint.OfWrite<EmployeesController>(nameof(EmployeesController.AddSupportStaff)), Company: true),
            [ProtonSurface.RecordStaffTimeOff] = new("the staff time off form", "record days off for a support staff member (id: the person)",
                ProtonEndpoint.OfWrite<TimeOffController>(nameof(TimeOffController.RecordForStaff)), ProtonRefType.Person, Company: true),
            [ProtonSurface.GiveSalaryAdvance] = new("the give advance form", "record a salary advance handed to a person (id: the person)",
                ProtonEndpoint.OfWrite<SalaryAdvancesController>(nameof(SalaryAdvancesController.Record)), ProtonRefType.Person, Company: true),
            [ProtonSurface.AddCompanyOneOffExpense] = new("the add one-off expense form", "add a company cost paid once, not a recurring one",
                ProtonEndpoint.OfWrite<OverheadController>(nameof(OverheadController.CreateOneOff)), Company: true),
        },
        new Dictionary<ProtonRefType, ProtonRecordKind>
        {
            [ProtonRefType.Client] = new("client", "a client's page", ProtonRecords.ClientGet,
                ProtonEndpoint.Of<ClientsController>(nameof(ClientsController.List))),
            [ProtonRefType.Person] = new("person", "a person's page: an employee, an admin or support staff", ProtonRecords.PersonGet,
                ProtonEndpoint.Of<EmployeesController>(nameof(EmployeesController.List))),
            [ProtonRefType.Invoice] = new("invoice", "one invoice with its PDF, not the draft editor",
                ProtonEndpoint.Of<InvoicesController>(nameof(InvoicesController.Get)), IdsFrom: "list_invoices") { Surface = ProtonSurface.ViewInvoice },
            [ProtonRefType.Payment] = new("payment", "one payment received, with its receipt",
                ProtonEndpoint.Of<PaymentsController>(nameof(PaymentsController.Get)), IdsFrom: "list_payments") { Surface = ProtonSurface.ViewReceipt },
            [ProtonRefType.BlockedChange] = new("blocked change", "a change the profit floor held, waiting for a decision",
                ProtonEndpoint.Of<BlockedChangesController>(nameof(BlockedChangesController.Get)), IdsFrom: "get_my_notifications")
            {
                Surface = ProtonSurface.BlockedChange,
            },
            [ProtonRefType.CompanyExpense] = new("company expense", "one recurring company cost (rent, a subscription)",
                ProtonEndpoint.Of<OverheadController>(nameof(OverheadController.Get)), IdsFrom: "list_overhead"),
            [ProtonRefType.CompanyOneOffExpense] = new("one-off expense", "one company cost paid once",
                ProtonEndpoint.Of<OverheadController>(nameof(OverheadController.OneOffs)), IdsFrom: "list_overhead"),
            [ProtonRefType.TimeOffRequest] = new("time off request", "one person's time off request, for those who decide it",
                ProtonEndpoint.Of<TimeOffController>(nameof(TimeOffController.List)), IdsFrom: "list_time_off"),
            // a holiday is set on the company calendar, for those who reach it
            [ProtonRefType.Holiday] = new("holiday", "one company holiday, on the company calendar",
                ProtonEndpoint.Of<CompanyCalendarController>(nameof(CompanyCalendarController.Year)), IdsFrom: "get_company_calendar"),
            [ProtonRefType.Schedule] = new("schedule", "one person's working days and hours (id: the person)",
                ProtonEndpoint.Of<SchedulesController>(nameof(SchedulesController.List)), IdsFrom: "find (type person)"),
        });
}

/// <summary>Reads the company area's records for open_record and find, through their own services. None is read yet.</summary>
public sealed class CompanyRecordReader : IProtonRecordReader
{
    public bool Reads(ProtonRefType type) => false;

    public Task<ProtonOpenable> ReadAsync(ProtonRefType type, long id, ProtonToolContext context, CancellationToken cancellationToken) =>
        throw new ArgumentOutOfRangeException(nameof(type), type, "Not read yet.");

    public Task<IReadOnlyList<FoundRecord>> SearchAsync(
        ProtonRefType type, string text, int max, ProtonToolContext context, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FoundRecord>>([]);
}

/// <summary>The item the company area's windows open on, checked as their pages check it. None is checked yet.</summary>
public sealed class CompanySurfaceRules : IProtonSurfaceRules
{
    public bool Checks(ProtonSurface surface) => false;

    public Task<long?> ItemAsync(OpenSurfaceInput input, ProtonRef? record, ProtonToolContext context, CancellationToken cancellationToken) =>
        Task.FromResult<long?>(null);
}
