# Spec: Review by Matter, Billing Review and Billable Time (Time & Expense, slice 3b)

**Status:** Accepted 2026-12-01 (product owner, with the Domain Expert's answers of 2026-11-30 and 2026-12-01). ADR-0053 decides the model; it amends ADR-0034, ADR-0036 §8, ADR-0041 §1 and ADR-0042 §3-§5 where it names them. This Spec extends the Time Approval of `docs/specs/timesheet-policies.md` (merged in #109/#110) and changes `docs/specs/time-entries.md` (billable flag and billed-as). Wording follows `GLOSSARY.md` and `docs/terminology.md`; legacy evidence is cited as `file:line` (ADR-0014).

**Why a new Spec and not `timesheet-policies.md`:** that Spec is about the Cut-off and the team's quality loop and is already long; this slice adds a second state, a second screen, a new field on every entry, a list on the Matter (Legal) and a Billing setting, and changes three modules. Keeping it apart lets each Spec be read in one sitting, and avoids conflicts with the open Time Approval follow-ups (#113). `timesheet-policies.md` and `time-entries.md` point here for everything below.

Abbreviations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `DDL` = `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`, `O4` = `LD/Banco de dados/Oracle/Instalação LegalDesk 04 - Dados Oficiais.sql`, `RTC` = `LD/WebAPI/Controllers/OData/RevisaoTimesheetPorCasoViewsController.cs`, `RT` = `LD/WebAPI/Controllers/OData/RevisaoTimesheetViewsController.cs`.

## 1. Status and scope

**In:** Billable Time on every Time Entry (field, rules, lists, totals, Pre-load); Billing Review (state, actions, history, undo); the Matter route (Responsible Partner, Matter Reviewer, Other Reviewers, a new list on the Matter); quality actions on the Matter route; the per-action Permissions and their built-in grants; the **Revisão por caso** screen and the changes to **Revisão de horas** and the **Timesheet**; review edits (transfer to another Matter, Narrative, day, record an entry on the Matter); the Tenant Settings `timeExpense.justifyBillableCuts`, `timeExpense.showBillableTimeOnTimesheet` and `billing.holdPrebillsUntilTimeReviewed`; the Pre-load of `HORA_REVISADA`, approval routes, `REVISAO_FATURAMENTO`, `CAD_CASO_REVISORES` and `FAT_TIMESHEET_CORTE_LOG`.

**Out (later slices, names reserved here):** Productive Time (`HORA_PRODUTIVA`, management reports); write-off from the review screens (needs Billing's write-off model); the Activity Type's "zero Billable Time" (`ZERAR_TEMPO_REVISADO_TS`, with Billing's non-billable Activity Types); Narrative edits after billing; the Pre-bill line's own edits (Pre-bill review Spec); the fixed-fee review (`RevisaoTimesheetFixoViewsController`, Fixed Fee Spec).

**In plain words.** Every entry now has two times: the time the lawyer **worked**, which only the lawyer (or whoever records for them) changes, and the time the Client will be **billed**, which starts equal and which the Matter's partner may cut or raise without touching what the lawyer recorded. Two reviews run side by side: the team Leader (or the Matter's partner) checks that the entry is **right** and approves or rejects it, as today; the Matter's partner and reviewers check **what to bill** and mark the entry reviewed. Neither waits for the other. Billing reads the billed time; a firm may choose to hold a Client's Pre-bill until its time is reviewed.

## 2. Terms

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Worked Time | Tempo trabalhado | Worked time | Tiempo trabajado | The minutes the Professional recorded (`duration_minutes`; LegalDesk 12 `HORA_TRABALHADA`) |
| Billable Time | Tempo revisado | Billable time | Tiempo facturable | The minutes billed; follows Worked Time until a reviewer sets it (LegalDesk 12 `HORA_REVISADA`, "Tempo revisado"; SISJURI `TEMPO_FATU`) |
| Billing Review | Revisão por caso (Pendente / Revisado) | Matter review (Not reviewed / Reviewed) | Revisión por asunto (pendiente / revisado) | The Matter route's check of what an entry bills |
| Other Reviewers (of a Matter) | Outros revisores | Additional reviewers | Otros revisores | Professionals besides the Responsible Partner and the Matter Reviewer who review the Matter's time (LegalDesk 12 "Revisores do Caso", `CAD_CASO_REVISORES`) |
| Matter route / team route | Pelo caso / pela equipe | By matter / by team | Por asunto / por equipo | Why a User may act on an entry (ADR-0053 §3); UI words only on the review screens |

LegalDesk 12 labels: *Revisão de Timesheet por Caso* (screen, `O4`, `LD/.ia/manual-cadastros/index.html:475`), *Editar Tempo Revisado* (`O4:2464`), *Tempo revisado*/*Tempo trabalhado* (`LD/.ia/manual-advogado`). "Revisão por caso" is the menu name LegalDesk 12 users know shortened; "Revisado" is the status word LegalDesk 12 uses for billing (`REVISAO_FATURAMENTO`, DDL:10658 "revisado pela tela de faturamento"). In en, "Billable time" (North American billing: "billable hours" vs "worked hours"); `docs/terminology.md`'s former en "adjusted time" is replaced. In es, *tiempo facturable* (South American legal software says *horas facturables*); *tiempo revisado* is a literal translation and avoided.

## 3. Behaviour

### 3.1 Model

New on `time_entry` (Time & Expense):

| Field | Column | Type | Rules |
|---|---|---|---|
| billableMinutes (set) | `billable_minutes` | int, nullable | null = follows Worked Time; 0 to 1,440 (CHECK `HasRange`); set only by a billing action or the Pre-load |
| billableMinutes (effective) | — | derived | `billable_minutes ?? duration_minutes`; what every list, total, export, Dataset, valuation and Pre-bill reads |
| billingReviewStatus | `billing_review_status` | text, NOT NULL, default `Pending` | `Pending` / `Reviewed` (CHECK `HasAllowedValues`) |
| billingReviewedBy, billingReviewedAt | `billing_reviewed_by`, `billing_reviewed_at` | sign-in, instant | set on mark reviewed, cleared on undo and reset |

`duration_minutes` keeps its name in the database (released); the domain property `Minutes` is renamed `WorkedMinutes` in code and the API field `minutes` stays (documented as Worked Time) to keep clients working.

The legacy `reviewed` column (`REVISAO_FATURAMENTO`, set by LegalDesk 12's fixed-fee review) keeps locking the entry as today; its domain property is renamed `FixedFeeReviewed` so it is never confused with Billing Review. The Fixed Fee slice will own it.

**On the Matter (Legal):** `matter_reviewer` (`matter_id`, `professional_id`, `added_by`, `added_at`, `legacy_source`, `legacy_id`), primary key (`matter_id`, `professional_id`), index (`professional_id`); foreign key to `matter` in Legal's migration, to `professional` in a Time & Expense migration (ADR-0051 §2-3). At most 20 per Matter (`too-many-reviewers`); each an active Professional (any Category; LegalDesk 12 doesn't restrict it); the Responsible Partner and the Matter Reviewer are not repeated there (`already-reviewer`). Changed with `matters.edit`, on the Matter screen ("Outros revisores", a Professional multi-picker), audited with the Matter. **Matters list:** filter `reviewerAny` (the Professional is Responsible Partner, Matter Reviewer or Other Reviewer; `in` only, through the read model below) and export column "Outros revisores" (names joined with "; ", resolved per export batch through `IProfessionalDirectory`, ADR-0051 §5); no sort (a list of names).

**Matter review route (read model, Time & Expense):** `matter_review_route` (`matter_id`, `professional_id`, `role` ∈ responsible / reviewer / other, `matter_code`, `client_id`), primary key (`professional_id`, `matter_id`, `role`), indexes (`professional_id`, `matter_code`, `matter_id`) and (`matter_id`). Legal calls `IMatterReviewRouteHandler.OnMatterReviewersChangedAsync(matterId, code, clientId, responsible, reviewer, others)` (`Legal.Contracts`, implemented by Time & Expense, the pattern of `IPersonsMergedHandler`) after saving a Matter whose Responsible Partner, Matter Reviewer, Other Reviewers, code or Client changed (Matter Code rewrites included, ADR-0052), in the same unit of work; a nightly reconciliation (Worker, per Tenant) pages Legal's Matters through `IMatterDirectory` by id (keyset, 1,000 at a time) and repairs differences (logged, metric `time_review.route_repaired`); the Pre-load rebuilds it after Legal's step 205. It is never a source of truth: authorization re-reads the Matter's current reviewers for the entries it acts on (`IMatterDirectory.ReviewersAsync`, new), so a stale row can only hide or show a line, never let an action through.

**History:** `time_entry_approval_history` gains `kind` (`quality` / `billing`, NOT NULL, default `quality`, CHECK) and `changes` (JSON, `JsonColumn`: `[{ field, before, after }]`). Actions: quality `approve`, `reject`, `undo`, `resubmit` (as built); billing `mark-reviewed`, `undo-review`, `review-reset`, `billable-time`, `billable`, `billed-as` (interim, §3.4), `edit-narrative` (a billing reviewer's Narrative edit, before and after); record edits by a reviewer `transfer`, `edit-day` (kind `quality`, because they change the record). `Text` holds the justification of a cut (§3.4).

### 3.2 Billable Time rules

1. **Follows Worked Time** while `billable_minutes` is null: a new entry, a Duplicate and every edit of Worked Time keep it null, so the effective value is the Worked Time.
2. **Set by a billing action** (§3.4) to a typed time: parsed and rounded **up** to the Billing Increment by `Durations` / `duration.ts` (the same `tests/conformance/durations.json` cases as Worked Time); 0 is allowed (bill nothing, keep the work billable for reports); more than the Worked Time is allowed (Domain Expert, 2026-11-30) and the screens mark it "acima do trabalhado" (en "above worked", es "por encima de lo trabajado"); above 1,440 is `out-of-range`. Sending the Worked Time sets it explicitly (it stops following). Sending `null` makes it follow again.
3. **Never re-rounded:** a stored Billable Time doesn't change when the Billing Increment changes (ADR-0044 §2). A migrated value keeps its legacy whole minutes (§6).
4. **Worked Time edits don't move a set Billable Time.** Bruno's 120 minutes cut to 90 stay 90 when Bruno corrects his time to 130 (LegalDesk 12 `TimesheetHoraRevisada.cs:88-95` does the same while the values differ). **A move to another Matter clears it** (owner, 2026-12-01): a set Billable Time was a decision about the old Matter's bill, so when the timekeeper (or whoever records for them) moves the entry to another Matter it follows its Worked Time again; a change of day on the same Matter keeps it. (The reviewer's transfer, step 7, applies the same rule unless decided otherwise then.)
5. **Daily rules** (24 hours, Daily Hour Limit, Hours Target, Missing Time) read Worked Time only.
6. **Totals:** the Timesheet and lists show "Tempo trabalhado" (sum of Worked Time) and "Tempo cobrável" (sum of effective Billable Time of billable entries; en "Billable", es "Facturable"); Decimal Hours from each total (ADR-0044 §3). Today's "billable total" (Worked Time of billable entries) is replaced.
7. **Timesheet display:** the lawyer never edits Billable Time. With `timeExpense.showBillableTimeOnTimesheet` (default off, LegalDesk 12 `TIMESHEET_EXIBIR_TEMPO_REVISADO`, `O4:4989` default N) the Timesheet shows it read-only per entry and in the totals; off, it shows only Worked Time and the billable total is hidden from Users without a route or `view-all` (TODO: `time-entries.view-billing` from the permissions audit replaces `view-all` here once it ships).

### 3.3 State machines

**Quality (Time Approval)**, unchanged except who (§3.5):

```
           approve                    reject (reasons)
 Pending ─────────────► Approved     Pending ─────────────► Rejected
    ▲   ◄───────────── undo             ▲  ◄──── undo ────────┘
    └──────── resubmit (worker saves within the Grace Window or open period) ──┘
```

**Billing Review:**

```
           mark reviewed
 Pending ─────────────────► Reviewed
    ▲  ◄───── undo-review ─────┘
    └───── review-reset (a save changed the record: anything but the internal note)
```

**How they interact** (`L` = `TimeEntry.Locked`: Billed, Written Off, on a Pre-bill, fixed-fee reviewed):

| Action | Allowed when | Refused with | Effect on the other state | Cut-off |
|---|---|---|---|---|
| Worker edit / delete | not L, not Approved | `entry-locked`, `entry-approved` | Rejected → Pending (resubmit); Reviewed → Pending (`review-reset`) unless only the note changed | checked; Grace Window for Rejected |
| Approve / reject / undo | not L; approve/reject from Pending, undo from Approved or Rejected | `entry-locked`, `invalid-approval-status` | none | never |
| Mark reviewed | not L, Billing Pending, quality not Rejected | `entry-locked`, `invalid-review-status`, `entry-rejected` | none | never |
| Undo billing review | not L, Billing Reviewed | `entry-locked`, `invalid-review-status` | none | never |
| Set Billable Time / billable flag / billed-as (interim) / edit Narrative (Matter route) | not L, Billing Pending (any quality state, Approved included) | `entry-locked`, `entry-billing-reviewed` | none: never changes the approval, never resets the Billing Review (the editor is the billing reviewer doing it) | never |
| Transfer / edit day (review edits) | not L, not Approved | `entry-locked`, `entry-approved` | Reviewed → Pending (`review-reset`); quality unchanged (a reviewer's edit is not a resubmission) | checked (both days for a day change); unlock, Reclassification Window or `closed-period` |
| Record an entry on the Matter | rules of a new entry | as `time-entries.md` | new entry: Pending / Pending | checked |
| Put on a Pre-bill | billable, Unbilled, not on a Pre-bill; with the hold setting, every billable entry of the unit Reviewed | Billing Issue `time-not-reviewed` | the entry becomes L; the Pre-bill line keeps both states for display | — |

**Grace Window:** only a quality rejection opens it, whoever rejected (team or Matter route), as today. **Freeze summary:** Approved freezes the record; Reviewed freezes the billing fields; L freezes everything. An entry Approved and Reviewed changes only through an undo.

### 3.4 Billing actions

Through `POST /api/time-entries/billing-review` (§3.8), each entry answered on its own:

- **Mark reviewed** / **undo**: needs `time-entries.billing-review`.
- **Set Billable Time** (`billableMinutes`: a number or `null` to follow): needs `time-entries.edit-billable-time`. When `timeExpense.justifyBillableCuts` is on (default off; LegalDesk 12 `JUSTIFICA_CORTE_HORAS`, `O4:6039` default N, `LD/Web/Areas/Faturamento/Scripts/RevisaoTimesheet/edit.timesheet.js:1037-1071`), lowering the effective Billable Time below the Worked Time needs a justification (≤ 2,000; `justification-required`), stored on the history row as LegalDesk 12 logs it (`FAT_TIMESHEET_CORTE_LOG`).
- **Mark billable / non-billable**: needs `time-entries.set-billable` (LegalDesk 12 `MarcarNaoCobravel`). The Billable Time is kept when an entry is made non-billable (billing ignores it; reports still see it).
- **Edit the Narrative** (`narrative`, ≤ 4,000, not blank): needs `time-entries.edit-narrative` (LegalDesk 12 `EditarDescricao`). Allowed on quality-Approved entries until the entry is on a Pre-bill (Domain Expert, 2026-12-01: the partner polishes what the Client reads); the approval stays as it is, the Billing Review is not reset, and the history row keeps the text before and after. The worker's own Narrative edits are record edits (§3.3: not on Approved entries, and they reset a Reviewed entry).
- **Change the billed-as Professional** (`billedAsProfessionalId`, an active Professional), **interim until the Pre-bill review ships** (owner, 2026-12-01): needs `time-entries.change-billed-as`. Allowed on Approved entries, frozen by Reviewed, never on the User's own time (`billed-as-own-time`). Target: when the Pre-bill review ships, this action is withdrawn from entries (`billed-as-on-prebill`) and the Pre-bill line, which copies the entry's value, is where it changes (plan step 9).

**Who (route):** the User's Professional is on the entry's Matter's review route (Responsible Partner, Matter Reviewer or Other Reviewer, read from the Matter now), or their Active Profile holds `time-entries.billing-review-any`. Otherwise: entry not visible 404; visible 403 `not-your-matter`. The team route and `approve-any` don't give billing actions.

**Own time** (ADR-0053 §6), the precise rule: on an entry whose Professional is the User's own, the billing actions mark reviewed, undo, Billable Time, billable flag and Narrative are allowed **if and only if** the User's Professional is on that entry's Matter route (Responsible Partner, Matter Reviewer or Other Reviewer), **partner or not** (Domain Expert, 2026-11-30 and 2026-12-01). Every other User is refused on their own time: 403 `cannot-review-own` (mark reviewed, undo, Narrative) or `billable-own-time` (Billable Time, billable flag); `billing-review-any` never lifts it. The billed-as Professional is never changed on one's own time, on any route (`billed-as-own-time`, ADR-0036 §8).

**Cut-off:** none of these actions is Cut-off checked, and none records a pass (ADR-0053 §5).

### 3.5 Quality actions on the Matter route

`POST /api/time-entries/{id}/approval` and the bulk form (as built) now also accept a User on the entry's **Matter route**, besides the team route and `approve-any`. Approve and undo need `time-entries.approve`; reject needs `time-entries.reject` (LegalDesk 12 `MarcarAprovado`, `MarcarReprovado`; its "mark pending" uses the approve grant, `LD/Web/Areas/Faturamento/Scripts/RevisaoTimesheetPorCaso/revisao.timesheet.js:724-760`). Own entries: `cannot-approve-own` without `approve-any`, on every route. Rejection notifications and the Grace Window are as built. A quality action never changes the Billing Review.

### 3.6 Review edits on the Matter route

Each needs the Matter route on the entry's (current) Matter, the Permission, and passes every rule of an edit except the right to record for that Professional (the route replaces it, as LegalDesk 12's by-Matter screen switches `TimesheetManagedProfessional` off, `RTC:128-144`):

- **Transfer to another Matter** (`time-entries.transfer`; `TransferirCaso`, `RTC:715-834`): ≤ 500 entries at once to one Matter that accepts them (not blocked, closed-date rule, `time-entries.md`); e-billing codes are asked for when the new Matter's effective E-billing Profile requires them (ADR-0037); the route on the new Matter is not required. Cut-off checked on the entry's day (a Reclassification Window covering the entry passes).
- **Edit day** (`time-entries.edit-day`; `EditarData`; both days checked against the Cut-off and the Matter's close date; not on Approved entries). The Narrative is a billing action (§3.4). Worked Time, Activity Type and Professional are not editable here: they are the worker's (team Leaders change them through the Work Group's rights on the Timesheet, as today).
- **Record an entry on the Matter** (`time-entries.record-on-review`; `NovoLancamento`, `RTC:1084-1126`): for any active Professional, every rule of a new entry; billed-as is the worker.
- **Write off** (`time-entries.write-off`; `MarcarWO`): reserved; ships with Billing's write-off model.
- **Edit Productive Time** (`time-entries.edit-productive-time`; `EditarTempoProdutivo`): reserved; ships with Productive Time.

### 3.7 Timesheet and entry edit changes (amends `time-entries.md`)

- The form has **no billable control and no billed-as field** (also for `set-billable` and `change-billed-as` holders): billed-as changes on Revisão por caso until the Pre-bill review ships, then on the Pre-bill line. It shows the billable flag and both review badges read-only.
- `POST/PUT /api/time-entries` never change the billable flag or the billed-as Professional: a new entry is billable and billed as the worker; an edit keeps them (billed-as follows the worker while it was the worker); a different value is 422 `billable-on-review` / `billed-as-on-review` with the screen to use. A Duplicate copies the source's billable flag (not the User's choice).
- The "only billed-as or billable changes" path of `PUT` (`OnlyReviewChanges`, `ReviewAsync`, `TimeEntry.Review`) is removed; those changes are billing actions now.
- `time-entries.set-billable` no longer lets a User change entries they merely see: it is route-bound on entries (§3.4) and will apply to Pre-bill lines. `time-entries.change-billed-as` is route-bound on entries (§3.4, interim) and moves to Pre-bill lines with the Pre-bill review.
- List fields (Time entries list, `docs/ux/list-parity.md`): `billableMinutes` (range filter, sort, export "Tempo revisado"), `billingReviewStatus` (filter, sort, export "Revisão por caso"); the existing `minutes` export column is relabelled "Tempo trabalhado". Index-backed for a Professional's or a Matter's entries; sorting everyone's entries by them is a scan of the period, as for `approvalStatus`.
- Home Dashboard: `TimeEntriesDataset` gets the measure `billableMinutes` (sum, scope parity unchanged); `time.unbilled` (Horas não faturadas) sums Billable Time.

### 3.8 Screens

**Tempo › Revisão por caso** (`/time-entries/matter-review`, new; `web/src/features/time-entries`), per `docs/ux/reference-patterns.md`:

- **Period** (required, at most 366 days; opens on the first day of last month to today, as Revisão de horas), filter chips **Cliente**, **Caso**, **Profissional**, **Revisão** (quality status), and the toggle **Só os meus casos como sócio responsável**.
- **Status tabs with counts:** *A revisar* (Billing Pending), *Revisados* (Reviewed), *Todos*.
- **Matters list** (level 1): one row per Matter of the User's route with entries in the period: Client and Matter code and title, the User's role ("Sócio responsável", "Revisor do caso", "Outro revisor"), entries, Worked Time, Billable Time, the difference, Pending / Reviewed counts, quality badges (pending, rejected), "acima do trabalhado" when any entry bills more than worked. Sorted by Matter code; keyset pages of 50. Row actions: **Abrir lançamentos**, **Marcar todos como revisados** (confirm dialog with the count; §3.9 matter-wide), **Lançar horas neste caso** (with `record-on-review`).
- **Entries of a Matter** (level 2, opens below the row or in its own page `/time-entries/matter-review/{matterId}`): newest day first, keyset pages of 50 (≤ 200): day, Professional, Activity Type, Narrative, Worked Time, **Billable Time** (inline editable while Billing Pending, with "voltar a seguir o tempo trabalhado"), billable toggle, billed-as (with `change-billed-as`, interim), quality badge, billing badge, lock icon with the reason when locked. Checkbox per row and "select page"; bulk **Marcar como revisado**, **Desfazer revisão**, **Marcar não cobrável / cobrável**, **Aprovar**, **Recusar** (reasons dialog), **Transferir para outro caso**. Row "Ações": edit Narrative (also on Approved entries), change billed-as (interim), edit day, history (both kinds). Disabled actions say why ("Aprovado: desfaça a aprovação para mudar a data", "Revisado: desfaça a revisão para mudar o tempo ou a descrição", "Seu perfil não permite…", "Suas próprias horas: só nos casos que você revisa").
- Every action confirms with a banner ("12 lançamentos marcados como revisados; 1 não pôde: está em pré-fatura").

**Tempo › Revisão de horas** (team, as built): adds the columns Billable Time and billing badge (read-only) and keeps its quality actions. Its scope stays the team route plus `approve-any`; Matter-route entries are on Revisão por caso.

**Timesheet:** as §3.7; badges "Aprovado"/"Recusado"/"Pendente" (as built) and "Revisado por caso"; with the setting on, Billable Time read-only.

**Matter screen (Legal):** "Outros revisores" next to Responsible Partner and Matter Reviewer.

Each screen ships with its Feature Guide sections (pt-BR, en, es) and Guided Tour steps (ADR-0013): the two times, the two reviews and why neither waits for the other, what freezes what, own-time rule, the hold setting.

### 3.9 API

| Endpoint | Needs | Notes |
|---|---|---|
| `GET /api/time-entries/matter-review/matters?from&to&status&clientId&matterId&professionalId&approvalStatus&onlyResponsible&after&pageSize` | signed in; route rows of the User's Professional, or `billing-review-any` | `{ items: [{ matter, role, entries, workedMinutes, billableMinutes, pending, reviewed, approvalPending, rejected, aboveWorked }], counts: { pending, reviewed }, next }`; keyset on (matter code, matter id) |
| `GET /api/time-entries/matter-review/entries?matterId&from&to&status&professionalId&approvalStatus&after&pageSize` | route on that Matter or `billing-review-any` | page of `TimeEntryView` with both states; keyset (worked_on, created_at, id) desc |
| `POST /api/time-entries/billing-review` | per action (§3.4) | `{ action: "mark-reviewed" \| "undo" \| "set-billable-time" \| "set-billable" \| "edit-narrative" \| "set-billed-as", items: [{ id, version, billableMinutes?, billable?, narrative?, billedAsProfessionalId? }], justification? }` (`set-billed-as` until the Pre-bill review ships); ≤ 500 items (`too-many`); per-entry answers `{ id, ok, version, code }`; the passing ones saved in one transaction |
| `POST /api/time-entries/billing-review/matter` | `billing-review` + route | `{ matterId, from, to, expectedPending }`: marks every Pending, unlocked, not Rejected entry of the Matter in the period; ≤ 2,000 (`too-many`: "escolha um período menor"); 409 `counts-changed` when the Pending count differs from `expectedPending` |
| `POST /api/time-entries/{id}/approval`, `POST /api/time-entries/approval` | as built + Matter route, `approve` / `reject` | unchanged shape |
| `POST /api/time-entries/transfer` | `transfer` + route on each source Matter | `{ items: [{ id, version }], matterId, ebilling? }`, ≤ 500, per-entry answers |
| `POST /api/time-entries/{id}/review-edit` | `edit-day` + route | `{ version, workedOn }` |
| `POST /api/time-entries` | as today, or `record-on-review` + route on `matterId` | |
| `GET /api/time-entries/{id}/approval-history` | as built | rows carry `kind` and `changes` |
| `GET/PUT /api/matters/{id}` (Legal) | `matters.edit` to change | `otherReviewerIds` |

Problems: 422 `{ path, code, message }`; permission and route refusals 403 with the same shape.

### 3.10 Permissions

New keys join `Permissions` (`Identity.Contracts`) with labels in three languages (Profiles screen); never renamed (ADR-0036 §4). LegalDesk 12 screen actions are per screen (`O4:2418-2470`); here they are per action and the route says where.

| Permission | pt-BR label | LegalDesk 12 action | Lets a User, on entries of their route |
|---|---|---|---|
| `time-entries.approve` (new) | Aprovar horas | `MarcarAprovado`, `MarcarAprovadoEmLote` | approve, and undo an approval or rejection |
| `time-entries.reject` (new) | Recusar horas | `MarcarReprovado`, `MarcarReprovadoEmLote` | reject with reasons |
| `time-entries.approve-any` (exists) | Aprovar horas de todos | — | the two above on anyone's entries, own included |
| `time-entries.billing-review` (new) | Revisar horas por caso | — (LegalDesk 12 had one status) | mark reviewed and undo (Matter route) |
| `time-entries.billing-review-any` (new) | Revisar horas de todos os casos | — | billing actions on any Matter's entries, never own |
| `time-entries.edit-billable-time` (new) | Editar tempo revisado | `EditarTempoRevisado` | set Billable Time |
| `time-entries.set-billable` (exists, now route-bound) | Marcar cobrável ou não cobrável | `MarcarNaoCobravel` | billable flag |
| `time-entries.transfer` (new) | Transferir para outro caso | `TransferirCaso` | transfer |
| `time-entries.edit-narrative` (new) | Editar descrição na revisão | `EditarDescricao` | edit the Narrative (billing action, also on Approved entries) |
| `time-entries.edit-day` (new) | Editar data na revisão | `EditarData` | edit day |
| `time-entries.record-on-review` (new) | Lançar horas na revisão por caso | `NovoLancamento` | record an entry for anyone on the Matter |
| `time-entries.write-off` (reserved) | Marcar write-off | `MarcarWO` | with Billing's write-off |
| `time-entries.edit-productive-time` (reserved) | Editar tempo produtivo | `EditarTempoProdutivo` | with Productive Time |
| `time-entries.change-billed-as` (exists) | Alterar profissional revisado | pre-bill only in LegalDesk 12 | billed-as on entries of the route until the Pre-bill review ships, then Pre-bill lines only |
| `time-entries.view-all` (exists) | Ver horas de todos | — | now also granted to Administrador de faturamento |

**Built-in grants** (accepted by the product owner on 2026-12-01; one migration, `TimeReviewPermissions`, rows whose `built_in_key` still exists, history by `system`, as `GrantApproveAnyPermission`; the Administrator has everything):

| Profile | approve, reject | billing-review, edit-billable-time, edit-narrative | transfer, edit-day, record-on-review | view-all |
|---|---|---|---|---|
| Sócio revisor | yes | yes (set-billable and change-billed-as already) | yes | already |
| Gerente jurídico, Coordenador (new built-ins, `docs/specs/access-by-permission.md`) | yes | no | no | Gerente jurídico only |
| Advogado, Paralegal, Secretariado, Estagiário | **no** (corrected 2026-12-01) | no | no | no |
| Faturista | **no** (corrected 2026-12-01) | no (billing works on the Pre-bill line; `set-billable` and `change-billed-as` kept for it) | no | already |
| Administrador de faturamento | no | no | no | **yes** (owner, 2026-11-30) |
| Administrador financeiro, Somente consulta | no | no | no | no |

*Corrected 2026-12-01 (product owner; ADR-0036 §11, ADR-0053 §3):* approve and reject are **not** granted to every Profile that records time. Plain lawyers, paralegals, trainees, secretaries and billing clerks record; Sócio revisor, Coordenador and Gerente jurídico approve and reject. `TimeApprovalService` checks `approve`/`reject` where it checked `time-entries.record`, so a Leader whose Profile holds only Advogado stops approving: the Readiness Scan (`leader-cannot-approve`) lists them for the Tenant Admin. The migration that grants them is `TeamReviewPermissions` (`access-by-permission.md` §8 step 3), not this Spec's `TimeReviewPermissions`. A Tenant that wants Advogados to review billing on their Matters grants them the billing Permissions; `billing-review-any` stays with the Administrator only; a Faturista acts on entries' billing only if added as an Other Reviewer or given `billing-review-any`.

### 3.11 Audit

Every action is a history row (§3.1) with who, when, kind, the changes and the justification or reasons. A save through a Cut-off pass is also in `time_entry_cutoff_use`, as today. Matter reviewer changes are in the Matter's audit.

## 4. Volumes and performance

**Expected volumes per Tenant** (assumption from LegalDesk 12 customers, as `timesheet-policies.md`; confirmed by the Readiness Scan counts of `FAT_TIMESHEET`, `CAD_CASO_REVISORES`, `FAT_TIMESHEET_CORTE_LOG` and of Matters per Responsible Partner):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| time_entry (+3 columns, ~30 bytes a row) | 300,000 | 5,000,000 | 20,000,000 |
| time_entry_approval_history (+ billing rows, ~1 per entry) | 300,000 | 2,000,000 a year | 20,000,000 (append-only) |
| matter_reviewer | 1,000 | 50,000 | 150,000 |
| matter_review_route | 2× Matters: 10,000 | 6,000,000 (3,000,000 Matters, mass litigation) | 10,000,000 |
| Matters on one User's route | 50 | 300,000 (a mass-litigation partner responsible for every Matter) | 500,000 |
| Entries on one route in a month | 2,000 | 170,000 | 300,000 |

**Queries and indexes** (each in both migrations):

- *Matters list (level 1):* `time_entry e JOIN matter_review_route r ON r.matter_id = e.matter_id WHERE r.professional_id = :me [AND r.client_id | r.matter_id | r.role] AND e.worked_on BETWEEN :from AND :to [AND e.professional_id] GROUP BY r.matter_code, e.matter_id ORDER BY r.matter_code, e.matter_id` with keyset `(matter_code, matter_id) > :after`, `FETCH FIRST 51`. Served by route `(professional_id, matter_code, matter_id)` and `time_entry (matter_id, worked_on)` (existing) per Matter, or by a hash join from `time_entry (worked_on, created_at)` when the route is large; the planner picks. Sums read `duration_minutes`, `billable_minutes`, `billable`, both statuses from the table rows (no covering index: 5 extra columns on 20 million rows cost more than the heap reads of one period).
- *Tab counts:* one `SUM(CASE …)` aggregate over the same join without the page (no second query per status).
- *Entries of a Matter (level 2):* `matter_id = :m AND billing_review_status = :s AND worked_on BETWEEN … ORDER BY worked_on DESC, created_at DESC, id DESC` keyset: new index `time_entry (matter_id, billing_review_status, worked_on, created_at, id)`; *Todos* uses `(matter_id, worked_on)`.
- *Authorization of an action on ≤ 500 entries:* entries by id (PK, IN lists of 500); `IMatterDirectory.ReviewersAsync(matterIds)` (one query on `matter` by PK plus `matter_reviewer` by `matter_id`, ≤ 500 Matters); the actor's Professional Period for own-time checks (cached per request).
- *Matter-wide mark reviewed:* `COUNT` then `UPDATE … WHERE matter_id = :m AND billing_review_status = 'Pending' AND worked_on BETWEEN … AND billing_status = 'Unbilled' AND on_pre_bill = false AND reviewed = false AND approval_status <> 'Rejected'` in batches of 500 ids read by the level-2 index, each with its history rows, one transaction, ≤ 2,000 rows.
- *Hold setting in a Pre-bill unit:* the unit already reads its items in pages; the predicate `billing_review_status = 'Pending'` on billable items adds no query.
- *Route maintenance:* a Matter save rewrites ≤ 22 rows of its Matter (`matter_id` index); the nightly reconciliation compares Legal's Matters page by page (1,000 ids) with the route rows of those ids: 3,000 pages at the largest Tenant, run in the Worker, < 10 min.
- *Timesheet and lists:* unchanged queries; `billableMinutes` and `billingReviewStatus` filters apply inside the existing `(professional_id, worked_on)` / `(matter_id, worked_on)` ranges.

**Pagination:** level 1 keyset by (matter code, id), 50 a page (≤ 200); level 2 keyset 50 (≤ 200); never OFFSET. History ≤ 200 rows. Bulk ≤ 500 by ids; matter-wide ≤ 2,000.

**Memory per request:** server: one page (≤ 200 entries or Matters with their names) or ≤ 500 tracked entries in a bulk action (a few hundred kB), ≤ 2,000 ids in a matter-wide action (≈ 32 kB of ids; entries updated in batches of 500 with the tracker cleared); browser: one page and the selected ids.

**Time and timeouts:** level 1 and counts: < 300 ms p95 for routes ≤ 5,000 Matters and a month; for a mass-litigation route (300,000 Matters, 170,000 entries a month) < 2 s for a month. A route above 10,000 Matters with a period over 31 days and no Client or Matter filter is refused `narrow-the-filter` ("escolha um cliente ou um período de até 31 dias") instead of running for minutes. Level 2 < 300 ms. Bulk 500 < 2 s; matter-wide 2,000 < 3 s (one transaction; row locks on those entries only). Nothing in the request runs longer; the route reconciliation is a Worker job. The ADD COLUMN migrations are metadata-only (nullable, or NOT NULL with a constant default on PostgreSQL 11+ and Oracle 12c+); the new `time_entry` index is created `CONCURRENTLY` on PostgreSQL (`suppressTransaction`) and `ONLINE` on Oracle, ≈ 30 s at 5 million rows, without blocking saves. **Step 1's migrations** (Billable Time), each safe to run again after a partial apply: `BillableMinutes` adds the column (`ADD COLUMN IF NOT EXISTS` on PostgreSQL; on Oracle ORA-01430 is ignored) and its CHECK, added without a scan under lock and validated in a statement of its own (PostgreSQL `NOT VALID` then `VALIDATE CONSTRAINT` outside the migration's transaction, which lets saves go on; Oracle `ENABLE NOVALIDATE`, ORA-02264 ignored on a rerun, then `MODIFY CONSTRAINT … VALIDATE`). `UnbilledTimeIndexWithBillableTime` rebuilds the unbilled-time index (`billing_status, billable, on_pre_bill, matter_id, duration_minutes`) with `billable_minutes` at its end, so `time.unbilled` keeps reading the index only: on PostgreSQL it drops the new index if a failed concurrent build left it INVALID (`pg_index.indisvalid`), builds it `CREATE INDEX CONCURRENTLY IF NOT EXISTS` under its own name, checks it is valid (else fails, to be run again), then `DROP INDEX CONCURRENTLY IF EXISTS` the old one, every statement outside a transaction; on Oracle one PL/SQL block does the same (an index not `VALID` is dropped, the new one built `ONLINE`, or plain where the edition lacks online builds, ORA-00439; checked; the old one dropped). A test fails a build half-way and runs the migration again. Migration statements run with their own command timeout (`Database:MigrationCommandTimeoutMinutes`, default 30), set on the migrator's context only; request contexts keep the provider default.

**Load on others:** bulk and matter-wide actions lock at most 2,000 `time_entry` rows for < 3 s; a worker saving one of them waits, then gets 409. A Matter save adds one route rewrite (≤ 22 rows) to its transaction. Revaluation messages from Billable Time changes go through the outbox (ADR-0041 §3), one per action, scoped to the entries' Matters and months.

**How it is tested:** unit tests of the state rules (every row of §3.3), `Durations` conformance for typed Billable Time; API tests on PostgreSQL (CI also on Oracle) for the Acceptance Examples, the per-entry answers and limits, the own-time rule, the route read model kept in step by Matter saves and the reconciliation; a test that level 1 and level 2 use the join and the index shapes above (no per-Matter round trip from the application); Pre-load tests against the synthetic legacy Oracle (`LEGALDESK_TEST_LEGACY=1`) with revised times, approvals, `REVISAO_FATURAMENTO`, `CAD_CASO_REVISORES` duplicates and `FAT_TIMESHEET_CORTE_LOG`; e2e for Revisão por caso and its tour. Performance suite (`tests/Performance.Tests`, weekly): a synthetic route of 300,000 Matters with 170,000 entries in a month, asserting level 1 < 2 s and level 2 < 300 ms, and a 5,000-Matter route < 300 ms.

## 5. Acceptance Examples

Synthetic Tenant; Billing Increment 10; holidays as `timesheet-policies.md`. Professionals: **BF** Bruno (associate, `bruno.lawyer`, Advogado), **CF** Carla (partner in every period, `carla.partner`, Sócio revisor), **DF** Diego (partner, `diego.partner`, Advogado), **EF** Elisa (associate flagged reviewer, `elisa.reviewer`, a Tenant Profile "Revisor" with `billing-review` and `edit-billable-time`), **GF** Gil (partner, `gil.partner`, Sócio revisor, no Matter role). Client "Empresa Fictícia Ltda": Matter **M1** "Consultoria Fictícia" (Responsible Partner CF); **M2** "Contencioso Fictício" (Responsible Partner DF, Matter Reviewer EF, Other Reviewer CF); **M3** "Parecer Fictício" (Responsible Partner GF). **HF** Helena (associate, `helena.coord`, Coordenador). Work Group "Contencioso" (time entries): HF Leader, BF Member (DF was its Leader until the 2026-12-01 correction: with Advogado he could no longer approve). User `fatima.billing` (Administrador de faturamento). Rate R$ 600,00/h for BF in Nov 2026.

1. **Billable Time follows.** BF records 65 minutes on M1: Worked 70, Billable 70 (follows). BF edits to 95: 100 / 100.
2. **Cut without touching worked.** CF sets Billable Time 45 on that entry: stored 50 (rounded up); Worked stays 100. BF changes Worked to 120: Billable stays 50. The week shows Worked 120, Tempo cobrável 50.
3. **Above worked, limits.** CF sets 150 on a 120-minute entry: accepted, marked "acima do trabalhado". 1,450: `out-of-range`. `null`: follows again (120).
4. **Justification.** With `justifyBillableCuts` on, CF lowers 120 to 60 without a justification: `justification-required`; with "Pesquisa repetida": saved, history row `billable-time` with 120 → 60 and the text.
5. **Independent reviews.** HF (Leader) approves BF's M1 entry: Approved. BF's edit is refused `entry-approved`. CF sets its Billable Time to 90 and marks it Reviewed without any undo: accepted. HF can still undo her approval; the entry stays Reviewed.
6. **Reviewed freezes billing.** CF changes Billable Time of the Reviewed entry: `entry-billing-reviewed`. CF undoes the review, changes it, marks it again: three history rows.
7. **A record change resets the billing review.** BF's Pending entry on M1 is Reviewed by CF; BF edits its Narrative: Billing Pending, history `review-reset` by `bruno.lawyer`. Editing only the internal note keeps Reviewed.
8. **Matter route rejects.** CF rejects BF's M1 entry with "Descrição insuficiente": Rejected, BF notified, Grace Window as built; its Billing Review unchanged. CF marking it reviewed now: `entry-rejected`.
9. **Partner's own time on own Matter.** CF records 60 minutes on M1 and marks it Reviewed and cuts it to 30: accepted (Matter route). CF approving it is accepted only because Sócio revisor holds `approve-any`; HF (Coordenador) approving her own entry: `cannot-approve-own`; DF (Advogado) approving anything: `approval-not-permitted`.
10. **Non-partner reviewer's own time.** EF (associate, Matter Reviewer of M2) records 90 minutes on M2, cuts it to 60 and marks it Reviewed: accepted (Domain Expert, 2026-12-01). EF on her own entry of M1 (not on its route; even with `billing-review-any`): `billable-own-time` / `cannot-review-own`. EF changing the billed-as Professional of her own entry: `billed-as-own-time`.
11. **No route, no billing action.** GF (Sócio revisor, `approve-any`, `view-all`) sets Billable Time on BF's M1 entry: 403 `not-your-matter`; he can approve it (quality). `fatima.billing` sees every entry (`view-all`) but can't mark one non-billable: `not-your-matter`. A User with `billing-review-any` on their own entry of a Matter they're not on: `billable-own-time`.
12. **Advogado partner.** DF (Advogado) opens Revisão por caso: M2's entries are listed; "Marcar como revisado" is disabled ("Seu perfil não permite revisar horas por caso"); approve and reject are disabled too ("Seu perfil não permite aprovar horas"; corrected 2026-12-01: Advogado holds neither `approve` nor `reject`). With Sócio revisor active, all work.
13. **Timesheet form.** BF's form shows no billable control and no billed-as. `PUT` with `billable: false` by `fatima.billing` (record-for-others not held): 403; by the Administrator: 422 `billable-on-review`; with another `billedAsProfessionalId`: 422 `billed-as-on-review`.
14. **Cut-off doesn't stop billing.** Monthly close, October closed. On 2026-12-10 CF cuts and marks Reviewed BF's 2026-10-20 M1 entry: accepted, no `time_entry_cutoff_use` row. CF editing its Narrative (a billing action, §3.4): accepted, no Cut-off pass either. CF transferring it to M2 or changing its day (record edits, §3.6): `period-closed`; with a Reclassification Window covering it: accepted and audited.
15. **Transfer.** CF transfers BF's Pending, Reviewed 2026-11-20 entry from M1 to M2: on M2, Billing Pending (`review-reset`), quality Pending. Transferring an Approved entry: `entry-approved`. To a Matter with time entries blocked: `matter-time-entries-blocked`.
16. **Record on the Matter.** CF records 30 minutes for BF on M1 from Revisão por caso (`record-on-review`): created Pending / Pending, billed as BF. On M3 (no route): 403 `not-your-matter`.
17. **Locks.** A Billed entry and one on a Pre-bill: every quality, billing and review-edit action answers `entry-locked`. A migrated fixed-fee-reviewed entry (`REVISAO_FATURAMENTO = 'S'`): locked, shown Reviewed.
18. **Bulk and matter-wide.** CF bulk-marks 3 entries, one on a Pre-bill: 2 ok, 1 `entry-locked`. CF marks all of M1's 1,200 Pending entries of November with `expectedPending: 1200`: done; with a stale 1,199: 409 `counts-changed`; a period with 2,500: `too-many`.
19. **Hold setting.** `billing.holdPrebillsUntilTimeReviewed` on; M1's arrangement has 10 billable Unbilled November entries, 1 Billing Pending: the batch gives it Billing Issue `time-not-reviewed` ("1 lançamento de M1 aguarda revisão por caso"); after CF marks it, "Reprocessar" generates the Pre-bill. Off: generated at once, each line showing its two states.
20. **Valuation reads Billable Time.** BF's entry Worked 120, Billable 90 at R$ 600,00/h: value R$ 900,00. CF sets 60: a revaluation message; value R$ 600,00. Rejecting or approving publishes none.
21. **Other Reviewers.** `fatima.billing` (`matters.edit`) adds EF to M1's Other Reviewers: EF's Revisão por caso lists M1 within the request (route rewritten in the Matter's save). Adding CF (already Responsible Partner): `already-reviewer`; a 21st: `too-many-reviewers`. The Matters list filtered by reviewer EF shows M1 and M2.
22. **Lists and Dashboard.** The Time entries list filters `billingReviewStatus = Reviewed` and `billableMinutes > 100`, sorts by Billable Time and exports both columns; "Horas não faturadas" sums Billable Time.
23. **Mass-litigation route.** A route of 300,000 Matters: level 1 for one month answers < 2 s; for 92 days without a Client filter: `narrow-the-filter`.
24. **Narrative on an approved entry.** HF (Leader) approves BF's M1 entry. CF (Matter route, `edit-narrative`) rewrites its Narrative on 2026-12-10, its October day closed: accepted, still Approved, Billing still Pending (no `review-reset`), history `edit-narrative` with both texts, no Cut-off pass. BF's own Narrative edit: `entry-approved`. After CF marks it Reviewed, CF's edit: `entry-billing-reviewed`. Once on a Pre-bill: `entry-locked`.
25. **Billed-as, interim.** CF (`change-billed-as`, route on M1) sets BF's approved M1 entry to be billed as GF: accepted, Approved kept, history `billed-as`; valued with GF's Category. On a Reviewed entry: `entry-billing-reviewed`. GF (no route on M1): `not-your-matter`. After the switch-over (plan step 9) the same request answers `billed-as-on-prebill`, and the Pre-bill line copies GF.

## 6. Pre-load (LegalDesk 12)

| New | LegalDesk 12 | Rule |
|---|---|---|
| `billable_minutes` | `FAT_TIMESHEET.HORA_REVISADA` (`NUMBER(15,7)`, NOT NULL default 0, DDL:10472) | Equal to `HORA_TRABALHADA` (compared as legacy decimals): null (follows). Different: whole minutes, a fraction rounded **up** (Data Issue `fractional-billable-minutes`, the legacy value), not re-rounded to the increment; < 0 → 0 and > 1,440 → 1,440 (Data Issue `billable-minutes-out-of-range`). Intentional Divergence `billable-time-explicit`: LegalDesk 12 resumes following when a reviewer types the worked value (`TimesheetHoraRevisada.cs:88-95`); here it stays set |
| `billing_review_status` | `FLUXO_APROVACAO`, `REVISAO_FATURAMENTO` | `A` → Reviewed (by `migration`, no instant: LegalDesk 12 keeps none); `REVISAO_FATURAMENTO = 'S'` → Reviewed (and locked, as today); else Pending. Warning `approval-route-unknown` once: LegalDesk 12 can't tell which screen approved, so Approved is also Reviewed, exactly as frozen as it was (`LancamentoRevisado.cs:57-87`) |
| `approval_status` | `FLUXO_APROVACAO` | as built (`timesheet-policies.md`) |
| history rows, kind `billing`, action `billable-time` | `FAT_TIMESHEET_CORTE_LOG` (DDL:27719: `ID_TIMESHEET`, `DATA`, `ID_PROFISSIONAL_REVISOR`, `OBSERVACAO`) | by `ldesk:<ID_PROFISSIONAL_REVISOR>` (the reviewer's sign-in when the Professional has one), at `DATA`, text `OBSERVACAO`, no before/after (LegalDesk 12 doesn't log them); matched by legacy key, rewritten on reruns. Table joins the step's `ArchivedTables` |
| `matter_reviewer` (Legal, step after Professionals, order 205 with ADR-0051's) | `CAD_CASO_REVISORES` (`ID_CASO`, `ID_PROFISSIONAL`) | by legacy key; a pair held twice (licences) is one row; the Matter's Responsible Partner or Matter Reviewer repeated there is skipped silently (already on the route); more than 20 on a Matter: the first 20 by `ORDEM_REVISAO`, Data Issue `too-many-reviewers` on the Matter; a Professional not migrated: Data Issue `reviewer-not-migrated` on the Matter with the legacy id. `TIPO_REVISOR`, `TIPO_REVISAO`, `ORDEM_REVISAO` are archived: LegalDesk 12's new pre-bill review reads them, its timesheet review doesn't (`RTC:139-141`) |
| `matter_review_route` | — | rebuilt from Matters after step 205 (order 206, Time & Expense) |
| Readiness Scan findings | `SIS_CONCESSAOACAO` / `SIS_RESTRICAOACAO` for `RevisaoTimesheetView` and `RevisaoTimesheetPorCasoView` (`O4:2418-2470`); `SIS_PERFIL_RULE` rows switching `LancamentoRevisado`, `LancamentoSituacao`, `TimesheetManagedProfessional` off | Listed per LegalDesk 12 profile with the Permissions of §3.10 that match, for the Tenant Admin to set on Profiles (ADR-0036: not mapped); plus the Users who are Responsible Partner, Matter Reviewer or Other Reviewer of a Matter and whose Profiles hold no billing Permission |
| Tenant Settings | `JUSTIFICA_CORTE_HORAS` (`O4:6039`), `TIMESHEET_EXIBIR_TEMPO_REVISADO` (`O4:4989`) | S → on, N or empty → off; general level only (other levels: Readiness Scan finding, as the Cut-off) |
| — (archived, later slices) | `HORA_PRODUTIVA`, `USUARIO_ALTERACAO_HORA_PROD`, `ZERAR_TEMPO_REVISADO_TS`, `REGRA_SUGESTAO_TEMPO_PRODUTIVO`, `VALIDA_TEMPO_PRODUTIVO`, `TOLERANCIA_TEMPO_PRODUTIVO` | stay in the Legacy Archive (`FAT_TIMESHEET` is archived whole), read from there by the Productive Time slice |

SISJURI v11's `TEMPO_FATU` reaches LegalDesk 12's `HORA_REVISADA` through the sync (`Instalação LegalDesk 05 - Sync com Sisjuri.sql:5252-5258`); `RCR.TIME_SHEET` stays archived. **Intentional Divergences** for the Migration Report (with texts in `features/migration-report/messages.ts`): `billable-time-explicit`, `approval-route-unknown`, plus the existing ones. **Reconciliation totals:** Billable Time per billing status and in all, and the legacy `HORA_REVISADA` read; they differ exactly by the repaired values.

## 7. Open questions

None open. Answered: a Matter Reviewer who is not a partner may billing-review their own time on the Matters they review, and Matter reviewers may edit the Narrative of a quality-approved entry before a Pre-bill exists (Domain Expert, 2026-12-01; §3.4); billed time may exceed worked time, and a partner may review their own time on their own Matters (Domain Expert, 2026-11-30). Accepted by the product owner on 2026-12-01: billed-as stays editable on entries by billing reviewers until the Pre-bill review ships (switch-over in plan step 9); billing Permissions for the built-in Sócio revisor only; `billing-review-any` for the Administrator only; the hold setting holds the whole arrangement; matter-wide marking capped at 2,000 entries per request.

## 8. Delivery plan (PR-sized, in order)

Each step ships its Feature Guide sections, tour steps and both migrations where it touches the schema. The open #113 (approval response flag) lands first; these steps rebase on it.

1. **Billable Time** *(feature)*. `TimeEntry`: `BillableMinutesSet` (column `billable_minutes`, nullable, `HasRange` 0–1,440), derived `BillableMinutes`, `Minutes` → `WorkedMinutes` in code (`duration_minutes` and API `minutes` unchanged); `TimeEntryView` adds `billableMinutes`, `billableMinutesSet`; `TimeEntryService.ListAsync` totals (`TimeEntryTotals.Billable` = effective Billable Time of billable entries); list fields and export columns; `TimeEntriesDataset` measure and `UnbilledWidget`; setting `timeExpense.showBillableTimeOnTimesheet` (`TimeExpenseSettings`); Timesheet read-only display; `TimeEntriesPreload`: `HORA_REVISADA` into `MappedColumns`, the follow rule, Data Issues, divergence `billable-time-explicit`, reconciliation totals; `Durations` cases for typed Billable Time. Migrations `BillableMinutes`. Examples 1, 3 (limits), 22.
   Built: as above, plus `Durations.BillableMinutes` / `billableMinutes` (`duration.ts`) with the `billableMinutes` cases of `tests/conformance/durations.json` (rounded up, 0 kept, null when negative or over 1,440 after rounding); `TimeEntry.SetBillableMinutes` (the rule the step-5 billing action calls; `out-of-range`, `entry-locked`), unit-tested for Examples 1–3; `TimeEntryView.billableMinutesSet` is a flag (whether it stopped following); the Time entries list's `billableMinutes` filter and sort (`COALESCE(billable_minutes, duration_minutes)`), export column `billable_minutes`; the unbilled index now ends with `billable_minutes` so `time.unbilled` still reads the index only (rebuilt without blocking saves by a migration of its own, §4 "Time and timeouts"); **visibility enforced by the server with one predicate** (`BillableTimeVisibility`: `view-all` or the setting): for other Users the views carry no `billableMinutes`/`billableMinutesSet`, `totals.billableMinutes` is null, the export has no `billable_minutes` column, filtering or sorting by it is refused (`field-not-permitted`) and the Dataset measure is refused; a timekeeper's save settles only the record's Data Issues (the Billable Time ones wait for the billing action); moving an entry to another Matter clears its Billable Time (§3.2 rule 4); the Readiness Scan counts legacy entries with worked time whose revised time is 0 (`billableZeroWithWork`); the Timesheet shows Billable Time and the billable total to `time-entries.view-all` holders, and to everyone when the setting is on (the route condition joins in step 3; **TODO:** when the permissions audit ships `time-entries.view-billing`, that Permission replaces `view-all` in this rule, in `time-entries-page.tsx` and the Timesheet guide); Pre-load warning `billable-time-explicit`, Data Issues `fractional-billable-minutes` and `billable-minutes-out-of-range`, totals `billableMinutes[:status]` and `legacyBillableMinutes`. The setting's Pre-load from `TIMESHEET_EXIBIR_TEMPO_REVISADO` stays in step 5, as planned.
2. **Other Reviewers on the Matter** *(feature, Legal + Time & Expense FK)*. `matter_reviewer` (Legal model, Matter screen field, `otherReviewerIds` on the API, Matters list filter `reviewerAny` and export column), FK migration in Time & Expense (ADR-0051 pattern, `ModuleOrderTests`), `IMatterDirectory.ReviewersAsync`, Pre-load of `CAD_CASO_REVISORES` in the Legal step 205. Example 21 (without the route).
   Built: as above; `reviewerAny` is answered from Legal's own tables (`matter.responsible_professional_id`, `matter.reviewer_professional_id`, `matter_reviewer.professional_id`, each indexed), so it accepts `in` and `notIn` without waiting for the read model; `IMatterDirectory.ReviewersAsync` returns `MatterReviewers` (code, Client, the three roles, `RoleOf`, `Route()`); the Matter screen's "Outros revisores" is a field of its own below the Layout (a list of Professionals isn't a Layout field type yet); `PUT` leaves them as saved when `otherReviewerIds` is left out, and a kept Other Reviewer who becomes the Responsible Partner or Matter Reviewer leaves the list silently (one sent explicitly is `already-reviewer`); the Pre-load reads `ORDEM_REVISAO` only where the table has it, one Data Issue `reviewer-not-migrated` per Matter with every missing legacy id, and skips a Tenant whose LegalDesk 12 lacks the table; Time & Expense's `MatterReviewerProfessional` adds the foreign key (ADR-0051).
3. **Matter review route** *(feature)*. `matter_review_route` + `IMatterReviewRouteHandler` called from `MatterService` saves and Matter Code rewrites, Pre-load step 206, nightly reconciliation job (Worker), metric. Example 21.
   Built: `IMatterReviewRouteHandler.OnMatterReviewersChangedAsync(IReadOnlyCollection<MatterReviewers>)` (`Legal.Contracts`), called by Legal's `MatterRouteNotifier` after a Matter's create, a save that changed its reviewers, and each batch of the Matter Code rewrite; it runs after Legal's commit (two DbContexts), so it is idempotent (delete and insert the Matter's rows in one transaction) and a failure is logged and left to the reconciliation, never undoing the save. The role column holds `Responsible` / `Reviewer` / `Other` (enum names, like every status here). The reconciliation is an `IPeriodicJob` (`time-expense.matter-review-route`, every 24 hours per Tenant on the worker) paging Legal by `IMatterDirectory.ReviewersAfterAsync` (keyset by id, 1,000) and rewriting only the Matters that differ (metric `time_review.route_repaired`); the Pre-load step 206 runs the same reconciliation. `matter_id` has a foreign key to `matter` (SQL in the migration, ADR-0031); `client_id` is a copy without one.
4. **Permissions** *(feature)*. New keys and labels (§3.10), migration `TimeReviewPermissions` (billing and review-edit keys to Sócio revisor; `view-all` to Administrador de faturamento); `approve`/`reject` themselves ship earlier in `access-by-permission.md` step 3 (`TeamReviewPermissions`: Sócio revisor, Coordenador, Gerente jurídico only), Profiles Feature Guide. Readiness Scan findings of §6.
5. **Billing Review and billing actions** *(feature)*. Columns `billing_review_status`, `billing_reviewed_by/at`; history `kind` and `changes`; `Reviewed` → `FixedFeeReviewed` in code; new `TimeReviewService` (mark reviewed, undo, Billable Time, billable flag, Narrative, and the interim billed-as behind one switch; per-entry answers; own-time rule: Matter route only, partner or not, `billed-as-own-time` always; route through `IMatterDirectory.ReviewersAsync` or `billing-review-any`; no Cut-off), matter-wide endpoint; `review-reset` in `TimeEntryService.UpdateAsync` (any change but the note); **removed:** `OnlyReviewChanges`, `ReviewAsync`, `TimeEntry.Review`, the billable and billed-as paths of `ValidateAsync` (`Billable`, `BilledAsAsync` become refusals `billable-on-review`, `billed-as-on-review`; `BilledAsAsync`'s checks move to the interim billed-as action), the billable flag in `ReclassifiesOnly` (a Reclassification Window no longer needs it); Matter route in `TimeApprovalService` (`ActOnAsync` authority: team, Matter, any); setting `timeExpense.justifyBillableCuts`; Pre-load of the billing state, `FAT_TIMESHEET_CORTE_LOG` and the two preferences; migration-report texts. Migrations `BillingReview` (index created concurrently/online). Examples 2–11, 13, 14, 17–18, 20 (the message only), 24, 25.
   Built: as above, with these choices: the history's `kind` holds `Quality` / `Billing` (enum names, like every status here) and `changes` is JSON; billing refusals are per entry (`not-your-matter`, `cannot-review-own`, `billable-own-time`, `billed-as-own-time`, `billing-review-not-permitted`, `entry-locked`, `entry-billing-reviewed`, `entry-rejected`, `invalid-review-status`, `justification-required`, `stale`), with 403 semantics marked `forbidden`; the matter-wide action leaves out the actor's own entries unless they are on the Matter route, and answers 409 `counts-changed`; a Matter reviewer also sees the entry for the quality actions (the Matter route joins `TimeApprovalService`'s authority); the Timesheet form's billable box is read-only for everyone and its billed-as field is gone (moved forward from step 6, since the API refuses them now; the Feature Guides say who decides instead); a billable change by a billing action tells Billing's coverage as any save does; no revaluation message yet (the valuation engine isn't merged; step 8 wires it); the two preferences `JUSTIFICA_CORTE_HORAS` and `TIMESHEET_EXIBIR_TEMPO_REVISADO` are read by the Tenant Settings step; `FAT_TIMESHEET_CORTE_LOG` and the §6 Readiness Scan findings are left for a follow-up (listed in the PR).
6. **Revisão por caso screen** *(feature, web)*. Level 1 and 2 endpoints (§3.9) and their queries; `features/time-entries/matter-review-page.tsx`, route in `routes.ts`, menu in `nav.ts`, guide and tour; Timesheet form without billable/billed-as (`time-entry-form.tsx`: `setsBillable`, `billedAsField`, `billedAsOnly` removed); Revisão de horas columns; e2e. Performance suite case. Examples 12, 23.
   Built: `MatterReviewQueries` (level 1: one grouped query over `matter_review_route ⋈ time_entry`, keyset by (Matter Code, id) with an opaque cursor, tab counts in one aggregate, `narrow-the-filter` above 10,000 route Matters and 31 days without a Client or Matter; level 2: the route re-read from the Matter, or `billing-review-any`, keyset by (day, creation, id) newest first, Billable Time always shown to the reviewer); `/time-entries/matter-review` and `/time-entries/matter-review/:matterId` (menu Tempo › Revisão por caso for the billing Permissions); per-row Billable Time dialog (with "voltar a seguir" and the justification), Narrative dialog, bulk mark reviewed / undo / billable / non-billable, matter-wide with the count confirmed. Level 1 lists only the User's own route; `billing-review-any` reaches other Matters through level 2 and the actions. Not yet: the Professional, Client and Matter chips and the quality filter on screen (the API takes them), approve/reject and the interim billed-as on this screen (they work through the API and Revisão de horas), the Billable Time column on Revisão de horas, the performance-suite case at 300,000 Matters. The Timesheet form changes moved to step 5.
7. **Review edits** *(feature)*. Transfer, edit day, record on the Matter (§3.6), with Cut-off passes and e-billing codes; screens' row and bulk actions. Examples 15, 16.
8. **Billing side** *(feature, Billing; with the Pre-bill emission slice, `docs/specs/prebill-emission.md` §3.4 step 6 and plan step 7)*. `billing.holdPrebillsUntilTimeReviewed` (Billing's `ITenantSettingsProvider`), Billing Issue `time-not-reviewed` in the Pre-bill unit, Pre-bill lines copying Billable Time, billable and billed-as with both states shown; valuation (ADR-0041) on Billable Time when the engine ships. Examples 19, 20.
9. **Billed-as switch-over** *(breaking, with the Pre-bill review slice)*. Withdraw the interim `set-billed-as` action from entries (`billed-as-on-prebill`), its column on Revisão por caso and its Feature Guide paragraph; `change-billed-as` applies to Pre-bill lines only; the Pre-bill line copies the entry's billed-as when generated. Example 25 (last part).

Later: Productive Time (`productive_minutes`, its Permission, Pre-load from the archive, the LegalDesk 12 options), write-off from the review screens, "zero Billable Time" Activity Types, Narrative after billing.
