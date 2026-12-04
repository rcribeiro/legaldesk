# Spec: Pre-bill Batches

**Status:** Proposed 2026-11-29 (ADR-0047); the product owner's answers of the same day are recorded as decided (§3.3, §3.4, §3.6, §10, §16), after an exhaustive re-check of SISJURI's filters (research §2). Legacy evidence in `docs/legacy/prebill-batch-research.md` ("research"; source keys EPF, EPFD, OBJ, R01, BER, BO as defined there). Wording follows `GLOSSARY.md` and `docs/terminology.md`. Billing Issues are ADR-0045 §11 and `docs/specs/billing-arrangements.md` §13 ("BA §13").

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
| Initial status | Situação inicial | Initial status | Estado inicial | §3.3 |
| Forwarded for draft invoice | Encaminhada para minuta | Ready for draft invoice | Enviada a borrador | Pre-bill status; LegalDesk 12 `EM`, SISJURI 2 |
| Forwarded for invoice | Encaminhada para faturar | Ready to bill | Enviada a facturar | Pre-bill status; LegalDesk 12 `EF`, SISJURI 4 |
| Draft Invoice | Minuta | Draft invoice | Borrador de factura | Glossary; §3.5 |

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

Each **unit** (shown as a row "Regra" in the batch, never called "unit" in the UI) has: arrangement, Client, billing attorney, weight (items counted at expansion), outcome, Pre-bill link, Billing Issue links, the open Pre-bills it left untouched (§3.4), attempts, error code, started/finished.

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

Research §2.1 lists **every control** of SISJURI's "Emissão de Pré-Fatura" (30 controls, each with its label, meaning, the SQL it adds with file and line, and the platform equivalent), §2.2 the selection rules that are not controls, §2.3 the preferences, §2.5 "Operação em Pré-Fatura". The re-check of 2026-11-29 found the design had **missed or got wrong**: Expenses on by default; "Hora" also bringing flat-fee services; "Não cobrar" behaving differently for expenses; Check only per Matter; the "omit Matter notes" report option; the precise meaning of "Emitir tudo pendente"; and that "Corrigir valor base" uses a correction **periodicity**, not a percentage. All are handled below.

### 3.1 Item Kinds and periods

| Criterion | pt-BR | Legacy | Rules |
|---|---|---|---|
| Item Kinds | Honorários, Tabelado, Despesas, Êxito | `chbHonorario` (time + flat fee), `chbDespesas` (EPFD:208, 183) | At least one. Default: Fees, Flat-fee services and Expenses, as SISJURI (both boxes on, EPFF:72-73) |
| Period per kind | Período (até / de-até) | Two date ranges (EPFD:217-238, 159-171) | "Up to" is required, "from" optional (SISJURI defaulted it to 1900, i.e. everything pending, EPFF:74-77). In a Batch Filter, relative: "mês anterior", "até o fim do mês anterior", "últimos N meses". Flat-fee services and expenses default to the fees period unless set (SISJURI puts flat-fee services under the fees dates, EPFD:193) |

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
| Billing method | Tipo de cobrança: hora / fixo / não cobrar | Billing method | Método de facturación | `chkHora`, `chkFixo`, `chkNaoCobrar` | The arrangement's Fee Type method: *hora* = hourly, hourly with caps; *fixo* = fixed instalments, mixed, minimum value; *não cobrar* = no charge, offered only with Check only. Empty = all but no charge. Unlike SISJURI, it never brings flat-fee services along (those are an Item Kind) and applies to fees and expenses alike (research S1, S5) |
| Billing Currency | Moeda | Billing currency | Moneda de facturación | `dblcbMoeda` | Arrangement's `currency`, multi; "Real (R$)" / "Outras moedas" shortcuts |
| Multiple Payors | Mais de um pagador | Split billing | Varios pagadores | `chkLitisconsorcio` | Arrangement has more than one Payor |
| Expense types | Tipos de despesa | Expense types | Tipos de gasto | `edtPesqTipoDespesa` | Only these expense types are billed (an arrangement with only other expenses has nothing to bill) |
| Advanced Condition | Condição avançada | Advanced condition | Condición avanzada | none | CEL, translatable subset (ADR-0023), over `arrangement.*` and `client.*` fields including Custom Fields; same validator as ADR-0040 Custom Widgets |
| All pending | Emitir tudo pendente | Everything pending | Todo lo pendiente | `chbTudoPendente` | Clears every criterion above, Matter and expense types included (SISJURI kept those, research S2); Item Kinds, periods and billing method stay; asks for confirmation with the count |

### 3.3 Options

| Option | pt-BR | Default | Rules |
|---|---|---|---|
| Check only | Somente conferência | off | §8 |
| Initial status | Situação inicial | Em revisão | **Decided 2026-11-29.** *Em revisão* (default), *Encaminhada para minuta* or *Encaminhada para faturar* (SISJURI `cbSituacao` 1 / 2 / 4, EPFD:668; LegalDesk 12 `P` / `EM` / `EF`). The last two **skip review** and need `prebill-batches.skip-review` (§10) when the batch starts and, for a schedule, at each run. Details below |
| Invoice template | Tipo de relatório | arrangement's | Overrides the arrangement's template on these Pre-bills only (EPFD:55) |
| PDF package | Gerar PDFs | off | After the batch, one ZIP per billing attorney in `IFileStore`, linked from the batch (SISJURI "Processamento Lote", EPF:166-186, and its "Impressão Lote" screen). Sub-option **Omit Matter notes** (*Omitir observações dos casos*, SISJURI `chkObservacao`, EPFD:18). Needs the Pre-bill report |

**Not offered:** "Apagar / Substituir pré-faturas" and "Apagar / Substituir minutas" (decided, §3.4); "Corrigir valor base" (automatic, §3.6); printing to a printer or screen and Word, Excel or RTF exports during the run (each Pre-bill opens and downloads in the browser); Protheus.

**Skipping review** (decided 2026-11-29: the billing operator may create Pre-bills already forwarded):

- The Pre-bill is created **in the chosen status** with the same content a reviewed one would start with; its history says "Encaminhada pelo lote N (revisão dispensada) por <User>". It is still a Pre-bill: the review Spec's actions (recall, return to review) apply to it.
- An arrangement that **requires a draft invoice** (`draftRequired`, *Minuta obrigatória*, `billing-arrangements.md` §1) gets *Encaminhada para minuta* even when the batch asked for *Encaminhada para faturar*; the unit says so. (Confirmed by the product owner 2026-11-30.)
- Units with Billing Issues create nothing, as always; Check only ignores the option.
- Without `prebill-batches.skip-review`, the option shows disabled with "Seu perfil não permite dispensar a revisão"; the API answers 403 `skip-review-not-allowed`. A schedule whose owner lost it is suspended like any lost Permission (§9, ADR-0047 §11).

### 3.4 Existing Pre-bills are never replaced (decided 2026-11-29)

A batch **never cancels, replaces or changes** an existing Pre-bill, in any status, nor a Draft Invoice. SISJURI's "Apagar / Substituir" options (on by default, EPFD:664) cancelled open Pre-bills, reviewed ones included (statuses 1, 3, 8, 9 and, with a preference, 4), and billed their items again, losing the review (research §2.1 rows 23-24, S4). In the platform:

- Items already on an open Pre-bill are **not selected** (SISJURI's behaviour without the option, EPF:1190-1191, 1248-1249).
- The arrangement's **other** pending items still get a new Pre-bill. Each Pre-bill keeps its own snapshot (`billing-arrangements.md` §2 rule 10).
- The unit lists the open Pre-bills it left untouched, with links ("2 lançamentos já estão na pré-fatura 4512, em revisão"); if nothing else is pending, its outcome is *Nada a faturar* with that note.
- A Pre-bill is corrected **in place** by its review (`docs/specs/prebill-review.md`): edits, write-off, defer, transfer and add. Cancelling is no longer the only way to redo it. When a fresh Pre-bill is still wanted, *Cancelar e gerar de novo* frees the items and runs a one-arrangement batch, and keeps the review's work: the edits are on the entries, and instructions and reviewer discounts are copied (`prebill-review.md` §3.3).

### 3.5 What a Draft Invoice ("minuta") is

In SISJURI, a **minuta** is the **draft of the invoice**: the invoice already laid out, with its number, due date, withheld taxes and net amount, sent to the Client to approve **before** the real Invoice is issued (`RCR.FATURAMINUTA`; research §2.6). A Pre-bill "marcada para emitir minuta" goes to *Minutas › Emissão*; the draft is then pending, approved, billed or cancelled; once approved, the Invoice is issued from it. A Pre-bill "marcada para emitir fatura" skips the draft. LegalDesk 12 BackOffice keeps the same two routes (`EM`, `EF`) and lets an arrangement make the draft mandatory (`MINUTA_OBRIGATORIA`).

Glossary term: **Draft Invoice** (pt-BR *Minuta*; es *Borrador de factura*), proposed with this Spec. It is not a Pre-bill: a Pre-bill is what the firm reviews internally; a Draft Invoice is what the Client approves. Issuing Draft Invoices is the Invoice Spec's work; this Spec only creates Pre-bills already *Encaminhada para minuta*.

### 3.6 Fixed amounts are corrected automatically (decided 2026-11-29)

SISJURI corrected the fixed amount of Misto and Valor mínimo Casos **only when the operator ticked** "Corrigir Valor Base" in the batch (EPFD:700; OBJ:8546-8582): forget it once and the Client is billed the old amount. The platform has **no such option**. Every fixed amount a unit bills (fixed instalments, the Misto fixed fee and its allowance when given as a value, the Valor mínimo) is the **amount its terms give for the period billed**:

- **Terms** (on the arrangement, `billing-arrangements.md` §4.1): base value, base date, correction *none / index / conversion table*, the index or table, and the **correction periodicity in months** (SISJURI `PERCORRECAO`, labelled "Periodicidade (meses) – Correção", CVC; not a percentage).
- **When it changes:** the base value is corrected from the base date at every correction anniversary (base date + *n* × periodicity) that falls **on or before the end of the period billed** (for an instalment, its reference period end; SISJURI used the last open instalment's end, then the reference period end, COR). Between anniversaries the amount stays the same; *none* never changes it. (This reading of the periodicity is confirmed or corrected by the Parity Run below.)
- **Computed, not typed:** the unit computes it from the terms and the index values, stores on the Pre-bill line the base value, index, start and end months, factor and corrected value (a trace, as ADR-0041's Valuation Trace), and shows it to the reviewer. The arrangement's base value is never overwritten (SISJURI wrote `PASTA.VALORATUALIZADO`).
- **Missing index value** for a month the correction needs: the arrangement's Pre-bill is not generated and a Billing Issue **`missing-correction-index`** names the index and month ("Onde corrigir": the index's values). It joins the codes of `billing-arrangements.md` §13.
- **The formula** (index month lag, compounding, rounding to the cent) is the fixed-fee Spec's and must match SISJURI's `SSJR.FAT_CORRECAOINDICE` and `FAT_CORRECAOTABCONV` in a Parity Run. Their source is not in the repositories (searched `sisjuriv11` and `_trunk`, only calls: `CasoVencCondCobFA.pas:564-566`, COR, `Instalação LegalDesk 05 - Sync com Sisjuri.sql:6290`), so it must be exported from a SISJURI schema's DDL (code only, no data) (§16).
- **Intentional Divergence** for migrated Tenants: SISJURI arrangements whose stored corrected value is stale because nobody ticked the box are billed at the correct value from the first platform Pre-bill; the Pre-load lists them (base value, stored value, value from the terms).

### 3.7 Preview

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
| Someone else acted on my batch, filter or schedule (`manage-all`) | yes | on | "Bruno pausou o lote 128." / "Bruno alterou o filtro compartilhado 'Sócios A-M'." |

Recipients: owner and followers; schedule events also go to Tenant Admins. Each User sets e-mail on/off per event in **Preferências › Notificações**. E-mails carry no amounts or Client names beyond the counts and the batch name (which the operator chose). The bell lists notifications with read/unread, kept 90 days.

## 8. Check only

Runs every unit without saving Pre-bills or Billing Issues. Each unit records outcome `checked` with the totals it would bill (fees, expenses, discounts, total in the Billing Currency), **broken down per Matter** (SISJURI's check run per child Caso, `RELCONFIGUALPREFAT`, EPF:241-244), or the Issues it would raise (code and text as BA §13). Items already on an open Pre-bill are reported, not counted (SISJURI's check run counted them, EPF:1190). The batch page lists them and exports CSV. Arrangements are claimed as in a real batch (they are read consistently), and claims are released at the end.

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

| Permission | pt-BR | Allows | Faturista | Others built-in |
|---|---|---|---|---|
| `prebill-batches.run` | Lotes de pré-faturas: gerar | Start, pause, resume, cancel and re-run own batches; save and share own Batch Filters | yes | Administrador, Faturista, Administrador de faturamento (migration `GrantPrebillBatchesRunToBillingAdmin`, 2026-12-01) |
| `prebill-batches.schedule` | Lotes de pré-faturas: agendar | Create and change own Batch Schedules | yes | Administrador |
| `prebill-batches.view-all` | Lotes de pré-faturas: ver todos | See every batch of the Tenant | yes | Administrador (corrected 2026-12-04 by the owner to match the seed `PrebillCoreSql`: the Sócio revisor follows its own Pre-bills through *Minhas revisões*; `docs/specs/workflow-templates.md` §7 O9) |
| `prebill-batches.manage-all` | Lotes de pré-faturas: gerenciar todos | Pause, resume, cancel and re-run **anyone's** batch; change, suspend or delete anyone's shared Batch Filter or Schedule | **yes** (decided 2026-11-29) | Administrador |
| `prebill-batches.skip-review` | Lotes de pré-faturas: dispensar revisão | Start or schedule a batch whose Pre-bills start *Encaminhada para minuta* or *para faturar* (§3.3) | **yes** (decided 2026-11-29) | Administrador |

**Why the Faturista manages every batch** (product owner, 2026-11-29): billing operators split the work by filter but **cover for each other**: one is away, another pauses the batch that is hitting a database problem, re-runs a colleague's failures after the rate is fixed, or moves a shared schedule. Making that wait for an Administrator would stop billing for a routine act. Every such act is audited with who and when (ADR-0047 §15), and the owner is notified when someone else pauses, cancels or re-runs their batch or changes their shared filter or schedule. A firm that wants each operator limited to their own batches removes `manage-all` from its Faturista Profile, or creates a "Faturista júnior" Profile without it: **every Permission above is configurable per Profile** (ADR-0036).

Starting any batch also requires `prebill-batches.run` at start time (checked again for schedules, with the stored Profile), and `skip-review` when the initial status skips review. Billing Issues' view/dismiss stay as BA §13.

## 11. API

| Method and path | Permission | Notes |
|---|---|---|
| `POST /api/prebill-batches` | run | Body: filter (inline or `filterId`), itemKinds, periods, options (`initialStatus`: `in-review` / `forwarded-draft` / `forwarded-invoice`; the last two need `skip-review`), name; optional `Idempotency-Key` header (same key and body → same batch; other body → 409). Returns 202 + id |
| `POST /api/prebill-batches/preview` | run | §3.7 |
| `GET /api/prebill-batches?state=&owner=&from=&to=` | run (own) / view-all | List |
| `GET /api/prebill-batches/{id}` | owner, follower or view-all | Header + counts + ETA |
| `GET /api/prebill-batches/{id}/units?outcome=&page=` | same | Rows |
| `GET /api/prebill-batches/{id}/events` | same | SSE |
| `POST /api/prebill-batches/{id}/pause`, `/resume`, `/cancel` | owner+run or manage-all | 409 when the state doesn't allow it |
| `POST /api/prebill-batches/{id}/rerun` | run | Body: arrangement ids (optional) → successor |
| `POST /api/prebill-batches/{id}/follow`, `DELETE …/follow` | can see it | |
| `GET/POST/PUT/DELETE /api/prebill-batch-filters[/{id}]`, `GET …/coverage` | run | Versioned (`IVersioned`, 409 on stale) |
| `GET/POST/PUT/DELETE /api/prebill-batch-schedules[/{id}]` | schedule | Response includes `nextRunAt` |

Errors: 403 `skip-review-not-allowed`; 409 `arrangement-in-batch`, `batch-state`, `filter-in-use`; 422 `no-arrangements`, `invalid-condition`, `period-invalid`.

## 12. Screens (web `features/prebill-batches`, with Feature Guide and Guided Tour)

- **Faturamento › Lotes de pré-faturas**: list per reference patterns; status tabs (Em andamento, Agendados, Concluídos, Todos) with counts; columns number, name, owner, started, progress bar or outcome counts; row actions by state (Acompanhar, Pausar, Cancelar, Reprocessar falhas, Ver pré-faturas, Ver pendências). Primary button "Novo lote".
- **Novo lote**: load a Batch Filter or start blank; criteria as filter chips (§3.2), Item Kinds and periods, options (initial status, disabled with its reason without `skip-review`); live preview; buttons "Gerar agora", "Salvar filtro", "Agendar". A warning, not a block, when the fees period ends after the latest closed Cut-off day ("O período ainda não fechou para todos os profissionais").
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
17. **Never replaces a Pre-bill in review.** Arrangement G has Pre-bill 4512 *Em revisão* with 2 November Time Entries; 3 more November entries were recorded after it. A batch for 11/2026 creates Pre-bill 4530 with the 3 new entries only; 4512 is unchanged (same lines, same reviewer notes); G's unit shows "2 lançamentos já estão na pré-fatura 4512, em revisão". Had there been no new entries, G's outcome would be *Nada a faturar* with the same note.
18. **Skip review.** Carla (Faturista, which holds `skip-review`) starts a batch over A, B and H with *Encaminhada para faturar*. A and B are created *Encaminhada para faturar*, history "Encaminhada pelo lote 130 (revisão dispensada) por carla"; H requires a draft invoice and is created *Encaminhada para minuta*, its unit saying so. Diego, whose Profile lacks `skip-review`, sees the option disabled ("Seu perfil não permite dispensar a revisão"); his API call with `forwarded-invoice` gets 403 `skip-review-not-allowed`.
19. **Automatic correction.** Arrangement M (Misto) has base value R$ 10.000,00 on 01/01/2026, correction by index "IPCA (fictício)" every 12 months. The index values of the synthetic Tenant give a factor of 1,0450 from 01/2026 to 01/2027. A batch for 12/2026 bills the fixed fee at 10.000,00 (no anniversary yet); a batch for 01/2027 bills 10.450,00, the line's trace showing base, index, months and factor. No operator option exists. With the 01/2027 index value missing, M's unit ends *Com pendências* with `missing-correction-index` naming the index and month, and the other arrangements are generated.
20. **Covering for a colleague.** Ana's batch 128 is running; Ana is away. Bruno (Faturista, `manage-all`) pauses it, and later re-runs its failures; both acts are in the batch's history with Bruno's name, and Ana gets "Bruno pausou o lote 128". A firm that removed `manage-all` from Bruno's Profile sees "Pausar" disabled for him ("Somente o responsável ou quem gerencia todos os lotes").

## 14. Testing

- **Unit:** ETA calculation, outcome aggregation, schedule next-run (calendar day, last day, after Cut-off with holidays and tolerance times), filter → query translation for each criterion (one case per row of research §2.1 that maps to a criterion), initial status with and without `draftRequired`, correction anniversaries.
- **Integration (PostgreSQL and Oracle):** claim/lease and expiry, unique `batch_unit_id`, arrangement claim conflict, versioned item link with a concurrent edit, examples 1, 3-9, 13, 16-18, 20 with a test generator implementing the emission contract (fixed outcomes per arrangement, including injected timeouts).
- **Fault injection:** kill the worker process mid-batch in an integration test host (example 3).
- **Performance suite** (`tests/Performance`): deterministic synthetic data generator (seeded), budgets of example 15 asserted; results kept as CI artifacts to show the trend.
- **e2e:** start a small batch, watch the bar reach 100%, open the Issues link, re-run; play the Guided Tour.

## 15. Volumes and performance

Firms generate thousands of Pre-bills at once. The budgets below are **per Tenant at parallelism 4** on the staging profile, measured by the performance suite (ADR-0047 §8); a regression fails the job.

| Measure | Budget | Why it holds |
|---|---|---|
| Batch of **5,000** arrangements, 250,000 Time Entries, 25,000 expenses | ≤ 15 min | 4 units at a time × 900 s ÷ 5,000 = **0.72 s per arrangement on average**; most arrangements have tens of items |
| Batch of **20,000** arrangements | ≤ 60 min at 4, ≤ 30 min at 8 | Linear in arrangements; parallelism is the Tenant Setting `billing.prebillBatchParallelism` (1-16) within the installation's ceiling |
| Expansion (filter → units) | 10,000 arrangements in ≤ 30 s | One set-based query per chunk of 500, no per-arrangement round trip |
| First Pre-bill | ≤ 30 s after start | Largest-first order starts working at once |
| Time per arrangement | p50 ≤ 0.5 s, p95 ≤ 2 s, 1,000-line Pre-bill ≤ 5 s | Items read set-based in pages; lines written in batches; rates, Professional Periods, Exchange Rates and index values cached once per batch |
| Statements per unit | ≤ 20, whatever its size | Set-based reads and batched writes; the performance suite counts them |
| Worker memory per unit | ≤ 64 MB for a 1,000-line Pre-bill | Items are **streamed in pages of 2,000**, never all loaded; a Pre-bill above 10,000 lines is still produced, page by page |
| Worker memory per batch | ≤ 256 MB of read cache | Per-batch cache with a size cap (least recently used out); invalidated by revaluation messages |
| Database contention | No row updated by more than one unit | Progress is counted from unit rows (indexed by batch, state), never a shared counter; units write only their own arrangement's rows |

**Nothing heavy reaches the browser.** The browser never receives the list of units or items in bulk:

- **Progress** is a small payload, **≤ 1 KB** (state, counts per outcome, weight done and total, throughput, ETA), pushed by SSE at most every 2 s, or polled every 5 s from `GET /api/prebill-batches/{id}` (header only, no units) when a proxy buffers the stream. A batch of 50,000 units costs the browser the same as one of 5.
- **Units** are paged on the server (50 per page, filtered by outcome); **Pre-bills and Billing Issues** open in their own paged lists, filtered by the batch.
- **Exports** (Check only CSV, PDF package) are built by the worker into `IFileStore` and downloaded by link; never assembled in the browser or in a request.
- The Home Dashboard Widget reads the same small progress payload.

**Indexes the units and items need** (both databases, ADR-0026): units by (batch, state, weight desc) for claiming and counting; claims by arrangement (primary key); Time Entries and expenses by (arrangement coverage Matter, billing status, date) so expansion and each unit read only pending items in the period.

## 16. Decisions of 2026-11-29 and open points

The product owner answered the three Domain Expert questions of the first draft on 2026-11-29:

1. **Replacing Pre-bills in review: no.** A batch never replaces or changes an existing Pre-bill (§3.4). SISJURI's "Apagar / Substituir pré-faturas (minutas)" (EPFD:658, 692; OBJ:7704-7930) and LegalDesk 12's `substituirPreFaturas/Minutas` (refused, R01) are not offered.
2. **Skipping review: yes, by Permission.** A batch may create Pre-bills already *Encaminhada para minuta* or *Encaminhada para faturar* (SISJURI EPFD:668, EPF:675-694; LegalDesk 12 `EM`/`EF`, R01), for any arrangement, by a User whose Profile holds `prebill-batches.skip-review`; built-in Faturista has it (§3.3, §10).
3. **"Corrigir valor base": automatic.** Fixed amounts follow the arrangement's correction terms (index or conversion table, and correction periodicity) whenever billed; there is no operator option (§3.6).

And on Permissions: the Faturista gets `manage-all` too, since operators cover for each other (§10).

**Confirmed by the product owner on 2026-11-30:** the performance target (5,000 arrangements in 15 minutes or less, §15); `Platform/Notifications` with MailKit as the SMTP library; the platform's own worker queue (no Hangfire or Quartz.NET); an arrangement already in another running batch is skipped with a link to it; `draftRequired` sends the Pre-bill to *Encaminhada para minuta* even when the batch asked for invoice; the Draft Invoice is its own step (`docs/PLAN.md` updated). **Changed:** SISJURI's "internacional" Client needs no special handling: the Billing Currency filter is enough, so there is no foreign-Client criterion.

Still open (researched; none blocks the batch runner):

1. **Correction formula parity.** `SSJR.FAT_CORRECAOINDICE` and `FAT_CORRECAOTABCONV` are database functions whose source is in neither repository (searched `/mnt/e/Projetos/sisjuriv11` and `/mnt/e/Projetos/_trunk`: only calls, e.g. `BCSCadastro/Frames/CasoVencCondCobFA.pas:564-566`, `00 - Atualizacao.sql:11105-11112`, `Instalação LegalDesk 05 - Sync com Sisjuri.sql:6290`). Their DDL (code, no data) must be exported from a SISJURI schema for the fixed-fee Spec; the Parity Run then confirms §3.6's anniversary reading.

## 17. Implementation plan (PR-sized)

1. **This PR** (`internal`): research, ADR-0047, this Spec, glossary, terminology, notes in billing-arrangements §13.
2. **Unit runner in the worker** (`internal`): Tenant loop, round-robin, per-Tenant cap and installation ceiling, lease claim/renew/expiry (portable), retry policy; tests on both databases.
3. **Notifications platform** (`feature`): `Platform/Notifications` (table, `INotifications`), bell in the shell, Preferências › Notificações, e-mail sender (Mailpit locally); Feature Guide.
4. **Batch core** (`feature`): `prebill_batch`, `prebill_batch_unit`, `prebill_arrangement_claim` (both migrations), expansion, states, pause/resume/cancel, progress and ETA, SSE, audit, Permissions migration; driven by a test generator behind `IPrebillUnitGenerator`; examples 3, 4, 7-10, 16.
5. **Batch screens** (`feature`): list, Novo lote (inline criteria), batch page, Feature Guide and Tour, e2e.
6. **Batch Filters** (`feature`): saved and shared filters, preview, coverage check, advanced Condition; examples 14.
7. **Emission wiring** (`feature`, after billing-arrangements step 9; milestone 2 ships a minimal batch core with it, `docs/specs/prebill-emission.md` §3.10): real generator, Billing Issues with the batch as run, item links through Time & Expense, valuation drain, re-run and Issues re-process; examples 1, 2, 5, 6.
8. **Schedules** (`feature`): one-off, monthly, after Cut-off (needs ADR-0042's Cut-off), run-as Profile check, missed runs; examples 11, 12.
9. **Notifications and Widget** (`feature`): batch events, digest, Home Dashboard Widget.
10. **Performance suite** (`internal`): synthetic generator, budgets, nightly and weekly jobs; example 15. Tuning PRs as needed.
11. **Check only and PDF package** (`feature`): example 13; PDFs after the Pre-bill report exists.
12. **Skip review** (`feature`, with the review Spec's statuses): `prebill-batches.skip-review` migration granting it to Faturista, initial status option, `draftRequired` rule; example 18.
13. **Automatic correction** (`feature`, in the fixed-fee Spec's PR): correction anniversaries, trace on the line, `missing-correction-index`; example 19; Parity Run against SISJURI's functions once their DDL is exported.
14. **Job queue screen** (`feature`, later; recommended by the product owner 2026-11-30): *Administração › Processos em segundo plano*, for Tenant Admins: every job of the Tenant's worker queue (Pre-bill Batches, exports, PDF packages, later job types) with type, owner, status, progress, started/finished and error code; filters and status tabs per `docs/ux/reference-patterns.md`; actions retry, pause/resume and cancel through each job type's own rules (a batch keeps §5's). Built on the shared unit runner (plan step 2), so each job type only registers its labels and actions.
