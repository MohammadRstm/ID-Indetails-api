namespace ID_Indetails.api.Constants;

/// <summary>Values of <c>activity_events.kind</c> written by the API.</summary>
public static class ActivityEventKinds
{
    // Permissions (subject: the user whose permissions changed)
    public const string PermissionGranted = "permission_granted";
    public const string PermissionRevoked = "permission_revoked";
    public const string PermissionReset = "permission_reset";
    public const string RoleAutoPromoted = "role_auto_promoted";
    public const string RoleAutoDemoted = "role_auto_demoted";

    // People (subject: the user)
    public const string EmployeeUpdated = "employee_updated";
    public const string EmployeeDeactivated = "employee_deactivated";
    public const string EmployeeReactivated = "employee_reactivated";
    public const string SupportStaffAdded = "support_staff_added";
    public const string SessionsEnded = "sessions_ended";
    public const string SignInRestored = "sign_in_restored";
    public const string EmailChanged = "employee_email_changed";
    public const string RoleChanged = "role_changed";
    public const string EmployeeMoved = "employee_moved";

    /// <summary>A Design employee was made hybrid (they also work in Execution), or no longer is.</summary>
    public const string EmployeeHybridChanged = "employee_hybrid_changed";
    public const string PayChanged = "pay_changed";

    // Teams (subject: the team)
    public const string TeamCreated = "team_created";
    public const string TeamRenamed = "team_renamed";
    public const string TeamDeleted = "team_deleted";

    // Clients (subject: the client)
    public const string ClientAdded = "client_added";
    public const string ClientUpdated = "client_updated";
    public const string ClientArchived = "client_archived";
    public const string ClientRestored = "client_restored";
    public const string ClientDeleted = "client_deleted";

    // Client portal (project and client are set; subject: the portal account; the email in the payload).
    // An account that set its password has no staff actor.
    public const string PortalClientInvited = "portal_client_invited";
    public const string PortalInvitationResent = "portal_invitation_resent";
    public const string PortalInvitationRevoked = "portal_invitation_revoked";
    public const string PortalInvitationAccepted = "portal_invitation_accepted";
    public const string PortalAccessGranted = "portal_access_granted";
    public const string PortalAccessRevoked = "portal_access_revoked";
    public const string PortalPublished = "portal_published";

    // Projects (subject: the project). Money goes in the amount columns, never the payload.
    public const string ProjectCreated = "project_created";
    public const string ProjectUpdated = "project_updated";
    public const string ProjectOwnerSet = "project_owner_set";
    public const string ProjectClientSet = "project_client_set";
    public const string RevenueSet = "revenue_set";
    public const string RevenueChanged = "revenue_changed";
    public const string ProjectFeeSet = "project_fee_set";

    /// <summary>An Execution site's permits changed, as a BOQ with permit lines was agreed or withdrawn.</summary>
    public const string PermitsSet = "permits_set";

    /// <summary>A Design VO's TVA was added or taken off (subject: the VO; its number and chargesTva in the payload, its TVA now in the amount).</summary>
    public const string DesignVoTvaSet = "design_vo_tva_set";

    /// <summary>History only: a site's default material markup changed. Markups are gone; nothing writes this any more, but older rows stay in the feed.</summary>
    public const string MaterialMarkupSet = "material_markup_set";

    public const string SupervisionRateSet = "supervision_rate_set";

    /// <summary>A new version of the project's cost budget (subject: the project; its total in the amount, the previous version's in prev_amount, the version in the payload).</summary>
    public const string BudgetSet = "budget_set";

    public const string ProjectHold = "project_hold";
    public const string ProjectResumed = "project_resumed";
    public const string ProjectCompleted = "project_completed";
    public const string ProjectArchived = "project_archived";

    /// <summary>
    /// A project made by mistake was deleted with everything on it; the one trace it leaves. <c>project_id</c> is null,
    /// <c>subject_id</c> the deleted project's id, and the payload its <c>title</c> and what it held (<c>removed</c>).
    /// </summary>
    public const string ProjectDeleted = "project_deleted";
    public const string ProjectReopened = "project_reopened";

    /// <summary>Revenue locked; <c>amount</c> is the revenue frozen at that moment.</summary>
    public const string ProjectFinalized = "project_finalized";

    /// <summary>What the client still owed was excused as the project was completed; <c>amount</c> is all of it, TVA included.</summary>
    public const string OwedExcused = "owed_excused";

    /// <summary>What the client still owed was written off as lost as the project was completed; <c>amount</c> as above.</summary>
    public const string OwedWrittenOff = "owed_written_off";

    /// <summary><c>amount</c> and <c>prev_amount</c> hold the new and previous progress percentage.</summary>
    public const string ProgressSet = "progress_set";

    // Requirements (subject: the requirement; project_id is set)
    public const string RequirementAdded = "requirement_added";
    public const string RequirementUpdated = "requirement_updated";
    public const string RequirementDone = "requirement_done";
    public const string RequirementReopened = "requirement_reopened";
    public const string RequirementDeleted = "requirement_deleted";

    // Expenses (subject: the expense; project_id is set; the amount in the amount column)
    public const string ExpenseAdded = "expense_added";
    public const string ExpenseRemoved = "expense_removed";

    // Work entries (subject: the work entry; project_id is set; minutes in the payload)
    public const string WorkEntryLogged = "work_entry_logged";
    public const string WorkEntryUpdated = "work_entry_updated";
    public const string WorkEntryDeleted = "work_entry_deleted";
    public const string WorkEntryRestored = "work_entry_restored";

    /// <summary>A super admin refused this time, undid it, or let it be logged again (subject: the refused entry).</summary>
    public const string WorkEntryRefused = "work_entry_refused";
    public const string WorkEntryRefusalUndone = "work_entry_refusal_undone";
    public const string WorkEntryRefusalOpened = "work_entry_refusal_opened";

    /// <summary>Subject: the work entry; the comment id in the payload.</summary>
    public const string WorkEntryCommented = "work_entry_commented";

    // Meetings (subject: the meeting; project_id is set; topic and times in the payload)
    public const string MeetingCreated = "meeting_created";
    public const string MeetingUpdated = "meeting_updated";
    public const string MeetingDeleted = "meeting_deleted";

    // Billing
    public const string BillingSettingsUpdated = "billing_settings_updated";

    // Domain settings (subject type only; no subject id)
    public const string DomainSettingsUpdated = "domain_settings_updated";

    /// <summary>Company-wide (no domain); the rate in the amount column.</summary>
    public const string ExchangeRateSet = "exchange_rate_set";

    // Invoices (subject: the invoice; project_id is set; the total in the amount column)
    public const string InvoiceCreated = "invoice_created";
    public const string InvoiceUpdated = "invoice_updated";
    public const string InvoiceDiscarded = "invoice_discarded";
    public const string InvoiceIssued = "invoice_issued";
    public const string InvoiceSent = "invoice_sent";
    public const string InvoiceVoided = "invoice_voided";
    /// <summary>A draft was given a day to go out on (<c>sendOn</c> in the payload), or its schedule cancelled (no <c>sendOn</c>).</summary>
    public const string InvoiceScheduled = "invoice_scheduled";

    // Payments (subject: the payment; project_id is set; the USD amount in the amount column)
    public const string PaymentRecorded = "payment_recorded";
    public const string PaymentApplied = "payment_applied";
    public const string PaymentVoided = "payment_voided";

    /// <summary>A payment's receipt was emailed to the client (<c>channel</c> in the payload).</summary>
    public const string ReceiptSent = "receipt_sent";

    /// <summary>A payment's account label was set, changed or cleared (the label names in the payload).</summary>
    public const string PaymentLabelSet = "payment_label_set";

    // Site expenses (subject: the expense, whose type is still "material"; project_id is set; the cost in the amount columns).
    // The kinds keep their stored names, so older rows read the same.
    public const string MaterialAdded = "material_added";
    public const string MaterialUpdated = "material_updated";
    public const string MaterialRemoved = "material_removed";

    /// <summary>History only: a material's client price was set or returned to the markup. Client prices are gone; nothing writes this any more, but older rows stay in the feed.</summary>
    public const string MaterialPriced = "material_priced";

    // Ground labour (project_id is set; money in the amount columns)
    /// <summary>Subject: the labour week; its total in <c>amount</c> (and the previous total when updated).</summary>
    public const string LabourWeekSubmitted = "labour_week_submitted";
    public const string LabourWeekUpdated = "labour_week_updated";

    /// <summary>Subject: the project; the new and previous daily pay in the amount columns, the crew sizes in the payload.</summary>
    public const string LabourDefaultsSet = "labour_defaults_set";

    // Client BOQs and VOs (subject: the BOQ; project and client are set; its total in the amount column; the kind and
    // number in the payload). Internal drafts are private working papers and raise none.
    public const string BoqCreated = "boq_created";

    /// <summary>An internal draft's author submitted it to the site, took it back, or kept what others changed in it.</summary>
    public const string BoqSubmitted = "boq_submitted";
    public const string BoqSubmissionWithdrawn = "boq_submission_withdrawn";
    public const string BoqChangesKept = "boq_changes_kept";

    /// <summary>The channel in the payload.</summary>
    public const string BoqSent = "boq_sent";

    /// <summary>Also writes <see cref="ProjectFeeSet"/> and <see cref="PermitsSet"/>, as the work price and the permits change.</summary>
    public const string BoqAgreed = "boq_agreed";

    /// <summary>The reason in the payload. Also writes <see cref="ProjectFeeSet"/> and <see cref="PermitsSet"/>, as the work price and the permits change.</summary>
    public const string BoqAgreementWithdrawn = "boq_agreement_withdrawn";

    // Supervision taken (subject: the withdrawal, type "supervision_withdrawal"; project_id is set; the USD amount in the amount column)
    /// <summary>The company took some of a site's supervision fee out of the project account. Not a cost.</summary>
    public const string SupervisionTaken = "supervision_taken";

    public const string SupervisionWithdrawalRemoved = "supervision_withdrawal_removed";

    // Company layer (no domain, except schedules, which carry the person's domain)
    public const string CompanySettingsUpdated = "company_settings_updated";
    public const string WorkingTimeChanged = "working_time_changed";
    public const string ScheduleChanged = "schedule_changed";

    // Company overhead (subject: the overhead line; money in the amount column)
    public const string OverheadAdded = "overhead_added";
    public const string OverheadUpdated = "overhead_updated";
    public const string OverheadAmountChanged = "overhead_amount_changed";
    public const string OverheadCurrencyChanged = "overhead_currency_changed";
    public const string OverheadCancelled = "overhead_cancelled";
    public const string OverheadResumed = "overhead_resumed";
    public const string OverheadRemoved = "overhead_removed";

    // One-off company expenses (subject: the expense, type "one_off_expense"; money in the amount column, the previous amount in prev_amount)
    public const string OverheadOneOffAdded = "overhead_one_off_added";
    public const string OverheadOneOffChanged = "overhead_one_off_changed";
    public const string OverheadOneOffRemoved = "overhead_one_off_removed";

    // Account labels
    public const string AccountLabelChanged = "account_label_changed";

    // Project types (company level, subject: the type; the change and its name in the payload)
    public const string ProjectTypeChanged = "project_type_changed";

    // Execution sites' progress by work type: the list, a site's items, and a correction of one
    public const string WorkTypeChanged = "work_type_changed";
    public const string WorkItemsSet = "work_items_set";
    public const string WorkItemProgressSet = "work_item_progress_set";

    // Company holidays (company level, subject: the holiday; the change, its name and days in the payload)
    public const string HolidayChanged = "holiday_changed";

    // Hours ledger (subject: the person; no amounts)
    public const string HoursExcused = "hours_excused";
    public const string HoursExcuseRemoved = "hours_excuse_removed";

    /// <summary>Hours were logged where an excuse stood in for them, and the excuse gave way (actor: who logged).</summary>
    public const string HoursExcuseReduced = "hours_excuse_reduced";

    // Closed months reopened for logging (company-level; subject: none, the month and the day it stays open until in the payload)
    public const string MonthReopened = "month_reopened";
    public const string MonthReopenEnded = "month_reopen_ended";

    // Time off (subject: the person; the request, its days and whether it is paid in the payload). Only those who decide time off see them.
    public const string TimeOffRequested = "time_off_requested";
    public const string TimeOffWithdrawn = "time_off_withdrawn";
    public const string TimeOffApproved = "time_off_approved";
    public const string TimeOffDeclined = "time_off_declined";
    public const string TimeOffExpired = "time_off_expired";
    public const string TimeOffRejected = "time_off_rejected";

    /// <summary>A super admin changed approved time off's days or pay; the old ones and the reason are in the payload.</summary>
    public const string TimeOffChanged = "time_off_changed";

    /// <summary>Cancelled or cut short because the person left, moved out of Design or became an admin.</summary>
    public const string TimeOffEnded = "time_off_ended";

    public static readonly IReadOnlyList<string> TimeOff =
        [TimeOffRequested, TimeOffWithdrawn, TimeOffApproved, TimeOffDeclined, TimeOffExpired, TimeOffRejected, TimeOffChanged, TimeOffEnded];

    // Salary advances (company level, subject: the person; the advance and its status in the payload, never an amount).
    // Only those who see salaries or give advances see them.
    public const string SalaryAdvanceRequested = "salary_advance_requested";
    public const string SalaryAdvanceWithdrawn = "salary_advance_withdrawn";
    public const string SalaryAdvanceApproved = "salary_advance_approved";
    public const string SalaryAdvanceDeclined = "salary_advance_declined";
    public const string SalaryAdvanceRecorded = "salary_advance_recorded";
    public const string SalaryAdvanceMonthsChanged = "salary_advance_months_changed";
    public const string SalaryAdvanceCancelled = "salary_advance_cancelled";
    public const string SalaryAdvanceSettled = "salary_advance_settled";

    public static readonly IReadOnlyList<string> SalaryAdvance =
    [
        SalaryAdvanceRequested, SalaryAdvanceWithdrawn, SalaryAdvanceApproved, SalaryAdvanceDeclined, SalaryAdvanceRecorded,
        SalaryAdvanceMonthsChanged, SalaryAdvanceCancelled, SalaryAdvanceSettled,
    ];
}
