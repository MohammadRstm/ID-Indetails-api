using System.Text.Json.Serialization;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Expenses;
using ID_Indetails.api.DTO.Response.Finance;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Projects;

public sealed record ProjectClientResponse(long Id, string DisplayName);

public sealed record ProjectOwnerResponse(long Id, string Name);

/// <param name="ProjectCode">The next code of this quarter in the domain: ID26Q4007.</param>
/// <param name="TakenBy">The project that already has the code checked, if any.</param>
public sealed record NextProjectCodeResponse(string ProjectCode, ProjectCodeHolderResponse? TakenBy);

public sealed record ProjectCodeHolderResponse(long Id, string Title);

/// <summary>
/// One of the palette's colours, in the picker's order, and the business's active or on-hold project that has it (the
/// oldest, when all thirty are in use and several share it); null when it is free.
/// </summary>
public sealed record ProjectColorResponse(string Name, string Hex, ProjectCodeHolderResponse? TakenBy);

/// <summary>One change of a project's agreed payment, newest first in a list.</summary>
/// <param name="Amount">USD: Design's customer payment, Execution's project fee.</param>
/// <param name="PreviousAmount">Null for the payment agreed at the start.</param>
/// <param name="MaterialMarkup">The default material markup after it, a fraction (0.125 is 12.5%). History only: markups are gone, so only rows written before are filled.</param>
/// <param name="SupervisionRate">Execution only: the supervision rate after it; null on Design rows and on rows from before supervision.</param>
/// <param name="Permits">Execution only: the agreed permits after it; null on Design rows and on rows from before permits.</param>
/// <param name="ChangedBy">Null when the person no longer exists.</param>
public sealed record ProjectPaymentChangeResponse(
    long Id,
    decimal Amount,
    decimal? PreviousAmount,
    decimal? MaterialMarkup,
    decimal? PreviousMaterialMarkup,
    string Description,
    DateTime ChangedAt,
    ProjectOwnerResponse? ChangedBy,
    decimal? TvaRate = null,
    decimal? PreviousTvaRate = null,
    decimal? SupervisionRate = null,
    decimal? PreviousSupervisionRate = null,
    decimal? Permits = null,
    decimal? PreviousPermits = null);

/// <summary>Only for callers with <c>financial:view</c>.</summary>
public sealed record ProjectMoneyResponse
{
    public string Currency { get; init; } = "USD";

    /// <summary>The price in CFA francs, typed in by hand as a reference; null when none was given. In no calculation.</summary>
    public decimal? CfaPrice { get; init; }

    /// <summary>
    /// Design: the agreed revenue. Execution: the agreed amount (the work price from the agreed BOQs plus supervision, plus
    /// the permits), calculated live while the project is open and frozen when it is finalised.
    /// </summary>
    public decimal Revenue { get; init; }

    /// <summary>Revenue, fee and rates can't change until the project is reopened.</summary>
    public bool IsLocked { get; init; }

    /// <summary>TVA on what the client pays for the work, 0.11 = 11%. Revenue and profit are net of it.</summary>
    public decimal TvaRate { get; init; }

    /// <summary>Execution only: the supervision rate, a fraction (0.10 is 10%).</summary>
    public decimal? SupervisionRate { get; init; }

    /// <summary>Execution only: the supervision, the work price × the supervision rate. Part of <see cref="Revenue"/>; no TVA on it.</summary>
    public decimal? SupervisionUsd { get; init; }

    /// <summary>The agreed payment (Design) or the agreed work price plus supervision and the permits (Execution), TVA included.</summary>
    public decimal PaymentWithTva { get; init; }

    /// <summary>Revenue with TVA included: what the client is agreed to pay so far. Execution: TVA is on the work price only.</summary>
    public decimal RevenueWithTva { get; init; }

    /// <summary>Execution: the work price, set by agreeing a BOQ; 0 until then.</summary>
    public decimal? ProjectFee { get; init; }

    /// <summary>Execution: the agreed BOQs' permits, charged with no supervision or TVA; 0 until a BOQ with permits is agreed.</summary>
    public decimal? PermitsUsd { get; init; }

    /// <summary>Project expenses, one total per currency.</summary>
    public IReadOnlyList<CurrencyTotalResponse> ExpenseTotals { get; init; } = [];

    public ProjectBillingResponse Billing { get; init; } = null!;

    public ProjectCostResponse Cost { get; init; } = null!;

    public decimal Profit { get; init; }

    /// <summary>Profit ÷ revenue; null until the project is done, 5% along or has 10 hours logged.</summary>
    public decimal? Margin { get; init; }

    public decimal RecognisedToDate { get; init; }

    /// <summary>Where cost, profit and margin are heading at the current progress. Open client projects 5%+ along.</summary>
    public ProjectProjectionResponse? Projected { get; init; }

    public decimal LabourHours { get; init; }

    public decimal CostPerHour { get; init; }

    /// <summary>Execution: received − cost − moved to the pocket money + paid by it.</summary>
    public decimal? CashProfit { get; init; }

    /// <summary>Execution: what was moved from the project into the pocket money. Lowers its profit, not what the client owes.</summary>
    public decimal? ToPocket { get; init; }

    /// <summary>Execution: what the pocket money paid to the project. Raises its profit.</summary>
    public decimal? FromPocket { get; init; }

    /// <summary>
    /// What the client still owed when the project was completed, TVA included, and was excused or written off: the price
    /// was lowered to what was received then. Null when nothing was settled so.
    /// </summary>
    public decimal? SettledOwedUsd { get; init; }

    /// <summary>How <see cref="SettledOwedUsd"/> was settled.</summary>
    public OwedSettlement? SettledOwedAs { get; init; }
}

/// <summary>
/// Cost in USD, each amount converted at the exchange rate of its day. Amounts with no rate that day
/// are listed in <see cref="Unconverted"/> (in their own currency) instead of being added in.
/// </summary>
/// <param name="SiteExpenses">Execution: what was recorded on the site as expenses (materials, contractors, equipment, fees).</param>
/// <param name="UnpricedLabourMinutes">Worked time of people with no pay record.</param>
public sealed record ProjectCostResponse(
    decimal Labour,
    decimal Expenses,
    decimal SiteExpenses,
    decimal GroundLabour,
    decimal Total,
    IReadOnlyList<UnconvertedCostResponse> Unconverted,
    int UnpricedLabourMinutes);

public sealed record UnconvertedCostResponse(CostSource Source, string Currency, decimal Amount);

public sealed record ProjectProjectionResponse(decimal Cost, decimal Profit, decimal? Margin);

/// <summary>What deleting a project would remove, or why it can't be deleted.</summary>
/// <param name="Blockers">Why it can't be deleted, one line each; empty when it can.</param>
/// <param name="Removes">What goes with it, in words ("3 site expenses"): only what it holds any of.</param>
public sealed record ProjectDeletionResponse(bool CanDelete, IReadOnlyList<string> Blockers, IReadOnlyList<string> Removes);

/// <summary>The project's cash position in USD, kept apart from revenue and profit.</summary>
/// <param name="Invoiced">Issued, live invoices.</param>
/// <param name="Outstanding">Left to pay on those invoices.</param>
/// <param name="Received">Every live payment, on account or not.</param>
/// <param name="OnAccount">Live payments not tied to an invoice.</param>
/// <param name="NotYetInvoiced">Revenue neither invoiced nor received on account, never below zero.</param>
/// <param name="LeftToInvoice">Revenue minus invoiced, never below zero: what a new invoice can still be for.</param>
/// <param name="Owed">Revenue minus received, never below zero.</param>
/// <param name="PaidAhead">Received beyond the revenue.</param>
/// <param name="IssuedCount">Issued, live invoices.</param>
/// <param name="PaymentCount">Live payments, on account or not.</param>
/// <param name="Overdue">Left to pay on invoices past their due date.</param>
/// <param name="OldestOverdueDays">Days past due of the oldest overdue invoice.</param>
/// <param name="Drafts">Invoices drafted but not issued yet.</param>
/// <param name="UnconvertedInvoices">Invoices left out of these figures for want of an exchange rate on their day.</param>
public sealed record ProjectBillingResponse(
    decimal Invoiced,
    decimal Outstanding,
    decimal Received,
    decimal OnAccount,
    decimal NotYetInvoiced,
    decimal LeftToInvoice,
    decimal Owed,
    decimal PaidAhead,
    int IssuedCount,
    int PaymentCount,
    decimal Overdue,
    int OverdueCount,
    int? OldestOverdueDays,
    decimal Drafts,
    IReadOnlyList<UnconvertedInvoicesResponse> UnconvertedInvoices);

public sealed record ProjectSummaryResponse
{
    public long Id { get; init; }

    public string Domain { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    /// <summary>ID26Q4001, unique in the domain.</summary>
    public string ProjectCode { get; init; } = string.Empty;

    /// <summary>Usually the name's initials: VK.</summary>
    public string BuildingCode { get; init; } = string.Empty;

    /// <summary>The full code, ID26Q4001-VK: the project code and the building code.</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>Shown under the project's name in lists and on employees' project cards.</summary>
    public string? Description { get; init; }

    /// <summary>Where the work is, when given.</summary>
    public string? Location { get; init; }

    /// <summary>The kind of project, when given (an archived type stays on the projects that carry it).</summary>
    public ProjectTypeRefResponse? Type { get; init; }

    /// <summary>How big the work is, in m², when given.</summary>
    public decimal? AreaM2 { get; init; }

    public string? Icon { get; init; }

    public string? Tint { get; init; }

    /// <summary>The project's own photo, read through <c>GET /api/files/{id}</c>; shown instead of the icon tile when set.</summary>
    public long? PhotoFileId { get; init; }

    public ProjectStatus Status { get; init; }

    public BillingType BillingType { get; init; }

    public ProjectClientResponse? Client { get; init; }

    public ProjectOwnerResponse Owner { get; init; } = null!;

    public DateOnly StartDate { get; init; }

    public DateOnly? TargetDate { get; init; }

    public int ProgressPct { get; init; }

    /// <summary>How many of an active Execution site's work types are past their deadline and not done; 0 for any other project.</summary>
    public int LateWorkTypes { get; init; }

    /// <summary>Only for callers with financial:view; left out entirely otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProjectListMoneyResponse? Money { get; init; }

    /// <summary>For callers who may see the project's hours (work_entry:view_all, or site_hours:view on a site); left out entirely otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProjectListWorkResponse? Work { get; init; }

    /// <summary>Execution sites only; left out entirely for Design projects.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SiteTeamResponse? Team { get; init; }
}

/// <summary>
/// An Execution site's team: the employees who oversee it.
/// </summary>
/// <param name="People">The first 5, in the order they were put on the site.</param>
/// <param name="Count">Everyone overseeing it.</param>
public sealed record SiteTeamResponse(IReadOnlyList<PersonRefResponse> People, int Count);

/// <summary>A Design project's logged work, as the project list shows it.</summary>
/// <param name="ActivityLevel">From the last 14 days: busy from 45 h a week, steady from 15 h, quiet with any work.</param>
/// <param name="Weekly">Minutes of the last 8 weeks, ending with this one, oldest first.</param>
/// <param name="Contributors">The 4 people who logged the most time on it.</param>
/// <param name="ContributorCount">Everyone who logged work on it.</param>
public sealed record ProjectListWorkResponse(
    int TotalMinutes,
    ActivityLevel ActivityLevel,
    int MinutesLast14Days,
    IReadOnlyList<int> Weekly,
    DateTime? LastStartedAt,
    IReadOnlyList<PersonRefResponse> Contributors,
    int ContributorCount);

public sealed record ProjectResponse
{
    public long Id { get; init; }

    public string Domain { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    /// <summary>ID26Q4001, unique in the domain.</summary>
    public string ProjectCode { get; init; } = string.Empty;

    /// <summary>Usually the name's initials: VK.</summary>
    public string BuildingCode { get; init; } = string.Empty;

    /// <summary>The full code, ID26Q4001-VK: the project code and the building code.</summary>
    public string Code { get; init; } = string.Empty;

    public string? Description { get; init; }

    /// <summary>Where the work is, when given.</summary>
    public string? Location { get; init; }

    /// <summary>The kind of project, when given (an archived type stays on the projects that carry it).</summary>
    public ProjectTypeRefResponse? Type { get; init; }

    /// <summary>How big the work is, in m², when given.</summary>
    public decimal? AreaM2 { get; init; }

    public string? Icon { get; init; }

    public string? Tint { get; init; }

    /// <summary>The project's own photo, read through <c>GET /api/files/{id}</c>; shown instead of the icon tile when set.</summary>
    public long? PhotoFileId { get; init; }

    public ProjectStatus Status { get; init; }

    public BillingType BillingType { get; init; }

    public ProjectClientResponse? Client { get; init; }

    public ProjectOwnerResponse Owner { get; init; } = null!;

    public DateOnly StartDate { get; init; }

    public DateOnly? TargetDate { get; init; }

    public DateTime? CompletedAt { get; init; }

    public DateTime? FinalizedAt { get; init; }

    /// <summary>When it was put on hold, while it is on hold.</summary>
    public DateTime? HeldSince { get; init; }

    /// <summary>Execution sites only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SiteTeamResponse? Team { get; init; }

    /// <summary>Execution sites only: everyone overseeing it, in the order they were put on it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<PersonRefResponse>? Staff { get; init; }

    /// <summary>Design projects only: the departments working on it, by name (empty for one made before departments).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ProjectDepartmentRefResponse>? Departments { get; init; }

    /// <summary>Design projects only: "Full file" when every department works on it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DepartmentsName { get; init; }

    public int ProgressPct { get; init; }

    /// <summary>When the progress was set by hand; null while it follows the requirements.</summary>
    public DateTime? ProgressSetAt { get; init; }

    /// <summary>Who set the progress by hand, while it is set so.</summary>
    public PersonRefResponse? ProgressSetBy { get; init; }

    public DateTime CreatedAt { get; init; }

    public ProjectMoneyResponse? Money { get; init; }
}
