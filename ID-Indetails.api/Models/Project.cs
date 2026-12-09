using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Models;

/// <summary>
/// A project of one domain. Only the current status is stored here; status and progress
/// history are recorded in <see cref="ActivityEvent"/>. Cost, profit and margin are never
/// stored: they are calculated from entries, expenses, site expenses and labour.
/// </summary>
public class Project
{
    public long Id { get; set; }

    public string DomainCode { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    /// <summary>ID26Q4001: unique in its domain (see <see cref="Business.Projects.ProjectCodeRules"/>).</summary>
    public string ProjectCode { get; set; } = string.Empty;

    /// <summary>Usually the name's initials: VK. Not unique; with the project code it makes the full code, ID26Q4001-VK.</summary>
    public string BuildingCode { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Where the work is: a site's address, a building, a town. Free text, optional.</summary>
    public string? Location { get; set; }

    /// <summary>The kind of project (villa, apartment, interior, ...), from the company's list. Optional.</summary>
    public long? ProjectTypeId { get; set; }

    public ProjectType? ProjectType { get; set; }

    /// <summary>How big the work is, in m². Optional.</summary>
    public decimal? AreaM2 { get; set; }

    public string? Icon { get; set; }

    public string? Tint { get; set; }

    /// <summary>The project's own photo, shown instead of its icon tile. Replaced or removed, the old one is cleaned up.</summary>
    public long? PhotoFileId { get; set; }

    public ProjectStatus Status { get; set; } = ProjectStatus.Active;

    public BillingType BillingType { get; set; } = BillingType.Client;

    /// <summary>Must be null for internal projects, and must belong to the same domain.</summary>
    public long? ClientId { get; set; }

    public long OwnerId { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly? TargetDate { get; set; }

    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// Agreed contract value (not cash received). Always 0 for internal projects.
    /// Design: typed in by an admin. Execution: 0 while open, because the agreed amount is
    /// calculated live (the work price + supervision); finalising writes the frozen
    /// agreed amount here.
    /// </summary>
    public decimal Revenue { get; set; }

    public string RevenueCurrency { get; set; } = "USD";

    public DateTime? RevenueLockedAt { get; set; }

    public DateTime? FinalizedAt { get; set; }

    /// <summary>
    /// What the client still owed (TVA included) when the project was completed and the person completing it excused it
    /// or wrote it off, all of it: the price was lowered to what was received then. Null when nothing was settled so.
    /// </summary>
    public decimal? SettledOwedUsd { get; set; }

    /// <summary>How <see cref="SettledOwedUsd"/> was settled; set with it.</summary>
    public OwedSettlement? SettledOwedAs { get; set; }

    /// <summary>Execution only (required there, null for Design): the work price. 0 until a price is agreed.</summary>
    public decimal? ProjectFee { get; set; }

    /// <summary>
    /// Execution only (required there, null for Design): the agreed BOQs' permits. Charged as they are: no supervision
    /// and no TVA on them. 0 until a BOQ with permits is agreed.
    /// </summary>
    public decimal? PermitsPrice { get; set; }

    /// <summary>
    /// What the project is worth in CFA francs, typed in by hand as a reference for whoever sees the money (<c>financial:view</c>).
    /// Optional and in no calculation: the project's money stays in USD.
    /// </summary>
    public decimal? CfaPrice { get; set; }

    /// <summary>Execution only: the company's supervision on the work price, 0.10 = 10%. Null for Design.</summary>
    public decimal? SupervisionRate { get; set; }

    /// <summary>
    /// TVA on what the client pays for the work, 0.11 = 11%, 0 when untaxed. Client work only; internal projects keep 0.
    /// Never shown to the client as a line: they see totals with it included (see <see cref="Business.Billing.Tva"/>).
    /// </summary>
    public decimal TvaRate { get; set; }

    /// <summary>
    /// Cached done / total requirements, 0–100. Updated in the same transaction as every
    /// requirement change, which also records a progress_set event; unless it was set by hand
    /// (<see cref="ProgressSetAt"/>), which requirements then leave alone.
    /// </summary>
    public byte ProgressPct { get; set; }

    /// <summary>When someone set the progress by hand; null while it follows the requirements.</summary>
    public DateTime? ProgressSetAt { get; set; }

    /// <summary>Who set the progress by hand, while it is set so.</summary>
    public long? ProgressSetById { get; set; }

    public User? ProgressSetBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public long? CreatedById { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public Domain Domain { get; set; } = null!;

    public Client? Client { get; set; }

    public User Owner { get; set; } = null!;

    public ICollection<ProjectRequirement> Requirements { get; set; } = new List<ProjectRequirement>();

    public ICollection<ProjectMeeting> Meetings { get; set; } = new List<ProjectMeeting>();

    public ICollection<ProjectExpense> Expenses { get; set; } = new List<ProjectExpense>();

    public ICollection<ProjectLabourDefault> LabourDefaults { get; set; } = new List<ProjectLabourDefault>();

    public ICollection<ProjectPaymentChange> PaymentChanges { get; set; } = new List<ProjectPaymentChange>();

    /// <summary>Execution only: who oversees the site, now and before.</summary>
    public ICollection<ProjectStaff> Staff { get; set; } = new List<ProjectStaff>();

    /// <summary>Design only: the departments working on it and their shares of the price.</summary>
    public ICollection<ProjectDepartment> Departments { get; set; } = new List<ProjectDepartment>();
}
