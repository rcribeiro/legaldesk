# Spec: Pre-bill Emission (hourly and fixed fee), Pre-load of Billing Arrangements and the Pre-bill Parity Run

**Status:** Proposed 2026-12-01 for milestone 2 of the billing baseline ("Pre-bills for hourly and fixed fee, with discounts, Payor splits, Invoice Contacts, Billing Issues and review by Matter; Pre-load of Billing Arrangements; Parity Report v1", target 10–12 Dec 2026). ADR-0055 records the decisions that bind other Features. Follows ADR-0045 (Billing Arrangements, Billing Issues), ADR-0047 (Pre-bill Batches), ADR-0041 as amended by ADR-0053 §8 (valuations from Billable Time), ADR-0053 (Billing Review, hold setting), ADR-0039 (rates), ADR-0036 and `docs/specs/access-by-permission.md` (Permissions), ADR-0028/0029/0030 (Data Issues, Legacy Archive), ADR-0026 (portable data), ADR-0048 (no OFFSET, exports in the worker). Wording follows `GLOSSARY.md` and `docs/terminology.md`; legacy evidence is cited as `file:line` (ADR-0014).

Abbreviations: `S11` = `/mnt/e/Projetos/sisjuriv11`; `OBJ` = `S11/BCSFaturamento/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql`; `ATU` = `S11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql`; `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`; `BO` = `LD/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql`; `S05` = `LD/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql`; `BKO` = `LD/.ia/BackOffice`; `STR` = the legacy structure print of 2026-11-30 (`make legacy-structure`, dictionary views only, no rows, not committed) of `RCR.PRE_FATURA`, `RCR.PRE_FATPASTA`, `RCR.PRE_TOTADV`, `RCR.FATURA`, `RCR.FATPASTA`, `RCR.TOTADV`, `SSJR.TIME_SHEET_FATURA`, `SSJR.DESPESA_FATURA`, `SSJR.LANCTABELADO_FATURA`, `SSJR.CONDVENCIMENTOS_FATURA`, `SSJR.FAT_PREFATURA_PAGADORES`, `RCR.COBRANCAPREFAT`, `RCR.FATURAMINUTA`, `RCR.FILA_IMPRESSAO`, `RCR.FILA_IMPRESSAOCASOS`, `SSJR.FAT_CONDVENCIMENTOS`, `SSJR.CAD_MULTIPAYER_PASTA`, `RCR.COPIAFATURA`, `SSJR.FAT_LIMITE_MULTIPAYER`, `SSJR.FAT_PERCENTUAL_RATEIO_FATURA`, `SSJR.FAT_SALDOLIMITE`; `BA` = `docs/specs/billing-arrangements.md`; `PB` = `docs/specs/prebill-batches.md`; `RV` = `docs/specs/rates-and-valuation.md`; `TR` = `docs/specs/time-review-by-matter.md`.

## 1. Status and scope

**In:** the Pre-bill (header per Billing Arrangement and period, a section per Matter, lines linked to the items they bill, the snapshot of the arrangement, totals, history, states); emission for the **hourly** method and the **fixed by instalments** method (`BA` §4); the one pure money function that turns valuations, instalments, discounts and Payor shares into amounts (`BA` §3 and §5, `BA` plan step 5); Payor splits with the leftover-cent rule; Invoice Contacts and per-Payor overrides copied into the snapshot (`BA` plan step 4); the Billing Issues emission raises (`BA` §13); the hold setting and the line's two review states (`TR` plan step 8); the minimal Pre-bill Batch that runs emission in M2 (`PB` plan steps 2 and 4, reduced); the Pre-bill list and page (read-only, cancel); the Pre-load of Billing Arrangements and instalments (`BA` §8, plan step 7) and what happens to open legacy pre-bills; the **Pre-bill Parity Run** (Parity Report v1); Permissions; volumes and performance.

**Out (named so later Specs keep them):** Misto, Valor mínimo, overall and per-invoice caps, success fees, monetary correction of fixed amounts and currency conversion (milestone 3: each method's Spec; until then the arrangement gets Billing Issue `billing-method-not-available` or `missing-exchange-rate`, §3.9); expenses and flat-fee services (no expense or service records exist yet; the model has their line kinds, §3.1); **Pre-bill review** (editing lines, invoice discount typed by a reviewer, forwarding, recall): `docs/specs/prebill-review.md` and ADR-0057, which also replace this Spec's reserved line overrides with edits written to the Time Entry and cancel ADR-0053's billed-as switch-over (`TR` plan step 9); Batch Filters, schedules, SSE progress, notifications, check only, skip review and PDF packages (`PB`, milestone 4); Draft Invoices and Invoices (milestone 5); gross-up and taxes (Regulation Reference).

**In plain words.** The billing operator picks a month and some Billing Arrangements (or a Client, or all) and clicks "Gerar pré-faturas". In the background the platform takes, for each arrangement, the billable time of its Matters in that month that is not billed yet, values it with the rates already computed for each entry, adds the fixed-fee instalments that are due, applies the arrangement's discounts, splits everything among its Payors, and saves one Pre-bill with a section per Matter. Each Pre-bill keeps a copy of the arrangement as it was, so later changes don't move it. When something prevents a correct Pre-bill (a missing rate, discounts above the fees, time still waiting for the partner's review when the firm asked to wait) that arrangement gets a Billing Issue and the others continue. Before Cutover, the same arithmetic is run over SISJURI's invoices of the last twelve closed months and the Migration Report shows, for each one, whether the platform reaches the same amounts or why not.

## 2. Terms

No new glossary term except one entry proposed with this Spec:

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Fixed-fee Instalment | Parcela | Installment | Cuota | One amount of a **Billing Arrangement**'s fixed-fee terms, with its reference period, due date and Matter, billed once on a **Pre-bill** (`BA` §4.1; SISJURI `SSJR.FAT_CONDVENCIMENTOS`) |

Screen words (not domain terms): "Seção do caso" (a Pre-bill's Matter section), "Valores mudaram desde a geração" (`ADR-0041` §5 flag), "Incluído no honorário fixo" (a time line consumed by an instalment, §3.4).

## 3. Behaviour

### 3.1 The Pre-bill

A Pre-bill belongs to one Billing Arrangement and one emission (one Pre-bill Batch unit, ADR-0047 §3). It is made of a header, Matter sections, lines, discount lines and Payor amounts. Everything that decides an amount is stored on it, so it can be shown, explained and audited without reading the arrangement again.

**Header** (`prebill`):

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| number | Número | Number | Número | Sequential per Tenant, reserved by the unit (gaps allowed: a rolled-back unit loses its number, as SISJURI's sequence does, `RCR.PRE_FATURA.NUMERO`, STR) |
| arrangement, client | Regra, cliente | Arrangement, client | Acuerdo, cliente | Foreign keys inside Billing (arrangement) and to Legal (Client, ADR-0031) |
| state | Situação | Status | Estado | §3.2 |
| feesFrom, feesTo | Período de honorários | Fees period | Período de honorarios | From the batch (`PB` §3.1); `from` optional (null = everything pending up to `to`) |
| itemKinds | Tipos de lançamento | Item kinds | Tipos de registro | The kinds the batch asked for that this arrangement covers; M2 bills **fees** only |
| currency | Moeda | Billing currency | Moneda de facturación | The arrangement's, from the snapshot |
| billingAttorney, billingOffice | Sócio responsável, escritório faturador | Billing attorney, billing office | Socio a cargo, oficina | Copied from the snapshot as columns, for filters |
| snapshot | Condições da regra | Arrangement terms | Condiciones del acuerdo | JSON (`JsonColumn`): §3.3. Never changed after generation. Keys are camelCase (as are an instalment line's); snapshots and lines written before 2026-12-01 carried some PascalCase keys (`FixedCurrency`, `CorrectedValue`, ...) and are renamed on read (`PrebillSnapshot.CamelCase`), never rewritten. Without `billing.view-amounts` an instalment line hides `baseValue` and `correctedValue` too |
| totals | Totais | Totals | Totales | fees gross, discounts, fees net, expenses (0 in M2), total; recomputed on every change of lines (review, later) |
| engineVersion | | | | Version of the pure function (§3.6) that computed it |
| valuesChanged, valuesChangedBy | Valores mudaram desde a geração | Values changed since generated | Los valores cambiaron | ADR-0041 §5: set when a line's Time Entry is revalued while the Pre-bill is *Em revisão*; the difference in the Pre-bill currency |
| batch, batchUnit | Lote | Batch | Lote | `batch_unit_id` unique (ADR-0047 §4) |
| generatedBy/At, canceledBy/At, cancelReason | | | | History; the full trail is in `prebill_event` |
| version | | | | `IVersioned` (ADR-0026) |

**Matter section** (`prebill_matter`): one per Matter with at least one line: Matter, its position on the Pre-bill (Matter code order), fees gross (sum of its rounding groups, §3.6 step 1, plus its instalment lines), each kind's subtotal, discounts, net. Presentation "as one Matter" (`BA` §5) is applied by the Invoice layout, never here: the Pre-bill always keeps each item's real Matter.

**Line** (`prebill_line`):

| Field | Rules |
|---|---|
| kind | `time` (M2), `instalment` (M2), `time-in-fixed-fee` (M2, §3.4, amount 0), later `service`, `expense`, `success-fee`, `minimum-adjustment`, `mixed-excess`, `cap-excess` (each by its method's Spec) |
| source | `time_entry` id or `fixed_fee_instalment` id; unique among the Pre-bill's lines |
| matter | The item's real Matter |
| day | Time Entry day or instalment due date |
| billedAs, category, invoiceCategory | From the valuation used (RV "Valuation"): the billed-as Professional, the Category of its Professional Period for the month, and the Category to print when a Rate Rule names one |
| minutes | The entry's **Billable Time** at generation (ADR-0053 §8), copied because a later revaluation must be explainable against it |
| rate, rateCurrency, value | The valuation's rate, the Rate Table currency and value (raw or 2 decimals per the Tenant's rounding mode, RV step 6) |
| valuation, fingerprint | The `time_entry_valuation` id and inputs fingerprint used (ADR-0041 §5) |
| factor | Conversion factor to the Pre-bill currency; 1 in M2 (a different currency is `missing-exchange-rate`, §3.9) |
| reviewState | The entry's approval and Billing Review states at generation, for display (`TR` §3.3 "the Pre-bill line keeps both states for display") |
| overrides | Nullable Billable Time, billable flag, billed-as, Narrative: reserved for the Pre-bill review Spec (ADR-0053 §4 last bullet: from the Pre-bill on, billing changes the line, never the entry). Null in M2 |
| instalment | For `instalment`: number of total, reference period, base and billed value, description (`BA` §4.1) |

The Narrative, Activity Type, Worked Time and e-billing codes are read from the Time Entry when shown: the entry is locked while on a Pre-bill (`TimeEntry.Locked`, ADR-0053 §4), so copying them would only cost space (about 70% of a line's bytes).

**Discount line** (`prebill_discount`): Matter, Payor (null when it applies to all), source (arrangement discount id, Matter discount, Payor discount, and later invoice discount and cap excess), label in the invoice language, kind (percentage or fixed), percentage, base, amount, itemised, order (`BA` §3 print order), and **month** (`discount_month`, the first day of the month whose fees it discounts; null unless the Pre-bill is split by month, §3.6 step 3).

**Payor amount** (`prebill_payor_amount`): Payor (position in the snapshot), Matter, Item Kind, gross, discounts, net. Σ over Payors = the Matter's amounts exactly (§3.6 step 6). Each Payor's Invoice (milestone 5) is the sum of its rows.

**History** (`prebill_event`): generated (batch, unit, counts), values changed (by which revaluation message), canceled (reason), and later every review action; who and when.

### 3.2 States

| State | pt-BR | en | es | Arrives |
|---|---|---|---|---|
| `in-review` | Em revisão | In review | En revisión | **M2**: every generated Pre-bill starts here |
| `canceled` | Cancelada | Canceled | Cancelada | **M2** |
| `forwarded-draft`, `forwarded-invoice` | Encaminhada para minuta / para faturar | Ready for draft invoice / Ready to bill | Enviada a borrador / a facturar | Pre-bill review Spec; batches that skip review (`PB` §3.3, M4) |
| `draft-issued` | Minuta emitida | Draft invoice issued | Borrador emitido | Draft Invoice Spec (M5) |
| `invoiced` | Faturada | Billed | Facturada | Invoice Spec (M5) |

There is **no "draft" Pre-bill state**: what an operator wants to see before generating is *Check only* (`PB` §8, M4), and the draft the Client approves is the **Draft Invoice** (glossary). SISJURI's eleven situations (`RCR.PRE_FATURA.SITUACAO` 0–10, STR; meanings `docs/legacy/prebill-batch-research.md` §2.5) and LegalDesk 12 BackOffice's `P, R, AF, EF, EM, ME, FT, C` (`BKO/10-estados-e-regras.md:9-18`) map onto these when their Specs arrive; none is migrated (§6.3).

**Cancel** (M2): *Em revisão* → *Cancelada*, with a reason (≤ 2,000, as LegalDesk 12 `CancelamentoPrefatura`, `BKO/10-estados-e-regras.md:40`), in one transaction: the lines stay for history; the Time Entries are released through Time & Expense's contract (§3.7); instalments go back to *pending*; Billing Issues are not touched. A canceled Pre-bill never comes back; the next batch makes a new one (`PB` §3.4).

**Versioning.** The header is `IVersioned`. Generation writes revision 1; each later change (review, M4+) is one `prebill_event` row with the values before and after and bumps the version; lines are updated in place, never copied. LegalDesk 12 BackOffice copies the whole composition per revision (`FAT_PREFAT_REV_BKO`, `FAT_PREFAT_ITEM_BKO`, BO:7698-7859): for a 1,000-line Pre-bill reviewed ten times that is 10,000 line rows; an event log gives the same audit at one row per change. *Corrected 2026-12-02 (ADR-0057, Context):* BackOffice keeps one open revision per review cycle, edited in place, with a field-level act log (BO:11122-11240, 12955-12961); the event log is still the lighter choice, but the size comparison above overstates the legacy cost.

### 3.3 The snapshot

Taken in the unit's transaction from the arrangement as it is when the unit runs (ADR-0047 §7): Fee Type and billing method; currency and languages; billing office and attorney; payment method and bank account; invoice template; presentation (`BA` §5); `draftRequired`; the **Payors** in their order with shares, billing addresses, PO numbers, **Invoice Contacts** (primary first) and **per-Payor overrides already resolved to effective values** with their origin ("da regra" / "deste pagador", `BA` §1.2), among them each Payor's **billing office** (`overrides.billingOffice`, its own or the arrangement's; also on that Payor's `prebill_payor_total.billing_office_id`, which the issue numbers and dates by, `invoices.md` §3.3, §3.4.2); the **discounts** in force for the period (`BA` §3, with each coverage row's Matter discount); the fixed-fee terms used (`BA` §4.1); the coverage rows that routed the items; the arrangement's `version`. About 2–20 KB of JSON per Pre-bill.

Rules: `BA` §2 rule 10 (a change to the arrangement never changes an open Pre-bill; the arrangement shows "N pré-faturas abertas usam os valores anteriores"); the Invoice (M5) reads Payors, contacts and overrides from the snapshot, never from the arrangement.

### 3.4 What a unit bills (M2)

For arrangement *A*, fees period [*from*, *to*] and Item Kinds *K* of the batch:

1. **Gates.** If *A* is not ready to bill (`BA` §2 rule 7) → `arrangement-not-ready`; if it has no billing office (`BA` §1; a guard, since that already makes it not ready) → `no-billing-office`. The Pre-bill freezes *A*'s billing office (`prebill.billing_office_id`), which its issue numbers and dates in (`invoices.md` §3.4.2). If its method is not hourly or fixed by instalments → `billing-method-not-available` (§3.9). If fees billing is stopped on *A* (`billingStopped`, `BA` §1) → nothing to bill for fees.
2. **Routing.** Fees coverage rows of *A* (`BA` §1.1) give, per Matter, the months *A* bills; intersected with [*from*, *to*] they give **date ranges per Matter**. Items outside them belong to other arrangements or to nobody (`not-covered`, raised by the Coverage Check, ADR-0045 §2).
3. **Time Entries** (hourly, and fixed by instalments for §3.4 step 5): billable, *Unbilled*, not on a Pre-bill, not locked by the fixed-fee review (`TimeEntry.Locked` false), dated in the ranges, read through `IPrebillItems.PageTimeAsync` (`TimeExpense.Contracts`, new) in pages of 2,000 by keyset (`matter_id`, `worked_on`, `id`). Non-billable entries are never selected (SISJURI `cobrar = 'S'`, ATU:4548-4549; `docs/legacy/prebill-batch-research.md` §2.2). Entries already on an open Pre-bill are not selected (`PB` §3.4).
4. **Valuations.** The unit drains the pending revaluation messages of its Matters first (ADR-0041 §6, ADR-0047 §7), then reads each entry's current valuation (Billing's own `time_entry_valuation`, by primary key in IN lists of 500). A valuation whose trace says *no rate*, *no Professional Period* or *no Matter Rate Terms* becomes `missing-rate`, `missing-professional-period` or `missing-rate-table`; two Rate Table currencies among one Matter's hours become `rate-table-currency` (SISJURI aborts the run there, OBJ:8255); a Rate Table currency other than the arrangement's (or a Payor's) becomes `missing-exchange-rate` until Exchange Rates exist (M3).
5. **Fixed by instalments.** Instalments of *A* that are *pending*, approved when `instalmentsNeedApproval` (else `instalment-not-approved`, naming them), with a **due date ≤ *to* + the lead days** (Tenant Setting `billing.instalmentLeadDays`, national and foreign, from SISJURI's `SUGVENCNAC` / `SUGVENCINTER`: SISJURI offers an instalment when `today + lead days ≥ due date`, OBJ:463-470, `B.SITUACAO = 'N'`). Each becomes an `instalment` line on **its Matter** (the instalment's Matter, §6.1; the Matter SISJURI keeps it on, `FAT_CONDVENCIMENTOS.PASTA`, STR) at its base value; terms with a correction index are `billing-method-not-available` until M3 (`PB` §3.6). Missing required terms → `fixed-fee-incomplete`.
   **Time of a fixed-fee arrangement:** when the Tenant Setting `billing.fixedFeeConsumesTime` is on (SISJURI preference `VINCTSFATFIXO`, OBJ:7628; cursor `CTimeSheet4` links the Caso's time entries dated in the instalment's reference period to the fixed invoice, OBJ:7019-7058), the billable Time Entries of *A*'s Matters dated in a billed instalment's reference period become `time-in-fixed-fee` lines at amount 0 ("Incluído no honorário fixo"), keep their valuation for reports, and are billed with the instalment. Off: they stay Unbilled. Default and meaning to be confirmed (§8, question 1).
6. **Hold setting** (`billing.holdPrebillsUntilTimeReviewed`, ADR-0053 §8, `TR` example 19): when on and any selected billable entry is *Pending* in Billing Review, the unit raises `time-not-reviewed` naming each Matter and its count, and generates nothing.
7. **Compute** with the pure function (§3.6). Discounts above the amount they apply to → `discounts-exceed-amount` (`BA` §3 step 8).
8. **Nothing to bill** when no line results; the unit says which open Pre-bills hold the rest (`PB` §3.4).
9. **Write**, in the unit's single transaction (ADR-0047 §3): header, sections, lines (batched inserts of 500), discount lines, Payor amounts, event; link the items (§3.7); mark instalments *on a Pre-bill*; raise or reopen Billing Issues, or resolve the arrangement's open emission Issues for this batch's parameters (`BA` §13 lifecycle); commit.

One Billing Issue per cause (`BA` §13): a unit with three Categories missing in one Rate Table raises one `missing-rate` listing the three. The unit collects every cause it can see before stopping (it does not stop at the first), so the operator fixes them in one pass.

### 3.5 Examples of what reaches a Pre-bill

Hourly arrangement, November 2026: BF's 3 entries of 60 minutes at 400,00 and CF's 2 entries of 90 minutes at 650,00 on M1 → section M1: BF group 1.200,00, CF group 1.950,00, fees gross 3.150,00. Fixed by instalments, R$ 5.000,00 monthly, instalment 3/12 for 11/2026 due 05/12/2026, lead days 10, batch up to 30/11/2026: 05/12 ≤ 30/11 + 10 → billed on M1 (its Matter) as "Parcela 3/12 – 11/2026" 5.000,00; with `fixedFeeConsumesTime` on, the 6 November entries of M1 are listed at 0,00 under it.

### 3.6 The money function (one function, one rounding rule)

`PrebillMath.Compute(input) → result`, pure, in `Billing.Domain`, decimal only, no I/O, no clock. Input: per Matter the valued lines (value, rate, rate currency, factor, billed-as, invoice Category), instalment amounts, the snapshot's discounts and Payors; optional invoice discount (for review and the Parity Run). Output: rounding groups, Matter gross, discount lines, Payor amounts, totals, and the Billing Issues it detects. The same function serves emission, the Pre-bill review's recomputation (later), the Parity Run (§7) and Check only (M4). **The one rounding rule** is `Money.Round` (2 decimals, midpoint away from zero, Oracle's `ROUND`; RV step 6), applied only at the points below; every other intermediate is exact.

1. **Rounding groups.** A Matter's time fees are the sum, per **rounding group** (Matter, billed-as Professional, rate, invoice Category, rate currency, factor), of `Money.Round(Σ values × factor)`. SISJURI does exactly this (`SSJR.FAT_VW_FATURAMENTO_TS_RESADVG`: `Round(sum(valor_advg) × indice, 2)` grouped by Caso, Professional, rate, index, currency and Category, ATU:2243-2254; summed per Caso by `FAT_VW_FATURAMENTO_TS_PASTA`, ATU:2256-2266), and LegalDesk 12's engine reproduces it (`BKO/11-calculos.md` §2, "Bruto do caso"). With the Tenant's raw rounding mode, two entries of 30 minutes at 283,33 by two Professionals give 141,67 + 141,67 = **283,34**; by one Professional, **283,33**. With the 2-decimal mode each value is already rounded (RV step 6) and the group sum is exact. Instalment amounts are already in cents. **Matter gross** = Σ groups + instalments.
2. **Cap excess and minimum** (milestone 3): zero in M2; the slot exists in the order of `BA` §3 step 2. Proposed computation: `docs/specs/billing-methods-m3.md` §3.
3. **Dated discounts, per month** (owner decision 7C, 2026-12-01). A discount (or a coverage row's Matter discount) applies to the work of the months it is in force in: when the discounts in force differ between the months billed (a time's month, an instalment's reference month), the Pre-bill is **split by month**: each Matter's gross is split by month (each rounding group's rounded amount spread over its months with `Allocation.Spread` by their exact sums, plus the instalments of each month), so the months add up to the Matter gross to the cent; then every step below runs per Matter **and month**, with that month's discounts, giving one discount line per (Matter, discount, month), each rounded once. A fixed amount is spread over the Matters by the base of the months it is in force in, then over those months. A Payor's own discount is applied per month on the Payor's share of the Matter gross spread over the months, so its month lines add up to its whole. Rounding groups never change. When the discounts are the same in every month (or one month is billed), there is no split: one line per discount, exactly as before. Engine `prebill-math/2`.
   **Percentage discounts**, per Matter, each `Money.Round(base × % / 100)` once, base = the Matter's gross (default, SISJURI `descontoincond = descpadrao / 100 × valorh_faturado`, OBJ:12982, 13066) or the amount after the discounts above it when the discount says so. The coverage row's Matter discount replaces the standard one for that Matter (`BA` §3). **Fixed instalments are fees** and take percentage discounts: SISJURI applies `descpadrao` to `valorh_faturado`, which for a fixed invoice is the fixed value (`DECODE(vlcFixo, 'S', vliValorHFaturado1, …)`, OBJ:12954).
4. **Fixed-amount discounts** (and later the reviewer's invoice discount): spread over the Matters in proportion to their base with **`Allocation.Spread`** (below).
5. **Discounts never exceed** the amount they apply to (`BA` §3 step 8): checked per Matter and in total → `discounts-exceed-amount` listing each discount, its base and the excess.
6. **Payor split.** Each Matter's gross, and each of its discount lines, is split among the Payors by share with `Allocation.Spread`, so Σ Payors = Matter exactly, for every line. A Payor with its own discount (`BA` §1.2) gets its percentage discount lines recomputed on its share of the gross, `Money.Round(gross_p × %_p / 100)`, replacing its split of the arrangement's percentage discounts (ADR-0045 §4); fixed amounts still split by share.
7. **Totals** = sums of the stored, rounded amounts (never re-rounded).

**`Allocation.Spread(amount, parts)`** (one routine for every spread: discounts over Matters, amounts over Payors, and later amounts over e-billing lines): each part gets `Money.Round(amount × base_i / Σ base)` (for Payors, `amount × share_i / 100`); the remainder `amount − Σ parts` (positive or negative, in cents) goes **whole to the part with the largest base after conversion to the Pre-bill currency**, ties to the **earliest** part: the lowest Matter code for Matters, the first Payor in the arrangement's order for Payors (product owner decision 35, 2026-11-30, `BA` §3 step 7; extended here to Payor splits, §8 decision B). Examples: 100,00 over three Matters of 1.000,00 → 33,33 each, remainder 0,01 to the lowest Matter code → 33,34 / 33,33 / 33,33. 100,01 split 50/50 → 50,01 + 50,01 = 100,02, remainder −0,01 to the first Payor → **50,00** and **50,01**.

**Intentional Divergences from SISJURI** (each declared by the Parity Run, §7): SISJURI rounds each Payor's share on its own (`round(g.valorh_faturado × f.percentual / 100, 2)`, OBJ:11888-11893; split of `pd_multipayer`, OBJ:14675-14681), so its Payor Invoices can add up to a cent more or less than the Pre-bill (it even special-cases "100,05 / 2", OBJ:10185-10186): `prebill-payor-cent`. SISJURI never applies the remainder of a spread discount (Suspect 7, `docs/legacy/billing-arrangements-research.md` §4.6): `prebill-discount-remainder`.

**As built (plan step 3, 2026-12-01).** `Billing.Domain`: `Money.Round` (moved ahead of #140, identical), `Allocation.Spread` (a total base of zero gives the whole amount to the earliest part), `PrebillMath.Compute` (version `prebill-math/1`; `prebill-math/2` adds the split by month, §3.6 step 3, without changing any single-month result) and `ArrangementMath.FeesDiscounts`. Payor discounts: a percentage line of the Matter is spread over the Payors; the parts of Payors with their own discount are removed from it and each such Payor gets its own line `Money.Round(gross_p × %_p / 100)` (example 5: arrangement line 60,00, Payor line 80,00). An invoice discount in *replace* mode removes every percentage line, Payor ones included. `discounts-exceed-amount` is checked per Matter, then per Payor, then in total. `Allocation.Spread` gives the remainder back cent by cent, largest base first, ties to the earliest, never taking a part past zero (0,02 over four equal Payors: 0,00 / 0,00 / 0,01 / 0,01); with a one-cent remainder this is decision 35 exactly. Property tests (3,000 seeded random Pre-bills, 20,000 spreads) check that groups, Payors and discount lines always add up to their Matter to the cent and that no part changes sign; a test bounds the allocations for 10,000 lines (one accumulator per rounding group); the wall-clock budget is the performance suite's (plan step 10). The function is tested by unit tests and by conformance vectors in `tests/conformance/prebill-math.json` (input, expected groups, lines and Payor amounts), each Acceptance Example a vector. The web never computes an amount (it displays the server's), so there is no TypeScript runner; if it ever does, it runs the same file.

### 3.7 Linking items (Time & Expense contract)

`IPrebillItems` (`TimeExpense.Contracts`, implemented by Time & Expense, used inside Billing's unit transaction on the same connection, as ADR-0047 §7 and its Consequences ask):

- `PageTimeAsync(ranges per Matter, after, 2000)` → entries (id, Matter, day, Billable Time, billable, billed-as, approval and Billing Review states, version, locked).
- `LinkAsync(entries with the versions read)`: per 500 ids, `SELECT id, version … FOR UPDATE` (portable on both databases), compare with the versions read, then `UPDATE time_entry SET on_pre_bill = 1, version = version + 1 WHERE id IN (…) AND on_pre_bill = 0 AND billing_status = 'Unbilled'`; any mismatch or affected count below the expected throws `concurrent-change` and the unit retries (ADR-0047 §5, `PB` example 5). An edit after the commit gets `entry-locked`.
- `UnlinkAsync(ids)`: on cancel; `on_pre_bill = 0`, version + 1.

Which Pre-bill an entry is on is answered by Billing's `prebill_line (source_kind, source_id)` index, so Time & Expense keeps only its flag (no reference to a Billing table). Revaluation of an entry on an *Em revisão* Pre-bill (ADR-0041 §5) compares the new valuation's fingerprint with the line's and sets the header's "values changed" flag and difference in the same worker batch; it never changes the line.

### 3.8 Payors, Invoice Contacts and per-Payor overrides

Built on the arrangement by `BA` plan step 4 (Invoice Contacts on the arrangement's Payors, ADR-0035 slice 6 retargeted; overrides with effective values). Emission only reads them into the snapshot (§3.3). In M2 they change amounts in two ways: the Payor's share (§3.6 step 6) and its discount override. A Payor currency override different from the arrangement's needs an Exchange Rate (`missing-exchange-rate` until M3); the Payor's billing office (built 2026-12-04) is frozen in the snapshot and on the Payor's total and decides the series and calendar of that Payor's Draft Invoice and Invoice (`invoices.md` §3.3); the other overrides (template, languages, bank account, ISS, closing type, service code, draft required, email) are carried for the Draft Invoice and Invoice Specs.

### 3.9 Billing Issues raised by emission

The codes of `BA` §13 that M2 can meet, plus three (dated discounts that change between the months billed are not an Issue: each month takes its own, §3.6 step 3, owner decision 7C):

| Code | Raised when | Where to fix |
|---|---|---|
| `missing-rate`, `missing-professional-period`, `missing-rate-table`, `rate-table-currency` | From the entries' valuations (§3.4 step 4) | as `BA` §13 |
| `missing-exchange-rate` | A conversion is needed (Rate Table or Payor currency ≠ Pre-bill currency); always in M2, since Exchange Rates arrive in M3 (decision 37) | Exchange Rates (M3); until then, the arrangement or the Rate Table |
| `discounts-exceed-amount` | §3.6 step 5 | Arrangement, Discounts tab |
| `arrangement-not-ready`, `no-billing-office`, `fixed-fee-incomplete` | §3.4 steps 1 and 5 | Arrangement |
| `time-not-reviewed` (ADR-0053 §8) | Hold setting on and billable entries *Pending* in Billing Review; one Issue naming each Matter and count | Revisão por caso, filtered by the Matters |
| **`instalment-not-approved`** (new) | An instalment due in the period needs approval and has none (SISJURI `APROVADO`, `FAT_CONDVENCIMENTOS`, STR; the view's `parcela_aprovada`, OBJ:446) | Arrangement, Fixed fee tab |
| **`billing-method-not-available`** (new, temporary) | The arrangement's method is Misto, Valor mínimo or hourly with a cap, or its fixed terms correct by an index (milestone 3). Dismissable; removed by milestone 3 | None until then; the text names the methods generation handles and never promises a release (user text holds no unshipped behaviour, ADR-0046) |

Texts in pt-BR, en and es, with "Onde corrigir", in `features/billing-issues/messages` as the existing codes. `not-covered` stays the Coverage Check's (`BA` §13a); the batch page shows the count of open `not-covered` Issues of the batch's Clients so the operator sees uncovered work before billing.

### 3.10 Running emission in M2: the minimal Pre-bill Batch

Every generation is a Pre-bill Batch (ADR-0047 §1). M2 ships the batch **core** of `PB` plan step 4 without what milestone 4 adds:

- **In M2:** `prebill_batch`, `prebill_batch_unit`, `prebill_arrangement_claim` (both migrations); units run on the existing worker queue (`IJobQueue`, `Platform/Jobs`, one job per unit, `JobLimits(PerTenant: billing.prebillBatchParallelism)`); lease, retry 3 times, `failed`, `skipped-in-other-batch`, idempotent by `batch_unit_id`; criteria **arrangements**, **Clients** or **all**, the fees period (`to` required), initial status *Em revisão* only; outcome counts on the batch page by polling `GET /api/prebill-batches/{id}` every 5 s (no SSE yet); "Reprocessar" from Billing Issues (`BA` §13) as a successor batch; cancel and re-run failed.
- **M4 adds** Batch Filters and every criterion of `PB` §3.2, schedules, SSE and ETA, notifications, check only, skip review, PDF package, auto-pause.
- **Entry points:** "Gerar pré-faturas" on Faturamento › Pré-faturas (dialog: arrangements or Clients picker, or all; period), and "Gerar pré-fatura" on an arrangement's page (that arrangement; 409 `arrangement-in-batch` when it is in a running batch, ADR-0047 §6).

### 3.11 API

| Method and path | Permission | Notes |
|---|---|---|
| `POST /api/prebill-batches` | `prebill-batches.run` | M2 body: `{ arrangementIds? , clientIds?, all?, feesTo, feesFrom?, itemKinds }`; 202 + id; `Idempotency-Key` as `PB` §11 |
| `GET /api/prebill-batches/{id}`, `…/units?outcome=&after=` | owner or `prebill-batches.view-all` | header with counts; units keyset (outcome, weight desc, id) |
| `GET /api/prebill-batches?tab=running\|finished\|canceled\|all&everyone=&after=&pageSize=` | `prebill-batches.run` or `.view-all` | the User's batches, everyone's with `view-all` and `everyone=true`; keyset on the batch number desc, 25–100; counts per tab with the first page; per row the outcome counts and weights of its units (one grouped query over the page's ≤ 100 batches) |
| `GET /api/prebills?state=&clientId=&arrangementId=&batchId=&billingAttorneyId=&feesTo=&after=&pageSize=` | `prebills.view` | keyset on (generated_at desc, id desc), 25–100; counts per state with the first page only |
| `GET /api/prebills/{id}` | `prebills.view` | header, snapshot summary, Matter sections, discount lines, Payor amounts, Billing Issues of its unit |
| `GET /api/prebills/{id}/lines?matterId=&kind=&after=&pageSize=` | `prebills.view` | keyset on (matter position, kind, day, id), ≤ 200; each time line with its entry's Narrative and Activity Type and the billed-as Professional's name (+2 queries per page) |
| `POST /api/prebills/{id}/cancel` | `prebills.cancel` | `{ version, reason }`; 409 on stale version or state |
| `GET /api/prebills/{id}/history` | `prebills.view` | events |
| Exports source `prebills` and `prebill-lines` | `prebills.view` | ADR-0048; amounts need `billing.view-amounts`. `prebills` takes the list's filters; `prebill-lines` takes `prebillId=` or `batchId=` (one of them), rows in the Pre-bill page's order with the Matter, billed-as, Activity Type, Narrative, hours, rate and value, approval and Billing Review states, instalment number and reference (never its values) |

Without `billing.view-amounts` every money field (rates, values, gross, discounts, net, totals, Payor amounts) is absent (null) in responses and exports, and filters or sorts on them answer 422 `field-not-permitted` (RV §3, `access-by-permission.md` §3.3); counts, Matters, Professionals, minutes and states remain. JSON fields go through allow-lists in `PrebillService`: the snapshot (`ShownWithoutAmounts`), an instalment line (`InstalmentWithoutAmounts`: number, reference, description; never the base or corrected value) and each history event's detail (`EventDetailWithoutAmounts`: counts, batch number, and `before`/`after` only when they name a state; the "values changed" difference is hidden).

### 3.12 Permissions

| Permission | pt-BR | en | es | Allows | Built-in grants |
|---|---|---|---|---|---|
| `prebills.view` (new) | Ver pré-faturas | View prebills | Ver prefacturas | List, open and export Pre-bills; menu Faturamento › Pré-faturas | Administrador, Sócio revisor, Faturista, Administrador de faturamento, Administrador financeiro; and every Profile holding `prebill-batches.run` or `prebills.cancel` (rule "view follows edit", `access-by-permission.md` §3.5) |
| `prebills.cancel` (new) | Cancelar pré-faturas | Cancel prebills | Cancelar prefacturas | Cancel a Pre-bill *Em revisão* | Administrador, Faturista, Administrador de faturamento (LegalDesk 12 keeps cancel apart from review: only the `CANCELAR` grant cancels, "o revisor atual não cancela", `BKO/10-estados-e-regras.md:40`) |
| `prebill-batches.run`, `.view-all` | as `PB` §10 | | | Generate (M2), see every batch | as `PB` §10 (migration of M2 grants `run` and `view-all` to the Faturista; the other three with M4). Migration `GrantPrebillBatchesRunToBillingAdmin` (2026-12-01) also grants `run` to the Administrador de faturamento |
| `billing.view-amounts` | as RV §3 | | | Every amount above | as RV §3 |
| `billing-arrangements.view` | as `access-by-permission.md` | | | The link from a Pre-bill to its arrangement | unchanged |
| `billing-issues.view`, `.dismiss` | as `BA` §13a | | | | unchanged |

A Pre-bill is a firm-wide billing record: `prebills.view` sees every Pre-bill, whatever the User's Matter visibility (as batches, ADR-0047 §14). Per-reviewer visibility (a partner sees the Pre-bills of their Matters) belongs to the Pre-bill review Spec. One migration, both providers, built-in Profiles only, a Profiles history row by `system` (as `BillingArrangementsView`).

### 3.13 Screens (web `features/prebills`, with Feature Guide and Guided Tour)

- **Faturamento › Pré-faturas**: list per `docs/ux/reference-patterns.md`: status tabs *Em revisão / Canceladas / Todas* with counts; filter chips Cliente, Regra, Sócio responsável, Lote, Período; columns number, Client, arrangement, period, Matters, minutes, fees net and total (with `billing.view-amounts`), state, generated; row "Ações": *Abrir*, *Cancelar* (with `prebills.cancel`; reason dialog); primary button *Gerar pré-faturas*.
- **Pre-bill page**: header (number, arrangement link, Client, period, state, totals), banner "Valores mudaram desde a geração: −40,00" (when flagged), Payors panel (share, effective overrides with their origin, primary Invoice Contact, net per Payor), Matter sections collapsible, one open at a time, with their lines paged (50 per page, *Anteriores / Próximas*, §4 Browser), each line showing Professional, day, Narrative, Billable Time, rate, value and the two review badges; discount lines under each section in `BA` §3's order; History.
- **Batch page (minimal)**: state, counts per outcome as chips, unit table paged, links to Pre-bills and Billing Issues; polling every 5 s.
- Disabled actions say why ("Pré-fatura cancelada", "Seu perfil não permite cancelar pré-faturas"); every action confirms with a banner.
- Feature Guide sections (pt-BR, en, es): what a Pre-bill is and why it keeps the arrangement's terms; why some entries are not on it (not covered, non-billable, on another open Pre-bill, waiting for review); how discounts and Payor splits are computed, with the cent rule; why an arrangement got a Billing Issue. Help Assistant golden cases for each.

### 3.14 Audit

`prebill_event` per Pre-bill; the batch's own audit (ADR-0047 §15); Billing Issues' history (`BA` §13a); item link and unlink are Time Entry history rows (kind `billing`, actions `on-prebill`, `off-prebill`, `TR` §3.1).

## 4. Volumes and performance

**Expected volumes per Tenant** (assumptions until the Readiness Scan of the pilot counts `RCR.PRE_FATURA`, `RCR.FATURA`, `SSJR.TIME_SHEET_FATURA` and `SSJR.FAT_CONDVENCIMENTOS`; the largest firm is the planning case of `exports.md` §3 and RV):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `prebill` | 1,000 a month | 20,000 a month (one per active arrangement) | 1,200,000 |
| `prebill_line` | 30,000 a month | 300,000 a month (each billed Time Entry once, plus instalments) | 15,000,000 |
| `prebill_matter` | 1.3 per Pre-bill | | 1,600,000 |
| `prebill_discount` | ≤ 2 per Matter section | | 3,000,000 |
| `prebill_payor_amount` | Payors × Matters × kinds (1–3 Payors) | | 4,000,000 |
| `prebill_event` | ~3 per Pre-bill in M2 (generated, values changed, canceled) | | 6,000,000 (review adds more) |
| `fixed_fee_instalment` | 2,000 | 300,000 (50,000 fixed arrangements × 12 a year × 5 years migrated) | 3,000,000 |
| `prebill_batch_unit` | = Pre-bills + Issues + nothing-to-bill | | 2,000,000 (compacted after 24 months, ADR-0047 §15) |
| `prebill_parity_unit` (Pre-load only, §7.1) | 1 per legacy pre-bill in scope: open ones (≈ 1 month of pre-bills, 1,000–20,000) + 12 months invoiced (12,000–250,000) | 270,000 per run | — (last two runs kept: ≤ 540,000) |
| `prebill_parity_amount` (§7.1) | per unit: its Matters + its Payors (≈ 3.5) | 950,000 per run | — (last two runs) |
| `prebill_parity_line` (§7.1) | only lines and rounding groups that differ (expected < 2 % of 300,000 lines a month) | 100,000 per run (capped: 200 per unit, the rest counted) | — (last two runs) |

**Queries and indexes** (both migrations):

- *Unit, items:* `time_entry` by `(matter_id, worked_on)` (existing) per Matter range, with the predicates billable, Unbilled, not on a Pre-bill, not locked; ranges OR-ed in chunks of 100 Matters, keyset on (`matter_id`, `worked_on`, `id`) in pages of 2,000. An arrangement covers one Matter typically and a few thousand at most (`BA` §7.1).
- *Unit, valuations:* `time_entry_valuation` by primary key, IN lists of 500 (Oracle's 1,000 limit).
- *Unit, instalments:* `fixed_fee_instalment (arrangement_id, status, due_date)` (new).
- *Unit, writes:* one header insert and update, lines in multi-row inserts of 500, sections, discounts, Payor amounts in one insert each; link per 500 (§3.7). **≤ 20 statements for a Pre-bill of ≤ 2,000 lines**, +6 per further 2,000 (ADR-0047 §8).
- *List:* `prebill (state, generated_at, id)`, `(client_id, generated_at, id)`, `(arrangement_id, generated_at, id)`, `(batch_id)`, `(billing_attorney_id, generated_at, id)`, unique `(number)`, unique `(batch_unit_id)` (nullable; both databases allow several nulls in a unique index). Counts per state: one grouped count over `(state, …)`.
- *List by number (2026-12-05):* `ListFields` number (`eq`, `between`, sort) and generatedAt (newest first only: `sort=-generatedAt`; `sort=generatedAt` is refused 400, since the list pages by that keyset); the quick filter *Número* sends `f=number:eq:98` or `number:between:90,120`, the same in the export. A number filter seeks the unique `(number)` index. `sort=number` / `-number` keysets on the unique number alone (cursor `n<number>`); with a state or Client filter the database walks the number index and filters, at worst the whole table (1,200,000 rows, ≈ 1 s) for a rare state: it is opt-in, the default order stays `(state, generated_at, id)`. Counts are computed only on the first page.
- *Batch list:* `prebill_batch (requested_by, requested_at)` (existing) for one's own, unique `(batch_number)` for everyone's, keyset on the number (rising with time); the page's outcomes in one `GROUP BY batch_id, outcome` over `prebill_batch_unit` by its `batch_id` index, IN list ≤ 100. Batches per Tenant: ~20 a month now, ≤ 1,000 a month in 5 years (schedules, M4), so a User's own list stays small. One page is a fixed number of statements (counts, page, outcomes, plus access): budget `GET /api/prebill-batches` in `tests/budgets.json`.
- *Lines of a section:* `prebill_line (prebill_id, matter_position, kind, day, id)`; *which Pre-bill holds an item:* `prebill_line (source_kind, source_id)`.
- *Revaluation flag:* the worker's revaluation batch (≤ 1,000 entries, RV) looks up their lines by `(source_kind, source_id)` IN lists, then updates at most the affected headers.
- *Parity (§7.1):* legacy units keyset on `RCR.PRE_FATURA.NUMERO` (open, and invoiced through `RCR.FATURA.NUMPREFAT`) in pages of 500; per page, one query each for `PRE_FATPASTA`, `PRE_TOTADV`, `FATURA`/`FATPASTA`, the payor shares, and the items (`RCR.TIME_SHEET` by `NUMEROPREFAT` IN 500 for open units, `SSJR.TIME_SHEET_FATURA` by invoice for invoiced ones). `RCR.TIME_SHEET.NUMEROPREFAT` must be indexed in the legacy: the Readiness Scan checks it in the dictionary views and, if absent, the run reads `TIME_SHEET` once as one stream ordered by `NUMEROPREFAT` and merges it with the unit pages (never a full scan per page). Ours: migrated entries by legacy key, their valuations and valuation-parity outcomes by entry id, IN lists of 500; the arrangements of the page's Matters once per page. Our tables: `prebill_parity_unit (run_id, outcome, unit_key)` (keyset of the flagged list), `(run_id, kind, currency)` (totals); `prebill_parity_amount (unit_id)`; `prebill_parity_line (unit_id)`.

**Pagination:** lists keyset 25–100; lines keyset ≤ 200; batch units keyset 50; parity CSV through Exports (pages of 2,000). Never OFFSET.

**Memory per request and per unit:**
- *Unit (worker):* one page of 2,000 items (≈ 400 KB with their valuations), the rounding-group accumulators (≤ one per Professional and rate per Matter: < 1 MB for 10,000 lines), the snapshot (≤ 20 KB), lines buffered 500 at a time for insertion. **Budget: ≤ 16 MB at 1,000 lines, ≤ 32 MB at 10,000, hard cap 64 MB** (ADR-0047 §8); a Pre-bill above 10,000 lines is still produced page by page. Four parallel units ≤ 128 MB plus the batch read cache (≤ 256 MB, ADR-0047).
- *CPU:* `PrebillMath` is O(lines + Matters × (discounts + Payors)); accumulators in a dictionary keyed by a struct (no per-line allocation beyond the row read); **≤ 10 ms for 10,000 lines**. A unit is I/O-bound: p50 ≤ 0.5 s, p95 ≤ 2 s, 1,000 lines ≤ 5 s (`PB` §15).
- *API:* a Pre-bill page holds the header, ≤ 500 sections (larger ones paged) and one page of ≤ 200 lines: < 1 MB on the server, < 200 KB to the browser. The browser never holds more than one page of lines per open section.
- *Browser (screens, plan step 8):* the Pre-bill list holds one keyset page of 25 rows plus the cursors of the pages before it (to go back), never OFFSET; the counts per state come with the first page only and are kept while paging. The Pre-bill page holds the header, ≤ 500 sections (`sectionsTruncated` says so above that) with their discount lines and Payor amounts (≤ 200 KB), and the lines of **one** Matter section at a time: opening a section closes the one open before and drops its lines; it shows one page of 50 lines with *Anteriores / Próximas* by the API's cursor (a cursor stack, never "load more" that keeps growing), so a 50,000-line Pre-bill never holds more than 50 lines (≈ 15 KB). Each page of lines comes with the billed-as Professional's name and the entry's Narrative and Activity Type, read by the lines API for the page (one query for the entries' texts through `IPrebillItems.TextsAsync`, one for the Professionals through `IProfessionalDirectory`, ≤ 200 ids each; never one request per line); a line whose Professional the API doesn't name shows "—". Payor and Invoice Contact names come from one `GET /api/billing-arrangements/{id}` (the arrangement's current Payors, matched by Payor id; only with `billing-arrangements.view`, otherwise "Pagador N"). The batch page holds the header and one page of 50 units with the same cursor stack, and polls `GET /api/prebill-batches/{id}` every 5 s only while the batch is *Preparando* or *Em andamento* and the browser tab is visible (the units page is re-read on the same tick only when the counts changed); a failed poll keeps the last answer, says so and tries again on the next tick. Reloads never add cache-busting parameters to API URLs. Batch creation sends an `Idempotency-Key` (one per dialog, one per *Cancelar e gerar de novo*). The browser never adds money: every amount shown is the server's (Payor amounts per Matter section, as stored). Tested by e2e (list, generate, batch page, permissions) and unit tests of the paging and polling helpers.
- *Parity Run:* one page of 500 units with their Matters, groups, items and Payors (≈ 20,000 rows) at a time, plus the page's arrangements: **≤ 32 MB**; nothing kept across pages but counters and per-currency totals. API: the flagged list keyset 50, a unit's detail ≤ 200 lines; CSV through Exports (worker, pages of 2,000).

- *Exports:* one ordered query each, read forward-only on its own context (`ListSnapshot`), described 2,000 rows at a time: Pre-bills with the page's Clients (one call) and arrangements (IN 500); lines with the page's Matters (one call), entry texts (`IPrebillItems.TextsAsync`, IN 500) and Professionals (one call); so a 50,000-line batch is 25 pages × 4 queries, ≤ 2,000 rows in memory. Lines of a batch use `prebill (batch_id)` and the line index `(prebill_id, matter_position, day, id)` (`kind` is not in it: the export reads every kind, so it needs no filter on it).

**Time and timeouts:** list and page requests < 300 ms p95; cancel < 1 s for 1,000 lines (one unlink per 500); generation always in the worker (202). Batch budgets: `PB` §15 (5,000 arrangements in ≤ 15 min at parallelism 4) apply to M2 with the minimal batch. Parity Run: ≈ 1 ms of compute per unit plus reads (≈ 6 legacy queries and 4 of ours per page of 500, ≈ 0,5 s); 50,000 units ≤ 5 min, 250,000 ≤ 25 min, one worker slot per Tenant, in the Pre-load job; writes per page in one transaction (multi-row inserts of 500).

**Load on others:** a unit's transaction holds row locks only on its own items (locked at link time, per 500) and its own new rows, for ≤ 5 s at 1,000 lines; a timekeeper saving one of those entries waits at most that long, then gets `entry-locked`. Revaluation adds one indexed lookup per batch of 1,000 entries.

**How it is tested:** unit tests and conformance vectors for `PrebillMath` and `Allocation.Spread`; integration tests on PostgreSQL and Oracle (CI) for generation, link under concurrency (`PB` example 5), cancel, Billing Issues, permissions and the amount gate, list keyset without gaps or repeats; the Parity Run against the synthetic legacy Oracle (`LEGALDESK_TEST_LEGACY=1`); performance suite case (weekly): 5,000 arrangements, 250,000 entries, 1,000-line Pre-bill under the budgets above, statements counted per unit.

## 5. Acceptance Examples

Synthetic Tenant as RV and `BA` §9: Client **Empresa Fictícia Ltda**, Matters **M1** "Consultoria Fictícia" and **M2** "Contencioso Fictício", Professionals **BF** (ADV, 400,00/h) and **CF** (SR, personal rate 650,00/h), Rate Table PAD in BRL, Tenant rounding mode 2 decimals unless said. Fee Types HORA (hourly) and FIXO (fixed by instalments). November 2026; batch up to 30/11/2026.

1. **Hourly.** Arrangement "0001 – Consultoria Fictícia" (HORA, standard discount 10%) covers M1's fees. BF: 3 entries of 60 min; CF: 2 entries of 90 min. The Pre-bill has section M1 with groups BF 1.200,00 and CF 1.950,00, gross 3.150,00, line "Desconto contratual 10%" 315,00, net 2.835,00; the five entries are on the Pre-bill and locked.
2. **Rounding groups.** Tenant mode raw. BF and CF each record 30 min on M1 at a rate of 283,33 (Matter flat rate): groups 141,67 + 141,67 = **283,34**. Had BF recorded both: one group, **283,33**.
3. **Payor split and the cent.** Arrangement with Payors Empresa Fictícia 50% and Fictícia Holding 50% (in that order) and gross 100,01, no discount: Empresa Fictícia **50,00**, Fictícia Holding **50,01**; the Pre-bill total is 100,01. SISJURI would have issued 50,01 + 50,01 (Parity outcome `payor-cent`).
4. **Spread discount.** A fixed-amount discount "Desconto fidelidade" 100,00 over M1, M2, M3 each with gross 1.000,00: 33,34 / 33,33 / 33,33 (remainder to the lowest Matter code).
5. **Payor discount.** Payors 60/40, the holding with its own discount 20%, arrangement standard 10%, gross 1.000,00: Empresa Fictícia gross 600,00, discount 60,00; holding gross 400,00, discount 80,00; Pre-bill discounts 140,00.
6. **Fixed by instalments.** Arrangement "Fixo mensal Fictícia" (FIXO, R$ 5.000,00 monthly, 12 instalments on M1, lead days 10). Instalment 3/12 (reference 11/2026, due 05/12/2026) is billed on M1 at 5.000,00 with the standard discount 10% (500,00). Instalment 4/12 (due 05/01/2027) is not. With `fixedFeeConsumesTime` on, M1's 6 November entries are lines at 0,00 "Incluído no honorário fixo" and become billed with the instalment.
7. **Approval needed.** Same arrangement with `instalmentsNeedApproval`; instalment 3/12 not approved: no Pre-bill, Billing Issue `instalment-not-approved` naming "Parcela 3/12 – 11/2026". After approval, "Reprocessar" generates it and the Issue is Resolved.
8. **Hold setting.** `billing.holdPrebillsUntilTimeReviewed` on; one of M1's 5 billable entries is *Pending* in Billing Review: no Pre-bill, `time-not-reviewed` "1 lançamento de M1 aguarda revisão por caso" (`TR` example 19).
9. **Missing rate.** CF's Category has no rate in PAD for 2026-11 (valuation trace *no rate*): `missing-rate` names PAD, SR, 2026-11, 2 entries, 1 Professional; nothing is generated for that arrangement; the others in the batch are.
10. **Method not yet available.** An arrangement migrated as Misto: `billing-method-not-available`, whose text names the methods generation handles and promises nothing about others (no unshipped behaviour in user text, ADR-0046); dismissable.
11. **Currency.** M2's Rate Table in USD under a BRL arrangement: `missing-exchange-rate` (USD → BRL).
12. **Snapshot.** Pre-bill P1 generated with discount 10%; the arrangement's discount changes to 15%: P1 still shows 10% and the arrangement says "1 pré-fatura aberta usa os valores anteriores" (`BA` example 10).
13. **Already on an open Pre-bill.** P1 *Em revisão* holds M1's 5 November entries; BF records 2 more November entries; a new batch for November creates P2 with the 2 only; P1 unchanged.
14. **Cancel.** Canceling P2 with reason "Gerada com período errado" releases its 2 entries (Unbilled, not on a Pre-bill, editable again); the next batch puts them on P3.
15. **Values changed.** An entry on P1 is revalued from 400,00 to 360,00 by a new Client Rate Rule: P1's line keeps 400,00; the header shows "Valores mudaram desde a geração: −40,00".
16. **Concurrent edit.** A unit reads BF's entry; BF edits its Narrative before the commit: the link sees a new version, the unit retries and bills the edited entry (`PB` example 5).
17. **Amount gate.** `diego.billing` without `billing.view-amounts` (a custom Profile) opens P1: Matters, Professionals, minutes and states shown; every amount null; sorting by total answers 422 `field-not-permitted`.
18. **Permissions.** `bruno.lawyer`: `GET /api/prebills` 403 and no menu; `carla.partner` (Sócio revisor) sees P1 but "Cancelar" is disabled; `fabio.clerk` (Faturista) cancels.

Pre-load and Parity examples are in §6 and §7.

## 6. Pre-load

### 6.1 Billing Arrangements and instalments

`BA` §8 is the mapping (SISJURI groups `decode(pastamaefilho, -1, decode(contrato, -1, pasta, contrato), pastamaefilho)`, `PASTABELADO` / `PASTADESPESA` coverage, Payors from `CAD_MULTIPAYER_PASTA`, Invoice Contacts from `RCR.COPIAFATURA`, LegalDesk 12 `CAD_REGRA_FATURAMENTO*` with coverage conflicts and per-Payor overrides, Data Issues `arrangement-member-differs`, `coverage-conflict`, `arrangement-created`, `misto-allowance-one-instalment`, `payor-duplicate`). This Spec adds:

| Source | Becomes | Rule |
|---|---|---|
| `SSJR.FAT_CONDVENCIMENTOS` (`COD_CLIENTE`, `PASTA`, `SEQUENCIA`, `VALORBASE`, `VALORATUALIZADO`, `DATAVENCIMENTO`, `DATAINICIAL`, `DATAFINAL`, `DESCRICAO`, `SITUACAO` N/F/W, `APROVADO`, `INSTRUCOES_REVISOR`, `FATURA`, `ORGNCODIG`, STR) | `fixed_fee_instalment` of the arrangement of the Caso's group, **Matter = `PASTA`**, legacy key `ssjr.fat_condvencimentos:<cod_cliente>/<pasta>/<sequencia>` | N → pending, F → billed (with the legacy invoice key kept for M5), W → written off; `APROVADO` → approved; `VALORATUALIZADO` kept as the stored corrected value (correction is M3). LegalDesk 12's synced copy has `DATA_INICIAL`/`DATA_FINAL` swapped (Suspect, `docs/legacy/billing-arrangements-research.md` §6): SISJURI is read when available |
| LegalDesk 12 `CAD_REGRA_FATURAMENTO_PARCELA` | instalments of the rule's arrangement, Matter = the rule's first Matter by code | legacy key `ldesk.cad_regra_faturamento_parcela:<ID>` |
| SISJURI preferences `SUGVENCNAC`, `SUGVENCINTER`, `VINCTSFATFIXO` (`SSJR.CAD_PREFERENCIA.VALOR`) | Tenant Settings `billing.instalmentLeadDays` (national, foreign) and `billing.fixedFeeConsumesTime` | Step `billing.fixed-fee-settings` (order 215), only where `LD_BACKOFFICE` ≠ L (owner decision 8, 2026-12-02). Not 0–365 days: the default, warning `instalment-lead-days-not-mapped`. `VINCTSFATFIXO` S → on, anything else → off. |
| Per-Client `SUGVENCNAC` / `SUGVENCINTER` (`SSJR.CAD_PREFEXCECAO`, `CODIGO1` = `COD_CLIENTE`, `CODIGO2` empty) | The Client's own instalment lead days (`client_instalment_lead_days`; Client page card, `GET/PUT /api/clients/{id}/instalment-lead-days`) | `CAD_FN_PREFERENCIA(nome, COD_CLIENTE, NULL)` (OBJ:467) returns `NVL(` the exception where `CODIGO1` = the Client and `CODIGO2` is empty `,` the general value `)`; with both codes it matches `CODIGO1` + `CODIGO2`; with only the second it looks up `CODIGO1` = that value; with neither, the general value (the function's code, read from the legacy structure print of 2026-12-01, code only, no rows). Onto every LegalDesk 12 Client the sync filed that code under (`CAD_CASO.COD_CLIENTE`). A code with no migrated Client or a value outside 0–365: warning `client-lead-days-not-migrated`. A row a User changed is never overwritten. One LegalDesk 12 Client under two SISJURI codes with different values: neither applies, warning `client-lead-days-conflict` naming both codes. |
| SISJURI preference `PERIODO_TS_FIXO` | — | Dead code in SISJURI (read once into a variable nothing uses, OBJ:8130; owner decision 8c): not mapped. |
| `RCR.PASTA.DESCPADRAO` per Caso | Matter discount of its fees coverage (`BA` §8) | |

### 6.1.1 SISJURI instalments (designed 2026-12-01, built after the SISJURI arrangement mapping)

**Source.** `SSJR.FAT_CONDVENCIMENTOS`, one row per instalment of a Caso.
- **Key and columns:** key (`COD_CLIENTE`, `PASTA`, `SEQUENCIA`); columns `VALORBASE`, `VALORATUALIZADO`, `DATAATUALIZACAO`, `DATAVENCIMENTO`, `DATAINICIAL`, `DATAFINAL`, `DESCRICAO`, `EXITO`, `TIPO_FATURA`, `SITUACAO`, `APROVADO`, `INSTRUCOES_REVISOR`, `FATURA`, `ORGNCODIG`, `WONCODIGO` (BCSCadastro `CasoDM.dfm:989-1021`).
- **Situations, as SISJURI writes them:**
  - N: pending.
  - F: billed. Set when the invoice is emitted from the print queue (OBJ:11086-11095). Each Payor invoice is linked through `SSJR.CONDVENCIMENTOS_FATURA` (`SEQUENCIA`, `FATURA`, `ORGNCODIG`, `SITUACAO`, `VALIDA`, `PERCENTUAL`; OBJ:15160-15185).
  - W: written off. `FATURA` and `ORGNCODIG` are cleared and `WONCODIGO` is set; with several Payors, only when every invoice of the instalment is written off (OBJ:3863-3890).
- **Draft Invoices** link through `SSJR.CONDVENCIMENTOS_MINUTA` (OBJ:15111).
- **Rows the engine writes itself:** some rows for the closed period come from the engine (OBJ:11669, 11757, 12320).

**Mapping** (step `billing.arrangements`, after the SISJURI arrangements it needs; only where `LD_BACKOFFICE` ≠ L, otherwise counted as `sisjuriInstalmentsNotApplied` and archived only; the value, due-date and numbering rules of LegalDesk 12's instalments, §6.1 "Step 6 as built"):

| Legacy | Becomes | Rule |
|---|---|---|
| Row with `EXITO` other than S or 1 | `fixed_fee_instalment`, legacy key `ssjr.fat_condvencimentos:<cod_cliente>/<pasta>/<sequencia>` | **Matter** = `PASTA`'s Matter (by `CAD_CASO` client and code; none or two: Problem `instalment-without-matter` / `instalment-matter-ambiguous`, the row stays in the Legacy Archive). **Arrangement** = the one whose fees coverage holds that Matter in the month of `DATAINICIAL` (else of the due date). Outside every fees row of the Matter: the row nearest in time, Data Issue `instalment-outside-coverage` (repaired, never skipped). A Matter with no fees coverage at all: Problem `instalment-without-arrangement`. |
| Row with `EXITO` S or 1 (a hidden checkbox, `CasoVencCondCobFA.dfm:281-291`; "Parcelar" writes 0, `CasoCondicoesTipoFatFA.pas:211`) | `fixed_fee_instalment`, as the row above, with Data Issue `instalment-flagged-success` (value: the flag) | SISJURI's fixed queue bills these rows as ordinary instalments (`RCR.VW_FILA_IMPRESSAO_FAT_FIXO` sets `0 CONDICAOEXITO`, OBJ:383); success fees are `RCR.CONDICAOEXITO` (`billing-methods-m3b.md` §3.1.1). *Changed 2026-12-02*: they were archived and counted as success-fee conditions before |
| `VALORBASE` | Value, `Money.Round` | `instalment-value-rounded` when rounding changed it; `instalment-value-not-positive` when ≤ 0 (the row is kept, never skipped) |
| `VALORATUALIZADO`, `DATAATUALIZACAO` | Stored corrected value and its date | Correction itself is milestone 3. SISJURI bills `NVL(VALORATUALIZADO, VALORBASE)` (OBJ:345) and never offers a row whose value is 0 (OBJ:488): a corrected value of 0 or less is not stored, `instalment-corrected-not-positive`, the base kept for the firm to decide (LegalDesk 12's 0 means "not corrected" and is not flagged). |
| `DATAVENCIMENTO`, `DATAINICIAL`, `DATAFINAL` | Due date and reference period | Read from SISJURI, never from LegalDesk 12's copy (which swaps the period dates, `billing-arrangements-research.md` §6). A missing due date is taken from the reference period's end (`instalment-due-date-repaired`). |
| `APROVADO`, `INSTRUCOES_REVISOR`, `DESCRICAO` | Approved, reviewer instruction, description | — |
| `SITUACAO` N | Pending | With an open Draft Invoice, as SISJURI decides it (OBJ:470-486: a valid `CONDVENCIMENTOS_MINUTA` link to an `RCR.FATURAMINUTA` in A or P, `x.conferencia = z.conferencia` and `z.conferencia = 'N'`): still pending, with `instalment-on-open-legacy-draft`. A Caso SISJURI never offers for billing (`TPCOBFIXO` ≠ S, `ENC_HONOR` ≠ N, `PASCSITUACAOCADASTRO` ≠ D, `CONFERENCIA` not N/A, `AGRUPADESP` or `AGRUPATAB` ≠ N, OBJ:457-462), read as SISJURI reads them, from its billing view `RCR.VW_PASTAS_PREFAT_FAT` (ATU:4156: a contract child takes `TPCOBFIXO`/`MOEDACOND` from its contract Caso, ATU:4215; `CONFERENCIA` is set per branch, 'S' for a mother/child group's children; a Caso with no row in the view is never offered); offered when any of the Caso's rows passes; a copy without the view falls back to the Caso's own columns, without `CONFERENCIA` (Totals `sisjuriCasoTermsFrom:*`): still pending, with `instalment-not-offered-in-legacy` naming the flags. Our emission does not read those Caso flags (only the arrangement's Fee Type), so the firm decides. |
| `SITUACAO` F | Billed | The invoice keys (`<orgncodig>/<fatura>` per valid `CONDVENCIMENTOS_FATURA` row, or the row's own `FATURA`/`ORGNCODIG`) are kept for milestone 5. F with no valid invoice: billed, with `instalment-billed-without-invoice` (never billed twice). |
| `SITUACAO` W | Written off | `WONCODIGO` kept |
| Any other situation | Billed | `instalment-situation-unknown` (never billed twice) |
| Currency | The arrangement's | When the Caso's fixed-fee currency (`MOEDACOND` of the view row that offers it, as above) differs: `instalment-currency-differs`, value kept as is |

- **Numbering per arrangement,** as for LegalDesk 12's instalments:
  - a migrated instalment keeps its number on every re-run, and until one of our Pre-bills takes it (`OnPrebill`) the legacy decides its status and values on every run (ADR-0017): SISJURI sets an instalment back to N when its invoice is canceled (`FATURA` cleared, OBJ:777-782) or its write-off undone (`WONCODIGO` cleared, ATU:7158-7160), and so does the re-run (the same for LegalDesk 12's);
  - new rows take the arrangement's next numbers, ordered by due date and then legacy key (the stream is sorted by the due date, repaired from the period when missing, so a group's Casos interleave by date);
  - a pending instalment whose Caso moved to another arrangement in the legacy is re-homed there with that arrangement's next number;
  - a pending migrated row gone from the legacy gets `instalment-removed-in-legacy`.
- **Data Issues** are on the instalment record (`BillingDataIssues`), with codes and legacy keys only. Every code is raised by the Billing Pre-load and resolved by a valid save.

**Volumes and performance.**
- **Rows:** typically 2,000–20,000; the largest firm 50,000 fixed Casos × 12 a year × 5 years ≈ **3,000,000** legacy rows. Plus `CONDVENCIMENTOS_FATURA` at about 1.3 per billed row.
- **Reads:**
  - one stream ordered by (due date, `COD_CLIENTE`, `PASTA`, `SEQUENCIA`) (one sort in Oracle over the table), in pages of 500 rows;
  - per page, one query each for the Casos' Matters (`CAD_CASO` by client and code), their `CONDVENCIMENTOS_FATURA` rows, their open `CONDVENCIMENTOS_MINUTA` rows and the Casos' `MOEDACOND`, by (`COD_CLIENTE`, `PASTA`, `SEQUENCIA`) IN lists of ≤ 500;
  - ours: migrated instalments by legacy key, IN 500 (unique index `(legacy_source, legacy_id)`, existing), the page's Matters' fees coverage and arrangements once, and the max number of arrangements not seen yet in one grouped query;
  - after the stream, pending migrated rows by id in pages of 500, each page checked against the legacy in one query (`instalment-removed-in-legacy`).
- **Writes:** multi-row inserts and updates of 500 in one transaction per page.
- **Memory:** one page and its links, ≤ 8 MB. Nothing is kept across pages except the next number per touched arrangement: a dictionary of ≤ 50,000 entries, < 4 MB.
- **Client lead days:** `client_instalment_lead_days`, one row per Client with its own value (SISJURI exceptions: tens to hundreds per Tenant; ≤ 1 per Client, so ≤ 300,000 in theory), primary key `client_id` (FK to `client`). Emission reads one row by key per fixed-fee arrangement; the Pre-load reads the whole table once (hundreds of rows) and writes it in one save. **Not a Clients list field:** only emission reads it and a Client has it rarely; filtering Clients by it answers no question a User has asked (Spec exception per CLAUDE.md); shown on the Client's page.
- **Time:** 3,000,000 rows ≈ 6,000 pages × ≈ 0,1 s ≈ **10 min** in the worker's Pre-load job; re-runs update only changed rows.
- **Tests:**
  - synthetic rows in the RCR fixture: N, F with two Payor invoices, F without an invoice, W, a pending row with a draft, `EXITO = 'S'`, a value with a third decimal, a missing due date, a Caso in a contract group, and a row removed on the second run;
  - Migration.Tests on PostgreSQL and Oracle, asserting numbers stable on re-run.
- **Parity (built 2026-12-02):** fixed units are compared on their instalments (§7.1, "Fixed units").

**As built (2026-12-02).** As above, in `BillingArrangementsPreload.SisjuriInstalments.cs` and `FixedFeeSettingsPreload.cs`; synthetic rows in `infra/legacy-oracle/init/04-ssjr-instalments-synthetic.sql`; `SisjuriInstalmentsPreloadTests` (both databases, `LD_BACKOFFICE` switched to S inside the `LegacyMutations` collection). The draft link is open as SISJURI decides it (OBJ:470-486): a valid `CONDVENCIMENTOS_MINUTA` row whose `RCR.FATURAMINUTA` is in A or P and not confirmed. An F row's invoice keys are its valid `CONDVENCIMENTOS_FATURA` rows (`<orgncodig>/<fatura>`, joined within 100 characters), else its own `FATURA`; a W row keeps `won:<WONCODIGO>`.

**Generation versus the reference period (owner question, 2026-12-02).** SISJURI's "Parcelar" is due-date driven (`CasoCondicoesTipoFatFA.pas:171-215`): due dates from `DATA_VENC` every `PERCOBFIXO` months **while the due date ≤ `DATAREFFIM`**; `DATAREFINI` is required but never read; each period is derived backwards (the month before the first due date, then from the previous due month). The reference end is a filter on due dates, not on periods, so a December–February reference with due dates from January gives two instalments in SISJURI too (January's for December, February's for January); the platform does the same. Options to do at least as well: (A) keep SISJURI's rule and say it on screen (a preview of the instalments before generating, the guide example), parity-exact; (B) filter by period instead (generate while the period starts ≤ reference end: three instalments in the example); (C) ask for a number of instalments, or a last due date, instead of the reference end. Migration parity is unaffected by any of them: migrated instalments are rows, never regenerated, and the Parity Run compares billed instalments, not generation. *Decided by the owner (2026-12-02):* A, SISJURI's rule as built (periods, guide example), plus a preview of the instalments on the Generate button in a follow-up; not B or C.

### 6.2 Synthetic legacy schema

`infra/legacy-oracle/init` gains `RCR.PASTA` (billing columns only), `SSJR.CAD_MULTIPAYER_PASTA`, `RCR.COPIAFATURA`, `SSJR.FAT_CONDVENCIMENTOS`, `LDESK.CAD_REGRA_FATURAMENTO` and children, `RCR.PRE_FATURA`, `RCR.PRE_FATPASTA`, `RCR.FATURA`, `RCR.FATPASTA`, `SSJR.TIME_SHEET_FATURA`, `SSJR.CONDVENCIMENTOS_FATURA`, `SSJR.FAT_PREFATURA_PAGADORES` with the columns STR prints that the steps read, and fictitious rows for every Acceptance Example (amounts computed by hand from SISJURI's formulas cited in §3.6).

### 6.3 Open legacy pre-bills: archived, not migrated (decision A, §8)

Pre-bills that are open at the Cutover (SISJURI `RCR.PRE_FATURA` in situations 1, 2, 3, 4, 7, 8, 9, 10; LegalDesk 12 BackOffice `FAT_PREFATURA_BKO` in `P`, `R`, `AF`, `EF`, `EM`) are **not migrated as Pre-bills**:

- Their tables are archived in full (ADR-0029/0030): `RCR.PRE_FATURA`, `RCR.PRE_FATPASTA`, `RCR.PRE_TOTADV`, `RCR.COBRANCAPREFAT`, `SSJR.FAT_PREFATURA_PAGADORES`, and LegalDesk 12 `FAT_PREFATURA_BKO`, `FAT_PREFAT_REV_BKO`, `FAT_PREFAT_REG_BKO`, `FAT_PREFAT_CASO_BKO`, `FAT_PREFAT_PAG_BKO`, `FAT_PREFAT_ITEM_BKO`, `FAT_PREFAT_TS_BKO` (BO:7643-7859). The invoice tables the Parity Run reads (`RCR.FATURA`, `RCR.FATPASTA`, `RCR.TOTADV`, `SSJR.TIME_SHEET_FATURA`, `SSJR.CONDVENCIMENTOS_FATURA`) are archived by the same step, so a Parity Run can be repeated from the Legacy Archive; their mapping is milestone 5's.
- Their Time Entries migrate **Unbilled and not on a Pre-bill** (today `TimeEntriesPreload` sets `onPreBill` from `ID_PREFATURA`, `src/Modules/TimeExpense/Preload/TimeEntriesPreload.cs:363`, which would leave them locked with no Pre-bill to release them; the fixed-fee review lock `ID_REVISAO_FIXO` stays), with Data Issue **`on-open-legacy-prebill`** naming the legacy pre-bill number and situation. Review edits already made in the legacy review are on the entries themselves (SISJURI's `TEMPO_FATU`, migrated as Billable Time through LegalDesk 12's `HORA_REVISADA`, `TR` §6), so the first platform batch rebuilds the same Pre-bill content; what is lost is only pre-bill-level text (SISJURI `OBS_FATURAMENTO`, `PRE_FATPASTA.OBSERVACAO_REVISOR` / `OBSERVACAO_FATURISTA`, STR), which stays readable in the Legacy Archive and is named by the Data Issue.
- **Draft Invoices issued and not yet invoiced or canceled** (SISJURI `RCR.FATURAMINUTA` pending; LegalDesk 12 `ME`) are a **Problem** `open-legacy-draft-invoice` (blocks the Cutover, ADR-0028): the Client already received them with numbers and amounts, so the firm issues or cancels them in the legacy system before the final delta (ADR-0001). The Readiness Scan counts open pre-bills per situation and open Draft Invoices, so the firm plans its last legacy billing cycle.
- Closed pre-bills (situations 0, 5, 6, invoiced) are archived only.

Why not migrate them: SISJURI rebuilds a pre-bill on every change (`pdGeraPreFatura` deletes and re-inserts it, OBJ:9367-9372), its totals depend on its per-user working tables (`FAT_CASOSTMP_FATURA_PREFAT`, `FAT_PASTAFATURAMENTO`), and its eleven situations and LegalDesk 12's revisions have no faithful image in a Pre-bill *Em revisão* without its review history; regenerating from migrated entries gives a correct, explained Pre-bill at the cost of redoing pre-bill-level notes.

### 6.4 Time entries the platform owns: a re-run leaves them alone (added 2026-12-05)

The Time Entries Pre-load runs again until the Cutover (ADR-0017), and on each run it rewrites an existing entry from its legacy row: worker, Activity Type, times, approval, Billing Review, the legacy pre-bill lock and the rejection reasons. Once one of our Pre-bills holds an entry, or one of our Invoices billed it, the entry is the platform's, as #323 decided for instalments (§6.1, `OwnedByPlatform`). The Pre-bill's line keeps a mirror of the entry's facts for the review filter (`docs/specs/prebill-review-ux-v2.md` §11), and the entry is locked by that Pre-bill. So a re-run:

- **leaves such an entry as it is:** its fields, its approval, its rejection reasons and its Data Issues;
- **counts it as updated**, as the instalments do, so the step's reconciliation (read = created + updated + merged + problems) still balances, and in the run's `entry-owned-by-platform` total;
- **reports a change in the legacy** as the Intentional Divergence `entry-owned-by-platform`, with the legacy id only (ADR-0025). The Migration Report explains it: the change should be made in LegalDesk (the Pre-bill review, or Cancelar e gerar de novo).

**What "a change in the legacy" means.** Every run stores on the entry a fingerprint of the legacy row's facts it applied (`time_entry.legacy_fingerprint`: 32 hex characters of a SHA-256 over the worker, Matter, Activity Type, day, times, Narrative, note, billable, billed-as, status, Billing Review, legacy lock and approval). For an owned entry the run compares the row's fingerprint with the stored one, never with the entry. A Pre-bill review edit made here is therefore not reported. A legacy change is reported on every run until the legacy row is as it was. An entry loaded before fingerprints existed has none and reports nothing (no Tenant is live).

**What counts as the platform's:**
- `time_entry.invoice_ref` is set (our Invoice billed it, invoices.md §3.4);
- or the entry is on a Pre-bill of ours in any state but Canceled. `OnPreBill` alone can't tell, because the legacy pre-bill lock (§6.3) sets it too. So Time & Expense asks Billing through `IPlatformPrebillItems.HeldAsync` (`Billing.Contracts`), and only about entries with `OnPreBill`.

**Concurrency.** Ownership is read when the batch loads. The one write the entry's `Version` doesn't guard is the delete of its rejection reasons, so inside the batch's transaction the entries that have reasons, and only those, are locked (a no-op update of their `Version`, in id order, 500 a statement) and their ownership read again before the delete. Linking an entry to a Pre-bill updates the same row, so a link either committed before that read, and the entry is left alone (its pending changes dropped, its reasons and Data Issues untouched), or waits for the batch to commit. An entry without reasons takes no lock: its field writes are guarded by its `Version` (a concurrency token), so a link committed in between fails the save. The rejection-reason pass after the batches skips every entry found owned.

**A failed save fails the run.** A save that still fails (a deadlock with Pre-bill generation, or an entry's `Version` concurrency token) fails the whole Pre-load run with the error, and the batches already committed stay. The operator runs it again (ADR-0017: every run is a re-run, matched by legacy key); nothing retries by itself.

**Volumes and performance.**
- **Queries:** batches of 1,000 legacy rows (`BatchSize`). Per batch:
  - at load, ≤ 2 `HeldAsync` queries of 500 ids (`prebill_line.source_id`, existing index, plus the Pre-bill's state by primary key), only for entries with `OnPreBill` and no `invoice_ref`;
  - in the transaction, ≤ 2 reads of which entries have rejection reasons (the reasons' primary key, which leads with `time_entry_id`, 500 ids each). Then, only for those entries: ≤ 2 lock updates, ≤ 2 reads of their flags by primary key, ≤ 2 `HeldAsync` and ≤ 2 deletes of their reasons.
  - With no flagged entry there are no `HeldAsync` queries; with no rejected entry, no lock, no re-read and no delete.
- **Writes:** a re-run writes only what changed: an entry whose legacy row is as the last run applied it is not written (the test checks the commands), and its open-Data-Issue count is updated only when it changes. One column more on created and changed entries (32 B a row); the first run after this change writes the fingerprint once on every existing entry. The worst case is every entry rejected with reasons (LegalDesk 12's approval flow): each run then locks those rows (an update that changes no value) and deletes and writes their reasons again, as the reasons pass did before this change, at most 1,000 rows a transaction.
- **Memory:** a batch's owned ids (≤ 1,000 Guids, 16 KB). The run keeps every owned id for the reasons pass: ≤ the Tenant's pre-billed and platform-billed entries, ≈ 40 B each (≈ 4 MB for 100,000).
- **Tests:** `TimeEntriesPreloadOwnedTests.A_rerun_leaves_the_entries_the_platform_owns_alone`, on PostgreSQL and Oracle (CI), with a fake legacy source and real Pre-bill generation:
  - M2's Pre-bill is generated and canceled; M1's Pre-bill takes ts-1; ts-2 is marked billed by an Invoice (`invoice_ref`);
  - a review edit on ts-1 with an unchanged legacy row reports nothing;
  - a legacy change reports ts-1 and ts-2 and keeps their fields, approval, rejection reason and open Data Issue;
  - ts-3 (legacy-locked, only on the canceled Pre-bill) and ts-4 follow the legacy;
  - the reconciliation balances on every run;
  - the re-run with the legacy unchanged writes no row of `time_entry` or `time_entry_rejection_reason` (every insert, update or delete it sends affects 0 rows).

## 7. Pre-bill Parity Run (Parity Report v1)

**Goal.** Prove before Cutover that the platform's Pre-bill arithmetic reaches the amounts SISJURI invoiced, and explain every difference, for the methods M2 supports. It runs at the end of the Billing Pre-load (and in a Readiness Scan, in memory), after the arrangements, instalments and valuations (RV's Parity Run) are loaded.

**Scope.** SISJURI invoices (`RCR.FATURA`, STR) with `SITUACAO` in (`A`, `P`, `V`) (not `C`), `DATA_EMI` in the **last 12 closed months** before the Pre-load (a setting of the run), `CONDICAOEXITO = 0`, `FATURAADICIONAL = 0`. One **comparison unit** per legacy pre-bill (`NUMPREFAT`), or per fixed invoice group (`FIXO = 'S'`, no pre-bill: SISJURI emits fixed instalments straight from the print queue, `RCR.VW_FILA_IMPRESSAO_FAT_FIXO`, OBJ:340-470), gathering the per-Payor invoices of one emission (`FATURA_MULTIPAYER`, `MULTIPLOSPAGADORESPERC`, STR).

**Inputs replayed.** The items billed: `SSJR.TIME_SHEET_FATURA` rows (`SITUACAO = 'F'`, `VALIDA = 'S'`) and `SSJR.CONDVENCIMENTOS_FATURA` rows of the unit's invoices, mapped to migrated Time Entries (by `COD_TIMESHEET` = `RCR.TIME_SHEET.NUMERO`) and instalments (by legacy key). Values: the entries' **frozen legacy valuations** (RV Pre-load: billed entries keep `RCR.TIME_SHEET.VALOR`), so the run tests the Pre-bill arithmetic, not the rates (which RV's Parity Run already tests). Payor shares: **the invoice's own percentages** (`MULTIPLOSPAGADORESPERC` per invoice), not today's. Discounts: the migrated arrangement's terms; the legacy invoice discount (`FATURA.DESCONTO` beyond the standard discount, spread as `FATPASTA.DESCONTO2`, STR) replayed as a reviewer's invoice discount in *replace* mode (`BA` §3 step 6, SISJURI OBJ:13192-13216). Arrangement: the migrated arrangement whose fees coverage routes the unit's Matters at the invoice's reference month (`ANOMES_REFFIMH`).

**Compared** (to the cent): per Matter, fees gross (`FATPASTA.VALOR_H`, summed over the Payor invoices), standard discount (`FATURA.DESCONTO` less the spread part) and spread discount (`FATPASTA.DESCONTO2`); per Payor invoice, `VALOR_FAT_H` and `DESCONTO`; per unit, the total.

**Outcomes** (each unit gets the first that applies; per-Matter details kept):

| Outcome | When | Kind |
|---|---|---|
| `out-of-scope` | The unit has a method or part M2 doesn't compute: Misto or Valor mínimo (`TPCOBHORA = TPCOBFIXO = 'S'`), a cap (cap excess `FATPASTA.DESCONTO` ≠ 0, or the Caso has `VALORLIMITEHORA` / `VALORLIMITEFAT`), flat-fee services (`VALORHTABELADO` ≠ 0), a conversion (`INDICE` ≠ 1 or currencies differ), expense-only invoices; the reason is kept (milestone 3 brings Misto, Valor mínimo and caps in scope, `docs/specs/billing-methods-m3.md` §6) | counted, not flagged |
| `item-missing` | An item of the legacy invoice has no migrated Time Entry or instalment | flagged |
| `grouping-differs` | The unit's Matters are routed to more than one migrated arrangement (the Pre-load grouping would split this invoice) | flagged (checks `BA` §8) |
| `equal` | Every compared amount equal | — |
| `payor-cent` | Only Payor amounts differ, each by ≤ 0,01, and the unit total equals ours or SISJURI's Payor invoices add up to more or less than its pre-bill by the same cents | explained: Intentional Divergence `prebill-payor-cent` (§3.6) |
| `discount-remainder` | Only the spread discount differs, by ≤ 0,01 per Matter | explained: `prebill-discount-remainder` (§3.6) |
| `legacy-value-typed` | The operator typed the fees or expenses on the print queue (`FATURA.VLFIXOH` / `VLFIXOD` = `'S'`; the computed value is `VALOR_FAT_H_ORIG`, STR) and ours equals the original | explained (the run shows both) |
| `terms-changed` | Only the standard discount differs and the discount % implied by the invoice differs from the migrated arrangement's (the Caso's `DESCPADRAO` changed after the invoice; SISJURI keeps no history of it) | explained, listed for the firm to glance at |
| `differs` | anything else | flagged (`prebill-differs`) |

**Report.** Section "Pré-faturas" of the Migration Report (ADR-0028): counts per outcome and per out-of-scope reason; per currency, the legacy and our totals of in-scope units; each flagged unit with its legacy keys (pre-bill number, invoice numbers and office), Client and Matter codes, month, and both amounts per compared field; exportable as CSV (amounts need `billing.view-amounts`). The run's `PreloadReport` carries counts and legacy keys only (ADR-0025), with `prebill-payor-cent`, `prebill-legacy-value-typed`, `prebill-terms-changed` and `prebill-valuation-explained` declared in `IPreloadStep.Divergences` and explained in `features/migration-report/messages.ts`; `prebill-discount-remainder` is not declared in v1 (the case is `differs` until the run replays `DESCONTOH`, §7.1 v1.1). The acceptance of a Pre-load shows the flagged count. Kept: `prebill_parity` (run, unit, Matter, outcome, reason, legacy and our amounts) for the last two runs.

**In CI.** `tests/Migration.Tests` (shard on the synthetic legacy Oracle) loads §6.2's rows and asserts the outcome counts: one unit `equal` per §5 example that applies (1, 2, 4, 5, 6), one of each explained outcome (`payor-cent` from example 3, `legacy-value-typed`, `terms-changed`; no `discount-remainder` unit in v1, §7.1 v1.1), one of each flagged outcome, and one `out-of-scope` per reason.

**Parity example.** Legacy pre-bill 7001 (synthetic) for M1, November 2026: 5 entries valued 3.150,00, `DESCPADRAO` 10%, two Payor invoices at 50%: SISJURI `FATPASTA.VALOR_H` 1.575,00 + 1.575,00, `DESCONTO` 157,50 + 157,50. Ours: gross 3.150,00 split 1.575,00 / 1.575,00, discount 315,00 split 157,50 / 157,50 → `equal`. Pre-bill 7002 with gross 100,01 at 50/50: SISJURI 50,01 + 50,01, ours 50,00 + 50,01 → `payor-cent`.

### 7.1 Parity Run v1 as designed for plan step 9 (2026-12-01)

This refines §7 after reading the legacy computation again; §7 stays the reference for invoiced units.

**Two kinds of unit, one per legacy pre-bill.** A unit is a SISJURI pre-bill (`RCR.PRE_FATURA.NUMERO`, the same number LegalDesk 12 mirrors as `FAT_PREFATURA.CODIGO`, S05:21545-21560), legacy key `rcr.pre_fatura:<numero>`, or a fixed invoice group without one (§7, key `rcr.fatura:<orgncodig>/<numero>`).

- **Invoiced:** emitted in the last 12 closed months, as §7. Payor amounts come from the invoices: one `RCR.FATURA` per Payor, so the Payor split is SISJURI's real one. Matter amounts come from the pre-bill (`PRE_FATPASTA`), because each invoice's `FATPASTA` holds its Payor's rounded share and their sum carries SISJURI's Payor cent.
- **Open:** every pre-bill open at the run (situations of §6.3), whatever its age. The truth is the pre-bill itself. Its entries migrate Unbilled (§6.3), so this unit tells the firm, before the Cutover, how the first platform Pre-bill for that work will differ from what it is reviewing in the legacy.

**Where SISJURI computes a pre-bill** (`pdGeraPreFatura`, OBJ:9191; inserts OBJ:9372-9440). The pre-bill is rebuilt from per-user working tables on every change, so only its stored results can be compared:

| Stored result | Meaning |
|---|---|
| `PRE_FATPASTA.VALOR_H` | Matter time value (`valorts`) |
| `VALOR_TABELADO` | Flat-fee services |
| `DESCONTO` | Cap excess (`descontoexcedido`) |
| `DESCONTO2` | Spread invoice discount (`descontorateado`) |
| `VALORH_FATURADO` | Fees after the cap |
| `PRE_FATURA.VALOR_FAT_H` | `Σ valorh_faturado` |
| `PRE_FATURA.DESCONTO` | `Σ descontoincond`, the standard discount `descpadrao / 100 × valorh_faturado` (OBJ:12982, 13066). It is stored for the pre-bill only, never per Matter. |
| `PRE_TOTADV` | One row per rounding group, `Round(Σ valor_advg, 2)` grouped by Caso, Professional, rate, index, currency and Category (`FAT_VW_FATURAMENTO_TS_RESADVG`, ATU:2243-2254) |
| `RCR.TIME_SHEET.VALOR` | The lines, linked by `NUMEROPREFAT` (OBJ:9460-9470) |

- **No Payor amounts on an open pre-bill.** It has no Payor amounts; SISJURI splits only when it issues the invoices.
  - Shares come from `SSJR.CAD_MULTIPAYER_PASTA` of the mother Caso, or the pre-bill's own `SSJR.FAT_PREFATURA_PAGADORES` (OBJ:14702-14762).
  - Each Payor gets `round(valorh_faturado × percentual / 100, 2)` (OBJ:14673-14681, 11888-11893).
  - For open units the run applies that formula to the pre-bill's own amounts and labels the result **predicted**.
- **The LegalDesk 12 mirror** (`FAT_PREFATURA`, `_CASO`, `_PROFISSIONAL`, `_TIMESHEET`, `_PAGADOR`) copies these values. It gets its lines only when the pre-bill is sent to review (S05:21591-21613). LegalDesk 12's review edits sync back to SISJURI.
  - The run therefore reads SISJURI, and reads the mirror only to check that no LegalDesk 12 review edit is still unsynced (`FAT_PREFATURA_TIMESHEET.HORA_REVISADA` against `TIME_SHEET.TEMPO_FATU`).
  - LegalDesk 12 BackOffice pre-bills (`FAT_PREFATURA_BKO`) are not compared: their emission screen only echoed and never emitted (`BKO/07-o-que-nao-esta-pronto.md`, recipe 01). They are counted by the Readiness Scan.
- **Without SISJURI tables** (a LegalDesk 12-only Tenant) the section says "no legacy pre-bills to compare".

**Recomputed with our engine.**
- The unit's items are replayed, not reselected: the run tests the arithmetic, not the batch selection.
  - **Matters:** the unit's Casos, mapped by legacy key.
  - **Lines:** the migrated Time Entries of its `TIME_SHEET` rows (open) or `TIME_SHEET_FATURA` rows (invoiced), by `NUMERO` = LegalDesk 12 `CODIGO`, as the valuation Parity Run does.
- **Values:** the stored valuation of each entry. That is the frozen legacy value for an invoiced entry. For an open entry, which migrates Unbilled, it is the engine's current value.
- **Instalments:** by legacy key (`ssjr.fat_condvencimentos:…`).
- **Terms: the legacy's own** (decided 2026-12-01), so the outcome tests the arithmetic, not the mapping:
  - each Caso's `RCR.PASTA.DESCPADRAO` as its Matter discount;
  - the legacy pre-bill's or invoice's Payor shares;
  - `DESCONTO2`, when not zero, replayed as an invoice discount in *replace* mode (§7).
- **Two counted checks per unit, apart from the outcome:**
  - *terms:* does the migrated arrangement's Matter or standard discount in force at the reference month equal `DESCPADRAO`?
  - *grouping:* do the unit's Matters route to one migrated arrangement?
  - Both are shown and counted in the report. They measure the SISJURI arrangement mapping (`BA` §8, built in parallel), and once it lands they should be about zero. §7's `grouping-differs` becomes this check.
- **One function for building and computing.** The input goes through the **same pure builder emission uses**: `PrebillInputBuilder.Build`, in its overload that takes the Payors, discounts and an invoice discount directly (the arrangement overload delegates to it), with each line from the stored valuation read by `IValuationReader` (`ValuedEntry.ToMathLine`). The result goes through `PrebillMath.Compute`, so parity and emission cannot drift (ADR-0055). No snapshot is stored for a legacy unit.

**Fixed units (built 2026-12-02).** A fixed unit (`TPCOBFIXO = 'S'` without `TPCOBHORA`, or a fixed invoice group) is compared on the instalments it billed, not on its time (time linked to a fixed invoice is billed with it at 0,00, `VINCTSFATFIXO`):
- **Units:** an invoiced fixed pre-bill, and every emission of fixed invoices with no pre-bill (`RCR.FATURA.FIXO = 'S'`, `NUMPREFAT` empty, situations A/P/V, the run's 12 months, no success fee or additional invoice). An emission is the Payor invoices that link the same first instalment (`CONDVENCIMENTOS_FATURA`), keyed `rcr.fatura:<orgncodig>/<numero>` of its first invoice; an invoice linking none is a unit of its own, and an item missing.
- **Items:** each instalment the unit's invoices link (valid `CONDVENCIMENTOS_FATURA` rows, once per instalment) against the migrated instalment by legacy key, valued as emission bills it (the corrected value above zero, else the base). The legacy value is what SISJURI billed: `RCR.CONDICOESCASOSFATURA.VALOR_BASE` per invoice and instalment, `decode(vl_atualizado, 0, base, nvl(vl_atualizado, base))` (OBJ:11370-11382), as it bills `NVL(VALORATUALIZADO, VALORBASE)` (OBJ:345); the link's own `VALOR` is only the base (OBJ:11165-11167) and is used only when that table is missing. Not migrated: `item-missing`; a different value: `prebill-valuation-flagged` (nothing explains it yet); a Caso with no Matter: `out-of-scope`, reason `matter-not-migrated` (Legal's step reports the Caso).
- **Amounts:** Matter instalments, then the same discounts, Payor split and totals as the other units, from the invoices (Payor fees and discounts, `FATPASTA` spread discount).
- **Volumes:** fixed invoices of 12 months, up to 600,000 in the largest firm: one stream ordered by the emission's first instalment (one Oracle sort), cut into pages of 500 units; per page one query each for links, `FATPASTA`, `CONDICOESCASOSFATURA` and the Casos, IN lists of ≤ 500 (`CONDICOESCASOSFATURA`'s primary key is (`FATURA`, `ORGNCODIG`, `COD_CLIENTE`, `PASTA`, `PARCELA`), so `FATURA IN (…)` uses it: legacy structure print of 2026-12-01, dictionary views only); our instalments by legacy key, IN 500. Nothing kept across pages. Memory per page ≤ 8 MB.
- **Open fixed pre-bills** are counted only (`fixed-open-prebill`); their instalments are pending and the first platform batch bills them.

**Compared, per level** (to the cent):

| Level | What is compared | Notes |
|---|---|---|
| Line | Each item's value | — |
| Rounding group | Σ of our groups per (Matter, Professional, rate) against Σ `PRE_TOTADV` (or `TOTADV`) on the same key | Both are sums of rounded groups; Category splits sit inside the key |
| Matter | Time, instalments, spread discount and gross | — |
| Payor | Gross, discounts and net, summed over Matters | Predicted for open units |
| Unit | Standard discount total and total | — |

**Classification.**
- **Per line:** `equal`, or else the entry's **valuation Parity Run outcome** (step 410).
  - That outcome is *explained* when the valuation run declares it an Intentional Divergence (`valuation-rounding`, `valuation-legacy-zero`, `valuation-personal-rate-category`, `valuation-billed-kept`), and *unexplained* otherwise.
  - So a rate difference is explained once, where it arises, and referenced here.
- **Per unit:** the first outcome of §7's table that applies, with these additions:

| Outcome | When | Kind |
|---|---|---|
| `out-of-scope`, reason `caso-ambiguous` | A Caso of the unit matches two LegalDesk 12 Casos once codes are compared without leading zeros (`migration-clients-matters.md`, "Legacy codes"): it can't be placed | counted |
| `out-of-scope`, reason `mixed` | A pre-bill both hourly and fixed (`TPCOBHORA = TPCOBFIXO = 'S'`: Misto or Valor mínimo, milestone 3) | counted |
| `out-of-scope`, reason `matter-not-migrated` | A fixed unit bills a Caso that has no migrated Matter (reported by Legal's step) | counted |
| `out-of-scope`, reason `fixed-open-prebill` | A fixed pre-bill still open: SISJURI links its instalments only when it emits the invoices (`CONDVENCIMENTOS_FATURA`, OBJ:11165-11180), so there is nothing to compare yet | counted |
| `review-edit-not-synced` | A LegalDesk 12 review edit of an open pre-bill differs from SISJURI's entry: the first platform Pre-bill would lose it | flagged |
| `valuation-explained` | Every difference is accounted for, to the cent, by lines whose outcomes are explained (Σ line differences, regrouped and rounded as the groups are, equals the Matter differences) | explained: Intentional Divergence `prebill-valuation-explained` |
| `valuation-flagged` | As above, but some line outcome is unexplained | flagged, pointing to those entries in "Valorização" |
| `group-differs` | Lines equal but a group sum differs (a grouping key we don't share, e.g. SISJURI's `percentual` or index) | flagged |

  - `equal` also needs the unit's own total (`VALOR_FAT_H − DESCONTO − Σ DESCONTO2`) to equal ours: an open pre-bill whose `VALOR_FAT_H` isn't `Σ VALOR_H` is not `equal`.
  - `payor-cent`, `legacy-value-typed` and `terms-changed` are as in §7.
  - `discount-remainder` needs the typed invoice discount. The run replays `Σ DESCONTO2`, so it can't see that suspect yet: in v1 the case is `differs` (flagged) and `prebill-discount-remainder` is not declared in `Divergences`. **v1.1:** for invoiced units, read `RCR.FILA_IMPRESSAO.DESCONTOH`, replay it instead, set the unit's `InvoiceDiscountReplayed` and declare the divergence again (the classifier case is already tested behind that flag).
  - `terms-changed` needs a clean implied percentage (`PrebillParity.CleanPercent`): fees of at least 1,000, the % with at most one decimal, giving the discount back to the cent. On smaller fees almost any amount is some two-decimal %, so the match would prove nothing; such units are `differs`. For open units the % is `PRE_FATURA.DESCONTO` over `VALOR_FAT_H`, compared with the arrangement's.
- **Totals** per Matter and per Payor are kept for every unit, legacy and ours side by side.
- **Payor cent (owner decision, 2026-12-01).** The platform keeps the leftover cent on the largest share. Every unit where SISJURI's per-Payor rounding gives a different split is reported as `payor-cent`, with both splits.

**Kept** (both migrations; the last two runs, older runs deleted by run id). No Data Issues are raised: a legacy pre-bill is no platform record. The flagged count shows on the Pre-load acceptance, as for rates.

| Table | Contents |
|---|---|
| `prebill_parity_unit` | Run, unit key, kind (open / invoiced), legacy situation, reference month, Client code, currency, outcome, reason, legacy and our total, line counts |
| `prebill_parity_amount` | Unit, level (Matter or Payor), legacy key and our id, the compared fields as legacy and ours |
| `prebill_parity_line` | Only lines and groups that differ: entry or group key, both values, the line outcome; at most 200 per unit, the rest counted |

**Report.** Section "Pré-faturas" of the Migration Report, beside "Valorização":
- Outcome and reason counts, split open / invoiced.
- Per currency, the legacy and our totals of in-scope units.
- The flagged units (keyset, 50 a page), each opening its Matters, Payors and differing lines.
- CSV through Exports.
- Amounts need `billing.view-amounts`; the section's API is `GET /api/migration/prebill-parity` (`migration-report.manage`).
- The `PreloadReport` carries codes and legacy keys only (ADR-0025): pre-bill and invoice numbers, Client and Caso codes, never names. Explained outcomes are declared in `IPreloadStep.Divergences` and explained in `features/migration-report/messages.ts`.

**Synthetic legacy** (§6.2, added by step 9):
- **Tables:** `RCR.PRE_FATURA`, `PRE_FATPASTA`, `PRE_TOTADV`, `FATURA`, `FATPASTA`, `TOTADV`, `SSJR.TIME_SHEET_FATURA`, `SSJR.FAT_PREFATURA_PAGADORES`, `SSJR.CAD_MULTIPAYER_PASTA`, `RCR.PASTA` (billing columns), and `RCR.TIME_SHEET.NUMEROPREFAT`.
- **Units:** one for each outcome above and in §7. That includes:
  - open 7101 `equal`;
  - open 7102 with a 50/50 split of 100,01 (`payor-cent`, predicted);
  - open 7103 whose entry the new rate values differently (`valuation-explained`);
  - open 7104 with a LegalDesk 12 edit not synced (`review-edit-not-synced`);
  - the invoiced 7001 and 7002 of §7.

## 8. Open questions

**Domain Expert** (researched first):

1. **Hours of a fixed-fee arrangement.** *Checked:* SISJURI links the time entries of a pure fixed Caso dated in the instalment's reference period to the fixed invoice when the preference `VINCTSFATFIXO` is `S` (`CTimeSheet4`, OBJ:7019-7058; preference read at OBJ:7628; the instalment's period is `DATAINICIAL`/`DATAFINAL`, OBJ:364-372); the preference's default and meaning are not in the help we have (`BCSFaturamento/Docs` is unreadable on the share) and LegalDesk 12 never billed fixed fees (`BKO/07-o-que-nao-esta-pronto.md:29`). *Built:* Tenant Setting `billing.fixedFeeConsumesTime`, migrated from `VINCTSFATFIXO`, default **on** for new Tenants: such entries are listed at 0,00 "Incluído no honorário fixo" and billed with the instalment. *Question:* is "on" the right default, and with "off", should those entries stay Unbilled indefinitely (SISJURI's behaviour), or be marked non-billable, or something else? Entries outside any instalment's reference period (after the last instalment) stay Unbilled in both cases: is that right?
2. **Lead days for instalments.** *Checked:* SISJURI offers an instalment when `today + SUGVENCNAC` (or `SUGVENCINTER` for a foreign currency) `≥ DATAVENCIMENTO` (OBJ:463-470), with per-Client values (OBJ:467). *Built:* due date ≤ the batch's "up to" date + `billing.instalmentLeadDays` (the batch date replaces "today", so a re-run of November gives the same result). *Question:* for a new Tenant, what default (SISJURI's installation default is not in the scripts we have: `04 - Adicional BCSFaturamento` and `ATU` only read it)? Proposed 0.

3. **First instalment's reference period.** *Decided by the owner (decision 8b, 2026-12-02):* SISJURI's rule. The first instalment's period starts at the first day of the month before the first due date whatever the periodicity (`CasoCondicoesTipoFatFA.pas:204`); later ones from the previous due date's month (`FixedFeeSchedule.FirstPeriodStart`).

**Product owner** (decisions taken in this Spec, to confirm):

- **A. Open legacy pre-bills are archived, not migrated**; their entries migrate Unbilled with Data Issue `on-open-legacy-prebill`; open Draft Invoices block the Cutover (`open-legacy-draft-invoice`) (§6.3).
- **B. The leftover-cent rule of decision 35 also splits amounts among Payors** (remainder to the largest share, ties to the first Payor), an Intentional Divergence from SISJURI's independent rounding (§3.6).
- **C. M2 bills fees only** (time and fixed instalments); expenses and flat-fee services wait for their records; Misto, Valor mínimo, caps, correction and conversion raise `billing-method-not-available` / `missing-exchange-rate` until milestone 3 (§1, §3.9).
- **D. Fixed instalments go through a Pre-bill** (reviewed like hours), where SISJURI emits them straight from the print queue; the Parity Run compares them with the fixed invoices (§7).
- **E. Pre-bill history is an event log**, not LegalDesk 12's full copy per revision (§3.2).
- **F. `prebills.view` / `prebills.cancel`** with the grants of §3.12; cancel apart from review, as LegalDesk 12.

## 9. Delivery plan (PR-sized, milestone 2: ready on main 10–12 Dec 2026)

Dependencies: rates (#136 tables and terms, #139 rules, #140 engine and `Money.Round`, #141 Pre-load and valuation Parity Run, and **rates step 5**, stored valuations and the outbox, branch `billing/rates-6-valuations`) and review by Matter (`TR` step 5, Billing Review state). Steps 2–6 and the UI of 8 **start now**, before rates merge; 7 and 9 need rates step 5 and #141.

| # | PR (label) | Contents | Needs | Start → ready |
|---|---|---|---|---|
| 1 | This Spec, ADR-0055, glossary and amendment notes (`internal`) | | — | 1 Dec |
| 2 | Invoice Contacts and per-Payor overrides (`feature`, `BA` step 4) | contacts on the arrangement's Payors, override columns with effective values, Feature Guide; `BA` examples 7, 8 | — | 1 → 3 Dec |
| 3 | Discounts, presentation and `PrebillMath` (`feature`, `BA` step 5) | discount list and Matter discount on screens; `Money.Round` (from #140, or moved to `Billing.Domain` first if #140 lags), `Allocation.Spread`, `PrebillMath` with `tests/conformance/prebill-math.json`; §5 examples 1–5 as vectors; `BA` examples 11–13 | — | 1 → 4 Dec |
| 4 | Fixed-fee terms and instalments (`feature`, `BA` step 6) | terms, `fixed_fee_instalment` with Matter, generation, approval, locks; Tenant Settings `billing.instalmentLeadDays`, `billing.fixedFeeConsumesTime`; `BA` example 9 | — | 2 → 5 Dec |
| 5 | Pre-bill core and minimal batch (`feature`) | `prebill*` and `prebill_batch*` tables (both migrations), `IPrebillItems` in Time & Expense (page, link, unlink), units on `IJobQueue` with a test generator, cancel, Permissions migration (`prebills.view`, `prebills.cancel`, M2 `prebill-batches.*` grants); `PB` examples 3, 4, 7, 16; §5 examples 13, 14, 16 with the test generator | — | 2 → 6 Dec |
| 6 | Pre-load of arrangements and instalments (`feature`, `BA` step 7) | §6.1 and `BA` §8, synthetic legacy tables (§6.2), open legacy pre-bills (§6.3) including the `TimeEntriesPreload` change, Readiness Scan counts; `BA` examples 16, 17, 22 | — | 2 → 7 Dec |
| 7 | Emission for hourly and fixed fee (`feature`) | the real generator (§3.4), valuation drain and read, Billing Issues incl. the three new codes, hold setting (`TR` step 8), snapshot, revaluation flag; §5 examples 1–12, 15, 17 | 3, 4, 5, rates step 5, `TR` step 5 | 5 → 9 Dec |
| 8 | Pre-bill screens (`feature`) | list, page, batch page (minimal), generate dialogs, cancel, Feature Guide and Tours, e2e; §5 example 18 | 5 (API); UI from 4 Dec on the API contract | 4 → 10 Dec |
| 9 | Pre-bill Parity Run (`feature`) | §7 and §7.1: synthetic SISJURI pre-bill and invoice tables, step `billing.prebill-parity` (order 420) with a pure classifier (`PrebillParity.Classify`, unit-tested per outcome), the three `prebill_parity_*` tables (both migrations), Migration Report section, API and CSV, divergence texts in three languages and the guide section, CI on the synthetic legacy (PostgreSQL and Oracle) | 3, 4, 6, #141, and step 7's pure input builder | 7 → 11 Dec |
| 10 | Performance suite case and tuning (`internal`) | §4 budgets, statements per unit | 7 | 10 → 12 Dec |

**Step 5 as built (2026-12-01).** Tables `prebill`, `prebill_matter`, `prebill_line`, `prebill_discount`, `prebill_payor_amount`, `prebill_event`, `prebill_batch`, `prebill_batch_unit`, `prebill_arrangement_claim` (both migrations; `billing_issue` gains `detail` and `attempts`); `IPrebillItems` (page by keyset, link with lock-and-version check per 500, unlink) on the unit's own connection and transaction; job kinds `prebill-batch` (expansion: claims, weights from `IUnbilledWork`, one `prebill-unit` job per unit, largest first) and `prebill-unit` (one transaction per unit; retries by the job runner; `failed` after 3 runs); `IPrebillGenerator`, the seam step 7 fills (until then units fail with `emission-not-available`); Billing Issues raised, met again (attempts) or resolved by units; the API of §3.11 without exports (step 8), plus `POST /api/prebill-batches/{id}/cancel`, `…/rerun` and `POST /api/billing-issues/reprocess`; Permissions `prebills.view`, `prebills.cancel`, `prebill-batches.run`, `prebill-batches.view-all` granted by the Billing migration. A line's index is `(prebill_id, matter_position, day, id)` (kind is a filter). Before writing, the unit reconciles the draft (lines against each section's gross within half a cent per line, discounts ≤ gross, Payor amounts = section gross and discounts exactly); a mismatch writes nothing and raises Billing Issue `prebill-not-reconciled`. Lines are written 500 per batch and detached (50,000-line unit measured under the 64 MB cap). A unit resolves only its batch period's open Issues. Without `billing.view-amounts` the snapshot shows only an allow-list of non-money fields (step 7 extends it). Units carry a version, so a batch cancel (one transaction) and a worker never both win. A unit marks the draft's Fixed-fee Instalments *on a Pre-bill* (a pending one only, else the unit retries) and cancel puts them back to *pending*.

**Step 6 as built (2026-12-01).** Step `billing.arrangements` (order 250) maps, where LegalDesk 12 was the back-office (`LD_BACKOFFICE = L`; elsewhere the rules are archived only, billing-arrangements.md §8), LegalDesk 12 BackOffice rules (`CAD_REGRA_FATURAMENTO`, `_CASO`, `_PAGADOR`, Fee Type by `CAD_TIPOHONORARIOS.CODIGO` onto the seeded Fee Types) into arrangements by legacy key. Per Matter and Item Kind (fees and success fees always; services with `COBRAR_TABELADO`; expenses with `COBRAR_DESPESA`) the newest **active** rule that bills the kind wins and the Matter's coverage rows of that kind move to it; two or more is `coverage-conflict`; a Matter in no active rule keeps its own arrangement (`arrangement-created`); inactive rules are migrated inactive and never take coverage; an own arrangement left empty is deactivated. Payor shares become cents with the leftover cent on the largest share when the legacy shares add up to 100; otherwise `payor-shares-not-100`; a Payor not migrated is left out with `payor-not-migrated` (both on the rule's Matters). Readiness counts of open legacy pre-bills per situation (`FAT_PREFATURA`) and the Problem `open-legacy-draft-invoice` per BackOffice Draft Invoice in `ME`; every pre-bill and invoice table of §6.3 archived. "Open" has one definition, `LegacyPrebills` (`Migration.Contracts`): P, R, D, F, A (LegalDesk 12 `PreFatura.cs:95`). `TimeEntriesPreload`: an Unbilled entry on an open legacy pre-bill is free (`on-open-legacy-prebill`); on a canceled one, free; on an invoiced or unknown one, locked as on a Pre-bill (`on-closed-legacy-prebill`), never billed twice; `ID_REVISAO_FIXO` still locks. LegalDesk 12's instalments (`CAD_REGRA_FATURAMENTO_PARCELA`, read as one stream, written 500 rules at a time) become the rule arrangement's Fixed-fee Instalments by legacy key, on the first Matter by code whose fees the rule won, numbered per arrangement and stable on re-run (a new one takes the next number; a pending one whose legacy row moved to another rule is re-homed there with that arrangement's next number and currency, never duplicated). Status as LegalDesk 12 decides it (billed when it has a pre-bill, `BackOffice LegalDesk 02 - Objetos.sql:146-157`), the pre-bill read by `LegacyPrebills`: none or canceled → pending; open → pending with `instalment-on-open-legacy-prebill`; invoiced → billed (pre-bill kept as invoice key); unknown, missing, or `SITUACAO` disagreeing → billed with `instalment-on-closed-legacy-prebill`. Values in cents by `Money.Round` (`instalment-value-rounded`, `instalment-value-not-positive`); a missing due date taken from the reference period (`instalment-due-date-repaired`); a pending migrated one whose legacy row is gone gets `instalment-removed-in-legacy`; `REVISADO` approved, `VALOR_ATUALIZADO` the stored corrected value. SISJURI groups, `CAD_MULTIPAYER_PASTA`, `COPIAFATURA` and SISJURI Matter discounts: built 2026-12-01 (billing-arrangements.md §8, "SISJURI side as built"). **Not yet:** the "rule whose Pre-bill last billed the Matter" tie-break (newest active rule instead); `ID_CONTATO`/`EMAIL_ENVIO` as primary Invoice Contact and per-Payor overrides (after #147); Matter discounts (after step 3); SISJURI `FATURAMINUTA` as a Problem (its links to instalments are read, §6.1.1). SISJURI's instalments and the settings from `SUGVENC*`/`VINCTSFATFIXO`: built 2026-12-02 (§6.1.1).

**Step 7 as built (2026-12-01).** `EmissionGenerator` replaces the placeholder. Before the unit starts, `PrepareAsync` drains the arrangement's Matters through `IValuationReadiness` (30 s, outside the unit's transaction); entries still held end the unit as `valuation-pending` (raised by readiness itself). In the unit, in this order and collecting every cause before returning: the method gate (hourly, fixed by instalments without correction, no charge; anything else `billing-method-not-available`; the guides make no promise about other methods), `arrangement-not-ready`, the hold setting (`time-not-reviewed`, entries per Matter), pending instalments due by `feesTo` + lead days (`instalment-not-approved` when approval is required, `fixed-fee-incomplete`, `missing-exchange-rate` for another currency), time read 2,000 per page with valuations by id (IN of 500), one Issue per valuation cause and Matter (`missing-rate`, `missing-rate-table`, `missing-professional-period`, `valuation-pending`), `rate-table-currency` and `missing-exchange-rate` (no conversion in M2). With fixed fee, only entries in an instalment's reference period are taken, and only when `billing.fixedFeeConsumesTime` is on, as *Incluído no honorário fixo* lines at 0,00. Then `PrebillMath.Compute` with Matters in code order, discounts filtered by Item Kind and months, `discounts-exceed-amount` from its issues; lines keep rate, currency, Category, fingerprint and both review states; the snapshot holds Payors with overrides, Invoice Contacts, discounts, coverage and the fixed-fee terms (allow-list extended). "Values changed" (§3.7): `ValuationWriter`, after saving a batch whose valuations changed, finds the lines of Pre-bills *in review* by source id (IN of 500) and sets `values_changed` / `values_changed_by` (Σ current − line value, per Pre-bill), with a `ValuesChanged` event; matching again clears it. The hold checkbox is shown in Tenant Settings. Discounts are those in force in each month billed (`ArrangementMath.FeesDiscounts` per month of the time and of each instalment's reference); when they differ, the Pre-bill is split by month (§3.6 step 3, owner decision 7C, which replaced the former Billing Issue `discounts-differ-by-month`). Payors are taken in one order on both databases (largest share first, then id; `BillingArrangement.PayorsInOrder`): positions, the snapshot and the ties of the leftover cent follow it, as the stored rows have no order of their own. **Not yet (step 7b):** mixed, minimum fee, caps, index correction, currency conversion.

**Step 8 as built (2026-12-01).** Web `features/prebills`, routes `/prebills`, `/prebills/:id`, `/prebill-batches/:id` (lazy), menu Faturamento › Pré-faturas (`prebills.view`). List: tabs *Em revisão / Canceladas / Todas* with the first page's counts, Client, arrangement, period-end and batch filters as chips in the URL, keyset pages of 25 (cursor stack), amount columns only with `billing.view-amounts`, row "Ações" *Abrir*, *Cancelar pré-fatura* (reason dialog; disabled with the reason), *Ver lote*. *Gerar pré-faturas* dialog: arrangements (needs `billing-arrangements.view` to search them), Clients or all; *De* optional, *Até* required (default last month); fees only; opens the batch page. *Gerar pré-fatura* on an arrangement's page with that arrangement fixed. Batch page: state in the words of `PB` §5, progress by weight, outcome chips with counts that filter the arrangements (keyset 50), links to Pre-bills and Billing Issues, *Reprocessar falhas* and *Cancelar lote* (owner) disabled with their reasons, the `not-covered` count; polls per §4 Browser. Pre-bill page: header, totals, *Valores mudaram desde a geração* with *Cancelar e gerar de novo* (cancel with a reason, then a batch for that arrangement and period; needs `prebills.cancel` and `prebill-batches.run`), Payors from the snapshot (names and primary contact read from the arrangement when the User may see it), sections with discount lines (origin) and Payor amounts as stored, one section's lines at a time, history. **Not in this step:** a batch list (added by the follow-up: Faturamento › Lotes de pré-faturas, `GET /api/prebill-batches`), the *Sócio responsável* filter (emission does not set `billing_attorney_id` yet), a per-Payor total across Matters (the browser never adds amounts).

**Critical path:** rates step 5 on main by **5 Dec** → step 7 (9 Dec) → step 9 (11 Dec). If rates step 5 slips, step 7 is built against `IValuationReader` with an in-memory fake and merges the day after rates step 5; milestone 2 moves one day per day of slip. Local builds share one dotnet slot (agent rules); CI runs both databases.

**After milestone 2:** Pre-bill review Spec (line edits, invoice discount on screen, forwarding, billed-as switch-over, `TR` step 9); milestone 3 methods (each removes its `billing-method-not-available` case); Batch Filters and the rest of `PB` (milestone 4).
