namespace LegalDesk.Platform.Identity.Contracts;

/// <summary>
/// The Permissions the platform checks (glossary: Permission; ADR-0036). A Profile grants a set of them; the User's Active
/// Profile decides what the User may do. Keys are stable: they are stored in each Tenant's profiles, so a key is never
/// renamed or reused. A new Permission is added here, to <see cref="All"/>, to the screen's labels
/// (<c>web/src/features/profiles/messages.ts</c>) and, when built-in Profiles should get it, to a migration that grants it.
/// </summary>
public static class Permissions
{
    // Administration
    public const string ProfilesManage = "profiles.manage";
    public const string ConfigurationManage = "configuration.manage";
    public const string DataIssuesManage = "data-issues.manage";
    public const string MigrationReportManage = "migration-report.manage";
    public const string PersonsMerge = "persons.merge";

    /// <summary>See every User's Exports at Administração › Exportações; never download them (ADR-0048 §8-9).</summary>
    public const string ExportsViewAll = "exports.view-all";

    // Registers
    public const string ClientsEdit = "clients.edit";
    public const string MattersEdit = "matters.edit";

    /// <summary>Full CPFs in the Clients export; without it they are masked (LGPD). Added for docs/ux/list-parity.md (ADR-0036 §8 amendment).</summary>
    public const string ClientsExportTaxIds = "clients.export-tax-ids";

    /// <summary>The main e-mail, phone and Social Profile in the Clients export; without it the file has no contact columns (LGPD, ADR-0035).</summary>
    public const string ClientsExportContacts = "clients.export-contacts";

    /// <summary>
    /// See full CPFs on screen and in the API (Clients, Persons, Payors, invoice contacts) and search by them; without it a CPF is
    /// masked (<c>***.456.789-**</c>) and CPF searches find nothing. A CNPJ is public company data and is never masked
    /// (ADR-0036 §11, LGPD; docs/specs/access-by-permission.md §3.3). Exports keep their own rule (<c>clients.export-tax-ids</c>).
    /// </summary>
    public const string PersonsViewTaxIds = "persons.view-tax-ids";
    public const string ProfessionalsManage = "professionals.manage";
    public const string ActivityTypesManage = "activity-types.manage";

    /// <summary>Create and change Work Groups: who leads whom, for what (ADR-0043 §6). Only the Administrator among the built-in Profiles.</summary>
    public const string WorkGroupsManage = "work-groups.manage";

    // Billing (ADR-0045; the billing-arrangements.* family goes to the built-in Administrador de faturamento, ADR-0036 §10)
    public const string BillingArrangementsEdit = "billing-arrangements.edit";

    /// <summary>
    /// Read Billing Arrangements (ADR-0036 §11; docs/specs/access-by-permission.md §3-4). Gates the Matters list's arrangements column,
    /// filter and export (billing-arrangements.md §7.1); the other reads it gates follow. The built-in Sócio revisor, Faturista,
    /// Administrador de faturamento and Administrador financeiro have it, and every Profile that edits arrangements or Fee Types.
    /// </summary>
    public const string BillingArrangementsView = "billing-arrangements.view";
    public const string BillingArrangementsFeeTypes = "billing-arrangements.fee-types";

    /// <summary>Code Sets and E-billing Profiles (ADR-0037; the ebilling.* family goes to the Administrador de faturamento, ADR-0036 §10).</summary>
    public const string EbillingManage = "ebilling.manage";

    /// <summary>See the Billing Issues list (ADR-0045 §11; spec billing-arrangements §13a). Faturista, Sócio revisor, Administrador de faturamento.</summary>
    public const string BillingIssuesView = "billing-issues.view";

    /// <summary>Dismiss Billing Issues with a reason, and reopen dismissed ones (spec §13a). Faturista.</summary>
    public const string BillingIssuesDismiss = "billing-issues.dismiss";

    /// <summary>
    /// Create and change Invoice Numbering Series and their reserved ranges at Administração › Séries de faturas (docs/specs/invoices.md
    /// §3.3, §3.13): the built-in Administrador de faturamento.
    /// </summary>
    public const string InvoiceSeriesManage = "invoice-series.manage";

    /// <summary>
    /// <b>Encaminhar</b> a reviewed Pre-bill for its Draft Invoices (docs/specs/prebill-review.md §3.3, §3.13; invoices.md §3.4.2). Faturista
    /// and Administrador de faturamento.
    /// </summary>
    public const string PrebillsForward = "prebills.forward";

    /// <summary>
    /// See the Minutas and Faturas menus, pages and downloads (docs/specs/invoices.md §3.13). Without it, a User still sees the documents
    /// of Pre-bills they reviewed or are the billing attorney of. Every <c>draft-invoices.*</c> and <c>invoices.*</c> Permission implies it.
    /// </summary>
    public const string InvoicesView = "invoices.view";

    /// <summary>Issue Draft Invoices from a Pre-bill forwarded for one (invoices.md §3.4). Faturista and Administrador de faturamento.</summary>
    public const string DraftInvoicesIssue = "draft-invoices.issue";

    /// <summary>
    /// Issue Invoices from a Pre-bill forwarded for one (invoices.md §3.1, §3.4.4); later also from approved Draft Invoices and to regenerate
    /// documents. Faturista and Administrador de faturamento.
    /// </summary>
    public const string InvoicesIssue = "invoices.issue";

    /// <summary>
    /// Issue Invoices from Draft Invoices that still await the Client's approval when the Tenant requires it (invoices.md §3.4.6, owner
    /// decision 2026-12-05, option B; SISJURI asks "emitir a fatura mesmo assim?"). Acts only together with <see cref="InvoicesIssue"/>,
    /// one Pre-bill at a time, after a confirmation naming those Drafts; recorded on the Pre-bill and each Draft. Administrador de
    /// faturamento.
    /// </summary>
    public const string InvoicesIssueUnapproved = "invoices.issue-unapproved";

    /// <summary><i>Reemitir</i> an Invoice: a new number and the Payor's current data, the same amounts (invoices.md §3.7.1, §3.7.5).</summary>
    public const string InvoicesReissue = "invoices.reissue";

    /// <summary>
    /// <i>Cancelar e corrigir</i> and <i>Cancelar e liberar lançamentos</i>: a Pre-bill's Invoices (invoices.md §3.7.2-§3.7.3, §3.7.5). The
    /// Faturista holds it too (owner decision 2026-12-03, O4).
    /// </summary>
    public const string InvoicesCancel = "invoices.cancel";

    /// <summary>Record the Client's approval of a Draft Invoice, and undo it (invoices.md §3.1).</summary>
    public const string DraftInvoicesApprove = "draft-invoices.approve";

    /// <summary>Cancel a Pre-bill's Draft Invoices and send it back for adjustment (invoices.md §3.1, §7 O2).</summary>
    public const string DraftInvoicesCancel = "draft-invoices.cancel";

    /// <summary>Read Rate Tables, Matter Rate Terms and Rate Rules (docs/specs/rates-and-valuation.md §3). A lawyer never has it.</summary>
    public const string RatesView = "rates.view";

    /// <summary>Change Rate Tables, Matter Rate Terms, Clients' default tables and Rate Rules; implies <see cref="RatesView"/>.</summary>
    public const string RatesEdit = "rates.edit";

    /// <summary>See the rate and value of Time Entries and every billing amount (ADR-0041; rates spec §3).</summary>
    public const string BillingViewAmounts = "billing.view-amounts";

    /// <summary>List, open and export Pre-bills (docs/specs/prebill-emission.md §3.12): every Pre-bill of the Tenant, a firm-wide billing record.</summary>
    public const string PrebillsView = "prebills.view";

    /// <summary>Cancel a Pre-bill in review, releasing its items (spec §3.2); apart from review, as LegalDesk 12's CANCELAR grant.</summary>
    public const string PrebillsCancel = "prebills.cancel";

    /// <summary>
    /// Review any Pre-bill (docs/specs/prebill-review.md §3.13): act on every section, and write Pre-bill-level and Payor-level
    /// instructions and invoice texts (§3.7). A section's own reviewer needs <see cref="PrebillsReviewOwn"/> for its section. Implies
    /// <see cref="PrebillsView"/> and everything <see cref="PrebillsReviewOwn"/> allows. Faturista and Administrador de faturamento.
    /// </summary>
    public const string PrebillsReviewEdit = "prebills.review-edit";

    /// <summary>
    /// Review one's own Matters on Pre-bills (docs/specs/prebill-review.md §3.2, §3.13; owner decision 2026-12-04): only Users whose
    /// Profiles grant it (or <see cref="PrebillsReviewEdit"/>) enter a section's reviewer flow at generation, receive a delegation or a
    /// second review; acting as the Section Reviewer needs it in the Active Profile at the time of the act. Sócio revisor, Gerente
    /// jurídico and Coordenador; never Advogado by default.
    /// </summary>
    public const string PrebillsReviewOwn = "prebills.review-own";

    /// <summary>
    /// Edit Total downward (docs/specs/prebill-review.md §3.5, §3.13): spread a lower total over a scope's Billable Time; later also
    /// reviewer discount lines. Sócio revisor, Faturista and Administrador de faturamento.
    /// </summary>
    public const string PrebillsLowerTotal = "prebills.lower-total";

    /// <summary>Edit Total upward (§3.5, §3.13); later also surcharge lines. Sócio revisor and Administrador de faturamento.</summary>
    public const string PrebillsRaiseTotal = "prebills.raise-total";

    /// <summary>Delegate sections reviewed by someone else, and take a section over (<i>Assumir</i>); one's own section needs <see cref="PrebillsReviewOwn"/> (or <see cref="PrebillsReviewEdit"/>) instead.</summary>
    public const string PrebillsDelegate = "prebills.delegate";

    /// <summary>Return a concluded section to its reviewer with an instruction (§3.2); later also recall and <i>Solicitar ajuste</i>.</summary>
    public const string PrebillsRecall = "prebills.recall";

    /// <summary>
    /// Change the Tenant's currencies, Exchange Rates and Correction Indexes, and import them now (docs/specs/billing-methods-m3b.md §3.5);
    /// reading them needs no Permission. Faturista, Administrador de faturamento and Administrador financeiro.
    /// </summary>
    public const string IndicatorsManage = "indicators.manage";

    /// <summary>Start, cancel and re-run own Pre-bill Batches (ADR-0047 §14); re-process Billing Issues.</summary>
    public const string PrebillBatchesRun = "prebill-batches.run";

    /// <summary>See every Pre-bill Batch of the Tenant, not only one's own (ADR-0047 §14).</summary>
    public const string PrebillBatchesViewAll = "prebill-batches.view-all";

    // Time
    public const string TimeEntriesRecord = "time-entries.record";
    public const string TimeEntriesViewAll = "time-entries.view-all";
    public const string TimeEntriesRecordForOthers = "time-entries.record-for-others";
    public const string TimeEntriesChangeBilledAs = "time-entries.change-billed-as";

    /// <summary>Set or change whether a Time Entry is billable; without it a new entry takes the default and an edit keeps the stored value (ADR-0036 §8 amendment, 2026-11-30).</summary>
    public const string TimeEntriesSetBillable = "time-entries.set-billable";

    // Time: exemptions from timesheet rules (LegalDesk 12 switched these rules off per profile, SIS_PERFIL_RULE)
    public const string TimeEntriesClosedMatter = "time-entries.closed-matter";
    public const string TimeEntriesClosedPeriod = "time-entries.closed-period";
    public const string TimeEntriesOverDailyCap = "time-entries.over-daily-cap";

    /// <summary>Create and end Cut-off Unlocks for anyone (ADR-0042 §4, §6).</summary>
    public const string TimeEntriesUnlockPeriods = "time-entries.unlock-periods";

    /// <summary>Create and end Reclassification Windows (ADR-0042 §4, §6).</summary>
    public const string TimeEntriesManageReclassification = "time-entries.manage-reclassification";

    /// <summary>
    /// Approve, reject and undo anyone's Time Entries, own included (ADR-0042 §5); without it only the worker's Work Group Leaders
    /// approve, never their own. The built-in Sócio revisor has it.
    /// </summary>
    public const string TimeEntriesApproveAny = "time-entries.approve-any";

    /// <summary>
    /// Approve, and undo an approval or rejection, on the User's routes (the team route today; the Matter route with ADR-0053).
    /// Leading a Work Group says whose time; this says what (ADR-0036 §11, docs/specs/access-by-permission.md).
    /// </summary>
    public const string TimeEntriesApprove = "time-entries.approve";

    /// <summary>Reject with reasons on the User's routes (ADR-0036 §11).</summary>
    public const string TimeEntriesReject = "time-entries.reject";

    /// <summary>Record, change and delete the time of the Professionals the User leads, as far as the Work Group's rights allow (ADR-0043 amendment 2026-12-01).</summary>
    public const string TimeEntriesEditTeam = "time-entries.edit-team";

    /// <summary>Create and end Cut-off Unlocks for the Members the User leads with the change right (ADR-0042 amendments).</summary>
    public const string TimeEntriesUnlockTeamPeriods = "time-entries.unlock-team-periods";

    /// <summary>Create a Cut-off Unlock for one's own Professional; replaces "the Active Profile is the Administrator" (ADR-0042 amendment 2026-12-01).</summary>
    public const string TimeEntriesUnlockOwnPeriods = "time-entries.unlock-own-periods";

    // Time: review by Matter (ADR-0053; docs/specs/time-review-by-matter.md §3.10). Billing actions take the Matter route
    // (Responsible Partner, Matter Reviewer, Other Reviewers) or billing-review-any; review edits take the Matter route.

    /// <summary>Mark entries reviewed (Billing Review) and undo it, on the Matter route (ADR-0053 §3). Sócio revisor.</summary>
    public const string TimeEntriesBillingReview = "time-entries.billing-review";

    /// <summary>The billing actions on any Matter's entries, never one's own (ADR-0053 §3, §6). Administrator only among built-ins.</summary>
    public const string TimeEntriesBillingReviewAny = "time-entries.billing-review-any";

    /// <summary>Set an entry's Billable Time on the Matter route (LegalDesk 12 <c>EditarTempoRevisado</c>). Sócio revisor.</summary>
    public const string TimeEntriesEditBillableTime = "time-entries.edit-billable-time";

    /// <summary>Edit the Narrative in review, also on approved entries, until a Pre-bill (LegalDesk 12 <c>EditarDescricao</c>). Sócio revisor.</summary>
    public const string TimeEntriesEditNarrative = "time-entries.edit-narrative";

    /// <summary>Transfer entries to another Matter on the Matter route (LegalDesk 12 <c>TransferirCaso</c>). Sócio revisor.</summary>
    public const string TimeEntriesTransfer = "time-entries.transfer";

    /// <summary>Change an entry's day on the Matter route (LegalDesk 12 <c>EditarData</c>). Sócio revisor.</summary>
    public const string TimeEntriesEditDay = "time-entries.edit-day";

    /// <summary>Record an entry for anyone on a Matter of the User's route, from Revisão por caso (LegalDesk 12 <c>NovoLancamento</c>). Sócio revisor.</summary>
    public const string TimeEntriesRecordOnReview = "time-entries.record-on-review";

    /// <summary>
    /// Set an entry's Productive Time in review, on Revisão por caso (Matter route) and, with the Pre-bill review, on the Pre-bill
    /// (LegalDesk 12 <c>HoraProdutiva</c>; docs/specs/prebill-review.md §3.11, §3.13). Sócio revisor, Faturista,
    /// Administrador de faturamento.
    /// </summary>
    public const string TimeEntriesEditProductiveTime = "time-entries.edit-productive-time";

    /// <summary>
    /// Change an entry's Activity Type on the Pre-bill review (LegalDesk 12 queue action TV, BackOffice <c>TROCAR_TIPO_ATIVIDADE</c>;
    /// docs/specs/prebill-review.md §3.4, §3.13). Sócio revisor, Faturista, Administrador de faturamento.
    /// </summary>
    public const string TimeEntriesChangeActivityType = "time-entries.change-activity-type";

    /// <summary>
    /// See how time is billed on the entries the User sees: Billable Time, the billed-as Professional, the billing status, on a
    /// Pre-bill, fixed-fee reviewed; filter, sort, export and chart by them (ADR-0036 §11, docs/specs/access-by-permission.md §3.3).
    /// The plain billable flag is shown to everyone who sees the entry.
    /// </summary>
    public const string TimeEntriesViewBilling = "time-entries.view-billing";

    /// <summary>See the Billable Time of one's own entries, without the rest of the billing details (owner, 2026-12-01; LegalDesk 12 <c>TIMESHEET_EXIBIR_TEMPO_REVISADO</c>).</summary>
    public const string TimeEntriesViewOwnBillableTime = "time-entries.view-own-billable-time";

    /// <summary>Every Permission, grouped by area, in the order the Profiles screen shows them.</summary>
    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(ProfilesManage, PermissionArea.Administration),
        new(ConfigurationManage, PermissionArea.Administration),
        new(DataIssuesManage, PermissionArea.Administration),
        new(MigrationReportManage, PermissionArea.Administration),
        new(PersonsMerge, PermissionArea.Administration),
        new(ExportsViewAll, PermissionArea.Administration),
        new(ClientsEdit, PermissionArea.Registers),
        new(MattersEdit, PermissionArea.Registers),
        new(ClientsExportTaxIds, PermissionArea.Registers),
        new(PersonsViewTaxIds, PermissionArea.Registers),
        new(ClientsExportContacts, PermissionArea.Registers),
        new(ProfessionalsManage, PermissionArea.Registers),
        new(ActivityTypesManage, PermissionArea.Registers),
        new(WorkGroupsManage, PermissionArea.Registers),
        new(BillingArrangementsView, PermissionArea.Billing),
        new(BillingArrangementsEdit, PermissionArea.Billing),
        new(BillingArrangementsFeeTypes, PermissionArea.Billing),
        new(EbillingManage, PermissionArea.Billing),
        new(BillingIssuesView, PermissionArea.Billing),
        new(BillingIssuesDismiss, PermissionArea.Billing),
        new(RatesView, PermissionArea.Billing),
        new(RatesEdit, PermissionArea.Billing),
        new(BillingViewAmounts, PermissionArea.Billing),
        new(PrebillsView, PermissionArea.Billing),
        new(PrebillsCancel, PermissionArea.Billing),
        new(PrebillsReviewEdit, PermissionArea.Billing),
        new(PrebillsReviewOwn, PermissionArea.Billing),
        new(PrebillsDelegate, PermissionArea.Billing),
        new(PrebillsLowerTotal, PermissionArea.Billing),
        new(PrebillsRaiseTotal, PermissionArea.Billing),
        new(PrebillsRecall, PermissionArea.Billing),
        new(PrebillBatchesRun, PermissionArea.Billing),
        new(PrebillBatchesViewAll, PermissionArea.Billing),
        new(IndicatorsManage, PermissionArea.Billing),
        new(PrebillsForward, PermissionArea.Billing),
        new(InvoicesView, PermissionArea.Billing),
        new(DraftInvoicesIssue, PermissionArea.Billing),
        new(DraftInvoicesApprove, PermissionArea.Billing),
        new(DraftInvoicesCancel, PermissionArea.Billing),
        new(InvoicesIssue, PermissionArea.Billing),
        new(InvoicesIssueUnapproved, PermissionArea.Billing),
        new(InvoicesReissue, PermissionArea.Billing),
        new(InvoicesCancel, PermissionArea.Billing),
        new(InvoiceSeriesManage, PermissionArea.Billing),
        new(TimeEntriesRecord, PermissionArea.Time),
        new(TimeEntriesViewAll, PermissionArea.Time),
        new(TimeEntriesRecordForOthers, PermissionArea.Time),
        new(TimeEntriesChangeBilledAs, PermissionArea.Time),
        new(TimeEntriesUnlockPeriods, PermissionArea.Time),
        new(TimeEntriesManageReclassification, PermissionArea.Time),
        new(TimeEntriesApprove, PermissionArea.Time),
        new(TimeEntriesReject, PermissionArea.Time),
        new(TimeEntriesApproveAny, PermissionArea.Time),
        new(TimeEntriesEditTeam, PermissionArea.Time),
        new(TimeEntriesUnlockTeamPeriods, PermissionArea.Time),
        new(TimeEntriesUnlockOwnPeriods, PermissionArea.Time),
        new(TimeEntriesViewBilling, PermissionArea.Time),
        new(TimeEntriesViewOwnBillableTime, PermissionArea.Time),
        new(TimeEntriesSetBillable, PermissionArea.Time),
        new(TimeEntriesBillingReview, PermissionArea.Time),
        new(TimeEntriesBillingReviewAny, PermissionArea.Time),
        new(TimeEntriesEditBillableTime, PermissionArea.Time),
        new(TimeEntriesEditNarrative, PermissionArea.Time),
        new(TimeEntriesTransfer, PermissionArea.Time),
        new(TimeEntriesEditDay, PermissionArea.Time),
        new(TimeEntriesRecordOnReview, PermissionArea.Time),
        new(TimeEntriesEditProductiveTime, PermissionArea.Time),
        new(TimeEntriesChangeActivityType, PermissionArea.Time),
        new(TimeEntriesClosedMatter, PermissionArea.TimeExemptions),
        new(TimeEntriesClosedPeriod, PermissionArea.TimeExemptions),
        new(TimeEntriesOverDailyCap, PermissionArea.TimeExemptions),
    ];

    public static bool IsKnown(string permission) => All.Any(p => p.Key == permission);
}

/// <summary>Where a Permission shows on the Profiles screen.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PermissionArea>))]
public enum PermissionArea
{
    Administration,
    Registers,
    Billing,
    Time,
    TimeExemptions,
}

public sealed record PermissionDefinition(string Key, PermissionArea Area);
