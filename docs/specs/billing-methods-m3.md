# Spec: Misto, Valor mínimo and caps in Pre-bill emission (milestone 3)

**Status:** Proposed 2026-12-01 for milestone 3 of the billing baseline. Research only so far: no code until the open questions (§7) marked *owner* are answered. Extends `docs/specs/prebill-emission.md` ("PE"), which bills the hourly and fixed-by-instalments methods and leaves these three out (PE §1, Billing Issue `billing-method-not-available`, PE §3.9). The business rules the product owner already decided are in `docs/specs/billing-arrangements.md` ("BA") §4.2 (Valor mínimo) and §4.3 (Misto); this Spec says how emission computes them, what it stores, how the Pre-load brings the legacy state over and how the Parity Run checks it. Follows ADR-0045 (Billing Arrangements, Billing Issues), ADR-0047 (Pre-bill Batches), ADR-0055 (Pre-bill emission), ADR-0041/0053 (valuations), ADR-0026 (portable data), ADR-0028/0029 (Data Issues, Legacy Archive), ADR-0048. Wording follows `GLOSSARY.md` and `docs/terminology.md`; legacy evidence is cited as `file:line` (ADR-0014).

Abbreviations: `S11` = `/mnt/e/Projetos/sisjuriv11`; `OBJ` = `S11/BCSFaturamento/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql` (the `SSJR.FAT_FATURAMENTO` package that runs; ATU holds an older copy of it, body at ATU:14558, replaced by OBJ); `ATU` = `S11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql`; `CAD` = `S11/BCSCadastro`; `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`; `BO1` = `LD/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql`; `BO4` = `LD/Banco de dados/Oracle/BackOffice LegalDesk 04 - Dados Oficiais.sql`; `BKO` = `LD/.ia/BackOffice`. UTs: SISJURI measures time in units of 10 minutes (`TPDC + TFSPC`, 6 per hour, ATU:43-45).

## 1. Status and scope

**In:** emission (PE §3.4) for the methods **Misto** (`mixed`) and **Valor mínimo** (`minimumValue`) and for the **overall cap** (`hourlyOverallCap`) and the **per-invoice cap** (`hourlyInvoiceCap`, with SISJURI's carry-forward balance); what each stores (periods, cap ledger); their Billing Issues; the Pre-load of their legacy state (SISJURI terms, billed periods, consumed cap, carried balance); the Parity Run outcomes that make them in scope; volumes and performance.

**Out:** monetary correction of fixed amounts by an index and Exchange Rates (their own Spec in milestone 3; until then a correction index or a cap in another currency raises `billing-method-not-available` / `missing-exchange-rate`, as in PE); success fees; ranges ("faixas", BA §10 question 2); expenses and flat-fee services as items (their records arrive later); the cap and fixed-fee fields SISJURI never reads (`VALORLIMITEFIXO`, `VALORLIMITECASO` and their currency and opening balance: archived only, §6).

**What LegalDesk 12 contributes: nothing to copy.** Its BackOffice has registration columns for these types (`CAD_REGRA_FATURAMENTO` `ID_MOEDA_LIMITE`, `VALOR_LIMITE_GERAL`, `SALDO_INICIAL_LIMITE`, `VALOR_DISPONIVEL_LIMITE`, `VALOR_LIMITE_FATURA`, `PERIODIC_COB_EXCEDENTE_FX`, `TIPO_COB_EXCEDENTE_FIXO`, `LIMITE_HORAS_EXCEDENTE_FX`, `PERC_DESC_EXCEDENTE_FX`, BO1:4155-4180) but no generation: the types 002, 007 and 008 are seeded inactive (BO4:1568-1593), `Parcelar` only handles fixed types (`LD/WebAPI/Controllers/OData/BackOfficeRegraFaturamentoViewsController.cs:452-463`), the classic generation endpoint echoes its input (`LD/WebAPI/Controllers/OData/BackOfficeResumoPendenciasViewsController.cs:21-25`), the new engine bills "pré-fatura por hora, simples, sem limite" only (`BKO/12-decisoes.md:7`; `LD/WebAPI/MotorFaturamento/ContratoPreFaturaV1.cs:1667-1668`; `FAT_PREFAT_REG_BKO_THO_CK ... IN ('HORA')`, BO1:7751), and `VALOR_DISPONIVEL_LIMITE` is never written. Where SISJURI is the back-office, LegalDesk 12 only displays SISJURI's synced cap values (`LD/Model/Models/PreFaturaContrato.cs`). So the behaviour below is SISJURI's, and a LegalDesk 12 BackOffice rule of these types (only migrated where `LD_BACKOFFICE = L`, BA §8) brings its terms and no consumption history.

**In plain words.** A *Misto* contract charges a fixed fee every month (or quarter) and, every so often, the hours above what the fixed fee includes. A *Valor mínimo* contract charges, each period, the hours or the minimum, whichever is greater. A *cap* limits what a Client pays for hours: overall (a budget for the whole engagement) or per invoice (no invoice above an amount; SISJURI carries what was cut to the next invoices). The platform computes all three in Pre-bill emission, keeps the running balances on the arrangement, brings SISJURI's balances over at the Pre-load and proves with the Parity Run that it reaches the amounts SISJURI invoiced.

## 2. Terms

Proposed glossary entries (to add to `GLOSSARY.md` with this Spec):

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Excess Period | Período de excedente | Excess period | Período de excedente | For a **Misto** arrangement, the months whose hours are netted together against the allowance to bill the excess (BA §4.3); its length is the excess frequency |
| Allowance | Franquia | Allowance | Franquicia | What a Misto or Valor mínimo fixed fee includes before hours are billed on top: a value, or a number of hours (BA §4.3) |
| Minimum Period | Período do valor mínimo | Minimum-fee period | Período del valor mínimo | For a **Valor mínimo** arrangement, the months compared with one minimum (BA §4.2) |
| Cap Ledger | Movimentos do limite | Cap ledger | Movimientos del tope | The record of what each Pre-bill reserved, and each cancellation gave back, of an arrangement's overall cap or per-invoice carried balance |
| Carried Balance | Saldo a faturar | Carried-over amount | Saldo a facturar | For a per-invoice cap, the hours' value cut from earlier Pre-bills, billed later when an invoice falls under the cap (SISJURI "banco de horas" of `VALORLIMITEFAT`) |

## 3. Behaviour

### 3.1 Where the methods enter the unit

PE §3.4 runs per arrangement and period. The methods change steps 5 and 7 and add rows written in step 9; the gates (step 1), routing (2), Time Entries (3), valuations (4) and hold (6) are unchanged. In the money function (PE §3.6, BA §3) their amounts sit in **step 2 "Cap excess and minimum"**, before discounts, so discounts apply to the billed fees (as SISJURI: `descontoexcedido` and the excess are taken before `DESCPADRAO`, OBJ:12929-12965).

`billing-method-not-available` stops being raised for `mixed`, `minimumValue`, `hourlyOverallCap` and `hourlyInvoiceCap`; it stays for a correction index (until that Spec) and is removed when that ships.

### 3.2 Misto (`mixed`)

**The fixed part** is the fixed-by-instalments path of PE §3.4 step 5 unchanged: the instalment is billed on its Matter, with **no time attached** (SISJURI links Time Entries to a fixed invoice only when the Caso has no excess type and no hourly flag, OBJ:7047-7055, 7145-7153; so `billing.fixedFeeConsumesTime` never applies to Misto). After an instalment is billed, open-ended terms create the next one (SISJURI OBJ:11740-11782).

**The excess** is billed per **Excess Period** (BA §4.3, decided 2026-11-29): `excessFrequency` months, counted from the fixed reference start (`fixedReferenceStart`), e.g. quarterly from January: Jan–Mar, Apr–Jun… A unit bills the excess of every Excess Period of the arrangement that **ended on or before the batch's fees "to"** and is not billed yet (state per period, §3.5), oldest first.

For one Excess Period *P*:

1. **Hours.** The arrangement's billable, Unbilled, not-on-a-Pre-bill Time Entries of the fees-covered Matters dated in *P* (PE §3.4 step 3), valued as PE step 4. *H* = their value; *T* = their billable minutes.
2. **Allowance.** As a value (`allowanceKind = value`): *A* = `allowanceValue` for the period (BA §4.3: new arrangements default to the fixed fees of the Excess Period; migrated ones keep SISJURI's one `VALORBASE`, with Data Issue `misto-allowance-one-instalment`). As hours (`allowanceKind = hours`): *Am* = `allowanceHours` × 60 minutes.
3. **Excess.** Value: *E* = max(*H* − *A*, 0), where a migrated allowance is the corrected `VALORBASE`, *A* = round(*i* × `VALORBASE`, 2), *i* the Caso's correction index (SISJURI `Round(vlh,2) − Round(indice × valorbase, 2)`, OBJ:12764; *i* = 1 until the correction Spec, which raises `billing-method-not-available` for a corrected arrangement, §1). Hours: the average value per hour *h* = *H* ÷ (*T* / 60); *E* = *h* × max(*T* − *Am*, 0) / 60. One rounding, to cents, at the end (`Money.Round`); SISJURI rounds the average rate first (OBJ:12745-12755), which the Parity Run explains (§6, `misto-average-rounding`).
4. **Lines.** Every entry of *P* is a `time` line at its valuation, as usual, so the Client sees the hours; one line **"Franquia do contrato – <period>"** of −min(*H*, allowance in value), so the section's fees gross equals *E*. With several Matters, *E* is the arrangement's, spread over the Matter sections in proportion to each Matter's *H* with the leftover-cent rule (BA §3 step 7; SISJURI spreads the same way, `CValorHDRateado`, OBJ:12641-12663, 13061-13070): each section shows its hours and its share of the allowance line. (*Open question 1:* this presentation versus SISJURI's, which prints hours and an excess total.)
5. **No excess** (*E* = 0): the Pre-bill is still generated, with total 0,00 and the line "Sem excedente no período", so the period's entries are billed (consumed by the allowance) and never offered again (SISJURI keeps such a pre-bill because it holds time entries, OBJ:9223-9229, `uFaturamento.pas:3963-3967`). (*Open question 2.*)
6. **Late entries** dated in a billed Excess Period are billed with the next unit as an adjustment of that period: the period is recomputed with them and the difference from what was billed is billed, never below zero, as "Ajuste do excedente – <period>" (the rule BA §4.2 decided for Valor mínimo, applied to Misto for the same reason; SISJURI selects entries by the operator's date window, so a late entry outside it is billed only by hand). (*Open question 3.*)
7. **Billing stopped** (`billingStopped` on the arrangement): no excess and **the period's hours are not billed either** (SISJURI sets the excess to 0 when `ENC_HONOR = 'S'`, OBJ:12773-12774, and the Caso's fees are `valorcontrato` plus flat-fee services only, OBJ:13021-13026, so its hours never reach the total). The entries stay Unbilled; the arrangement shows why.

**Periods in SISJURI.** SISJURI never reads `PERCOBEXCEDENTE` to compute a period (it is only required to be set, OBJ:11778, 12341): the excess is computed over the date window the operator picks for the pre-bill, and the allowance is subtracted once per pre-bill (OBJ:12716-12765). The owner's decision (BA §4.3) makes the period explicit; for migrated arrangements the first Excess Period starts the month after the last excess SISJURI invoiced (§6). Listed as Intentional Divergence `misto-excess-period` for every Tenant migrating Misto arrangements.

**As built (step 4, 2026-12-02).** The Misto path reuses the Valor mínimo machinery (§3.3 as built): Excess Periods (`billing_period` kind *Excess*, `excessFrequencyMonths` from the fixed reference start) bill when ended, read from their own first day, the hold covering them, more than three at once waiting for a User's confirmation, late entries billing the difference they make (question 3 (a)); the period's hours are rounded per period; `ExcessFee` computes the excess (value: max(*H* − *A*, 0); hours: the minutes above the allowance at the average value per minute, one rounding); one `ExcessAllowance` line per period and Matter ("Franquia do contrato", spread by hours) takes the hours to the excess, so a period with no excess bills 0,00 and its entries are billed (question 2 (a)); question 1 (a) for the presentation. The fixed part is the instalments path unchanged, with no time attached. Billing Stopped (`StoppedFeesReason`, step 6) stops it before any period is billed, as for Valor mínimo. Not built: the per-Matter fixed-fee split (`DIVISAOCASOSMISTO`, presentation only, `misto-fixed-split`).

**Fixed part shared by a contract's Matters** (SISJURI `DIVISAOCASOSMISTO = 'S'`, OBJ:12591-12620, 12790-12807; `N` at the first pilot, with no Client exceptions, so this divergence does not arise there): printing each Caso's share of the fixed fee in proportion to its hours is presentation only; the platform prints the instalment on its Matter (PE §3.4 step 5) and, when the arrangement's presentation is "as one Matter", under the lead Matter. Reporting revenue per Matter is Analytics' (BA §10 question 1). Divergence `misto-fixed-split`.

### 3.3 Valor mínimo (`minimumValue`)

**Minimum Periods** are the fixed periodicity (`fixedPeriodicityMonths`) from `fixedReferenceStart` (BA §4.2; SISJURI `DATAREFINI`..`DATAREFFIM` of the contract Caso, advanced by `PERCOBFIXO` at each invoice, OBJ:11702-11708). A unit bills every Minimum Period that ended on or before its fees "to" and is not billed, oldest first; **a period with no hours is billed too** (SISJURI offers the Caso through a synthetic row dated `DATAREFFIM`, ATU:4665-4690, and keeps a zero pre-bill, OBJ:9288).

For one period *P* with hours *H* (value) and *T* (minutes), minimum *M* = round(*i* × base, 2), base being `fixedBaseValue` or the period's instalment value when instalments exist and *i* the correction index (SISJURI `ROUND(indice × valorbase, 2)`, OBJ:12764, 12778-12780; *i* = 1 until the correction Spec, §1):

| Variant | Billed | Source |
|---|---|---|
| Plain (new arrangements, BA §4.2) | max(*H*, *M*) | decided 2026-11-29 |
| % discount on the minimum (migrated, `minimumDiscountPercent` = SISJURI `LIMHORADESC` with `TIPOCOBEXCE = 'V'`) | max(*H* − *M*, 0) + round(*i* × (base − base × *p*/100), 2) | OBJ:12764, 12780; note the discount applies even when *H* > *M* (§7 question 8) |
| Hour allowance (migrated, `TIPOCOBEXCE = 'H'`) | *M* + *h* × max(*T* − allowance minutes, 0) / 60, *h* = *H* ÷ (*T*/60) | OBJ:12743-12756, 12778 |

**`LIMHORADESC` null.** SISJURI computes a minimum only when `LIMHORADESC` is set (the Caso enters the block only with `mistohoralim is not null`, OBJ:12720, 12741); without it, neither variant applies and no minimum is billed. The Pre-load never turns such a Caso into a plain minimum (that would bill more than SISJURI did): it migrates the arrangement with its variant unset, so emission raises `excess-terms-incomplete` until someone chooses, and raises Data Issue `minimum-without-terms` with the legacy values.

**Billing stopped** (`ENC_HONOR = 'S'`): nothing is billed for the period, neither the minimum nor the hours. SISJURI sets the amount to 0 before it adds the minimum (`If vlcEncHonor = 'S'` precedes the `excedentefixo` branch, OBJ:12773-12782), and the Caso's fees are `valorcontrato` plus flat-fee services only (OBJ:13021-13026). The period stays open and its entries Unbilled.

**Lines:** the period's entries at their value; when *H* < the billed amount, one line "Complemento ao valor mínimo" for the difference (BA §4.2); for the % variant, the discount on the minimum is a discount line "Desconto sobre o valor mínimo" (BA §4.2). Late entries: "Ajuste do valor mínimo – <period>" as BA §4.2 decided (Intentional Divergence: SISJURI orphans them, ATU:4547/4598 vs 4721/4774).

**Closing a period:** billing a period's Pre-bill marks it *on a Pre-bill*; cancelling the Pre-bill reopens it (SISJURI does both on its invoice: OBJ:9917-9937, 11599-11732; reversed on cancel in `CAD/Scripts/Atualizacao/02 - Objetos BCSCadastro Versao Atual.sql:899-901`). Invoices (milestone 5) mark it *billed*.

**As built (step 3, 2026-12-02).** `MinimumFee` (Domain) computes the periods and each variant; `EmissionGenerator` bills, per unit, every Minimum Period that ended by the batch's fees "to" and isn't on a Pre-bill or billed. The period is the unit: its hours are read from its own first day whatever the batch's fees "from" (a monthly batch "mês anterior" still bills a quarter whole), but never before the month the arrangement started covering the Matter's fees. Each period's entries are billed as `time` lines; the period's signed adjustment (what takes its hours to what it bills) is spread over the period's Matters in proportion to their hours (`MinimumFee.Spread`, `Allocation.Spread`; SISJURI `CValorHDRateado`, OBJ:12641-12663), one `MinimumAdjustment` line per period and Matter, so no Matter's fees go below zero; with no hours, on the lead Matter (the presented-as Matter, else the lowest code). The Pre-bill page labels it "Complemento ao valor mínimo" (positive), "Desconto sobre o valor mínimo" (the % variant, negative) or "Ajuste ao valor mínimo"; one line per period and Matter carries both the complement and the discount of the % variant, instead of a separate discount line. The adjustment is part of the fees in the money function's step 2 (`MathMatter.Adjustments`), so the arrangement's discounts apply to it. A minimum's time is rounded per period (`MathTimeLine.RoundingPeriod` in the rounding group), so each period's hours are exactly what its minimum was compared with and every period reaches what it bills to the cent, however many periods one Pre-bill bills. Entries of a period not yet ended stay Unbilled. **Late entries (step 3b, built 2026-12-02):** an Unbilled entry dated in a period already on a Pre-bill or billed goes on the next Pre-bill; the period is recomputed with it against what the arrangement's Pre-bills that weren't cancelled billed for it (their time lines dated in the period, rounded per Pre-bill and group, plus the period's adjustment lines, dated its last day), and the entry's Pre-bill bills the difference, never below zero: its time lines at their value plus a `MinimumAdjustment` line (`late: true`, "Ajuste do valor mínimo por lançamentos posteriores") taking them to that difference. Nothing is stored: cancelling either Pre-bill changes what the next one compares with. The unit writes the periods `OnPrebill` with their billed amount; cancelling the Pre-bill reopens them. A fixed-fee currency other than the arrangement's raises `missing-exchange-rate`; missing terms keep the arrangement *Incomplete* (`arrangement-not-ready`). More than three ended periods in one batch (a reference start in the past) raise `minimum-many-periods` and bill nothing until a User confirms them through the last one ("Cobrar os N períodos", `POST …/minimum-periods/confirm`, history `MinimumPeriodsConfirmed`; the arrangement shows the ended periods not billed yet) or moves the reference start. *Billing stopped* (`StoppedFeesReason`, which step 6 migrates from SISJURI `ENC_HONOR`) stops emission before any period is billed; the temporary gate `minimum-awaiting-legacy-terms` that stood in for it until then is removed (step 3b). The variants follow the recommendations of §7 question 8 (the % variant discounts the minimum even above it), pending the owner's and Domain Expert's answers.

### 3.4 Overall cap (`hourlyOverallCap`)

Terms on the arrangement (BA §1): `overallCap` currency, amount, opening consumed amount (SISJURI `MOEDALIMITEHORA`, `VALORLIMITEHORA`, `SALDOINICIALHORA`: SISJURI adds `SALDOINICIALHORA` to what was invoiced, so it is an **amount already consumed**, not a balance left, OBJ:8652, 12553; `CAD/DMs/CasoDM.dfm:4823`; the name "saldo inicial" in the UI is kept, its help says "valor já consumido antes").

**Remaining** = amount − opening consumed − Σ reserved by the arrangement's Pre-bills that are not canceled (Cap Ledger, §3.5). SISJURI computes it live from its invoices net of discounts and gross-up (`fn_retornavalfaturado`, OBJ:2812-3060; cancelled invoices give it back, OBJ:2893), at invoice time only. The platform has no invoices until milestone 5, so a Pre-bill **reserves** its billed fees when generated and a cancellation **gives them back**; Invoices (M5) will turn reservations into consumption without changing the remaining (*open question 4*).

**SISJURI's two cap functions** (reference environment: `migration-reports/settings-20261201-193954.txt`, `migration-reports/structure-20261201-194010.txt`, aggregates and code only, read by the coordinator 2026-12-01): `RCR.LIMITE(consumed, cap)` returns 0 when consumed > cap, else cap − consumed (the remaining, never negative); `RCR.FNLIMITE(flag, v1, v2, limit)` returns, for `'i'`, max(nvl(v1,0) − nvl(v2,0), 0) and, for `'s'`, min(nvl(v1,0) + nvl(v2,0), limit); any other flag returns NULL (its result variable is never assigned). Emission calls it with `'i'` (OBJ:12929), so the cap cut is max(fees − remaining, 0): a truncation of the fees to the remaining cap, which is what the excess line below does. All four calls in the repository pass `'i'`, so the NULL branch is never reached; the platform has no equivalent.

**At emission** (money step 2): fees *F* of the Pre-bill (all its Matters, in the cap currency; another currency needs an Exchange Rate, `missing-exchange-rate` until that Spec):

- *F* ≤ remaining: nothing changes; *F* is reserved.
- *F* > remaining > 0: one line **"Excedente do limite do contrato"** of −(*F* − remaining), spread over the Matter sections by their fees (leftover-cent rule); the time lines keep their full value (SISJURI: `descontoexcedido`, subtracted from the billed fees and stored as the section's discount, OBJ:12929, 12954, 13025, 9415). Reserved: remaining.
- remaining ≤ 0,00 ("exhausted"): no Pre-bill; Billing Issue **`cap-exhausted`** naming the cap and what is consumed, unless the Tenant Setting `billing.billWhenCapExhausted` is on (SISJURI `EMIPREFATLIMTOTALEXCEDIDO`, `S` at the first pilot, so the Pre-load sets it on there and `cap-exhausted` will not be seen at that Tenant; off: SISJURI leaves such Casos out of the selection and attaches no time, `CAD/../EmissaoPreFaturaFA.pas:255-257`, OBJ:6959-6960); when on, the Pre-bill is generated with the excess line taking the fees to 0,00 so the entries are billed. SISJURI's threshold is "remaining ≤ 1" (one currency unit); the platform uses 0,00 (Divergence `cap-threshold`, §7 question 10).

Caps apply to the hourly methods only: SISJURI's Misto and Valor mínimo totals skip the cap amounts (OBJ:13021-13026; Suspect 5 of the research), and the platform's Fee Types put caps only on `hourlyOverallCap` and `hourlyInvoiceCap` (BA §4). A migrated Misto or Valor mínimo Caso with cap fields gets Data Issue `cap-ignored-on-method` (§6).

### 3.5 Per-invoice cap with carried balance (`hourlyInvoiceCap`)

Terms: `invoiceCap` amount, in the overall cap's currency (BA §1). SISJURI (`VALORLIMITEFAT`, OBJ:12887-12918): an invoice's fees above the cap are **cut and carried** to later invoices; an invoice under the cap **draws** from what was carried, up to the cap. The platform keeps the **Carried Balance** per arrangement:

- *F* ≥ cap: billed = cap; line "Excedente do limite por fatura" −(*F* − cap); carried += *F* − cap.
- *F* < cap and carried > 0: drawn = min(cap − *F*, carried); line "Saldo de faturas anteriores" +drawn; carried −= drawn.
- A period with no fees and a carried balance still yields a Pre-bill drawing up to the cap (SISJURI offers Casos with a non-zero balance even without time, ATU:4797-4854).
- Both caps on one arrangement: the per-invoice cap first, then the overall cap on the result.
- Payors: the cut and the draw are arrangement amounts split by the Payor shares like any fees line (PE §3.6 step 6); SISJURI keeps per-Payor and per-office slices of the balance (`SSJR.FAT_SALDOLIMITE`, `FAT_LIMITE_MULTIPAYER`, `FAT_PERCENTUAL_RATEIO_FATURA`, OBJ:9753-9817, 10792-10828), which the Pre-load sums into one arrangement balance (§6; Divergence `invoice-cap-balance-per-payor`).
- Cancelling the Pre-bill reverses its ledger rows (SISJURI `pdatualiza_lanc_fatura`, ATU:7663-7708).
- **Per Caso in SISJURI.** SISJURI applies `VALORLIMITEFAT` to each Caso's own fees (`vliValorH` = the Caso's `reg.vlh`, OBJ:12882; compared with that Caso's `reg.valorlimitefat`, OBJ:12888-12907), not to the invoice. The platform applies the cap to the arrangement's Pre-bill. For an arrangement with one Matter they agree; for a migrated group of Casos they differ (Divergence `invoice-cap-per-caso`; §7 question 7).
- **Multi-payer draw.** SISJURI skips the draw when the Caso is under its cap, belongs to a cap group (`grupolimite < 0`) and the invoice is multi-payer (OBJ:12888): the balance is then only drawn by single-payer invoices. The platform draws on every Pre-bill and splits the draw by Payor share (Divergence `invoice-cap-multipayer-draw`; §7 question 7).

(*Open question 6:* keep the carry-forward, as SISJURI, or drop what exceeds the cap.)

### 3.6 Stored state

| Table (both migrations) | Rows | Columns (main) |
|---|---|---|
| `billing_arrangement` (new columns) | | `excess_frequency_months`, `allowance_kind` (value/hours), `allowance_value`, `allowance_hours`, `minimum_discount_percent`, `minimum_allowance_hours`, `overall_cap_currency`, `overall_cap_amount`, `overall_cap_opening_consumed` (SISJURI `SALDOINICIALHORA`, or typed), `cap_legacy_consumed` (SISJURI's invoiced consumption, written only by the cap Pre-load slice so neither overwrites the other), `caps_from_preload` (the remaining is *unknown*, never shown as the full cap, until `cap_legacy_consumed` is migrated), `invoice_cap_amount`, `cap_reserved` (running sum of the ledger, for the list and the check), `carried_balance`. As built (step 2): columns `excess_*`, `minimum_*`, `cap_*`, `carried_balance` |
| `billing_period` (new) | one per Excess Period or Minimum Period billed or started | arrangement, kind (excess / minimum), from and to months, state (*Open / OnPrebill / Billed*), Pre-bill id, billed amount, legacy key |
| `cap_ledger` (new) | one per Pre-bill of a capped arrangement, one per cancellation | arrangement, Pre-bill, kind (*reserve / release / carry / draw*), amount in cap currency, at, legacy key |

Every write happens in the unit's transaction (PE §3.4 step 9), under the arrangement's emission lock that the unit already holds (ADR-0047 §3), so two units never consume the same remaining. The arrangement's screen shows the remaining cap and the carried balance; the Arrangements list gains `capCurrency`, `capReserved` and `carriedBalance` as list fields (filter, sort, export); the remaining cap is computed (amount − opening − reserved), so it is exported, not filtered.

### 3.7 Billing Issues (new codes, `BA` §13)

| Code | When | Fix |
|---|---|---|
| `cap-exhausted` | Overall cap remaining ≤ 0 and `billing.billWhenCapExhausted` off | The arrangement's cap, or the setting |
| `excess-terms-incomplete` | Misto without excess frequency or allowance, or Valor mínimo without minimum or, when migrated, without its variant (§3.3) | The arrangement |
| `period-already-on-prebill` | An Excess or Minimum Period the batch would bill is on an open Pre-bill | That Pre-bill |

Each has its text in pt-BR, en and es, its "Onde corrigir" and help in the Billing Issues guide (ADR-0046: no unshipped behaviour).

### 3.8 Screens, API, permissions

The arrangement form already shows the fixed terms for fixed, mixed and minimum value (BA §4.1); it adds the excess and allowance fields (Misto), the % or hours variant (Valor mínimo, shown only when set by the Pre-load) and the caps with their remaining and carried balance (read-only), with field help in three languages. The Pre-bill page shows the new line kinds. API: the arrangement payload gains the fields; `GET /api/billing-arrangements/{id}/cap-ledger` (keyset, 50 a page) lists the ledger. Permissions: unchanged (`billing-arrangements.view/edit`), and **every amount needs `billing.view-amounts`**: without it the arrangement's payload leaves out the fixed base value, the allowance value, the cap amounts and the cap state (`amountsHidden: true`); a save keeps the arrangement's amounts whatever it sends; sorting or filtering the list by `capReserved` or `carriedBalance` answers 422 `field-not-permitted` (ADR-0036 §11); the CSV leaves out `fixed_base_value`, `excess_allowance_value`, `cap_*` amounts and `carried_balance`; the ledger answers 403.

## 4. Volumes and performance

**Expected volumes per Tenant** (assumptions until the pilot's Readiness Scan counts Misto, Valor mínimo and capped Casos in `RCR.PASTA` and their invoices):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| Arrangements with these methods or caps | 100 | 5,000 | 10,000 |
| `billing_period` | 1,200 a year | 60,000 a year (5,000 × 12) | 300,000 |
| `cap_ledger` | 1,000 a year | 50,000 a year (one per capped Pre-bill + cancellations) | 250,000 |
| `prebill_line` added | +1–2 lines per Pre-bill of these methods (allowance, complement, cap) | | negligible against PE §4 |

**Queries and indexes:** `billing_period (arrangement_id, kind, from_month)` unique (find the open and billed periods of an arrangement; ≤ 60 per arrangement in 5 years); `cap_ledger (arrangement_id, at, id)` for the ledger page and `(prebill_id)` for cancellation; the remaining cap is read from `billing_arrangement.cap_reserved` (no sum at emission); a nightly check recomputes `cap_reserved` and `carried_balance` from the ledger and raises an internal alert on a difference. Late-entry adjustments read the billed period by the unique index and its entries by the existing `prebill_line (prebill_id, …)`. No query scans all arrangements or all periods.

**Pagination:** ledger page keyset 50; periods are few per arrangement (shown whole, ≤ 60).

**Query budget:** `GET /api/billing-arrangements/{id}/cap-ledger` gets the key `billing-arrangements.cap-ledger` in `tests/budgets.json`: 3 queries (access scope, the arrangement's cap columns, one keyset page), asserted by a `[QueryBudget]` test. The arrangement read already has a budget; the new columns add none.

**Browser:** the arrangement screen holds one ledger page (50 rows, < 50 KB) and the periods (≤ 60 rows); nothing else is loaded for these methods.

**Pre-load consumption pass:** one grouped query per page of 500 capped Casos over `RCR.FATPASTA` joined to `RCR.FATURA` (by `CLIENTE`, `PASTA`, filtered on `CALCULARVLDISP = 'S'`), summing in Oracle and returning one row per Caso and currency; then one query per page for the carried-balance tables. Largest Tenant: 5,000 capped Casos × ≤ 200 invoices = 1,000,000 `FATPASTA` rows read by the legacy database through its `(CLIENTE, PASTA)` index, 10 round trips, ≤ 2 minutes; memory one page (500 rows, < 1 MB). Re-runs repeat it (the consumed amount is recomputed, not accumulated).

**Nightly recompute:** one grouped query over `cap_ledger` per keyset page of 1,000 arrangements (`GROUP BY arrangement_id`, index `(arrangement_id, at, id)`), compared with the stored columns; 250,000 ledger rows in 5 years, ≤ 10 pages, under 10 s; memory one page; writes only on a difference (an internal alert, never a silent fix).

**Memory per unit:** unchanged order (PE §4): one page of 2,000 entries; Excess and Minimum Periods add one accumulator each (≤ 60 per unit). Budgets of PE §4 hold (≤ 16 MB at 1,000 lines).

**Time and timeouts:** +2 indexed statements per unit for these methods (period upsert, ledger insert, arrangement update merged into the unit's existing arrangement update): within PE's ≤ 20 statements for ≤ 2,000 lines. Parity Run: +1 query per page of 500 invoices for `FATPASTA` excess and cap columns.

**Load on others:** none beyond the unit's transaction; the arrangement row is already locked by the unit.

**How it is tested:** `PrebillMath` unit tests and conformance vectors (`tests/conformance/prebill-math.json`) for every formula in §3.2–3.5 including the examples of §5; integration tests on PostgreSQL and Oracle for periods, ledger, cancellation and the exhausted cap; the Parity Run on the synthetic legacy Oracle with one Caso per variant; the performance suite case of PE §4 with 10% of arrangements Misto and 10% capped.

## 5. Acceptance Examples

1. **Misto, quarterly excess, value allowance** (BA §4.3): fixed 10.000,00 monthly; Q1 hours 33.000,00; allowance 30.000,00 → excess Pre-bill: hours 33.000,00, "Franquia do contrato – 01/2027 a 03/2027" −30.000,00, fees 3.000,00.
2. **Misto, hours allowance:** allowance 60 h a quarter; 66 h worth 33.000,00 (average 500,00) → excess 3.000,00.
3. **Misto, no excess:** Q2 hours 25.000,00, allowance 30.000,00 → Pre-bill 0,00 "Sem excedente no período"; the entries are billed.
4. **Valor mínimo, plain:** minimum 10.000,00; hours 8.000,00 → 10.000,00 with "Complemento ao valor mínimo" 2.000,00; hours 13.500,00 → 13.500,00.
5. **Valor mínimo, 10% discount (migrated):** hours 13.500,00 → 3.500,00 + 9.000,00 = 12.500,00 (BA §4.2).
6. **Overall cap:** cap 50.000,00, opening consumed 45.000,00, Pre-bill fees 8.000,00 → "Excedente do limite do contrato" −3.000,00, fees 5.000,00, reserved 5.000,00, remaining 0,00; next batch → `cap-exhausted`. Cancelling the Pre-bill → remaining 5.000,00 again.
7. **Per-invoice cap:** cap 10.000,00; January fees 14.000,00 → billed 10.000,00, carried 4.000,00; February fees 7.000,00 → billed 7.000,00 + "Saldo de faturas anteriores" 3.000,00 = 10.000,00, carried 1.000,00; March no time → 1.000,00, carried 0.
8. **Late entry, Misto:** Q1 billed with excess 3.000,00; an entry of 2.000,00 dated February recorded in April → next Pre-bill "Ajuste do excedente – 01/2027 a 03/2027" 2.000,00.

## 6. Pre-load

| Source (SISJURI) | Becomes | Notes |
|---|---|---|
| `RCR.PASTA` `PERCOBEXCEDENTE` | `excess_frequency_months` | Required for Misto (`excess-terms-incomplete` when null) |
| `TIPOCOBEXCE`, `VALORBASE` (`nvl(VALORATUALIZADO, VALORBASE)` of the mother, ATU:4205-4225), `LIMHORADESC` | Misto: allowance value = `VALORBASE` (one instalment, Data Issue `misto-allowance-one-instalment` when the excess frequency is longer, BA §8) or hours = `LIMHORADESC`; Valor mínimo: `minimum_discount_percent` = `LIMHORADESC` with `V`, `minimum_allowance_hours` with `H`; **`LIMHORADESC` null** → variant unset and Data Issue `minimum-without-terms` (§3.3), never a plain minimum | **Misto with `LIMHORADESC` null**: SISJURI skips its excess logic and bills the hours in full on top of the fixed fee (OBJ:12720; research Suspect 1) → migrated as Misto with no allowance (bills all hours as excess) and Data Issue `misto-without-allowance` |
| `EXCEDENTEFIXO` | Misto vs Valor mínimo (BA §8, Fee Type) | |
| `DATAREFINI`, `DATAREFFIM`, `PERCOBFIXO` (Valor mínimo) | the current open Minimum Period; earlier ones *billed* from `SSJR.FAT_CONDVENCIMENTOS` rows `SITUACAO = 'F'` that `CValorMinimo` wrote (OBJ:11662-11700) | |
| Misto: last excess invoiced | first open Excess Period = the month after the latest `RCR.FATURA.DATAREFFIMH` of a non-cancelled invoice with fees of the contract (`FIXO = 'N'`) | none → from `fixedReferenceStart` |
| `MOEDALIMITEHORA`, `VALORLIMITEHORA`, `SALDOINICIALHORA` | overall cap; opening consumed = `SALDOINICIALHORA` (step 2) and, in its own column `cap_legacy_consumed` (step 5), SISJURI's consumed at Pre-load time (the formula of `fn_retornavalfaturado`, OBJ:2812-3060, computed by the step from `RCR.FATURA`/`RCR.FATPASTA`: only invoices with `CALCULARVLDISP = 'S'`, OBJ:2866, 2892, minus cancelled ones, net of the discount, in the cap currency at each invoice's own rate) | `RCR.LIMITE`/`RCR.FNLIMITE` read from the reference environment (§3.4): the cut is a truncation to the remaining cap |
| `VALORLIMITEFAT` and the carried balance | invoice cap (stored from step 2; a Caso with only `VALORLIMITEFAT` keeps the hourly Fee Type, billed as in milestone 2, until step 5 bills caps and moves it to `HORA-LF`); `carried_balance` = SISJURI's `fat_saldobancohoras_moeda` (ATU:9136-9249) at Pre-load time, summed over Payors and offices | Clearing `VALORLIMITEFAT` in SISJURI erases the balance (ATU:9158-9159, 9221): a Caso with balance rows but no cap gets `invoice-cap-balance-orphaned` |
| `VALORLIMITEFIXO`, `VALORLIMITECASO` and their currency and opening balance | archived only | SISJURI never reads them in billing (`CAD/Forms/CasoF.pas:225-233`) |
| Cap fields on a Misto or Valor mínimo Caso | archived; Data Issue `cap-ignored-on-method` (raised by step 6) | SISJURI ignores them there (§3.4) |
| `LIMHORADESC` out of range (hours below zero; a Valor mínimo percentage outside 0-100) | the Misto allowance or the Valor mínimo variant left blank (incomplete), Data Issue `method-terms-invalid` with the legacy value (raised by step 2); a valid save of the arrangement resolves it | never read as a plain minimum or a zero allowance |
| A contract (`CONTRATO`) whose children inherit the mother's cap | one cap on the group's arrangement; Data Issue `cap-shared-by-group` with each Caso's SISJURI consumed amount | SISJURI computes consumption per child, so each child had its own full cap (research Suspect 9; §7 question 7) |
| LegalDesk 12 rule (002/004/007/008, only with `LD_BACKOFFICE = L`) | the same terms from `CAD_REGRA_FATURAMENTO` (BO1:4155-4180); opening consumed 0 | LegalDesk 12 never billed these types (§1) |

Every source table is already archived (BA §8; `SSJR.FAT_SALDOLIMITE`, `SSJR.FAT_LIMITE_MULTIPAYER`, `SSJR.FAT_PERCENTUAL_RATEIO_FATURA` join the archived list). Re-runs match periods and ledger rows by legacy key and write nothing when nothing changed.

**Preferences the Readiness Scan must read** (keys of `SSJR.CAD_PREFERENCIA`; values at the first pilot (reference environment: `migration-reports/settings-20261201-193954.txt`, `migration-reports/structure-20261201-194010.txt`, aggregates and code only, read by the coordinator 2026-12-01), all global with no Client exceptions):

| Key | Read at | Pilot | Effect here |
|---|---|---|---|
| `DIVISAOCASOSMISTO` | OBJ:12614 | `N` | Misto fixed fee not split by hours; `misto-fixed-split` does not arise. A Tenant with `S` (or Client exceptions) gets the Divergence |
| `EMIPREFATLIMTOTALEXCEDIDO` | OBJ:6959, 7437 | `S` | Pre-load sets `billing.billWhenCapExhausted` on: exhausted-cap Matters still get a Pre-bill at 0,00 that bills their entries |
| `PERIODO_TS_FIXO` | OBJ:8127-8138 | `N` | No period restriction on time for fixed Casos; nothing to map |
| `GERARPRETSZERADO` | OBJ:9228 | `S` | Zero Pre-bills are kept: supports question 2 (a) |
| `VINCTSFATFIXO` | OBJ:7628, 7052-7150 | `N` | Already mapped by PE (`billing.fixedFeeConsumesTime` off); Misto's fixed part never takes time anyway |
| `CALCVLTSPREFAT` | OBJ:6909 | `S` | Entries valued at Pre-bill time, as the platform does; nothing to map |

**Parity Run (PE §7) gains these units in scope**, removing their `out-of-scope` reasons:

| Compared | SISJURI | Ours |
|---|---|---|
| Misto excess per Caso | `FATPASTA.VALORCONTRATO` (the spread excess, OBJ:9413-9416, 12965) | the section's fees |
| Valor mínimo billed | `FATPASTA.VALORCONTRATO` | the section's fees |
| Overall cap cut | `FATPASTA.DESCONTO` (`descontoexcedido`, OBJ:9415) | the cap line |
| Invoice cap | `FATPASTA.SALDOFATPROXFAT`, `FATSALDOANT` (OBJ:10781-10790) | cut and draw lines |

New explained outcomes: `misto-average-rounding` (SISJURI rounds the average hourly value before multiplying, OBJ:12745), `invoice-cap-currency` (SISJURI compares fees in the Caso currency with the raw cap, OBJ:12897, research Suspect 6), `cap-gross-up` (Delphi and PL/SQL measure consumption gross and net, `EmissaoPreFaturaFA.pas:257` vs OBJ:8652, Suspect 8). Units whose period SISJURI chose differently from the platform's Excess Period are compared on SISJURI's window (the run replays the legacy window), so the arithmetic is tested; the period rule itself is the divergence `misto-excess-period`.

### 6.1 Cap Pre-load as built (step 6b+c, 2026-12-02)

Step `billing.arrangements`, after the SISJURI groups and instalments (`BillingArrangementsPreload.SisjuriCaps.cs`), on every Caso with an overall cap, a per-invoice cap or a balance row:
- **Consumed** (`cap_legacy_consumed`): SISJURI's `RCR.FN_RETORNAVALFATURADO` as the cap calls it (`vpcBruto = 'N'`, OBJ:12553, 8652; OBJ:2812-3060), recomputed by the step: Σ over `RCR.FATPASTA` ⨝ `RCR.FATURA` with `CALCULARVLDISP = 'S'` and not cancelled of `round(VALORH_FATURADO, 2) − round(DESCONTO2, 2) − VALOR_GROSSUP_H` (emitted less cancelled, each net of gross-up, OBJ:2904), in the cap currency at the invoice's own rate (`SSJR.FAT_FN_INDICE_FATURA_CONV`, OBJ:2659: `SSJR.FAT_CAMBIOFATURA` ⨝ `RCR.TABCONV` of type `D`, direct or inverted), else the general table (`RCR.INDICE_CONV2(cap, currency, trunc(DATA_EMI))`, OBJ:2850-2852). With neither: left out, warning `cap-consumed-rate-missing`. The arrangement's value is the sum over the capped Casos whose fees it bills now; two or more: warning `cap-shared-by-group` (§7 question 7, option a).
- **Carried balance:** SISJURI's `SSJR.FAT_SALDOBANCOHORAS_MOEDA` (ATU:9136-9249) recomputed: Σ `SALDOFATPROXFAT − FATSALDOANT` over the Caso's `FATPASTA` rows with a balance, outside a multi-payer limit group (the `NOT EXISTS` on `SSJR.FAT_LIMITE_MULTIPAYER`, ATU:9163-9169), less the cancelled ones without a write-off (`WO = 0`) outside one, less the cancelled ones whose write-off was cancelled (`RCR.WO.WOCSITUACAO = 'C'`, ATU:9182-9211), each at `SSJR.FAT_FN_INDICE(cap, currency, DATA_EMI)`; less what multi-payer invoices used (situation not N, valid) at `FAT_FN_INDICE` of the row's own `DATA_ATUAL`, a stored date, so a re-run converts the same amount. The general rate is read, not called: `RCR.INDICE_CONV2` and `SSJR.FAT_FN_INDICE` (bodies read in the reference environment's structure print, 2026-12-02: read-only, the same rule) take 1 in the same currency, else `RCR.TABVAL_D.VALOR` of the `RCR.TABCONV` pair (`CODIGO` = cap, `CODIGO2` = the other currency, type `D`) dated the **previous day** (`TRUNC(date) − 1`), else 1 / the reverse pair's; the step reads `TABVAL_D` with exactly that rule in one query per 100 needs, so the customer's functions are never executed and no EXECUTE grant is needed. With no rate, the row raises `cap-consumed-rate-missing`. One `Carry` ledger row per Caso, legacy key `ssjr.fat_saldolimite:<client>/<pasta>`; a re-run that finds another balance adds the difference as `…#2`, `…#3` (the ledger is append-only); unchanged, nothing is written. A balance on a Caso without a per-invoice cap is not brought: warning `invoice-cap-balance-orphaned` (SISJURI stops using it once `VALORLIMITEFAT` is cleared, ATU:9158-9159).
- **Volumes and performance:** capped Casos are a few thousand at most (`RCR.PASTA` filtered on the cap columns, one stream in pages of 500); per page one query for their invoice rows by (`CLIENTE`, `PASTA`) IN 500 pairs (SISJURI's own `FATPASTA` access path), one for the foreign invoices' rates by (`ORGNCODIG`, `FATURA`) IN 500, one for the multi-payer rows; on the platform the Matters by legacy key and their fees coverage, 500 at a time. Memory: one page of Casos and their invoice rows (a capped Caso has tens to a few hundred invoices: ≤ 10 MB a page) plus one decimal per arrangement touched. Writes: one save per 500 arrangements. Tested by the SISJURI Pre-load test on `05-rcr-caps-synthetic.sql` (gross-up; same currency, the invoice's own rate, the general table's previous-day rate (with a decoy on the issue day), its reverse pair and no rate at all; cancelled and not-counted invoices; cancellations with and without a write-off and with a cancelled one; an invoice of a multi-payer limit group and a multi-payer use; an orphaned balance; a re-run that writes nothing).

## 7. Open questions (researched; options and recommendation)

1. **Misto presentation** (*owner*). (a) Hours at value plus a negative "Franquia" line, fees = excess (recommended: the Client sees what was worked and what the fixed fee covered; the arithmetic is visible); (b) hours at value and a single "Excedente" total, SISJURI's print; (c) only the excess line. Recommendation (a).
2. **Misto with no excess** (*owner*). (a) Zero Pre-bill that bills the entries (recommended: SISJURI keeps it; the entries never come back); (b) no Pre-bill and the entries marked billed by the allowance silently; (c) entries stay Unbilled and roll into the next period (changes the period rule). Recommendation (a), confirmed by the pilot's `GERARPRETSZERADO = S` (SISJURI keeps zero pre-bills there).
3. **Late entries in a billed Excess Period** (*owner*). (a) Adjustment line as decided for Valor mínimo (recommended, consistent); (b) bill them in full with the next period (SISJURI-like when the operator's window covers them). Recommendation (a).
4. **When the overall cap is consumed** (*owner*). (a) Reserved at Pre-bill, released on cancel, invoiced in M5 (recommended: two open Pre-bills can't both bill the last 5.000,00); (b) only at Invoice, as SISJURI (open Pre-bills can overrun, SISJURI then blocks at invoice with `-20021`, OBJ:10181-10194). Recommendation (a).
5. **Caps on Misto and Valor mínimo** (*Domain Expert*). SISJURI ignores them. (a) Keep ignoring, Data Issue at Pre-load (recommended: parity); (b) apply them. Recommendation (a).
6. **Per-invoice cap carry-forward** (*owner*). (a) Carry forward, as SISJURI (recommended: parity; nothing worked is lost); (b) drop the excess. Recommendation (a).
7. **A contract group with a cap** (*owner*). (a) One cap for the group's arrangement, consumption of all members, Data Issue listing SISJURI's per-Caso amounts (recommended: what the contract says; SISJURI's per-child full cap is a defect); (b) a cap per Matter, as SISJURI computed. Recommendation (a). **The per-invoice cap has the same shape:** SISJURI caps each Caso's fees, not the invoice (OBJ:12882-12907), and skips the draw on multi-payer invoices of a cap group (OBJ:12888). Options: (a) one cap per arrangement's Pre-bill, drawn on every Pre-bill and split by Payor share, with Divergences `invoice-cap-per-caso` and `invoice-cap-multipayer-draw` (recommended: one rule a Client can read on the invoice; the multi-payer skip leaves a balance only single-payer invoices can bill, which looks unintended); (b) a cap per Matter inside the Pre-bill and SISJURI's multi-payer skip (exact parity, per-Matter cap terms on the coverage); (c) (a) for new arrangements and (b) for migrated groups (two rules to maintain). Recommendation (a); the Readiness Scan counts migrated groups with `VALORLIMITEFAT` on more than one Caso and multi-payer Casos with a balance, so the owner decides on numbers.
8. **Valor mínimo % discount above the minimum** (*Domain Expert*). SISJURI's formula discounts the minimum even when hours exceed it. (a) Keep for migrated arrangements, labelled (recommended: parity, already in BA §4.2); (b) apply only when hours fall short. Recommendation (a), confirm with the Domain Expert that firms rely on it.
9. **Misto without allowance** (`LIMHORADESC` null, *Domain Expert*). (a) Bill all hours as excess plus the fixed fee, as SISJURI does, with a Data Issue (recommended: parity); (b) treat `VALORBASE` as the allowance. Recommendation (a).
10. **Exhausted-cap threshold** (*owner*). SISJURI treats remaining ≤ 1 currency unit as exhausted. (a) 0,00 (recommended); (b) 1,00 as SISJURI. Recommendation (a), a Divergence. Low stakes at the first pilot: with `EMIPREFATLIMTOTALEXCEDIDO = S` the Matter is billed either way, and the cut (`FNLIMITE 'i'`) takes the fees to the remaining, so only a remaining under 1,00 is billed differently.
11. ~~`rcr.Limite` / `FNLIMITE`~~ **Closed 2026-12-01:** bodies read from the reference environment (§3.4). The cap line is a truncation to the remaining cap, as specified; `FNLIMITE` returns NULL for flags other than `'i'`/`'s'`, a branch no caller in the repository reaches.

## 8. Delivery plan (PR-sized)

1. **This Spec** (`internal`): glossary entries, BA cross-references, Divergences listed.
2. **Terms storage** (`feature`): new arrangement columns, `billing_period`, `cap_ledger` (both migrations), form fields and field help, list fields, guide sections.
3. **Valor mínimo emission** (`feature`): periods, three variants, the adjustment line; examples 4-5; removes its `billing-method-not-available` case (built 2026-12-02). 3b: the late-entry adjustment (built 2026-12-02).
4. **Misto emission** (`feature`): Excess Periods, both allowances, allowance line, zero Pre-bill, late adjustment, spread; examples 1-3, 8.
5. **Caps** (`feature`): ledger, overall and per-invoice caps, `cap-exhausted`, cancel release, nightly recompute; the cap Pre-load (`cap_legacy_consumed` from SISJURI's invoices, the carried balance as a `Carry` ledger row with its legacy key) and the switch of `VALORLIMITEFAT`-only Casos from `HORA` to `HORA-LF`; examples 6-7.
6. **Pre-load and parity** (`feature`): the remaining §6 mappings and Data Issues (`misto-without-allowance`, `misto-allowance-one-instalment`, `minimum-without-terms`, `cap-ignored-on-method`, `cap-shared-by-group`, `invoice-cap-balance-orphaned`), preferences, Parity Run outcomes; synthetic RCR fixtures for each variant.
