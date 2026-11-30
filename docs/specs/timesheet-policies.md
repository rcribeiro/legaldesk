# Spec: Timesheet Cut-off, Time Approval and exemptions (Time & Expense, slice 3)

ADR-0042 decides the model and ADR-0043 the Work Groups it relies on (`docs/specs/work-groups.md`). Legacy research: `docs/legacy/timesheet-policies-research.md` (LegalDesk 12 profiles, cut-off, review, Work Groups, Daily Hour Limits) and `docs/specs/time-entries.md` open questions 1 and 4, which this slice answers.

Abbreviations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `PCH` = `LD/Rule/Helpers/PeriodoCorteHelper.cs`, `O4` = `LD/Banco de dados/Oracle/Instalação LegalDesk 04 - Dados Oficiais.sql`.

**In:** the Cut-off setting and its enforcement, Cut-off Unlocks, Reclassification Windows, the Grace Window, Time Approval (approve, reject with reasons, resubmit, undo), the edit rules after approval, exemptions by permission, the Pre-load of all of these.
**Out:** the Daily Hour Limit, the Billing Increment and future days (ADR-0044), reviewed and productive time (Billing), shared entries, timers, notifications (they use Work Groups when the notification slice arrives).

## Cut-off (Tenant Setting)

| Field | pt-BR | en (UI) | es | Type | Rules |
|---|---|---|---|---|---|
| monthly | Corte mensal | Monthly close | Cierre mensual | on/off + tolerance | LegalDesk 12 `PERIODO_CORTE_MENSAL` |
| semiMonthly | Corte quinzenal | Semi-monthly close | Cierre quincenal | on/off + tolerance | New: 1–15 and 16–end of month |
| dayOfMonth | Corte no dia | Close on day | Cierre el día | 1–31 or off + tolerance | `PERIODO_CORTE_DATA`; beyond the month's length, its last day |
| weekly | Corte semanal | Weekly close | Cierre semanal | weekday or off + tolerance | `PERIODO_CORTE_SEMANAL`; the week is the 7 days ending the day before that weekday |
| rollingBusinessDays | Corte por dias úteis | Rolling close (business days) | Cierre móvil (días hábiles) | N ≥ 1 or off | `PERIODO_CORTE_N_DIAS`; no tolerance |
| requireCompleteDays | Bloquear com lacunas | Block while days are incomplete | Bloquear con días incompletos | yes/no | Only with rolling: `PERIODO_CORTE_N_DIAS_BLOQUEIO_POR_LACUNAS` |
| tolerance (each kind) | Tolerância | Grace period | Tolerancia | business days T ≥ 0 and optional time hh:mm | Closes at that time on the T-th business day after the period's last day (end of that day without a time); T = 0: end of the period's last day |
| rejectedGraceDays | Prazo para corrigir recusados | Days to fix rejected entries | Días para corregir rechazados | business days ≥ 0 | `CORTE_FLUXO_REVISAO`; 0 = until the end of the rejection day |

Defaults for new Tenants: everything off, grace 2 business days. It is a Tenant Setting of Time & Expense in the versioned configuration (ADR-0044 §1: keys `timeExpense.cutoff.*`, a change publishes a new version and is audited, never changed as a side effect of a draft or rollback), changed on Administração › Configurações by Profiles with `configuration.manage`.

**Calendar and clock.** Business days are Monday to Friday minus the holidays of the office of the entry's Professional in the entry's month (ADR-0033 periods, when offices exist); until then, the Tenant's holiday list. "Now" is the office's time zone (the Tenant's until offices exist).

**Checks** on create, edit, duplicate and delete of a Time Entry: refused with `period-closed` (naming the period and when it closed) when the new day or, on edit and delete, the stored day is closed for the entry's Professional. Approval actions never check it. The Timesheet shows a banner: "O período de 16 a 30/11 fecha em 02/12 às 12:00".

## Ways through a closed period

### Cut-off Unlock (Desbloqueio de período)

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| professional | Profissional | Timekeeper | Profesional | required |
| period | Período | Period | Período | a closed period of a kind in force (or a day range) |
| until | Válido até | Valid until | Válido hasta | date and time, in the future, at most 30 days ahead |
| reason | Motivo | Reason | Motivo | required |

Created by Users with **unlock periods**, or by the Professional's Work Group leaders with the time-entries purpose. It opens only that period for that Professional's entries, until `until`. Ending it early is allowed; nothing is deleted.

### Reclassification Window (Janela de reclassificação)

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| users | Usuários | Users | Usuarios | optional; empty = anyone who may edit those entries |
| client, matter | Cliente, Caso | Client, Matter | Cliente, Asunto | optional filters on the entry's current Matter |
| professional | Profissional | Timekeeper | Profesional | optional filter on the entry |
| from, to | Lançamentos de, até | Entries from, to | Registros desde, hasta | day range, required |
| until | Válido até | Valid until | Válido hasta | required |
| reason | Motivo | Reason | Motivo | required |

Within it, a closed-period entry may change **only** Matter, Activity Type, Narrative, internal note and billable flag; a change of day or minutes is still `period-closed`. Created by Users with **manage reclassification windows**.

### Grace Window for rejected entries

A Rejected entry can be edited or deleted by its worker (or whoever may record for them, ADR-0043) until the end of the `rejectedGraceDays`-th business day after the rejection, whatever the Cut-off says. Saving it resubmits it.

### Exemptions (Permissions on Profiles, ADR-0036)

| Permission | Lets a User |
|---|---|
| `time-entries.closed-period` | record, change and delete in closed periods (ADR-0036) |
| `time-entries.closed-matter` | record after a closed Matter's close date (ADR-0036, already wired) |
| `time-entries.blocked-matter` | record on a Matter with time entries blocked (new) |
| `time-entries.over-daily-cap` | exceed the Category's Daily Hour Limit (ADR-0036, ADR-0044 §4) |
| `time-entries.unlock-periods` | create Cut-off Unlocks for anyone (new) |
| `time-entries.manage-reclassification` | create Reclassification Windows (new) |
| `time-entries.approve-any` | approve or reject anyone's entries, own included (new) |
| `time-entries.record-for-others`, `time-entries.view-all` | record for and see anyone's time (ADR-0036); Work Groups grant the same per team without them |

The new keys join the `Permissions` catalogue (`Identity.Contracts`) with labels in three languages and, for built-in Profiles, the migration that grants them (Faturista and Sócio revisor get the exemptions; Sócio revisor `approve-any`), as ADR-0036 §4 requires. Only the **Active Profile**'s Permissions count. A save that used one records it on the entry's audit row (`exemptions: ["time-entries.closed-period"]`). Never exemptable: 24 hours a day, inactive Professional or Activity Type, future days outside the Complementary Time Client (ADR-0044 §5), frozen entries.

## Time Approval

| Field | pt-BR | en (UI) | es | Rules |
|---|---|---|---|---|
| approvalStatus | Revisão | Approval | Aprobación | Pending / Approved / Rejected (pt-BR UI: Pendente / Aprovado / Recusado, LegalDesk 12) |
| approvedBy, approvedAt | Aprovado por, em | Approved by, on | Aprobado por, el | set on approve |
| rejectedBy, rejectedAt, reasons, rejectionNote | Recusado por, em; Motivos; Observação | Rejected by, on; Reasons; Note | Rechazado por, el; Motivos; Nota | reasons from a Tenant Admin list (LegalDesk 12 `CAD_MOTIVO_REPROVACAO`), at least one |
| resubmittedAt, response | Reenviado em; Justificativa | Resubmitted on; Response | Reenviado el; Respuesta | set when the worker saves a Rejected entry |

**Actions** (`POST /api/time-entries/{id}/approval`, and in bulk on the review list): approve, reject, undo (back to Pending). Allowed for the worker's Work Group leaders with the time-entries purpose and for `approve-any`; never on one's own entries without `approve-any` (`cannot-approve-own`). Billed, written-off or pre-billed entries can't change approval. Every action goes to `time_entry_approval_history`.

**What stays editable:**

| State | Worker (or who records for them) | Reviewer |
|---|---|---|
| Pending | everything, under every rule including the Cut-off | approve, reject |
| Rejected | everything within the Grace Window; saving resubmits (→ Pending) | undo |
| Approved | nothing (`entry-approved`) | undo (→ Pending) |
| Billed, Written Off, on a Pre-bill, reviewed by billing | nothing (`entry-locked`) | nothing here (Pre-bill review) |

**Review screen** (Tempo › Revisão de horas): entries of the Professionals one may approve, filter chips (Professional, Matter, period, status), status tabs with counts (Pending, Rejected, Approved), bulk approve and reject, the reasons dialog. Rejection notifies the worker when notifications exist.

## API

`GET/PUT /api/time-entries/cutoff` (setting) and `GET /api/time-entries/cutoff/status?professional=` (open and closed periods, next closes, unlocks); `GET/POST /api/cutoff-unlocks`, `POST /api/cutoff-unlocks/{id}/end`; `GET/POST /api/reclassification-windows`, `POST /api/reclassification-windows/{id}/end`; `POST /api/time-entries/{id}/approval`, `POST /api/time-entries/approval` (bulk); `GET/POST /api/rejection-reasons`, `GET/PUT /api/rejection-reasons/{id}`. Problems: 422 `{ path, code, message }`; permission refusals 403.

## Acceptance Examples

Synthetic Tenant; holidays: 2027-01-01. Professionals BF (`bruno.lawyer`) and CF; Work Group "Contencioso" (time entries) with CF as leader and BF as member; a User "faturista" whose Active Profile (Faturista) has `record-for-others` and `closed-period`. Dates are in the Tenant's time zone.

1. **Monthly with tolerance.** Monthly on, 2 business days at 12:00. On 2026-12-02 11:59 BF records 60 minutes on 2026-11-27: accepted. At 12:00: refused `period-closed` ("novembro de 2026, fechado em 02/12/2026 12:00"). October is closed throughout December.
2. **Monthly without tolerance.** T = 0: on 2026-12-01 00:00 November is closed.
3. **Semi-monthly.** On, 1 business day at 18:00. 1–15 Dec 2026 closes on 2026-12-16 18:00; 16–31 Dec closes on 2027-01-04 18:00 (01/01 holiday, then the weekend).
4. **Day of month.** Day 25, T = 0: entries up to 2026-11-25 close at the end of 2026-11-25; on 2026-11-26 BF can't record 2026-11-25 but can record 2026-11-26.
5. **Weekly.** Monday, 0 business days at 12:00 (LegalDesk 12's default `0/12:00`): the week 2026-11-23 to 2026-11-29 closes on Monday 2026-11-30 12:00; with 1 business day, on Tuesday 2026-12-01 12:00. Closing on Saturday with 0 days: the week Saturday to Friday closes on Saturday at that time (ADR-0042 §2 amendment).
6. **Rolling.** 3 business days: on Wednesday 2026-12-02, 2026-11-27 and earlier are closed; 2026-11-30 is open.
7. **Two kinds together.** Monthly (2 days, 12:00) and weekly (Monday, 0 days, 12:00): on 2026-12-01 BF can't record 2026-11-27 (its week closed on 2026-11-30 12:00), although November is still open.
8. **Can't move out or in.** BF's Pending entry of 2026-10-30 (closed) can't be moved to 2026-12-01 nor deleted; an entry of 2026-12-01 can't be moved to 2026-10-30.
9. **Unlock.** CF (leader) unlocks November for BF until 2026-12-10 18:00 with a reason: BF records 2026-11-20 on 2026-12-09; on 2026-12-11 it is refused again. BF can't unlock his own period (403).
10. **Reclassification.** A window for the Client "Empresa Fictícia Ltda", entries 2026-10-01 to 2026-10-31, until 2026-12-15, for anyone: CF (leader, no `closed-period`) moves BF's 2026-10-20 entry from M1 to M2: accepted; changing its minutes: `period-closed`.
11. **Grace Window.** Grace 2 business days. CF rejects BF's 2026-11-10 entry on Thursday 2026-12-03 with reason "Descrição insuficiente": BF edits the Narrative on Monday 2026-12-07: accepted, the entry is Pending with `resubmittedAt`. Had BF waited until 2026-12-08, the edit would have been refused `period-closed`.
12. **Approval freezes.** CF approves BF's entry: BF's edit is refused `entry-approved`; CF undoes it: BF can edit (subject to the Cut-off).
13. **No self-approval.** CF approving his own entry: `cannot-approve-own`; a User whose Active Profile has `approve-any` can.
14. **Exemption.** The faturista records for BF on 2026-10-15 with `record-for-others` and `closed-period`: accepted; the audit row lists both exemptions. The same User can't record 25 hours on one day (`day-over-24h`).
15. **Approval isn't cut-off.** CF approves BF's 2026-10-20 entry on 2026-12-20 (October closed): accepted.

## Pre-load (LegalDesk 12)

| New | LegalDesk 12 | Rule |
|---|---|---|
| Cut-off setting | General-level `PERIODO_CORTE_MENSAL`, `_DATA`, `_N_DIAS`, `_SEMANAL`, `_TOLERANCIA`, `_TOLERANCIA_SEMANAL`, `_N_DIAS_BLOQUEIO_POR_LACUNAS`, `CORTE_FLUXO_REVISAO` (`O4:5932-6033`) | Tolerance `d/hh:mm`: T = d with its time for every kind (monthly and day-of-month: time ignored when d = 0, as `PCH:88-95`; weekly counted from the closing weekday, as `PCH:173-216`) |
| exemption Permission on a Profile | `SIS_PERFIL_RULE` rows with `RODAR='N'` for `TimesheetPeriodoCorte*`, `CasoEncerrado`, `CasoBloqueado`, `TimesheetEstagiario`; profile-level cut-off preferences that turn a kind off | On the Profile the identity Pre-load creates from that LegalDesk 12 profile (ADR-0036) |
| Readiness Scan finding | User- and screen-level cut-off preference overrides | No per-user policy here: the Tenant decides a Profile (Intentional Divergence `cutoff-user-override`) |
| reclassification_window | `FAT_EXCECAO_CORTE_TIMESHEET` | Professional → users (that Professional's User); `Ativo='N'` → ended |
| cutoff_unlock | `SIS_TSMONITOR_DESBLOQUEIO` | The month of its date, for that Professional; ended when `CORTE_PERMITE_EXCECAO_POR_DATA='N'` (LegalDesk 12 ignored them) |
| approval | `FAT_TIMESHEET.FLUXO_APROVACAO` (A/R/P), `MOTIVO_REPROVACAO`, `ID_PROFISSIONAL_REPROVACAO`, `DATA_REPROVACAO`, `DATA_REENVIO_REVISAO`, justification columns; `FAT_TIMESHEET_FLUXO_APROV` | Unknown values → Pending with a Data Issue |
| rejection_reason | `CAD_MOTIVO_REPROVACAO` | |

All these tables are archived (most already are, `docs/specs/time-entries.md`). **Intentional Divergences** to list in the Migration Report: monthly grace now applies to rejected entries (`cutoff-monthly-grace`); reclassification can't change minutes (`reclassification-minutes`); approval is not cut-off checked (`approval-not-cutoff`); self-approval needs a permission (`self-approval`).

## Open questions for the Domain Expert

None on the rules above: each comes from the LegalDesk 12 code cited in the research, or is a product-owner decision listed for confirmation (semi-monthly periods, reclassification without minutes, approval outside the Cut-off, no self-approval).

## Implementation plan (PR-sized, in order)

1. **Business-day calendar**: Tenant holiday list (later the office holidays of the Court Holiday Calendar) and `IBusinessDays` with tests. *(feature)*
   Built as the Calendar module (`src/Platform/Calendar`): Firm Holidays (dated or every year) kept on Administração › Feriados do escritório by `configuration.manage`, `IBusinessDays` (`Calendar.Contracts`) returning a pure `BusinessCalendar` (business days and the time zone), and `GET /api/business-days` for screens. One calendar per Tenant until offices exist. `IBusinessDays.GetAsync(office, ct)` takes an optional Office, ignored until Offices exist.
   **Decided (owner, 2026-11-30), later steps:** (a) **Firm Holidays per Office** once Offices exist: each holiday has a scope (national; state, by UF; municipal, by IBGE code; or the firm's own, for every Office or one), and an Office's calendar is national + its state + its municipality + the firm's own days; the Tenant-wide list migrates as firm-wide days; LegalDesk 12's `CAD_FERIADO.ID_ESCRITORIO` maps to the Office then. (b) **Import holidays** for a year: national holidays from BrasilAPI (`GET https://brasilapi.com.br/api/feriados/v1/{year}`), state and municipal sources to research; the screen shows what will be added and the User confirms; the usual rules apply (one holiday per day, `holiday-in-closed-period`).
2. **Cut-off setting and enforcement**: setting API and admin screen, `CutoffRules` (pure, every example above as a unit test), checks in Time Entry save/delete, status endpoint and Timesheet banner, Feature Guide. *(feature)*
   Built: settings `timeExpense.cutoff.{monthly, semiMonthly, dayOfMonth, weekly, rollingBusinessDays}` with `…ToleranceDays` (0–30) and `…ToleranceTime` (`HH:mm`) per kind, changed through `/api/configuration/settings` (no separate `GET/PUT /api/time-entries/cutoff`); `CutoffRules` (examples 1–7 as unit tests); `period-closed` on create, edit, duplicate and delete (examples 8, 14 in part); `GET /api/time-entries/cutoff/status`; the Timesheet banner; the Pre-load of the general `PERIODO_CORTE_*` preferences (`time-expense.cutoff`). A save that changes only the billed-as Professional is not Cut-off checked (a billing correction, like approval; ADR-0042 §3 amendment). `period-closed` carries `params` `from`, `to` and `closedAt` (ISO, the firm's offset), which the screen words in three languages. Firm Holidays that would move a close are refused (`holiday-in-closed-period`, ADR-0042 consequences). **Deferred:** `requireCompleteDays` (LegalDesk 12 lacunas, which locks a Professional out until a Cut-off Unlock exists: it ships with step 4), `rejectedGraceDays` (step 3), recording the exemption used on an audit row (no Time Entry audit trail yet), profile/user-level overrides (identity Pre-load).
3. **Time Approval**: fields, history, rejection reasons, approve/reject/undo/resubmit, Grace Window, review screen. Needs Work Groups (work-groups plan step 2) for who approves; until then `approve-any` only. *(feature)*
4. **Unlocks and Reclassification Windows**: entities, screens, enforcement, audit of exemptions. *(feature)*
   Built: `cutoff_unlock` and `reclassification_window` (TimeExpense), `/api/cutoff-unlocks` and `/api/reclassification-windows` (create, list by in effect/ended, `POST …/{id}/end`), enforcement in Time Entry save/delete (an unlock reopens a Professional's day range; a window allows only Matter, Activity Type, Narrative, note and billable changes on closed entries, never delete), Permissions `time-entries.unlock-periods` and `time-entries.manage-reclassification` (step 5 for these two: catalogue, labels, granted to the built-in Sócio revisor and Faturista by `GrantCutoffExceptionPermissions`), Tempo › Desbloqueios e reclassificações, status endpoint fields `unlocks` and `reclassification`. Review (2026-11-30): window Users are a child table of known Users (`reclassification_window_user`, `unknown-user`); ending needs the version read (409 when stale); unlocks and windows cover closed days only (`range-not-closed`, `nothing-closed`), at most 92 days / a year (`range-too-long`); deadlines are typed in the firm's time zone; nobody unlocks their own days unless acting as the Administrator (`unlock-own-days`); every save through an unlock, window or `closed-period` is audited in `time_entry_cutoff_use`. **Not yet:** Work Group leaders creating unlocks (needs Work Groups), a screen showing the audit, the Pre-load of `SIS_TSMONITOR_DESBLOQUEIO` and `FAT_EXCECAO_CORTE_TIMESHEET` (step 6).
5. **Permissions**: add the new keys to the catalogue and built-in Profiles (ADR-0036 §4) and check them in the rules above. *(feature)*
6. **Pre-load** of settings, exceptions, unlocks, approvals and reasons, with the divergences. *(feature)*
