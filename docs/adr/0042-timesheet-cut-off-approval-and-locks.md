# Timesheet Cut-off, Time Approval and what stays editable

> **§2 ("until offices exist, the Tenant's") and the consequences on holidays amended by ADR-0054:** Firm Holidays have a Holiday Scope and each Office has its own calendar; a Professional's day uses the Office of that month's Professional Period; national holidays are computed from the law instead of imported from BrasilAPI.

> **§3-§5 amended by ADR-0053:** Time Approval is the *quality* review, and may also be done by the entry's Matter route; a separate Billing Review (Pending / Reviewed) by the Matter route freezes the billing fields. Approved freezes the record but no longer the billing fields; billing actions (Billable Time, billable flag, mark reviewed) are never Cut-off checked, so a Reclassification Window no longer covers the billable flag; "marked reviewed by billing" in §5 is LegalDesk 12's fixed-fee review lock, not the Billing Review.

Firms close their timesheets so that hours are final for billing, payroll and management. LegalDesk 12 has four cut-off rules (monthly, from a day of the month, rolling N business days, weekly), each with its own preference and tolerance, a reclassification exception, a monitor unlock, a grace window for rejected entries (missing from the monthly rule), and a review flow that freezes approved entries (`docs/legacy/timesheet-policies-research.md` §2-§3). Exemptions for administrators and billing clerks are configured per profile (`SIS_PERFIL_RULE`, profile preferences), not built in. The product owner asked to keep these rules unless a better, more flexible way exists, and to add semi-monthly periods, which many firms use.

## Decision

1. **A Cut-off** (glossary) is a Tenant Setting made of one or more **period kinds**, each with a tolerance; a day is closed when **any** enabled kind has closed it, as in LegalDesk 12 where monthly and weekly can both be on:
   - **monthly:** each calendar month;
   - **semi-monthly:** the 1st to the 15th, and the 16th to the end of the month (new);
   - **from a day of the month D:** periods end on day D (the month's last day when shorter);
   - **weekly:** seven days ending the day before a chosen weekday;
   - **rolling N business days:** a day is closed once it is N business days before today; optionally also while any earlier business day of the month is below the Professional's expected hours (LegalDesk 12 "lacunas").
2. **Tolerance** is T business days and an optional time: a period closes at that time on the T-th business day after its last day (end of that day without a time); T = 0 closes it at the end of its last day.
   *Amendment (2026-11-30, review of the first slices):* the **weekly** close counts its tolerance from its **closing weekday** (the day after the week), as LegalDesk 12 does (`PeriodoCorteHelper.GetDateTimeCorteSemanal`, `DiaUtilHelper.ProxDiaUtil`): T = 0 closes at the time (00:00 without one) on the closing weekday itself, even when it is a weekend day or a holiday; T ≥ 1 on the T-th business day after it. LegalDesk 12's `d/hh:mm` then maps as it is, with no divergence. Business days and "now" are the **office calendar and time zone of the entry's Professional** in the entry's month (ADR-0033); until offices exist, the Tenant's.
3. **What is checked.** Creating, editing or deleting a Time Entry is refused when its day is closed, and an edit also when its **stored** day is closed: an entry can't be moved out of, or into, a closed period (`period-closed`). Approval actions (approve, reject, undo) change only approval fields and are never subject to the Cut-off.
   *Amendment (2026-11-30):* neither is a save that changes **only the billed-as Professional** (ADR-0036 §8): it is a review or billing correction made by the billing clerk or a reviewing partner, like approval, and it changes no recorded fact of the timekeeper (day, minutes, Matter, Narrative).
4. **Ways through a closed period**, each recorded with who, when and why:
   - a **Cut-off Unlock**: a reviewer reopens one closed period for one Professional until a deadline (LegalDesk 12 `SIS_TSMONITOR_DESBLOQUEIO`, which opened the whole month);
   - a **Reclassification Window**: lets named Users (or anyone) move closed-period entries of a Client or Matter and day range to another Matter or Activity Type, or fix the Narrative and billable flag, until a deadline; never the day or the minutes (LegalDesk 12 `FAT_EXCECAO_CORTE_TIMESHEET` blocked only the day);
   - a **Grace Window** for rejected entries: the worker can edit a rejected entry for G business days after the rejection, in every period kind (LegalDesk 12 had no grace in the monthly rule);
   - the Permission `time-entries.closed-period` on the User's Active Profile (below).
   *Amendment (2026-11-30, review of the first slices):* an unlock or window covers only days closed when it is created, at most 92 days for an unlock and a year for a window; its deadline is typed in the firm's time zone; a window names known Users only (none: anyone). **Nobody unlocks their own Professional's days** unless their Active Profile is the Administrator (`unlock-own-days`). Every save that goes through an unlock, a window or `time-entries.closed-period` is recorded on the entry (`time_entry_cutoff_use`: action, who, when, which unlock or window or Permission, and its reason).
5. **Time Approval** (glossary): an entry is Pending, Approved or Rejected (with reasons). Approving and rejecting is done by the leaders of the worker's Work Groups (ADR-0043) or by Users with `time-entries.approve-any`; never one's own entries without that permission.
   - **Approved:** frozen for everyone except the approval fields, which a reviewer can undo from the review screen (back to Pending).
   - **Rejected:** editable or deletable by the worker (or whoever may record for them) within the Grace Window, even in a closed period; saving it **resubmits** it (Pending, `resubmittedAt`).
   - **Billed, Written Off, on a Pre-bill, or marked reviewed by billing:** frozen, as today (`entry-locked`).
6. **Exemptions are Permissions on Profiles** (ADR-0036), not per-user settings or rule switches; only the Active Profile's count. ADR-0036 already names `time-entries.closed-period`, `time-entries.closed-matter`, `time-entries.over-daily-cap`, `time-entries.record-for-others` and `time-entries.view-all`; this ADR adds `time-entries.blocked-matter`, `time-entries.unlock-periods`, `time-entries.manage-reclassification` and `time-entries.approve-any`. Every save that used an exemption records which one in the entry's audit trail. Never exemptable: 24 hours a day, inactive Professional or Activity Type, future days outside the Complementary Time Client (ADR-0044 §5), frozen entries.
7. **Migration.** LegalDesk 12's general cut-off preferences become the Tenant's Cut-off; profile-level overrides and `SIS_PERFIL_RULE` rows that switch the cut-off rules off become the matching exemption Permission on the Profile created from that LegalDesk 12 profile; user-level overrides are reported in the Readiness Scan for a decision; exceptions, unlocks, approval states and reasons are migrated, and every table is archived.

## Considered options

- **One period kind per Tenant.** Simpler, but LegalDesk 12's default configuration has monthly and weekly on together; migrating it would change behaviour.
- **Per-profile and per-user cut-off preferences, as LegalDesk 12.** Rejected: five override levels nobody can audit. Profiles with Permissions answer "who may record in a closed period" in one place.
- **Let reclassification change minutes too, as LegalDesk 12.** Rejected: the Cut-off exists so recorded hours stop moving; billing adjusts billable time in Pre-bill review, not by editing the timekeeper's record.
- **Cut-off also for review edits, with a reviewer grace window** (LegalDesk 12 `DataReenvioRevisao`). Rejected: approving and rejecting do not change the recorded facts, so they need no window.

## Consequences

- Business days need an office calendar: the Court Holiday Calendar's office holidays (ADR-0020 consequences). A minimal Tenant holiday list comes first if that slice is later.
- *Decided (owner, 2026-11-30):* holidays are **per Office** (a São Paulo holiday may not be one in Rio de Janeiro). Once Offices exist, Firm Holidays get a **scope**: national, state (UF) or municipal (IBGE code), plus days of the firm itself; an Office's calendar is the national days + its state's + its municipality's + the firm's own (for all Offices or for that Office). The single Tenant-wide list is the interim. `IBusinessDays.GetAsync` already takes an optional Office, ignored until then, so callers don't change. Firms enter a year's holidays in advance: an **import** of holidays (national ones from BrasilAPI `/api/feriados/v1/{year}`; state and municipal sources to research) is planned, never a silent sync: imported days are reviewed and saved like typed ones, under the same rules.
- Holidays count in tolerances and in the rolling close, so changing one could move a close that already happened. While a Cut-off is on, a Firm Holiday on or before the day of the latest close can't be created, changed or deleted, nor a yearly one whose change would reopen a closed day (`holiday-in-closed-period`, through `IFirmHolidayGuard`): closed periods never reopen. *(Added 2026-11-30.)*
- Tolerances map from LegalDesk 12's `d/hh:mm` as they are: the weekly one counts from the closing weekday, as there (§2 amendment). LegalDesk 12's monthly tolerance with 0 days ignores the time; so does T = 0 here. Other edge cases are listed as Intentional Divergences in the Spec.
- Self-approval without permission is refused, which LegalDesk 12 allowed: an Intentional Divergence.

## Amendment (2026-11-30): Cut-off Unlocks by Work Group Leaders

*Decided by the coordinator on the review of ADR-0043's second slice; to be confirmed by the product owner.*

Without `time-entries.unlock-periods`, a User may create a Cut-off Unlock for a Professional only when all of these hold on the unlock's first and last day: their Active Profile holds `time-entries.record`; they lead that Professional as a **Member** (never a fellow Leader) in an active Work Group with the time-entries purpose whose rights over members include **change**; and that Professional leads no such group the User is in (no mutual unlocking between two people who review each other). Such a User lists and ends only the unlocks of the Members they lead. Every unlock keeps who created it, when and why, as in §4.

## Amendment (2026-11-30): Time Approval as built

*Decided by the coordinator on the review of the Time Approval slice; to be confirmed by the product owner.*

- **The Grace Window keeps the entry where it is.** It lets a Rejected entry change on its own closed day only while it keeps its Professional and its day (minutes, Matter, Activity Type, Narrative and the rest may change), or be deleted; moving it to another day or Professional is checked against the Cut-off as any change (`period-closed`), so it never takes an entry out of a closed period.
- **The Grace Window is not the reviewer's.** The User who rejected an entry can't use its Grace Window to change or delete it on a closed day (`grace-not-for-reviewer`); the worker, or whoever may record for them, can. This closes a reject-then-edit way around the Cut-off.
- **`time-entries.approve-any` also shows everyone's time**, as `time-entries.view-all` does (ADR-0036): who may approve anyone's time must be able to open it. Leaders approve through Work Groups only while their Active Profile holds `time-entries.record`, as for every right through a group.

## Amendment (2026-11-30): answering a rejection is resubmitting it

*Decided by the product owner.*

A worker who disagrees with a rejection answers by saving the entry with a response; that resubmits it (Pending). There is no separate "justify" action and no reviewer's decision on a justification, as LegalDesk 12 had (`SITUACAO_JUSTIFICATIVA`): the reviewer approves or rejects the resubmitted entry again, and finds the answered ones with the review screen's **Com resposta** filter (index-backed; docs/specs/timesheet-policies.md). The Pre-load brings LegalDesk 12's justified rejections still awaiting a decision as Pending, with the justification as the response and the rejection kept (Intentional Divergence `justified-rejection-pending`).

## Amendment (2026-12-01): authority by Permission

Product owner, with ADR-0036 §11. Where this ADR and its amendments let a Leader act because their Active Profile holds `time-entries.record` (approving, rejecting and undoing through Work Groups; Cut-off Unlocks for led Members), the Permission is now the action's own: `time-entries.approve`, `time-entries.reject`, `time-entries.unlock-team-periods`; the Work Group conditions are unchanged. "Nobody unlocks their own Professional's days unless their Active Profile is the Administrator" becomes "unless their Active Profile holds `time-entries.unlock-own-periods`" (the Administrator has it; no other built-in Profile).
