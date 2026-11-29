# Spec: Pre-bill Batches

**Status:** Proposed 2026-11-29 (ADR-0047). Legacy evidence in `docs/legacy/prebill-batch-research.md` ("research"; source keys EPF, EPFD, OBJ, R01, BER, BO as defined there). Wording follows `GLOSSARY.md` and `docs/terminology.md`. Billing Issues are ADR-0045 §11 and `docs/specs/billing-arrangements.md` §13 ("BA §13").

**This Spec covers** starting, scheduling, running, following, pausing, cancelling and re-running batches of Pre-bill generation, saved Batch Filters, notifications, permissions and audit. **It does not cover** what goes into a Pre-bill and how its amounts are computed (the Pre-bill emission Spec, billing-arrangements plan step 9, and each billing method's Spec), nor Pre-bill review.

**In plain words:** the billing operator picks (or loads) a filter, clicks "Gerar", and goes on working. The platform generates one Pre-bill per Billing Arrangement in the background, several at a time. An arrangement that can't be billed gets a Billing Issue and the rest continues. A bar shows how far it is and when it should end; a notification says when it's done and whether there are Issues to fix.

## 1. Terms

| Term | pt-BR | en | es | Notes |
|---|---|---|---|---|
| Pre-bill Batch | Lote de pré-faturas | Pre-bill batch | Lote de prefacturas | Every generation, even of one arrangement |
| Batch Filter | Filtro de lote | Batch filter | Filtro de lote | Saved, named, per operator; shareable |
| Batch Schedule | Agendamento de lote | Batch schedule | Programación de lote | One-off or monthly |
| Check only | Somente conferência | Check only | Solo verificación | SISJURI's caption (EPFD:128) |
| Re-run failed | Reprocessar falhas | Re-run failed | Reprocesar fallidos | Successor batch |

## 2. The batch

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| number | Número | Number | Número | Sequential per Tenant |
| name | Nome | Name | Nombre | Default: the Batch Filter's name and the fees period, e.g. "Sócios A-M · 11/2026" |
| filter | Filtro | Filter | Filtro | Snapshot of the criteria (§3); kept forever, used by re-runs |
| itemKinds + periods | Tipos de lançamento e períodos | Item kinds and periods | Tipos de registro y períodos | §3.1 |
| options | Opções | Options | Opciones | §3.3 |
| owner, profile | Responsável, perfil | Owner, profile | Responsable, perfil | The User who started it (or the schedule's owner) and the Active Profile used |
| origin | Origem | Origin | Origen | Manual / Schedule (link) / Re-run of batch N / Billing Issues re-process |
| state | Situação | Status | Estado | §4 |
| counts, weight, ETA | Andamento | Progress | Avance | §6 |
| startedAt, finishedAt | Início, fim | Started, finished | Inicio, fin | |

Each **unit** (shown as a row "Regra" in the batch, never called "unit" in the UI) has: arrangement, Client, billing attorney, weight (items counted at expansion), outcome, Pre-bill link, Billing Issue links, attempts, error code, started/finished.

| Outcome | pt-BR | en | es |
|---|---|---|---|
| generated | Gerada | Generated | Generada |
| nothing-to-bill | Nada a faturar | Nothing to bill | Nada que facturar |
| billing-issues | Com pendências | Billing issues | Con pendientes |
| failed | Falhou | Failed | Falló |
| skipped-in-other-batch | Em outro lote | In another batch | En otro lote |
| canceled | Cancelada | Canceled | Cancelada |
| checked (check only) | Conferida | Checked | Verificada |

## 3. Filters and options (every legacy filter, research §2)

An arrangement enters the batch when **all** filled criteria match and it has items of the chosen kinds in the periods that are not on another Pre-bill. Multi-value criteria match any of their values.

### 3.1 Item Kinds and periods

| Criterion | pt-BR | Legacy | Rules |
|---|---|---|---|
| Item Kinds | Honorários, Tabelado, Despesas, Êxito | `chbHonorario` (time + flat fee), `chbDespesas` (EPFD:208, 183) | At least one. Default: Fees and Flat-fee services |
| Period per kind | Período (até / de-até) | Two date ranges (EPFD:217-238, 159-171) | "Up to" is required, "from" optional (SISJURI defaulted it to 1900, i.e. everything pending). In a Batch Filter, relative: "mês anterior", "até o fim do mês anterior", "últimos N meses". Expenses default to the fees period unless set |

Fixed-fee instalments are billed when due in the period, as the fixed-fee Spec decides; the batch only passes the period.

### 3.2 Criteria

| Criterion | pt-BR | en | es | Legacy (research §2) | Platform meaning |
|---|---|---|---|---|---|
| Billing attorney | Sócio responsável | Billing attorney | Socio a cargo | `dblcbRespFatu` | Arrangement's `billingAttorney`, multi |
| Except billing attorneys | Exceto sócios | Except billing attorneys | Excepto socios | `edpsqExcetoSocios` | |
| Billing attorney status | Situação dos sócios | Billing attorney status | Estado de los socios | `rdgSituacaoSocio` | All / active / inactive Professional |
| Client | Cliente | Client | Cliente | `dblcbCliente` (one) | Multi |
| Except Clients | Exceto clientes | Except clients | Excepto clientes | `edpsqExcetoClientes` | |
| Corporate group | Grupo de empresas | Corporate group | Grupo económico | `dblcbGrupoEmpresa` | Client's group, when Clients get it |
| Matter | Caso | Matter | Asunto | `edpsqCaso` (list) | Label "Regras que contêm o caso": selects every arrangement covering the Matter for a chosen kind; the whole arrangement is billed (LegalDesk 12 BDE:26). The result says so |
| Billing Arrangement | Regra de faturamento | Billing arrangement | Acuerdo de facturación | LegalDesk 12 `regraId` | Multi |
| Billing office | Escritório faturador | Billing office | Oficina de facturación | `dblcbEscritorio` | Arrangement's `billingOffice` |
| Billing cycle | Tipo de fechamento | Billing cycle | Ciclo de facturación | `dblcbTipoFechamento` | Arrangement's `closingType` |
| Fee Type | Tipo de honorário | Fee type | Tipo de honorario | `dblcbTipoHonorario` | Multi |
| Billing method | Tipo de cobrança: hora / fixo / não cobrar | Billing method | Método de facturación | `chkHora`, `chkFixo`, `chkNaoCobrar` | The Fee Type's method; "Não cobrar" only with Check only, as in SISJURI |
| Billing Currency | Moeda | Billing currency | Moneda de facturación | `dblcbMoeda` | Arrangement's `currency`, multi; "Real (R$)" / "Outras moedas" shortcuts |
| Foreign Client | Cliente estrangeiro | Foreign client | Cliente extranjero | none (SISJURI split by currency) | Client's Person kind is Foreign. For SISJURI's "internacional" (foreign **or local subsidiary**, research §5) use a Custom Field and the advanced Condition |
| Multiple Payors | Mais de um pagador | Split billing | Varios pagadores | `chkLitisconsorcio` | Arrangement has more than one Payor |
| Expense types | Tipos de despesa | Expense types | Tipos de gasto | `edtPesqTipoDespesa` | Only these expense types are billed (an arrangement with only other expenses has nothing to bill) |
| Advanced Condition | Condição avançada | Advanced condition | Condición avanzada | none | CEL, translatable subset (ADR-0023), over `arrangement.*` and `client.*` fields including Custom Fields; same validator as ADR-0040 Custom Widgets |
| All pending | Emitir tudo pendente | Everything pending | Todo lo pendiente | `chbTudoPendente` | Clears every criterion above; asks for confirmation with the count |

### 3.3 Options

| Option | pt-BR | Default | Rules |
|---|---|---|---|
| Check only | Somente conferência | off | §8 |
| Replace Pre-bills in review | Substituir pré-faturas em revisão | off | SISJURI `chbApagarPreFat` (EPFD:658). **Domain Expert question 1.** Until answered: off and not offered |
| Initial status | Situação inicial | In review | SISJURI offered "marcado p/ emitir minuta/fatura" (EPFD:668). **Domain Expert question 2.** Until answered: In review only |
| Invoice template | Tipo de relatório | arrangement's | Overrides the arrangement's template on these Pre-bills only (EPFD:55) |
| PDF package | Gerar PDFs | off | After the batch, one ZIP per billing attorney in `IFileStore`, linked from the batch (SISJURI "Processamento Lote", EPF:166-186). Needs the Pre-bill report |

Not offered (research §6): "Corrigir valor base" (**Domain Expert question 3**), printing during the run, Protheus.

### 3.4 Preview

The filter screen shows, live (debounced, ≤ 2 s), "N regras, M lançamentos" that would enter now, with the first 50 arrangements, and how many are in a running batch. A batch with 0 arrangements can't be started ("Nenhuma regra com lançamentos a faturar para este filtro").

## 4. Lifecycle

`Agendado` (scheduled) → `Na fila` (queued) → `Preparando` (expanding, draining valuations) → `Em andamento` ⇄ `Pausado` → `Concluído` | `Concluído com pendências` | `Concluído com falhas` | `Cancelado`.

- **Concluído com pendências:** at least one unit with Billing Issues, none Failed. **Com falhas:** at least one Failed (it also lists Issues).
- **Pausado** by a User, or automatically after 3 consecutive Failed units or > 20% Failed after 50 units (ADR-0047 §5), with the reason shown.
- Expansion: arrangements matching the filter with items to bill, in chunks of 500; each is claimed in `prebill_arrangement_claim`; already claimed → unit `skipped-in-other-batch` with the other batch's link.
- Units run largest weight first, up to `billing.prebillBatchParallelism` shared across the Tenant's batches.
- A unit: lease → drain its Matters' pending revaluations → read arrangement and items → compute → write Pre-bill, lines, item links (versioned) and outcome in **one** transaction → release claim. Billing Issues are raised or reopened (BA §13) in the same transaction, with the batch as their run.
- Technical failure: rollback, retry up to 3 times (5 s, 30 s, 2 min), then `failed` with the code (`timeout`, `deadlock`, `concurrent-change`, `unexpected`; detail in the server log, never personal data).
- Worker crash: leases expire after 60 s; units go back to the queue; committed units are never redone (unique `batch_unit_id` on the Pre-bill).

## 5. Pause, cancel, re-run

| Action | pt-BR | Who | Effect |
|---|---|---|---|
| Pause / Resume | Pausar / Retomar | owner with `run`, or `manage-all` | Stops / restarts claiming; running units finish |
| Cancel | Cancelar lote | same | Confirm dialog with counts; queued units → Canceled; generated Pre-bills stay, linked ("Ver pré-faturas geradas") |
| Re-run failed | Reprocessar falhas | `run` | Successor batch, same parameters, arrangements with outcome Billing Issues or Failed, pre-ticked, untickable. Disabled while the batch runs ("Aguarde o fim do lote") |
| Re-process Issues | Reprocessar (BA §13) | `run` | Successor batch of the chosen Issues' arrangements with their batch's parameters |
| Follow | Acompanhar | anyone who sees the batch | Adds them to the batch's notifications |

## 6. Progress

- **Bar** by weight, with "X de Y regras" and counts per outcome as status chips that filter the unit list.
- **ETA**: remaining weight ÷ smoothed weight per second of the last 2 minutes; "calculando…" until 10 units or 30 s; shown as "termina em ~12 min (por volta de 14:35)"; while paused, "pausado".
- **Throughput** in Pre-bills per minute, for Operations and curious operators.
- **Live**: SSE `GET /api/prebill-batches/{id}/events` (event `progress` at most every 2 s, `finished`), fallback polling `GET /api/prebill-batches/{id}` every 5 s. The page is a normal route: closing the browser and reopening it shows the same state.
- **Accessibility**: the bar is a `progressbar` with `aria-valuenow` and text; screen readers get a polite announcement every 10% and at the end, not every update.
- **Home Dashboard Widget** "Lotes de pré-faturas" (ADR-0040): the User's running batches and the last 5 finished, with bars and outcome counts; Permission `prebill-batches.run`.

## 7. Notifications (`Platform/Notifications`)

| Event | In-app | E-mail default | Text (pt-BR) |
|---|---|---|---|
| Batch finished | yes | on | "Lote 128 concluído: 1.204 pré-faturas geradas, 37 regras com pendências, 2 falhas." Link to the batch |
| First Billing Issue of a batch | yes | off | "Lote 128: primeiras pendências de faturamento." Link to Pendências filtered by the batch |
| Issues digest (max every 15 min while running) | yes | off | "Lote 128: mais 12 regras com pendências (total 37)." Same link |
| Batch paused automatically | yes | on | "Lote 128 pausado: muitas falhas seguidas. Veja o motivo." |
| Schedule skipped or suspended | yes | on | "O agendamento 'Sócios A-M mensal' não rodou: …" |

Recipients: owner and followers; schedule events also go to Tenant Admins. Each User sets e-mail on/off per event in **Preferências › Notificações**. E-mails carry no amounts or Client names beyond the counts and the batch name (which the operator chose). The bell lists notifications with read/unread, kept 90 days.

## 8. Check only

Runs every unit without saving Pre-bills or Billing Issues. Each unit records outcome `checked` with the totals it would bill (fees, expenses, discounts, total in the Billing Currency) or the Issues it would raise (code and text as BA §13). The batch page lists them and exports CSV. Arrangements are claimed as in a real batch (they are read consistently), and claims are released at the end.

## 9. Batch Filters and Schedules

**Batch Filter:** name (unique per owner, ignoring case), criteria (§3.2), Item Kinds with relative periods (§3.1), options (§3.3), shared yes/no. Screens: **Faturamento › Lotes de pré-faturas › Filtros**, list per `docs/ux/reference-patterns.md` (tabs "Meus" / "Compartilhados", row actions "Gerar agora", "Agendar", "Duplicar", "Editar", "Excluir"). Deleting a filter used by a schedule is refused (409 `filter-in-use`).

**Coverage check** ("Conferir divisão"): over all shared filters, lists arrangements with items to bill that match **none** or **more than one** filter, with which ones. It answers "does our split among operators cover everything, once?".

**Batch Schedule:** filter, options, timing, active, Profile.

| Timing | pt-BR | Example |
|---|---|---|
| Once | Uma vez | 02/12/2026 07:00 |
| Monthly, calendar day | Mensal, no dia D | Day 3 at 07:00; day 31 runs on the month's last day |
| Monthly, after the Cut-off | Mensal, N dias úteis após o fechamento do mês | 2 business days after the month's Cut-off closes, at 07:00 |

"After the Cut-off" is computed from the Tenant's Cut-off (ADR-0042 §1-2): the moment the last enabled period kind closes the month's last day, plus N business days of the Tenant calendar, at the chosen time. If the Cut-off setting changes, the next run is recomputed and shown. The schedule list shows the **next run** of each. Missed runs: ADR-0047 §11.

## 10. Permissions (ADR-0047 §14)

| Permission | pt-BR | Faturista | Others built-in |
|---|---|---|---|
| `prebill-batches.run` | Lotes de pré-faturas: gerar | yes | Administrador |
| `prebill-batches.schedule` | Lotes de pré-faturas: agendar | yes | Administrador |
| `prebill-batches.view-all` | Lotes de pré-faturas: ver todos | yes | Administrador, Sócio revisor |
| `prebill-batches.manage-all` | Lotes de pré-faturas: gerenciar todos | no | Administrador |

Starting any batch also requires `prebill-batches.run` at start time (checked again for schedules, with the stored Profile). Billing Issues' view/dismiss stay as BA §13.

## 11. API

| Method and path | Permission | Notes |
|---|---|---|
| `POST /api/prebill-batches` | run | Body: filter (inline or `filterId`), itemKinds, periods, options, name; optional `Idempotency-Key` header (same key and body → same batch; other body → 409). Returns 202 + id |
| `POST /api/prebill-batches/preview` | run | §3.4 |
| `GET /api/prebill-batches?state=&owner=&from=&to=` | run (own) / view-all | List |
| `GET /api/prebill-batches/{id}` | owner, follower or view-all | Header + counts + ETA |
| `GET /api/prebill-batches/{id}/units?outcome=&page=` | same | Rows |
| `GET /api/prebill-batches/{id}/events` | same | SSE |
| `POST /api/prebill-batches/{id}/pause`, `/resume`, `/cancel` | owner+run or manage-all | 409 when the state doesn't allow it |
| `POST /api/prebill-batches/{id}/rerun` | run | Body: arrangement ids (optional) → successor |
| `POST /api/prebill-batches/{id}/follow`, `DELETE …/follow` | can see it | |
| `GET/POST/PUT/DELETE /api/prebill-batch-filters[/{id}]`, `GET …/coverage` | run | Versioned (`IVersioned`, 409 on stale) |
| `GET/POST/PUT/DELETE /api/prebill-batch-schedules[/{id}]` | schedule | Response includes `nextRunAt` |

Errors: 409 `arrangement-in-batch`, `batch-state`, `filter-in-use`; 422 `no-arrangements`, `invalid-condition`, `period-invalid`.

## 12. Screens (web `features/prebill-batches`, with Feature Guide and Guided Tour)

- **Faturamento › Lotes de pré-faturas**: list per reference patterns; status tabs (Em andamento, Agendados, Concluídos, Todos) with counts; columns number, name, owner, started, progress bar or outcome counts; row actions by state (Acompanhar, Pausar, Cancelar, Reprocessar falhas, Ver pré-faturas, Ver pendências). Primary button "Novo lote".
- **Novo lote**: load a Batch Filter or start blank; criteria as filter chips (§3.2), Item Kinds and periods, options; live preview; buttons "Gerar agora", "Salvar filtro", "Agendar". A warning, not a block, when the fees period ends after the latest closed Cut-off day ("O período ainda não fechou para todos os profissionais").
- **Batch page**: header with state, bar, ETA, counts as chips; unit table (arrangement, Client, billing attorney, outcome, Pre-bill or Issues link, time); actions; "Parâmetros" panel with the snapshot.
- Disabled actions say why; every action confirms visibly (toast + state change).

## 13. Acceptance Examples

Synthetic data only. Unless said otherwise, Tenant parallelism 4.

1. **Issues never stop the batch.** Batch for 11/2026 matches 6 arrangements A-F. C's Category has no rate (`missing-rate`) and E's discounts exceed its fees (`discounts-exceed-amount`). A, B, D, F get Pre-bills; C and E end "Com pendências" with their Issues linked to the batch; the batch ends "Concluído com pendências" with 4 / 0 / 2 / 0 (generated / nothing / issues / failed).
2. **Notification.** The owner, who set e-mail for "finished" on, gets in-app "primeiras pendências" when C's unit ends and, at the end, an in-app and e-mail summary linking to Pendências filtered by the batch.
3. **Worker crash.** A batch of 1,000 arrangements; the worker is killed after 400 units committed and 4 were running. After restart, the 4 leases expire within 60 s, those units run again, and the batch ends with exactly 1,000 outcomes and no duplicated Pre-bill (the unique `batch_unit_id` holds); progress never went backwards.
4. **Overlapping operators.** Ana's batch (billing attorney ≠ none, all currencies) is running with arrangement X queued. Bruno starts "Moeda: USD", which also matches X. Bruno's X unit is "Em outro lote" linking to Ana's batch; Bruno's other units run. Clicking "Gerar pré-fatura" on X's page returns 409 `arrangement-in-batch`.
5. **Edit during the batch.** Unit Y has read its 30 Time Entries; before it commits, a reviewer edits one entry's narrative. Y's commit fails on the version, Y retries, and its Pre-bill contains the new narrative. An edit after Y committed gets `entry-locked`.
6. **Fix and re-run.** After example 1, the operator adds the missing rate and clicks "Reprocessar falhas" (C and E pre-ticked), unticks E: successor batch 2 generates C's Pre-bill; C's Issue becomes Resolved; E's stays Open.
7. **Technical failure.** Unit Z times out three times; it ends `failed` (`timeout`) after ~2.6 min of retries while the other units continue. The batch ends "Concluído com falhas"; "Reprocessar falhas" offers Z.
8. **Automatic pause.** A database outage makes 3 consecutive units fail; the batch pauses with "Pausado automaticamente: 3 falhas seguidas"; owner and Operations are notified; "Retomar" after recovery finishes it.
9. **Cancel.** At 300 of 1,000 with 4 running, the owner cancels: the 4 finish, 696 become Canceled, the 304 Pre-bills stay and "Ver pré-faturas geradas" lists exactly them.
10. **ETA.** Weights 1,000 (one arrangement) and 999 × 10; the biggest runs first; after 2 minutes, with 4,000 weight done, the estimate shows ~3 min remaining; it does not jump to hours when the big unit takes longer than the others.
11. **Schedule after the Cut-off.** Cut-off monthly, tolerance 3 business days, no time; schedule "2 dias úteis após o fechamento" at 07:00, filter "Sócios A-M", relative period "mês anterior". November 2026 closes at the end of the 3rd business day after 30/11 (03/12, with no holidays); the batch starts on 07/12/2026 at 07:00 for 01-30/11/2026 as the schedule's owner.
12. **Lost Permission.** The schedule's owner lost the Faturista Profile on 05/12. On 07/12 the batch doesn't start; the schedule is suspended; owner and Tenant Admins are notified.
13. **Check only.** A check-only batch over A-F records totals for A, B, D, F and would-be Issues for C and E; no Pre-bill, no Billing Issue exists afterwards, and A-F are free for a real batch.
14. **Coverage check.** Shared filters "Sócios A-M" and "Sócios N-Z, BRL" leave arrangements of partners N-Z in USD unmatched; the check lists them under "Nenhum filtro".
15. **Performance.** Synthetic Tenant with 5,000 arrangements, 250,000 Time Entries and 25,000 expenses, all billable in 11/2026, no Issues: the batch completes within 15 minutes at parallelism 4 on the staging profile; the first Pre-bill exists within 30 s; the largest Pre-bill (1,000 lines) takes under 5 s. Measured nightly (PostgreSQL) and weekly (Oracle).
16. **No double billing.** Two batches started in the same second with identical filters: every arrangement has exactly one unit that is not "Em outro lote"; every Time Entry ends on at most one Pre-bill.

## 14. Testing

- **Unit:** ETA calculation, outcome aggregation, schedule next-run (calendar day, last day, after Cut-off with holidays and tolerance times), filter → query translation for each criterion.
- **Integration (PostgreSQL and Oracle):** claim/lease and expiry, unique `batch_unit_id`, arrangement claim conflict, versioned item link with a concurrent edit, examples 1, 3-9, 13, 16 with a test generator implementing the emission contract (fixed outcomes per arrangement, including injected timeouts).
- **Fault injection:** kill the worker process mid-batch in an integration test host (example 3).
- **Performance suite** (`tests/Performance`): deterministic synthetic data generator (seeded), budgets of example 15 asserted; results kept as CI artifacts to show the trend.
- **e2e:** start a small batch, watch the bar reach 100%, open the Issues link, re-run; play the Guided Tour.

## 15. Domain Expert questions (researched first)

1. **Replacing Pre-bills in review.** SISJURI offers "Apagar / Substituir pré-faturas (minutas) existentes neste(s) caso(s)" (EPFD:658, 692), cancelling open Pre-bills and drafts and billing their items again (OBJ, `VPCAPAGAPREFATANT` / `VPCAPAGAMINUTAANT` set at EPF:665-673; cancellation in `FAT_FATURAMENTO.InsereTabelaTemp`, OBJ:7704-7835); without it, items already on a Pre-bill are left out (EPF:1190-1191). LegalDesk 12 BackOffice refuses the option (`SUBSTITUICAO_NAO_SUPORTADA`, R01:47). Neither says what happens to a reviewer's changes on the replaced Pre-bill. **Question:** should a batch be able to replace an arrangement's Pre-bill that is in review, and if so only when the reviewer changed nothing, or always (losing the changes)? Proposed default until answered: not offered.
2. **Initial status.** SISJURI lets the batch create Pre-bills already "Marcado p/ Emitir Minuta" or "p/ Emitir Fatura" (EPFD:668-683, EPF:663-684); LegalDesk 12 allows "EF/EM" only behind a capability switch (R01:56; BDE:31). **Question:** may a batch skip review, for which arrangements or Fee Types, and who may choose it? Proposed until answered: always "Em revisão".
3. **"Corrigir valor base" of Misto/Mínimo Casos.** SISJURI re-indexes the base amount by the Caso's index and percentage up to the fees end date, only when the operator ticks it in the batch (EPFD:700; OBJ:8545-8580, `fat_correcaocasomisto`). **Question:** is the readjustment of fixed amounts an operator's choice per batch, or should it follow the arrangement's readjustment terms automatically (fixed-fee Spec)? Not offered in batches until answered.

## 16. Implementation plan (PR-sized)

1. **This PR** (`internal`): research, ADR-0047, this Spec, glossary, terminology, notes in billing-arrangements §13.
2. **Unit runner in the worker** (`internal`): Tenant loop, round-robin, per-Tenant cap and installation ceiling, lease claim/renew/expiry (portable), retry policy; tests on both databases.
3. **Notifications platform** (`feature`): `Platform/Notifications` (table, `INotifications`), bell in the shell, Preferências › Notificações, e-mail sender (Mailpit locally); Feature Guide.
4. **Batch core** (`feature`): `prebill_batch`, `prebill_batch_unit`, `prebill_arrangement_claim` (both migrations), expansion, states, pause/resume/cancel, progress and ETA, SSE, audit, Permissions migration; driven by a test generator behind `IPrebillUnitGenerator`; examples 3, 4, 7-10, 16.
5. **Batch screens** (`feature`): list, Novo lote (inline criteria), batch page, Feature Guide and Tour, e2e.
6. **Batch Filters** (`feature`): saved and shared filters, preview, coverage check, advanced Condition; examples 14.
7. **Emission wiring** (`feature`, after billing-arrangements step 9): real generator, Billing Issues with the batch as run, item links through Time & Expense, valuation drain, re-run and Issues re-process; examples 1, 2, 5, 6.
8. **Schedules** (`feature`): one-off, monthly, after Cut-off (needs ADR-0042's Cut-off), run-as Profile check, missed runs; examples 11, 12.
9. **Notifications and Widget** (`feature`): batch events, digest, Home Dashboard Widget.
10. **Performance suite** (`internal`): synthetic generator, budgets, nightly and weekly jobs; example 15. Tuning PRs as needed.
11. **Check only and PDF package** (`feature`): example 13; PDFs after the Pre-bill report exists.
