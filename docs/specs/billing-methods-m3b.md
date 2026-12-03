# Spec: Monetary correction and currency conversion in Pre-bill emission (milestone 3, second part); success fees deferred

**Status:** Proposed 2026-12-02 for milestone 3 of the billing baseline ("all known types … success fee, monetary correction, currency conversion + their migration (contracts, instalments, indices, exchange rate history) + parity per type", target 18–20 Dec 2026). Research only: no code until the open questions (§7) marked *owner* are answered.

**Owner decisions of 2026-12-02:**

- **Success fees are out of M3b.** They will come automatically from the Lawsuit/Counselling module (Assuntos Jurídicos) later. Their research is kept in §9 for that Spec. The Pre-load already archives the legacy success-fee tables (#229).
- **Domain Expert answers, given by the product owner, recorded as decided:**
  - a correction periodicity under 12 months is warned and never blocked (§3.3.1);
  - the rate is the closing PTAX sell rate (§3.4, §3.5);
  - IGP-M "with interest" counts interest until the day the invoice is generated, as SISJURI does (§3.3).
- **Exchange rate at issue:** the date the rate is taken from is the Pre-bill date or the issue date (`docs/specs/prebill-review.md` §3.10). Extends `docs/specs/prebill-emission.md` ("PE") and `docs/specs/billing-methods-m3.md` ("M3"), which leave these three out (PE §1, M3 §1). Decisions already taken: Exchange Rates stored as `numeric(18,10)` and a missing one is a Billing Issue (owner decision 37, 2026-11-30); the leftover cent goes to the largest part after conversion (decision 35); fixed amounts are corrected automatically, with no operator option (ADR-0047 §13c, `docs/specs/prebill-batches.md` ("PB") §3.6, 2026-11-29). Follows ADR-0045 (Billing Arrangements, coverage, Billing Issues), ADR-0047, ADR-0055 (snapshot, one money function), ADR-0026 (portable data), ADR-0028/0029/0030 (Data Issues, Legacy Archive), ADR-0031 (cross-module keys), ADR-0032 (reference data in every Tenant schema), ADR-0046 (guides), ADR-0048. Wording follows `GLOSSARY.md` and `docs/terminology.md`; legacy evidence is cited as `file:line` (ADR-0014).

Abbreviations: `S11` = `/mnt/e/Projetos/sisjuriv11`; `OBJ` = `S11/BCSFaturamento/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql`; `ATU` = `S11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql`; `CAD` = `S11/BCSCadastro`; `FAT` = `S11/BCSFaturamento`; `CADOBJ` = `CAD/Scripts/Atualizacao/02 - Objetos BCSCadastro Versao Atual.sql`; `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`; `BO1` = `LD/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql`; `LD01` = `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`; `SYNC` = `LD/Banco de dados/Oracle/Atualização LegalDesk 05 - Sync com Sisjuri.sql`; `STRX` = `structure-20261202-103136.txt` and `SET` = `settings-20261202-103211.txt`, the reference environment's prints of 2026-12-02 (DDL, code and aggregate settings only, no rows; read by the coordinator, who passed the excerpts; not committed); `STR` = the legacy structure print of 2026-11-30 (`make legacy-structure`, code and DDL only, not committed; `docs/legacy/billing-open-points-research.md` ("research") §b cites it); "research §b" = that file's section b, whose formulas this Spec adopts.

## 1. Status and scope

**In:**
- **Monetary correction** of fixed amounts (fixed-fee instalments, Misto's fixed fee and value allowance, the Valor mínimo) by a Correction Index or by an exchange-rate table, computed by emission; the index tables, their import and their migration.
- **Currency conversion** wherever a Pre-bill meets another currency: Rate Table currency, fixed-fee currency, cap currency, Payor currency override; the Exchange Rates, their import, the rate frozen on the Pre-bill, and the migration of the exchange rate history.
- The **Indicators** platform module that holds currencies, Exchange Rates and Correction Indexes; volumes and performance; Billing Issues; Data Issues; Parity Run outcomes.

**Out:** **success fees** (deferred to Assuntos Jurídicos, §9; the legacy tables are archived by the Pre-load); court release orders ("alvarás", SISJURI's `SSJR.FAT_ALVARA*` pass-through module, `FAT/DMs/AlvarasDM.pas:176-182`; archived only, their own Spec if a pilot uses them, §7 question 11); fee-shifting awards ("honorários de sucumbência", which the losing party pays the lawyer, Law 8.906/1994 art. 23, not billed to the Client); expenses and flat-fee services and their conversion dates (`DTCONVDESP`, `DTCONVTABELADO`: their own Specs, which reuse §3.4); late-payment interest and correction of receivables (milestone 7; Civil Code art. 389); the Pre-bill review's "refresh rates" action (review Spec); taxes and gross-up (Regulation Reference).

**What LegalDesk 12 contributes: nothing to copy.** Its BackOffice records success-fee conditions (`LDESK.CAD_CASO_CONDICAOEXITO`, BO1:389-415, fed from SISJURI by `SSJR.LDESK_SYNC_TASIUD_CONDEXITO`, SYNC:1462-1500) and fixed-fee correction terms (`CAD_REGRA_FATURAMENTO.TIPO_CORRECAO_FX`, `PERIODIC_CORRECAO_FX`, `ID_INDICE_CORR_FX`, BO1:4174-4176) but bills neither: its engine bills hourly rules only (`LD/.ia/BackOffice/12-decisoes.md:7`; M3 §1). Its exchange tables (`CAD_TABELACONVERSAO`, `CAD_VALORCOTACAO`, LD01:25351, 25393) are SISJURI's synced copy where SISJURI is the back-office. Its indices (`CAD_INDICE`, `CAD_INDICE_VALOR`) serve the legal side. So the behaviour below is SISJURI's, and a LegalDesk 12 BackOffice Tenant (`LD_BACKOFFICE = L`) brings terms, rates and index values, no billing history.

**In plain words.** *Correction:* a fixed fee agreed in January 2026 "corrected yearly by the IPCA" is billed in 2027 at the corrected amount. The platform computes that amount itself from the index values it imports from the Central Bank, and shows how. *Conversion:* hours priced in dollars on a contract billed in reais are converted at the PTAX rate of the day before the Pre-bill. That rate is written on the Pre-bill, so the Invoice uses the same one.

## 2. Terms

Proposed glossary entries, added to `GLOSSARY.md` with this Spec:

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Correction Index | Índice de correção | Adjustment index | Índice de reajuste | A published series (IPCA, IGP-M…) or one a **Tenant** keeps, with a value per month, by which fixed amounts are corrected; never an **Exchange Rate** |
| Monetary Correction | Correção monetária | Inflation adjustment | Reajuste por inflación | Updating a fixed amount from its base date by a **Correction Index**, or by an **Exchange Rate** table, at its correction periodicity |

Existing term used as is: **Exchange Rate**. Its glossary entry is widened. It converts between any two **Billing Currencies**, not only to the **Functional Currency**, because a USD Rate Table can price hours on a EUR arrangement. Its _Avoid_ list gains "cotação" outside UI text.

Screen words (not domain terms): "Câmbio da pré-fatura" (the rates frozen on a Pre-bill), "Valor corrigido" (a line's corrected amount), "Memória da correção" (its trace).

## 3. Behaviour

### 3.1 Success fees: deferred

Out of this Spec (owner decision 2026-12-02): §9.

### 3.2 Fixed amounts: the order of operations

Every fixed amount a unit bills (a Fixed-fee Instalment, Misto's fixed fee and value Allowance, the Valor mínimo) goes through the same three steps, each rounded once with `Money.Round`: **(1) correct** it in its own currency from its base date to the target month of the period billed (§3.3); **(2) convert** it to the Pre-bill currency at the rate frozen on the Pre-bill (§3.4); **(3) compute** with it in `PrebillMath` (PE §3.6, M3 §3.2-3.5). SISJURI does the same in that order: the correction is stored first in `VALORATUALIZADO` (in the condition currency), and emission multiplies it by the exchange rate (`vl_atualizado × indicecond`, OBJ:12813; `ROUND(indice × valorbase, 2)`, OBJ:12764).

### 3.3 Monetary correction of fixed amounts

**SISJURI behaviour (settled from code).**

- **Terms** on the Caso (`RCR.PASTA`): `TIPOCORRECAO` (`N` none, `I` index, `T` conversion table), `INDICECONV` (index code of `RCR.TABIND`), `TABELACONV` (a `RCR.TABCONV`), `PERCORRECAO` (the correction periodicity **in months**, not a percentage), `DATA_BASE`, `VALORBASE`, and the stored result `VALORATUALIZADO` / `DATAATUALIZACAO` (research §b; `docs/legacy/billing-open-points-research.md`, "How index correction works").
- **Index formula** (`SSJR.FAT_CORRECAOINDICE`, body read from the reference environment's structure print, STR:2-158): for each month *m* from the month after the base month up to the target month, the running factor is multiplied by (1 + *r*(*m*−1)/100), *r* the index value of the **previous** month (STR:27-38, 141); the amount only changes in **anniversary months** (base month + *n* × `PERCORRECAO`), where the running factor is captured (STR:134-137); result = base × last captured factor (STR:146), unrounded; every caller rounds to 2 decimals (ATU:11112, 11116; `CAD/Frames/CasoVencCondCobFA.pas:562`; `FAT/Units/uFaturamento.pas:592`). Days are ignored (months compared as `yyyy-mm`); negative rates reduce the amount (the zero floor is commented out, STR:60-62); **a missing month counts as 0 %** (STR:45-57); `SELIC` and `TJ` are recognised by their code as accumulated series (STR:64-132).
- **Conversion-table formula** (`SSJR.FAT_CORRECAOTABCONV`, STR:160-219): base × *v*(target − 1 day) / *v*(base − 1 day) from a **daily** `RCR.TABVAL_D` table, exact days, no periodicity; only when the target is today or earlier; a missing day leaves the base unchanged; a negative result returns the base.
- **Where it runs — three places, none automatic:**
  1. *Registration* of an instalment (`CAD/Frames/CasoVencCondCobFA.pas:547-600`): the screen computes the corrected value of the selected instalment to its **reference period end** (`DATAFINAL`, :587) and the User may store it in `VALORATUALIZADO` (:540-543).
  2. *Invoice of a fixed instalment* (`FAT/Units/uFaturamento.pas:578-650`): when `TIPOCORRECAO` is `I` or `T` and the invoice is fixed, not additional and not a success fee (:578-582), SISJURI recomputes to the **hours reference end** (`DATAREFFIMH`, :615) and, if it differs, **asks** "O valor da parcela não está atualizado. Deseja fazer a correção?" (:620); *Yes* writes `VALORATUALIZADO` and `DATAATUALIZACAO = trunc(sysdate)` (:631-636); an error only shows a message and the invoice goes out uncorrected (:648-650).
  3. *Pre-bill of a Misto or Valor mínimo Caso* (OBJ:8540-8583, procedure called with `vpcCorrigeValorBase`): only when the operator ticks "Corrigir Valor Base" (`FAT/Frames/EmissaoPreFaturaFA.pas:698-701`), `SSJR.FAT_CORRECAOCASOMISTO` (ATU:11066-11122) corrects `PASTA.VALORBASE` to the latest reference end of the Caso's pending instalments (`MAX(datafinal)` of `SITUACAO = 'N'`, ATU:11089-11094), else the batch's hours end date (ATU:11099-11103), and writes `PASTA.VALORATUALIZADO` when the result is above zero (OBJ:8574-8583; any error gives 0, which is ignored, OBJ:8568-8571).
- **What is billed:** the stored value. Instalments: `decode(vl_atualizado, 0, valor_base, nvl(vl_atualizado, valor_base))` (OBJ:11372, 12624-12625; OBJ:345 for the print queue). Misto and Valor mínimo: `nvl(VALORATUALIZADO, VALORBASE)` through `RCR.VW_PASTAS_PREFAT_FAT` (ATU:4168, 4192, 4216, 4240).
- **The `indice` of the Misto and Valor mínimo formulas is an exchange rate, not a correction.** `billing-methods-m3.md` §3.2-3.3 read OBJ:12764's `ROUND(indice × valorbase, 2)` as "the correction index". The cursor that feeds it defines `indice` as `fat_fn_indicemult(b.moeda, nvl(b.moedacond, b.moeda), fat_fn_indice_faturamento(…, 'C', trunc(sysdate), …))` (OBJ:12538-12539): the **conversion from the fixed-fee currency (`MOEDACOND`) to the Caso currency**. The correction is already inside `valorbase` (= `nvl(VALORATUALIZADO, VALORBASE)`). This Spec corrects that reading (§8 step 1 edits `billing-methods-m3.md`); nothing built changes, since the code treats a fixed-fee currency other than the arrangement's as `missing-exchange-rate`, which §3.4 now converts.

**Platform behaviour** (ADR-0047 §13c, `docs/specs/prebill-batches.md` §3.6, both decided 2026-11-29: correction is automatic, never typed, never an operator option).

- **Terms** (already stored on the arrangement, `BA` §4.1; `fixed_correction` *None / Index / ConversionTable*, `fixed_correction_index`, `fixed_correction_periodicity_months`, `fixed_base_date`): `fixed_correction_index` becomes a foreign key to a **Correction Index** (§3.5); for *ConversionTable* the arrangement names the **Exchange Rate pair** whose ratio corrects the amount (`fixed_correction_rate_from`, `fixed_correction_rate_to`; SISJURI `TABELACONV` → its `TABCONV` `CODIGO2`/`CODIGO`), since the ratio of a pair is the inverse of its reverse's.
- **One pure function** `Correction.Apply(base, baseMonth, targetMonth, periodicityMonths, values) → (corrected, factor, monthsUsed)` in `Billing.Domain`, decimal only, reproducing `FAT_CORRECAOINDICE` exactly (previous month's value, compounding, anniversaries, negative rates allowed, no rounding inside), plus the index kinds of §3.5 instead of hard-coded codes; `Money.Round` once on the result. `Correction.ApplyRate(base, rateAtBase, rateAtTarget)` for the conversion-table kind. Conformance vectors in `tests/conformance/correction.json` (examples 1-4 of §5 and research §b examples 1-2).
- **Target month** of each fixed amount: an instalment's **reference period end** (SISJURI's registration rule, `CasoVencCondCobFA.pas:587`; the invoice path's `DATAREFFIMH` is the same month for monthly instalments); a Minimum Period's last month; for Misto, each instalment's reference end for the fixed part and the Excess Period's last month for an allowance given as a value. Base month = `fixed_base_date`'s month.
- **Periodicity** null or 0: never corrected (STR, item 4). A periodicity under 12 months is allowed but warned (§3.3.1).
- **An index "with interest"** (SISJURI `RCR.FN_IGPM` with `pJuros = 'S'`: 1 % simple interest per whole month on top of the index, STRX): *decided 2026-12-02 (Domain Expert answer, option (a))*: the interest months count **until the day the invoice is generated**, as SISJURI computes it to `today`. No fixed-fee correction term of SISJURI uses it; it is recorded here for whichever correction term asks for interest (the deferred success-fee closed value, §9).
- **In emission** (PE §3.4 step 5, `billing-methods-m3.md` §3.2-3.3): every fixed amount is computed when the unit runs: `amount = Money.Round(Correction.Apply(base, …))` in the fixed-fee currency, **then** converted (§3.4) when the currencies differ; the instalment's own base value is the base (it can differ from the arrangement's when typed). The line keeps the trace (JSON `correction`: kind, index code, base, base month, target month, periodicity, the months used with their values, factor `numeric(18,10)`, corrected); the arrangement's and the instalment's base values are never overwritten. `fixed_fee_instalment.corrected_value` becomes what the last Pre-bill billed (written by the unit, cleared when it is cancelled), so the instalment list shows it.
- **Correction None**: unchanged from PE (the instalment's stored corrected value above zero, else its base): a migrated instalment SISJURI's User corrected by hand keeps its value.
- **Missing value** of a month the correction needs → Billing Issue `missing-correction-index` naming the index and months (BA §13); SISJURI's silent 0 % is Intentional Divergence `correction-missing-month`. Conversion-table kind with no rate → `missing-exchange-rate` (SISJURI: base unchanged, divergence `correction-table-missing-day`).
- **The latest month.** An instalment for 11/2026 corrected at an anniversary in 11/2026 needs the October value, published by IBGE/FGV in early-to-mid November; a batch run on 1 December has it. A batch run before the value exists raises `missing-correction-index` and the operator re-processes when it is loaded (no estimate, no "use last month").
- `billing-method-not-available` is **removed**: every method and option is computed after this Spec (§8 step 5).

#### 3.3.1 The legal rule on periodicity

Law 10.192/2001 art. 2 (https://www.planalto.gov.br/ccivil_03/leis/leis_2001/l10192.htm, current): correction or readjustment by price indices is admitted in contracts lasting one year or more (caput), and "É nula de pleno direito qualquer estipulação de reajuste ou correção monetária de periodicidade inferior a um ano" (§1). SISJURI accepts any `PERCORRECAO` (the research's own example uses 3). The platform does not refuse (the contract's validity is the firm's call, contracts under foreign law exist), but the arrangement form shows a warning with the citation when the periodicity is 1-11 months, and the Pre-load raises Data Issue `correction-periodicity-under-a-year`. *Decided 2026-12-02 (Domain Expert answer, option (a)):* warn on the form and raise a Data Issue, never block. Civil Code art. 389 sole paragraph as amended by Law 14.905/2024 (IPCA when no index was agreed, https://www.planalto.gov.br/ccivil_03/_ato2023-2026/2024/lei/l14905.htm) applies to late payment of an obligation, i.e. receivables (milestone 7), not to the fixed fee's agreed readjustment; it is cited in the Rule Note so Users don't confuse the two.

### 3.4 Currency conversion (Exchange Rates)

**SISJURI behaviour** (research §b "Conversion: settled from the dumped functions", STR:442-832):

- A rate in `RCR.TABVAL_D` of a daily `RCR.TABCONV` (`CODIGO` = A, `CODIGO2` = B, `TIPO = 'D'`) with value *v* means **1 B = v A**; converters are called as (target, source) and multiply the source amount.
- **Day:** exactly `TRUNC(date) − 1`, the previous calendar day, no look-back (STR:463, 547, 781): a Monday invoice needs a Sunday row.
- **Direction:** the direct pair, else 1 / the inverse pair; a missing or zero rate raises -20001/-20007, or returns −1/−2 "as rates" in some callers (STR:506-520, 814-828).
- **Which date per item** (`SSJR.FAT_FN_INDICE_FATURAMENTO`, STR:639-715): on a Pre-bill, fees and fixed fees at the office's issue date (`FAT_FN_DATAEMICANCFATURA(office, 'E', 'P')`); expenses at their own date when `DTCONVDESP = 'D'`; on the Invoice, the rate frozen on the print queue.
- **Time:** each Caso's hours are converted from the Rate Table currency (`moeda_tabh`) to the Caso currency, `fat_fn_indice_d(moeda, moeda_tabh, dataemi) × valor` (OBJ:12594, 12602); on the entry, `indice_prefatura` (OBJ:8090); rounding by group `Round(sum(valor_advg) × indice, 2)` (ATU:2243-2254), which PrebillMath already does with the line's factor (PE §3.6 step 1).
- **Fixed fees:** instalments `vl_atualizado × indicecond`, `indicecond` = `MOEDACONDICAO` → Caso currency (OBJ:12623-12628, summed unrounded per Caso at OBJ:12813; stored per invoice in `RCR.CONDICOESCASOSFATURA.INDICECOND`, OBJ:11368-11378); Misto allowance and Valor mínimo `ROUND(indice × valorbase, 2)` (OBJ:12764, 12778-12780).
- **Caps:** the per-invoice cap and the carried balance converted from `MOEDALIMITEHORA` to the Caso currency (OBJ:12543-12551); the overall cap's consumption in the cap currency at each invoice's own rate (`billing-methods-m3.md` §6.1).
- **Frozen rate:** `SSJR.FAT_CAMBIOFATURA` (one row per invoice and conversion table, OBJ:11507) and `FAT_CAMBIOMINUTA` (OBJ:12414).

**Platform behaviour** (owner decisions 35 and 37 of 2026-11-30; research §b "Our single Exchange Rate rule"):

- **Exchange Rates** (glossary) live in the new platform module **Indicators** (§3.5), read only through `IExchangeRates.RateFor(from, to, referenceDate)` (`Indicators.Contracts`): returns the rate ("1 *from* = rate *to*", `numeric(18,10)`), its date, source (PTAX, Tenant, Legacy), bulletin and whether a look-back applied, or *missing*. One direction is stored per pair; the inverse is `1 / rate` in decimal at full precision (never stored, so SISJURI's inverse loss cannot happen).
- **Rate date:** the **day before the reference date**, as both legacy systems (the pilot's LegalDesk 12 `COTACAO = DA`, SET). SISJURI's Pre-bill issue date is `SSJR.FAT_FN_DATAEMICANCFATURA(office, 'E', 'P')` (STRX). It is today when `UTILFECHAMENTOFAT = 'N'`. Otherwise it is the last day of the oldest open closing month (`SSJR.CAD_FECHAMENTO`, module `FATURAMENTO_EMI`) when that month is earlier than the current one, unless the office already issued a later Pre-bill. So a firm billing November in December got November's last-day rate. This is §7 question 8; the reference date of a Pre-bill is the date its unit runs (the Tenant's time zone; §7 question 8), for fees, fixed fees, minimums, allowances and caps alike (SISJURI's Pre-bill issue date). Expenses and flat-fee services wait for their records (out of scope).
- **Look-back** (*§7 question 7, owner*): when the day before has no rate (weekend, holiday; PTAX publishes on business days only), the latest rate of the 5 preceding **Business Days** of the Tenant calendar (`IBusinessDays`), with the trace saying so; none → `missing-exchange-rate`. SISJURI needs a row for that exact day: Intentional Divergence `exchange-rate-lookback`.
- **Frozen on the Pre-bill**: `prebill_exchange_rate` (one row per pair used: from, to, rate, rate date, source, bulletin, look-back); every converted line carries its `factor` (already a PE column) and a reference to that row. The Invoice (M5) copies them (as `FAT_CAMBIOFATURA`). A Pre-bill review "refresh rates" action is the review Spec's. *Amended 2026-12-02:* the frozen rate is **provisional**. At Draft Invoice or Invoice issue (M5), the issuer may update it to the date the arrangement's "Data do câmbio" names (the Pre-bill date or the issue date; any later adjustment belongs to Receivables, M7), on by default from a Pre-bill and off from an approved Draft Invoice, with `PrebillMath` recomputing everything: `docs/specs/prebill-review.md` §3.10 (ADR-0057 §9).
- **Where conversion happens** (PrebillMath input, PE §3.6):
  - *Time:* each line's `factor` = rate (Rate Table currency → Pre-bill currency); the rounding group already includes rate currency and factor, so `Money.Round(Σ values × factor)` per group, as SISJURI.
  - *Fixed instalments:* `Money.Round(corrected × factor)` per instalment line (SISJURI sums unrounded per Caso, OBJ:12813: Intentional Divergence `conversion-instalment-cent`, ≤ 0,01 per instalment).
  - *Valor mínimo, Misto allowance:* `M = Money.Round(rate × corrected base)`, as SISJURI's `ROUND(indice × valorbase, 2)` (OBJ:12764) with *i* = the rate.
  - *Caps:* the remaining overall cap and the per-invoice cap are converted to the Pre-bill currency at the frozen rate; what a Pre-bill reserves is converted back to the cap currency with the inverse, `Money.Round`; when the cut takes the fees to the remaining, the reservation is **the remaining exactly** (no round-trip cent).
  - *Payor currency override* (`BA` §1.2): Payor amounts stay in the Pre-bill currency; each Payor's net is also stored converted (`prebill_payor_amount.net_payor_currency`, `Money.Round(net × rate)`), the amount that Payor's Invoice will bill.
- **Billing Issues:** `missing-exchange-rate` stays (decision 37) but is now raised only when `RateFor` finds none; `rate-table-currency` stays (two Rate Table currencies on one Matter).

### 3.5 Exchange Rates and Correction Indexes: the Indicators module

A new platform module **`src/Platform/Indicators`** ("Indicadores econômicos"; registered before Billing in `ModuleRegistration`, `ModuleOrderTests`), because Billing, Receivables (milestone 7), Analytics and the Claims' monetary correction (PLAN "Claims and Provisions") all read the same rates and indices. Contracts: `IExchangeRates`, `ICorrectionIndexes`, `ICurrencies` (`Indicators.Contracts`). Its tables are in every Tenant schema, as Localities (ADR-0032), because a Tenant may type its own rates and indices and the Pre-load brings each firm's history.

| Table (both migrations) | Columns (main) | Notes |
|---|---|---|
| `currency` | code (the Tenant's, `varchar(10)`: SISJURI keeps codes such as `R$`/`US`, LegalDesk 12 ISO), ISO 4217 code (nullable; PTAX needs it), name, symbol, decimals (2), active, legacy key | Seeded with BRL, USD, EUR, GBP, JPY, CHF, CAD, ARS, CLP, MXN; Pre-load maps the legacy codes onto them (§6.2). Every currency column of Billing holds an ISO 4217 code: a User chooses only an active currency whose code is its ISO code (`ICurrencies.ActiveIsoCodesAsync`; Problem `currency-unknown`; a record keeps the value it holds), in the shared `CurrencyPicker`; Billing's Pre-load maps legacy codes through the currency's legacy key (`ICurrencies.ByLegacyKeyAsync`), and one with no ISO code keeps the row as it was with Data Issue and Problem `currency-not-iso`, never a guess. Volumes: tens of rows per Tenant, one small query per save, no cache |
| `exchange_rate` | from currency, to currency, rate date, rate `numeric(28,10)` > 0 (widened from decision 37's `numeric(18,10)` in step 3, §6.1), source (*Ptax / Tenant / Legacy*), bulletin (PTAX "Fechamento"), note, by/at, legacy key, `IVersioned` | Unique (from, to, rate date, source). Meaning "1 from = rate to". Precedence when two sources have the same day: *Tenant* over *Ptax* over *Legacy* (Tenant Setting `indicators.exchangeRateSource`: `tenantFirst` default, or `ptaxOnly`; §7 question 12) |
| `correction_index` | code (`IPCA`, `IGPM`, …, the Tenant's), name, kind (§ below), source (*BcbSgs* with series code / *Tenant*), active, legacy key | Seeded: IPCA (SGS 433), INPC (188), IGP-M (189), IGP-DI (190), all *MonthlyPercent* (series codes confirmed against the SGS metadata in step 2) |
| `correction_index_value` | index, month (first day), value `numeric(28,10)`, source, by/at, legacy key | Unique (index, month) |

**Index kinds** (replacing SISJURI's codes `SELIC` and `TJ`, STR:64-132): *MonthlyPercent* (the month's % change; IPCA, IGP-M); *AccumulatedDecreasing* (SISJURI `SELIC`: month rate = A(m−2) − A(m−1)); *AccumulatedIncreasing* (SISJURI `TJ`: A(m−1) − A(m−2)); *Factor* (a level such as a court's "Tabela Prática": month rate = F(m)/F(m−1) − 1). The Pre-load sets `SELIC` and `TJ` to SISJURI's kinds so the arithmetic matches; the Parity Run (§6.3) shows whether a Tenant's `TJ` series is really simple-accumulated.

**Imports** (worker jobs, `IJobQueue`, nightly at 20:00 Brasília and on demand from the screen):
- PTAX (*decided 2026-12-02, Domain Expert answer (a): the closing PTAX sell rate*): Banco Central "Fechamento PTAX" sell rate per ISO currency of the Tenant's active currencies, `CotacaoMoedaPeriodo` for the days missing since the last import (one call per currency per run), stored as *Ptax* (foreign → BRL). The response is fetched once per installation per day and shared through a `BoundedCache` (`indicators.ptax`, 1 MB, key = currency and period), so 500 Tenants make ~10 calls, not 5,000.
- SGS: monthly values of the seeded indices, the last 24 months each run (the source revises recent months; a changed value is a new row version with history, and a Pre-bill already generated keeps its trace).
- Open data: BCB OData/SGS are public under ODbL-compatible terms (research §b item 7); no dependency is added (HTTP client and `System.Text.Json`).

**Screens** (Administração › Indicadores; any signed-in User reads them, since rates and indices aren't sensitive and Billing screens show them (owner, 2026-12-02); `indicators.manage` to change, which the built-in Faturista, Administrador de faturamento and Administrador financeiro get): Exchange Rates list (pair, date range; keyset 100, newest first; add/edit a *Tenant* rate; import now), Correction Indexes (list, values by month as a 12-column year grid, add/edit a *Tenant* value, import now). Every change is a history row. Field help and Feature Guide in three languages; the Rule Note "Correção monetária e câmbio" (Help Reference, `rulesAsOf`, Law 10.192/2001 art. 2, CC art. 389 as of Law 14.905/2024; approved by the Domain Expert).

**API:** `GET /api/exchange-rates?from=&to=&since=&until=&after=` (keyset), `GET /api/exchange-rates/rate?from=&to=&date=` (what `RateFor` answers, with the look-back), `PUT /api/exchange-rates` (a Tenant rate), `POST /api/exchange-rates/import`; `GET/POST /api/correction-indexes`, `GET/PUT /api/correction-indexes/{id}/values?year=`, `POST /api/correction-indexes/{id}/import`. Lists are not entity lists with `ListFields` (pairs and months, not records people filter by many fields); the CSV export of each list is its page's columns (§4).

**As built (step 2, backend, 2026-12-02).** `src/Platform/Indicators` (+ `.Contracts`), registered after Calendar and before Billing. Reading needs only a signed-in User, since rates and indices are public and every converted amount shows its rate (the spec's `indicators.view` is dropped). `indicators.manage` is granted to the built-in Faturista, Administrador de faturamento and Administrador financeiro. API: `GET /api/currencies`, `POST /api/currencies`, `PUT /api/currencies/{code}`; `GET /api/exchange-rates` (keyset 100) and `GET /api/exchange-rates/rate`; `PUT /api/exchange-rates` (a typed rate, one per pair, day and source); `DELETE /api/exchange-rates/{id}` (typed ones only); `GET/POST /api/correction-indexes`, `PUT /api/correction-indexes/{id}`, `GET/PUT /api/correction-indexes/{id}/values`; `POST /api/indicators/import` (PTAX and SGS at once, bypassing the shared cache). Tenant Settings: `indicators.exchangeRateSource` (`tenantFirst`/`ptaxFirst`), `indicators.exchangeRateLookbackDays` (0-10, default 5), `indicators.importPtax`. Every change bumps `indicator_stamp` in its transaction and writes an `indicator_change` row. Configuration `Indicators:Bcb:Enabled` off for installations without internet. With it on and no connection, each call times out after 30 s, and a run stops after two failures in a row (the rest reported `skipped`); the next try is 6 hours later. CI never calls the Banco Central (tests use a fake in its JSON shapes). Screens, guide and the Pre-load follow (§8 steps 2-3).

### 3.6 Where each part enters emission and the money function

| Unit step (PE §3.4) | Added by this Spec |
|---|---|
| 1. Gates | `billing-method-not-available` is removed (§3.3). |
| 4. Valuations | The `factor` of each time line is the rate from the Rate Table currency to the Pre-bill currency (§3.4). `missing-exchange-rate` is raised only when there is no rate. |
| 5. Fixed fees | The corrected amount of each instalment, of the minimum and of a value allowance (§3.3), then converted (§3.4). The trace goes on the line. |
| 7. Compute | `PrebillMath` takes converted, corrected inputs: it never reads a rate or an index (no I/O, ADR-0055). Step 1, rounding groups: time, as today with the factor; instalments, already rounded per line. Step 2, cap and minimum: in the Pre-bill currency, with the converted remaining cap. Step 6, Payors: as today, plus the Payor-currency net. Engine version `prebill-math/3`; no single-currency, uncorrected result changes. |
| 9. Write | `prebill_exchange_rate` rows, the line traces, `fixed_fee_instalment.corrected_value`. |

The unit loads the rates and index values it needs **once per batch** (ADR-0047 §8). They go into a per-batch read cache: a `BoundedCache` `billing.indicators`, 4 MB, keyed by Tenant schema, batch and the Indicators version stamp, which any change to a rate or value bumps in its own transaction. A unit therefore never mixes two versions of a rate.

**As built (step 4, conversion in emission, 2026-12-03).** Both emission paths (item by item and the set-based Item Stage) convert alike; `PrebillSetBasedPropertyTests` runs USD time, a USD Misto, a USD per-invoice cap and a USD Payor on both.
- **Rates per unit, not per batch.** The unit looks each pair up once (`ExchangeRateCache`, ≤ 1 statement per pair, none in one currency) for the day it runs (`BillingClock.Today`, Brasília). The per-batch `BoundedCache` of §3.6 is not built: a cache would still read the Indicators stamp once per unit to stay fresh, the same one statement. Revisit if a batch's units ever share many pairs.
- **Lines keep their own currency.** A time line and an instalment line keep their value in their currency (`rate_currency`) and the rate as their `factor`; the section bills `Round(value × factor)` (per group for time). Minimum, allowance and cap lines are in the Pre-bill's currency (factor 1). So no `exchange_rate_id` column on the line: its currency and the Pre-bill's name the `prebill_exchange_rate` row (unique per Pre-bill and pair).
- **Payor currency on `prebill_payor_total`.** The Payor × Matter rows are no longer stored (prebill-review §3.8.9), so the Payor's currency and frozen rate go on its total row (`payor_currency`, `payor_rate`) and the net in its currency is `Round(net × rate)` on read (`netInCurrency` in `GET /api/prebills/{id}/payors`): a review edit that moves the net needs no extra write.
- **Caps.** The terms keep the caps as found in the cap currency (`capInCapCurrency`) and the rate (`capRate`); emission and the re-spread convert what is reserved, carried and drawn back with the same function (`PrebillConversion.CapMoves`).
- **API.** `GET /api/prebills/{id}/exchange-rates` (budget 2): the frozen rates for the "Câmbio da pré-fatura" panel. The Pre-bill's line grid shows "× rate = converted amount" under a converted line.
- `missing-exchange-rate`'s detail gains `date`, the day wanted (the day before the unit ran).
- **Open question (owner / Domain Expert): late Minimum Periods in another currency.** A period billed before and billed again for late entries (billing-arrangements §4.2) is recomputed with today's rate, against what its earlier Pre-bills billed at their own rates: the late adjustment then also absorbs the change of the exchange rate between the two Pre-bills, not only the late hours. Options: (a) keep it so (the period is billed at the rate of the Pre-bill that bills the difference); (b) recompute the period at the earlier Pre-bills' frozen rates and convert only the difference at today's. Built as (a), unchanged until answered.

**As built (step 5, correction in emission, 2026-12-03).** Both emission paths correct alike (`Correction`, `tests/conformance/correction.json`).
- **The index stays a code.** `fixed_correction_index` keeps the Correction Index's code, checked on save against the Tenant's indexes by one indexed read (`ICorrectionIndexes.FindAsync`; Problems `correction-index-unknown`, `correction-index-inactive`; a migrated code the record already holds is kept). A foreign key is not added: the index is read by code through `ICorrectionIndexes`, and the Pre-load of correction terms (below) will map codes. The rate pair is `fixed_correction_rate_from` / `_to`, ISO currencies of the Tenant.
- **Incomplete terms** (no base date, no index or no pair) → `fixed-fee-incomplete` naming them; a periodicity of none or 0 never corrects.
- **A target after the day the unit runs**, by exchange rate, is not corrected yet (SISJURI corrects only to today or before): the line keeps the base with factor 1 in its trace.
- **The trace** goes into the line's existing text column (`instalment`, JSON `correction`, amounts in the fixed fee's currency), not a new `correction` column: instalment lines and minimum/allowance lines already carry their detail there. A period's adjustment split over several Matters carries the trace on its first Matter's line only. Periods keep their corrected base on the terms (`PeriodTerm.Base`), so the review's recompute bills the same minimum. The Pre-bill page opens it as "Memória da correção" (months and values).
- **`corrected_value`** is written to each corrected instalment by the unit; the line keeps the value the instalment held before (`correctedValue`), and cancelling the Pre-bill puts that back, a migrated `VALORATUALIZADO` included. What decides it is the line's trace, never the arrangement's current setting; without correction it is never touched.
- **`billing-method-not-available` is no longer raised**; an arrangement without a Fee Type raises `arrangement-not-ready`. Open issues of that code are resolved after the Tenant's migrations (`RetiredIssueCodes`); the code stays known, and explained in the guide, for those raised before.
- **`missing-exchange-rate`**: one issue per Matter and month; when a unit misses several pairs there, every pair is listed under `pairs`.
- **"Data do câmbio"** is `exchange_rate_date` (`IssueDate` default, `PrebillDate`; an enum list field). Recorded only: nothing reads it before milestone 5, and the guide says so.
- The arrangement form warns under 12 months (§3.3.1).

**As built (Pre-load of the fixed-fee terms, 2026-12-03).** Step `billing.arrangements`, SISJURI side: the mother Caso's fixed-fee terms now go on the group's arrangement (and a Caso alone's own) for the fixed, mixed and minimum-value Fee Types: currency (`MOEDACOND`, else `MOEDA`), base value, base date (`DATA_BASE`), billing periodicity (`PERCOBFIXO`), reference period (`DATAREFINI`, `DATAREFFIM`), first due date (`DATA_VENC`), open-ended (`PARCELAFIXA`), at the end of the Matter (`FINALCASO`), description (`DESCRICAORELAT`) and the correction:
- `TIPOCORRECAO` `I` → *Index*, `INDICECONV` matched to the Tenant's index the Indicators Pre-load brought (`ICorrectionIndexes.ByLegacyCodeAsync`, so SISJURI's `IGP-M` is the seeded `IGPM`), periodicity `PERCORRECAO`; `T` → *ConversionTable*, `TABELACONV`'s `RCR.TABCONV` row (daily, `TIPO = 'D'`) giving the pair (`CODIGO2` → `CODIGO`, as ISO codes). Anything missing (§6.1 row) → *None* with Data Issue `correction-terms-incomplete` listing the legacy columns, on each member Matter. `RCR.TABCONV` and `SSJR.FAT_CONDVENCIMENTOS` are probed first, like the step's other optional tables.
- An index correction every 1-11 months is kept, with Data Issue `correction-periodicity-under-a-year` (DE answer 1a).
- Fixed-fee terms the arrangement can't hold (§6.1 row) → Data Issue `fixed-terms-invalid`.
- **The base.** With the correction mapped, the base value and a Misto value allowance are `VALORBASE` (the platform corrects them); without it they stay `nvl(VALORATUALIZADO, VALORBASE)`, the value SISJURI bills. For a Misto or Valor mínimo with an index correction, a stored `VALORATUALIZADO` that no month SISJURI may have corrected to gives (§6.1 row) raises the warning `correction-stale-legacy` (Intentional Divergence; the step's progress log shows both values at the first month that computes). Not compared when no such month can be computed (a month without a value).
- Pending instalments keep their `VALORATUALIZADO` as their corrected value (PE §6.1); with the correction mapped emission recomputes it, so their stale check is not repeated.
- **Readiness Scan.** It raises the same Data Issues, matching `INDICECONV` against the codes the Indicators Pre-load will bring (`RCR.TABIND` and `RCR.TABIND_M`).
- A re-run writes nothing when the terms didn't change. The synthetic `RCR.PASTA` gains these columns (`07-rcr-fixed-terms-synthetic.sql`); `SisjuriArrangementsPreloadTests` sets them on group 103/1, and `SisjuriFixedTermsTests` checks the stale comparison.
- **Not yet:** LegalDesk 12's `_FX` correction terms (`LD_BACKOFFICE = L`), and the Readiness Scan counts per `TIPOCORRECAO`.

### 3.7 Stored state

| Table (both migrations) | Rows | Columns (main) |
|---|---|---|
| `currency`, `exchange_rate`, `correction_index`, `correction_index_value` (Indicators) | §3.5 | §3.5 |
| `prebill_exchange_rate` (Billing) | one per pair used by a Pre-bill | Pre-bill, from, to, rate `numeric(18,10)`, rate date, source, bulletin, look-back days |
| `billing_arrangement` (new columns) | | `fixed_correction_index_id` (FK, replaces the text `fixed_correction_index`, which the step's migration converts by code), `fixed_correction_rate_from`, `fixed_correction_rate_to` |
| `prebill_line` (new columns) | | `exchange_rate_id` (null when no conversion), `correction` JSON trace (instalment, minimum and allowance lines) |
| `prebill_payor_amount` (new column) | | `net_payor_currency`, `payor_currency` |

Enum columns get CHECK constraints (`HasAllowedValues`); rates and values get `HasRange` (rate > 0). These are integrity rules, not business rules (ADR-0003).

### 3.8 Billing Issues (new codes, `BA` §13)

| Code | When | Fix |
|---|---|---|
| `missing-correction-index` | (exists in BA §13) a month the correction needs has no value; it names the index and the months | Indicators › the index |
| `missing-exchange-rate` | (exists) no rate for the pair on the day before the reference date, nor in the look-back; it names the pair and the date | Indicators › Exchange Rates |
| `billing-method-not-available` | **removed** | |

Each has its text in pt-BR, en and es, its "Onde corrigir" link and its help in the Billing Issues guide (ADR-0046: no unshipped behaviour).

### 3.9 Screens, API, permissions (summary)

- **Indicators:** §3.5.
- **Arrangement form:** the correction index becomes a picker of Correction Indexes. The conversion-table kind picks a pair. A warning shows under 12 months (§3.3.1).
- **Pre-bill page:** each converted line shows its rate. The header has a "Câmbio da pré-fatura" panel listing the frozen rates with their date and source, and each corrected line has a "Memória da correção" popover.
- **Permissions:** `indicators.view`, `indicators.manage`. Amounts need `billing.view-amounts` (PE §3.11), and Exchange Rates and index values are not amounts.

## 4. Volumes and performance

**Expected volumes per Tenant** (assumptions until the pilot's Readiness Scan counts `RCR.TABVAL_D`, `RCR.TABIND_M` and the Casos with `TIPOCORRECAO <> 'N'`):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `currency` | 3 | 15 | 20 |
| `exchange_rate` | 5,000 (2 pairs, legacy history) | 220,000 (20 daily pairs × 30 years of `TABVAL_D`) | 270,000 (+10 currencies × 250 PTAX days a year) |
| `correction_index` / `_value` | 5 / 1,500 | 40 / 15,000 | 50 / 18,000 |
| `prebill_exchange_rate` | 0 | 30,000 a year (≤ 3 per converted Pre-bill) | 150,000 |
| Arrangements with correction | 20 | 5,000 | 10,000 |

**Queries and indexes** (both migrations):
- `exchange_rate (from_currency, to_currency, rate_date DESC, source)` unique. `RateFor` reads ≤ 8 rows by range (the day before and the look-back) per pair. A batch reads each pair once for its reference date, so ≤ 20 statements per batch. The list pages by `(from, to, rate_date DESC, id)`.
- `correction_index_value (index_id, month)` unique. A batch reads each index's months from its earliest base month, one query per index (≤ 600 rows each).
- `prebill_exchange_rate (prebill_id)`.
- No query scans the whole set. The Exchange Rate list and the import never sort the 270,000 rows without the pair prefix.

**Pagination:** Exchange Rates keyset 100. Index values one year (12 rows) per request.

**Query budgets** (`tests/budgets.json`, `[QueryBudget]`):

| Key | Statements | What they are |
|---|---|---|
| `exchange-rates.list` | 2 | |
| `exchange-rates.rate` | 2 | |
| `correction-indexes.values` | 2 | |

The arrangement read keeps its budget (the index name comes in the same projection).

**Memory per request:** server, one page (≤ 100 rows, < 100 KB). Browser, one page, or one year of index values. Per unit (PE §4), + ≤ 20 rates and ≤ 50 index series of ≤ 600 decimals each (< 1 MB, held in the per-batch cache, shared by the batch's units). The traces add ~300 bytes per corrected line (a handful per Pre-bill).

**Time and timeouts:**
- `RateFor` and the index reads are < 5 ms (indexed range) and run once per batch, not per unit.
- Emission adds ≤ 2 statements per unit (rate rows insert, instalment corrected values), within PE's ≤ 20.
- PTAX import: ≤ 10 HTTP calls per installation per night (cached across Tenants, 30 s timeout, 3 retries with backoff), then ≤ 50 upserts per Tenant.
- SGS import: ≤ 10 calls per installation, 24 months each.
- A failed import raises an operational alert and never blocks emission (which raises `missing-exchange-rate` with the pair and date instead).

**Load on others:** the imports write one small transaction per Tenant. Rates and values are read-mostly, so emission takes no locks on Indicators.

**Pre-load:**
- `TABVAL_D` is streamed ordered by (`COD_CONV`, `DATA`) in pages of 5,000 and saved in batches of 1,000 (`TimeEntriesPreload`'s pattern): 220,000 rows in ≤ 2 minutes, memory one page (< 2 MB).
- `TABIND_M` is one query (≤ 15,000 rows).
- Re-runs match by legacy key and write nothing when nothing changed.

**Parity additions:** + 1 query per page of 500 units for `SSJR.FAT_CAMBIOFATURA` and `RCR.CONDICOESCASOSFATURA`.

**How it is tested:**
- `Correction` and the conversion rules in `PrebillMath`: unit tests and conformance vectors (`tests/conformance/correction.json`, `prebill-math.json`), including §5's examples and research §b's.
- Property tests: conversion of a spread keeps Σ parts = whole to the cent, and the leftover goes to the largest part after conversion (decision 35).
- Integration tests on PostgreSQL and Oracle: `RateFor` with the look-back and the Tenant calendar, emission with conversion and correction, and cancel.
- Import tests against recorded PTAX and SGS responses (fixtures, no network in CI).
- The Pre-load and Parity Run on the synthetic legacy Oracle (§6.3).
- The PE §4 performance case with 10 % of arrangements in USD, and 10 % corrected.

## 5. Acceptance Examples

All values are synthetic; the indices are fictitious.

1. **Correction, quarterly index** (research §b example 1). Base R$ 10.000,00 on 15/01/2026, index "IGP-M (fictício)" Jan 0,50 %, Feb 0,40 %, Mar 0,30 %, Apr 0,20 %, periodicity 3.
   - Instalment with reference end 31/03/2026 → **10.000,00** (no anniversary yet).
   - Reference end 30/04/2026 → factor 1,0120470600 → **10.120,47**.
   - Reference end 31/05/2026 → **10.120,47** (between anniversaries).
2. **Correction, annual IPCA.** Base R$ 10.000,00 on 01/01/2026, "IPCA (fictício)" 0,40 % every month, periodicity 12.
   - Instalment for 12/2026 → **10.000,00**.
   - Instalment for 01/2027 → factor 1,004¹² = 1,0490702075 → **10.490,70**. The trace lists the 12 months and values.
3. **Missing index month.** As in 6 with the 12/2026 value not loaded → the 01/2027 batch raises `missing-correction-index` "IPCA (fictício): 12/2026". After the value is loaded, "Reprocessar" generates the Pre-bill.
4. **Correction by an Exchange Rate pair** (research §b example 2). Base R$ 10.000,00 on 01/03/2026, pair USD→BRL 5,0000 on 28/02/2026 and 5,2500 on 31/05/2026, target 01/06/2026 → **10.500,00**.
5. **Hours in another currency.** Rate Table in USD, 10 h at USD 400,00 = USD 4.000,00 on a BRL arrangement, generated 10/03/2027 → rounding group `Round(4.000,00 × 5,1234)` = **R$ 20.493,60**.
6. **Look-back.** Generated Monday 08/03/2027. Sunday 07/03 has no rate, so the rate of Friday 05/03 is used (2 Business Days back), with the trace "cotação de 05/03/2027 (sem cotação em 07/03)". With no rate in the 5 Business Days before → `missing-exchange-rate` USD→BRL 07/03/2027.
7. **Valor mínimo in USD.** Minimum USD 2.000,00 on a BRL arrangement at 5,1234 → *M* = **10.246,80**. Hours R$ 9.000,00 → "Complemento ao valor mínimo" 1.246,80.
8. **Cap in USD.** Remaining USD 1.000,00 at 5,0000 → R$ 5.000,00.
    - Fees R$ 8.000,00 → cut 3.000,00, reserved **USD 1.000,00** exactly.
    - Fees R$ 4.000,00 → reserved Round(4.000,00 / 5,0000) = **USD 800,00**.
9. **Payor in USD.** Payor B's net R$ 5.000,00 at 5,1234 → **USD 975,91** (`net_payor_currency`).
10. **Correction then conversion.** A fixed fee of USD 1.000,00 corrected by factor 1,02 → USD 1.020,00 → × 5,1234 = 5.225,868 → **R$ 5.225,87**. The trace shows both steps.

## 6. Pre-load

### 6.1 Mapping

| Source | Becomes | Notes |
|---|---|---|
| `RCR.MOEDA` (STRX: `CODIGO VARCHAR2(2)` key, `SIGLA VARCHAR2(5)` unique, `TIPO` M currency / I index, `DATA_INICIO`/`DATA_FIM`, `CORRECAO`, `MOEDAINTEGRACAO` (the Protheus code)) | `currency` for `TIPO = 'M'`: code = `CODIGO` as is (the pilot's official currency is `R`, SET), name and symbol from `SIGLA`, active from the dates; ISO from `MOEDAINTEGRACAO` when it is a 3-letter ISO code, else from `SIGLA` by a fixed map (`R$`→BRL, `US$`→USD, `€`→EUR, …), else blank | Blank ISO → Data Issue `currency-iso-unknown` (PTAX can't import that currency; Tenant rates still work). `TIPO = 'I'` (an index kept as a "currency") → not a currency, matched to a Correction Index of the same code when one exists, else archived with warning `currency-is-index` |
| `RCR.TABCONV` (`TIPO = 'D'`) + `RCR.TABVAL_D` | `exchange_rate` source *Legacy*, from = `CODIGO2`, to = `CODIGO`, rate = `VALOR` ("1 `CODIGO2` = v `CODIGO`", research §b), date = `DATA`; legacy key `rcr.tabval_d:<cod_conv>/<data>` | Both directions are kept as typed (`RateFor` tries the direct pair, then the inverse, as SISJURI, STR:483). `VALOR` ≤ 0 → not stored, Data Issue `exchange-rate-not-positive`. Two tables for one pair with different values on a day: the lowest `COD_CONV`'s is stored, Data Issue `exchange-rate-conflict` (SISJURI's `FAT_FN_TABCONV` fails there, STR:727-731). More than 10 decimals → rounded half away from zero, Data Issue `exchange-rate-rounded` |
| `RCR.TABCONV` `TIPO = 'M'` | archived only | No converter reads monthly tables (STR:467-802). Counted by the Readiness Scan |
| LegalDesk 12 `CAD_TABELACONVERSAO` + `CAD_VALORCOTACAO` (only `LD_BACKOFFICE = L`) | `exchange_rate` the same way (`ID_MOEDA2` = from, `ID_MOEDA1` = to, LD01 comments), currencies by `CAD_MOEDA` ISO | Elsewhere they are SISJURI's synced copy: archived |
| `RCR.TABIND` | `correction_index` (code, name); kind *AccumulatedDecreasing* for `SELIC`, *AccumulatedIncreasing* for `TJ`, else *MonthlyPercent*; matched to the seeded IPCA/INPC/IGP-M/IGP-DI by normalised code (`IGPM` = `IGP-M`) | A matched index keeps the legacy values (source *Legacy*). From the Cutover month the import fills new months. A legacy month that differs from the SGS value → Data Issue `index-value-differs` with both values; the legacy value is kept so billed amounts stay explainable |
| `RCR.TABIND_M` (STRX: key (`MESANO DATE`, `CODIGO`), `VALOR NUMBER`, `FONTE`, `OBS`, `DATA_ATUALIZACAO`, `VALOR_MES_ANTERIOR`) | `correction_index_value`: month = first day of `MESANO`'s month, value = `VALOR`, source note = `FONTE`/`OBS` | Null `VALOR` → not stored (SISJURI reads it as 0 %, `NVL(valor, 0)` in `FN_IGPM`), so emission raises `missing-correction-index` there: Data Issue `index-value-missing`. `VALOR_MES_ANTERIOR` archived (no billing code reads it). `TABIND.TIPO` (the frequency) and `MESAMES` archived (not read by the correction functions, research §b item 9) |
| LegalDesk 12 `CAD_INDICE`/`CAD_INDICE_VALOR` | not mapped | They serve the legal side (research §b), so they are archived until the Claims Spec |
| `RCR.PASTA` `TIPOCORRECAO`, `INDICECONV`, `TABELACONV`, `PERCORRECAO`, `DATA_BASE` (the group's mother Caso, as BA §8) | arrangement `fixed_correction` (N→None, I→Index, T→ConversionTable), index by code, rate pair from `TABCONV` (`CODIGO2`→`CODIGO`), periodicity, base date | `I` without an index (or one neither `TABIND` nor `TABIND_M` has), `I` with `PERCORRECAO` null or outside 1–120, `T` without a table, with one that isn't `TIPO = 'D'` (a monthly table has no daily rate) or whose currencies have no ISO code, or `DATA_BASE` null → *None*, Data Issue `correction-terms-incomplete` listing the columns. 1–11 months → `correction-periodicity-under-a-year` (§3.3.1). LegalDesk 12 `TIPO_CORRECAO_FX`, `PERIODIC_CORRECAO_FX`, `ID_INDICE_CORR_FX` (BO1:4174-4176) the same where `LD_BACKOFFICE = L` |
| `RCR.PASTA` `MOEDACOND`, `VALORBASE`, `PERCOBFIXO`, `DATAREFINI`/`DATAREFFIM`, `DATA_VENC`, `PARCELAFIXA`, `FINALCASO`, `DESCRICAORELAT` (the mother Caso) | the arrangement's fixed-fee terms (BA §8) | `PERCOBFIXO` outside 1–120 or a base ≤ 0 → left blank, and `DESCRICAORELAT` over 200 characters (SISJURI allows 2000, `CAD/DMs/CasoDM.dfm:594-597`) → its first 200 kept: Data Issue `fixed-terms-invalid` listing the columns |
| `RCR.PASTA.VALORATUALIZADO`, `DATAATUALIZACAO` | archived when the correction is mapped (the platform computes the value); else the base, as SISJURI bills it | Written by SISJURI only for a Misto or Valor mínimo (`TPCOBHORA` and `TPCOBFIXO` = S, ATU:11086-11087), with `DATAATUALIZACAO` = the day it ran (OBJ:8574-8583). With an index correction, when no month SISJURI may have corrected to gives it: warning `correction-stale-legacy` with both values (PB §3.6). Those months: the latest reference end of the Caso's pending instalments when it has any (ATU:11089-11094), else the batch's hours end (not stored: the month of `DATAATUALIZACAO` or the one before) or `DATAREFFIM` (ATU:11099-11103) |
| `SSJR.FAT_CONDVENCIMENTOS.VALORATUALIZADO` of pending instalments of a corrected arrangement | kept in `corrected_value` until emission rewrites it | Not compared: emission recomputes it from the base (the invoice path, `FAT/Units/uFaturamento.pas:615-636`, corrects to `DATAREFFIMH`) |
| `SSJR.FAT_CONDVENCIMENTOS` rows with `EXITO` S/1 | **ordinary Fixed-fee Instalments** (PE §6.1 mapping), Data Issue `instalment-flagged-success` | Corrects PE §6.1's hand-off. SISJURI's fixed queue bills them as fixed instalments (`0 CONDICAOEXITO`, OBJ:383); only a draft carries the flag (OBJ:530). §7 question 13 |
| Success-fee tables: `RCR.DETALHECONDEXITO`, `RCR.CONDICAOEXITO`, `SSJR.CONDICAOEXITO_FATURA`, `SSJR.CONDICAOEXITO_MINUTA`, `RCR.PASTA.EXITO`/`PASNCONDICAOEXITO`, LegalDesk 12 `CAD_CASO_CONDICAOEXITO` | archived only (every row and column, already merged in #229); mapping deferred (§9) | |
| `RCR.FATURA.CONDICAOEXITO`, `SSJR.FAT_CAMBIOFATURA`, `FAT_CAMBIOMINUTA`, `RCR.CONDICOESCASOSFATURA` | archived; read by the Parity Run | |
| `SSJR.FAT_ALVARA`, `_ENVOLVIDOS`, `_RESUMO`, `_FATURA_DESPESA` | archived (every row and column in the Legacy Archive, owner 2026-12-02: out of scope must not lose a row); counted by the Readiness Scan | §1 Out; §7 question 11 |

Every source table joins the archived list of step `billing.arrangements` (ADR-0030). The new step is `indicators.legacy` (order before Billing). All are re-runnable by legacy key.

**As built (step 3, `indicators.legacy`, order 96, 2026-12-02).** `src/Platform/Indicators/Preload`. Clarified while building it:
- **Which source.** Currencies and rates come from SISJURI (`RCR.MOEDA`, `RCR.TABCONV`/`RCR.TABVAL_D`) unless `LD_BACKOFFICE = L`. Then they come from LegalDesk 12's `CAD_MOEDA` and `CAD_TABELACONVERSAO`/`CAD_VALORCOTACAO`, and SISJURI's rates are archived only (total `sisjuriRatesNotApplied`). `RCR.TABIND`/`TABIND_M` are read whenever present.
- **The ISO code wins** (owner, 2026-12-02). A legacy currency whose ISO code is known (`MOEDAINTEGRACAO`, LegalDesk 12 `ISO`, else the symbol map) becomes the Tenant's currency of that code. The pilot's `R` is the seeded BRL. Its legacy code is the legacy key (`rcr.moeda` / `ldesk.cad_moeda`), so a re-run finds it, and every rate typed in the legacy code is stored under the ISO code. An ISO code no Tenant currency has creates that currency with the ISO code. Without an ISO code, the currency is created with its legacy code and raises `currency-iso-unknown`. A second legacy currency of an ISO code already taken keeps its legacy code and the ISO code (warning `currency-iso-shared`). A currency changed by a User since the last run keeps its state.
- **Rates whose unit is not a currency** (a `TIPO = 'I'` row, or a code with no `MOEDA` row) are kept under the legacy code (warning `exchange-rate-unit-not-currency`), so a correction by conversion table (step 5) can still read them.
- **Rows not stored.** These are counted as *merged* in the reconciliation; each also has a Data Issue or a warning:
  - a rate ≤ 0: Data Issue `exchange-rate-not-positive` on the pair's currency, which lists the days;
  - the same rate for a pair and day in a second table: warning `exchange-rate-duplicate`;
  - a different rate for a pair and day: `exchange-rate-conflict` on the kept rate;
  - a blank month: `index-value-missing` on the index;
  - a second day of one month (§7 question 14, answered): for a monthly-% index, SISJURI applies every row of the month (`RCR.FN_IGPM`). The month therefore stores their compounded equivalent, ((1 + a/100)(1 + b/100) − 1) × 100, in decimal rounded to 10 places, with the informational Data Issue `correction-index-conflict` listing the rows and the result. For an accumulated or factor index (a level), the first day's value is kept, with warning `index-value-same-month` when equal or Data Issue `correction-index-kept-first` when different;
  - a rate or value beyond `numeric(28,10)`: `exchange-rate-out-of-range` on the pair's currency, or `index-value-out-of-range` on the index, with the raw value. The row stays in the Legacy Archive.
- **Data Issues** live on three record kinds: `currency` (keyed by a UUID derived from the code), `exchange-rate` and `correction-index`. Index values over 10 decimals raise `index-value-rounded`. Saving a currency with an ISO code resolves `currency-iso-unknown`.
- **Matching.** Rates match on their natural key (pair, day, source *Legacy*), and index values on (index, month). A value the Tenant typed (`tenant`) is kept. An SGS value that differs is replaced by the legacy one, with `index-value-differs`. `TABIND_M` codes missing from `TABIND` still get their index.
- **Precision.** Rates and index values are stored as `numeric(28,10)`, which allows 18 integer digits. They were `numeric(18,10)`, owner decision 37, which allows 8. The legacy columns are unconstrained `NUMBER`s (`TABIND_M.VALOR`, `VALOR_MES_ANTERIOR`, `TABVAL_D.VALOR`, LegalDesk 12 `CAD_VALORCOTACAO.VALOR`), and index-number series and high-nominal currencies exceed 8 digits. The scale stays 10. Migration `IndicatorValuePrecision` widens both providers. The typed-rate and typed-value limits follow.
- **Readiness Scan.** The scan checks rate units against the Tenant's currencies plus those created by this run, so its warnings match the Pre-load's.
- **Writes.** The Pre-load writes no `indicator_change` rows (they record Users' changes). It bumps the Indicators stamp once per run.
- **Streaming.** The rate stream is ordered by the Tenant's pair (the legacy-code → code map is applied in the `ORDER BY`), then day and table. It is saved in batches of at most 1,000 rows of one pair, one lookup query each.

### 6.2 Preferences and settings

Values at the first pilot from SET (global only, no Client exceptions for any key).

| Key (`SSJR.CAD_PREFERENCIA`) | Read at | Pilot | Effect here |
|---|---|---|---|
| `SUGVENCNAC`, `SUGVENCINTER` | ATU:3606, 3687 | 11, 11 | Already mapped to `billing.instalmentLeadDays[Foreign]` |
| `MOEDAOFICIAL` | ATU:3572 | `R` (the code of the real in `RCR.MOEDA`) | Must be the Functional Currency (BRL). Otherwise Problem `functional-currency-differs` |
| `APROVACAOMINUTA` | ATU:3657 | `N` | Draft Invoices (M5) |
| `UTILFECHAMENTOFAT` | `SSJR.FAT_FN_DATAEMICANCFATURA` (STRX) | `N` | The Pre-bill issue date is today, so the rate date is yesterday, as §3.4. `S` → warning `exchange-rate-closing-date` (§7 question 8) |
| `DTCONVDESP`, `DTCONVTABELADO` | STR:639-715 | `E`, `E` | Expenses and flat-fee services at the issue date, i.e. with the fees: the platform's one rate per Pre-bill (§3.4) needs no exception at the pilot. Their Specs map other values |
| `COTACAO` (LegalDesk 12, `LD/Banco de dados/Oracle/Instalação LegalDesk 02 - Objetos.sql:6225-6231`) | | `DA` | `DA` (day before) is the platform rule. `DM` (same day) → warning `exchange-rate-same-day` (the platform keeps the day before; §7 question 8) |

### 6.3 Parity Run (PE §7) additions

The run gains these units in scope, which removes the `out-of-scope:conversion` reason (`PrebillParityPreload.cs:780`). Success-fee invoices stay out of scope, as in PE (§9):

| Compared | SISJURI | Ours |
|---|---|---|
| Converted fees per Matter | `FATPASTA.VALOR_H` | The section's fees, replayed with **the invoice's frozen rates** (`SSJR.FAT_CAMBIOFATURA` per invoice and table, research §b) so the arithmetic is tested |
| The rate itself | `FAT_CAMBIOFATURA.VALOR` | Our migrated rate of the issue date − 1. A difference is outcome `rate-typed-on-invoice` (explained: SISJURI lets the operator change the print queue's rate) |
| Corrected instalment | What `RCR.CONDICOESCASOSFATURA` billed (`decode(vl_atualizado…)`, PE §7.1) | `Correction.Apply` to its reference end with the migrated index values |

**New outcomes:**

| Outcome | Kind | Meaning |
|---|---|---|
| `correction-not-applied` | explained, Intentional Divergence `correction-automatic` | SISJURI billed the base or a stale value because nobody corrected it. Ours is the terms' value. Listed with both amounts for the firm to see before Cutover |
| `correction-missing-month` | explained, `correction-missing-month` | SISJURI counted a missing month as 0 % (STR:45-57). Ours needs the value |
| `correction-target-month` | explained | SISJURI's invoice path corrected to `DATAREFFIMH` (`uFaturamento.pas:615`), a month other than the instalment's reference end |
| `conversion-instalment-cent` | explained | ≤ 0,01 per instalment (§3.4) |
| `differs` | flagged | Anything else |

The `TJ` and `SELIC` kinds are checked by the corrected-instalment comparison: a Tenant whose `TJ` is compound shows `differs` on those units, and the index's kind is changed before Cutover (research §b item 9).

In CI the synthetic RCR fixture gains:
- one unit per outcome;
- a USD Rate Table Caso;
- a corrected Misto;
- a quarterly-corrected instalment Caso with a missing month;
- an `EXITO`-flagged instalment;
- `TABVAL_D` rows with a weekend gap, an inverse-only pair and a conflict.

**As built (step 6, 2026-12-03).**
- **Conversion.** An invoiced unit whose time is in another currency is replayed at the rates its Payor invoices froze (`SSJR.FAT_CAMBIOFATURA` joined to `RCR.TABCONV`, codes as ISO through Indicators' currencies; the direct pair, else 1 / the reverse): the legacy values at the legacy item currency's rate, ours at our valuation currency's. An open pre-bill in another currency, a rate its invoices don't hold, Payor invoices that froze different rates for one pair, or a Payor invoice in another currency stays out of scope (`out-of-scope:conversion`); the open ones need SISJURI's issue-date rate, a later slice.
- **The rate itself.** Each frozen rate is compared with the rule's rate at the pre-bill's issue date over the migrated (*Legacy*) and Tenant-typed rates only, never PTAX whatever the Tenant's source order (`IExchangeRates.RateForAsync` with sources; once per pair and day for the run): equal (nothing reported), `check:rate-not-migrated` (none that day) or warning `prebill-rate-typed-on-invoice` (Intentional Divergence).
- **Corrected instalments.** A fixed unit's instalment on an arrangement that corrects by an index is ours at `Correction.Apply` to its reference end. When SISJURI billed the instalment's base or its stored corrected value, the line outcome is the explained `prebill-correction-not-applied` (or `prebill-correction-missing-month` when a month has no value); any other amount stays `prebill-differs`. The explained ones are each a warning per unit and an Intentional Divergence; the unit is `prebill-valuation-explained` when nothing else differs. Not compared yet: correction by a conversion table, `correction-target-month` and `conversion-instalment-cent` (fixed units in another currency stay out of scope).
- **CI fixture:** `08-rcr-parity-conversion-synthetic.sql` (pre-bill 7306 in dollars, its entry in reais, the invoice's frozen 0,2). The corrected-instalment comparison has no synthetic unit yet: SISJURI's instalments are archived only where LegalDesk 12 is the back-office, as in that test's copy.

### 6.4 Prints from the reference environment

**Read on 2026-12-02** (STRX, SET): the DDL of `RCR.MOEDA`, `RCR.TABIND`, `RCR.TABIND_M`, `RCR.CONDICAOEXITO`, `RCR.DETALHECONDEXITO`, `SSJR.CONDICAOEXITO_FATURA`, `SSJR.CONDICAOEXITO_MINUTA` and `SSJR.CONDICOESCASOSMINUTA`; `RCR.VW_CONDICAOEXITO`; the bodies of `RCR.FN_IGPM`, `RCR.PROXDIAUTIL` (skips Saturdays, Sundays and the office's holidays through `RCR.FN_VERIFICAFERIADO`), `SSJR.FAT_FN_DATAEMICANCFATURA` (§3.4) and `SSJR.FAT_PD_EXECUTAALVARA` (it only calls `SSJR.FAT_PK_ALVARA.GerarFaturasAlvara`, so alvarás bill through their own package, §1 Out); the spec of `SSJR.FAT_PK_ATUALZ_DADOS` with its success-fee parts; the settings of §6.2. `RCR.VW_PASTAS_PREFAT_FAT` was printed earlier (for #200) and ATU:4156 covers it.

**Still to print, when their step starts:**
- `SSJR.FAT_PK_ALVARA`, only if §7 question 11 brings alvarás in.

The Readiness Scan counts:
- `TABVAL_D` rows per table and type;
- Casos per `TIPOCORRECAO`, and with `PERCORRECAO` < 12;
- `FAT_CONDVENCIMENTOS` rows with `EXITO` S/1 per `SITUACAO`;
- `FAT_ALVARA` rows.

## 7. Open questions (researched; options and recommendation)

Questions keep their numbers so earlier references stay valid. Questions 1-5 (success fees) moved to §9. Questions 6 and 9 were answered on 2026-12-02: see §3.3.1 and §3.5.

7. **Exchange Rate look-back** (*owner*).
   - *Checked:* SISJURI needs the exact previous calendar day (STR:463); PTAX has no weekend rates.
   - *Options:* (a) look back up to 5 Business Days, with the trace (Intentional Divergence `exchange-rate-lookback`); (b) exact day only, as SISJURI, so a Monday Pre-bill fails without a Sunday rate.
   - *Recommendation:* (a).
8. **Reference date of the rate** (*owner*).
   - *Checked:* SISJURI uses the office's issue date on Pre-bills and the print queue's rate on Invoices (research §b, STR:639-715). That issue date is today, or with closing control (`UTILFECHAMENTOFAT`) the last day of the oldest open billing month (`SSJR.FAT_FN_DATAEMICANCFATURA`, STRX). At the first pilot `UTILFECHAMENTOFAT = N` globally, with no exceptions (SET, coordinator's print of 2026-12-02), so its Pre-bills were dated today and their rate was the previous day's: option (a) matches it exactly.
   - *Options:* (a) the day the unit runs, minus one; (b) the batch's fees "to" date, minus one; (c) the Invoice date (M5), with the Pre-bill showing an estimate.
   - *Recommendation:* (a), frozen and copied to the Invoice. Refreshing at Invoice time is the review Spec's action. (b) would bill November work at the 29/11 rate, even when invoiced on 10/12. A later Tenant with `UTILFECHAMENTOFAT = 'S'` gets Intentional Divergence `exchange-rate-closing-date`. If a Tenant needs it, add option (d): the last day of the open billing month when that is earlier than today.
10. **Index revisions** (*owner*).
    - *Context:* SGS can revise a recent month after a Pre-bill used it.
    - *Options:* (a) keep the Pre-bill as generated (its trace shows the value used) and update the series; (b) flag open Pre-bills that used the old value.
    - *Recommendation:* (a) plus (b) as a "Valores mudaram desde a geração" note, the same as PE's flag for revaluations.
11. **Alvarás** (*owner*).
    - *Checked:* SISJURI's alvará module computes contractual fees from court release orders (`FAT/Frames/AlvarasFA.pas:180-195, 515-529`), through an out-of-tree procedure.
    - *Options:* (a) out of milestone 3, archived, counted by the Readiness Scan, own Spec if a pilot uses it; (b) include now.
    - *Recommendation:* (a). The pilot's count decides.
12. **Rate precedence** (*owner*).
    - *Options:* (a) a Tenant's typed rate wins over PTAX for the same day (`tenantFirst`); (b) PTAX only.
    - *Recommendation:* (a), so a contract rate can be honoured.
13. **`EXITO`-flagged instalments** (*owner*, reverses PE §6.1's hand-off).
    - *Checked:* SISJURI bills them as ordinary instalments (OBJ:383).
    - *Options:* (a) migrate them as instalments with Data Issue `instalment-flagged-success`; (b) turn them into Success Fees.
    - *Recommendation:* (a), for parity.

14. **Two values of one index in one month** (*answered from SISJURI's code*).
    - *Checked:* `RCR.TABIND_M`'s key is (`MESANO`, `CODIGO`), so a month can hold two days (research §b, STR:913-933). The coordinator read `RCR.FN_IGPM` in the reference environment's structure print (STRX, 2026-12-02). Its cursor selects every `TABIND_M` row with `codigo = 'IGPM'` whose `yyyy-mm` is at or after the base month and before the due month. It multiplies `vTaxa *= (1 + valor/100)` over all of them.
    - *Answer:* two rows in one month are both applied. The Pre-load stores the month as their compounded equivalent, so the correction gives SISJURI's result. The rows stay in the Legacy Archive, and the informational Data Issue `correction-index-conflict` shows them.
    - *Also from `RCR.FN_IGPM`, for step 5 (Correction in emission):* (i) the code is hard-wired to `'IGPM'`; the platform reads the arrangement's index. (ii) With `pJuros = 'S'` it adds simple interest of 1 % a month over `months_between(sysdate, pData_Base)`, i.e. counted to the day the function runs, not to the due date. That is question 15.
15. **Interest in SISJURI's IGP-M correction** (*Domain Expert*).
    - *Checked:* `RCR.FN_IGPM` in STRX (above). With `pJuros = 'S'` it adds 1 % a month of simple interest from the base date to `sysdate`. Which callers pass `'S'`, and whether the pilot's arrangements use it, is not in the print excerpt. Late-payment interest of receivables is milestone 7 (CC art. 389, art. 406 as of Law 14.905/2024).
    - *Options:* (a) match SISJURI and count to the run day; (b) count to the due date.
    - *Recommendation:* (a), for parity during the migration. Note on the trace that the amount depends on the day the Pre-bill runs, and revisit with (b) once the Parity Run has shown which arrangements use it.

## 8. Delivery plan (PR-sized)

1. **This Spec** (`internal`). Glossary entries (§2); widened Exchange Rate entry. Notes in M3 §3.2-3.3, which corrects the reading of `indice` (an exchange rate, OBJ:12538-12539), and in PE §6.1 (`EXITO` rows, §7 question 13).
2. **Indicators module** (`feature`):
   - `currency`, `exchange_rate`, `correction_index`, `correction_index_value` (both migrations);
   - `IExchangeRates` with the look-back over `IBusinessDays`, and `ICorrectionIndexes`;
   - screens, permissions, Feature Guide, Rule Note;
   - PTAX and SGS imports with recorded fixtures;
   - query budgets.
3. **Indicators Pre-load** (`feature`): currencies, `TABCONV`/`TABVAL_D`, `TABIND`/`TABIND_M`, the LegalDesk 12 equivalents and their Data Issues, with synthetic fixtures. Needs §6.4's structure print.
4. **Conversion in emission** (`feature`):
   - `prebill_exchange_rate`;
   - factors on time lines, then fixed amounts, minimum, allowance, caps and Payor currency;
   - `prebill-math/3`;
   - examples 5-9;
   - `missing-exchange-rate` raised only when no rate exists.
5. **Correction in emission** (`feature`):
   - `Correction` with conformance vectors;
   - arrangement FK and rate-pair columns, form warning;
   - the trace on lines and `corrected_value`;
   - `missing-correction-index`; removal of `billing-method-not-available`;
   - Pre-load of correction terms and `correction-stale-legacy`;
   - examples 1-4, 10.
6. **Parity Run additions** (`feature`): §6.3 units and outcomes, the declared Divergences with their `messages.ts` texts, and the CI fixture.

Steps 2-5 unblock milestone 3's remaining scope. Success fees have no step here (§9).

## 9. Deferred: success fees (kept for the Assuntos Jurídicos Spec)

**Owner decision 2026-12-02.** Success fees are out of M3b. They will come **automatically** from the Lawsuit/Counselling module (Assuntos Jurídicos), whose events (a judgment, a settlement, a release) will give the amount. Until that module's Spec, nothing here is built:

- no tables, screens, emission path or Billing Issue;
- the batches' *Êxito* Item Kind and the arrangement's success-fee coverage stay as they are and bill nothing;
- the Pre-load archives every row and column of the legacy success-fee tables (already merged in #229) and maps none of them;
- the Parity Run keeps success-fee invoices out of scope, as PE does.

What follows is the research and the design drafted before the decision. It is kept so the later Spec starts from it. The section numbers inside are this section's own. "§7 question N" in the original text became "§9.8 question N".


### 9.1 SISJURI behaviour

**SISJURI never computes a success fee.** It records conditions and bills an amount a User types.

- **On the Caso:** `RCR.PASTA.EXITO` 'S'/'N' ("Êxito?", `CAD/Frames/CasoCadastroFA.dfm:913-924`) and `PASNCONDICAOEXITO`, the condition type, written on save (`CAD/Frames/CasoCondExitoFA.pas:507-515`) and nulled when the last condition is deleted (:605-610). Conditions and the bill can be saved only when `EXITO = 'S'` (:165-200, :90-143; `CasoCondExitoFatFA.pas:48-67`).
- **Conditions,** `RCR.DETALHECONDEXITO` ("Condição" tab; query `CAD/DMs/CasoDM.dfm:2789-2804`, fields :2807-2873). Columns: `DTCNID` (key, `fnProxCod`, `CasoCondExitoFA.pas:101`), `DTCNCLIENTE`, `DTCNPASTA`, `DTCNCONDICAO`, `DTCNVALORINICIAL`, `DTCNVALORFINAL`, `DTCCANOINICIAL`, `DTCCANOFINAL`, `DTCNPORCENTUAL`, `DTCDDATABASE`, `DTCCTAXA` (an index code of `RCR.TABIND`, `CasoCondExitoFA.dfm:308-313`), `DTCNVALORCORRIGIDO`. `DTCNTAXA` and `DTCCCORRECAO` are never written. Types (`CasoCondExitoFA.pas:12-18`; labels `.dfm:374-395`):

  | Code | Label | Fields |
  |---|---|---|
  | 1 | Percentual | % (:198-233) |
  | 2 | Faixa de Valor | value from–to, % per band (:235-274) |
  | 3 | Faixa de Anos (Data de Distribuição) | year from–to, % per band (:276-315) |
  | 4 | Percentual (c/ Limite de Valor) | limit, % (:317-348) |
  | 5 | Valor Fechado | value, base date, index (:408-482) |

  The type is locked after the first row (:176-179, 574-579). Only types 2 and 3 take several rows (:170-174). "Valor Limite", "Valor Fechado" and "Valor Inicial" are all bound to `DTCNVALORINICIAL` (`.dfm`, `dbeValorInicial`/`dbeValorLimite`/`dbeValorFechado`). Bands are checked to be in order (:104-120). The % is checked 0-100 as an integer (:634-641). Type 5 with index `IGPM` stores `ROUND(RCR.FN_IGPM(value, base date, today, 'V', 'N'), 2)` in `DTCNVALORCORRIGIDO` (:122-127, 729-760). No other index is computed (Suspect S3). A condition has no currency and no event date.

  **Confirmed by the DDL** (STRX, `RCR.DETALHECONDEXITO`):
  - `DTC_NULL_CC` requires the % for types 1-4, both values for type 2, both years for type 3, and `DTCNVALORINICIAL` for types 4 (the limit) and 5 (the closed value). So the limit's column is settled (Suspect S1).
  - `DTC_100PC_CC` caps the % at 100. `DTC_VFVI_CC` and `DTC_AFAI_CC` keep final ≥ initial.
  - Column types: values `NUMBER(20,5)`, % `NUMBER(12,5)`, years `VARCHAR2(4)`.
  - The rows reference the Caso by (client, Caso, type) (`DTC_CLI_PAS_COND_FK` → `RCR.PASTA`, `ON DELETE CASCADE`).

  **`RCR.FN_IGPM`** (STRX) multiplies (1 + `VALOR`/100) over the `IGPM` rows of `RCR.TABIND_M` from the base month up to the month before the target month. The result is base × factor, with no periodicity and no rounding inside. A month with no row is skipped silently, and a null value counts as 0. With `pJuros = 'S'` it adds 1 % simple interest per whole month; the screen passes `'N'`. *Decided 2026-12-02 (Domain Expert answer (a)):* when interest applies, it counts until the day the invoice is generated, as SISJURI (§3.3). This is `FAT_CORRECAOINDICE` with a periodicity of one month.
- **The bill,** `RCR.CONDICAOEXITO` ("Fatura" tab; `CasoDM.dfm:2662-2747`). Columns: `CDENCLIENTE`, `CDENPASTA`, `CDEDVENCIMENTO` (due date), `CDENVALOR` (15,2), `CDECMOEDA`, `CDECDESCRICAO` (2000), `SITUACAO` N/F/W (`CasoCondExitoFatFA.dfm:112-129`), `APROVADO` (default 'N', `.pas:98-105`), `INSTRUCOES_REVISOR` (4000), `CDENFATURA`, `CDENORGANIZACAO`, `CDEDDATAFATURA` (never written in the tree, only nulled), `CDENCONDICAO`. Every procedure addresses it by (`cdencliente`, `cdenpasta`) (`CADOBJ:786-792`; OBJ:3905-3910, 11793-11801), so **one Success Fee per Caso**, billable once (Suspect S5; its primary key, STRX). Nothing generates it from the conditions. `RCR.VW_CONDICAOEXITO` (STRX) shows each Payor's part as `nvl(CONDICAOEXITO_FATURA.VALOR, CDENVALOR) × PERCENTUAL_ORIGINAL / 100`, which is the per-Payor value the Parity Run compares.
- **Billing** never goes through a Pre-bill (Pre-bill and fixed paths filter `condicaoexito = 0`, e.g. OBJ:9895-9937). The queue is `RCR.VW_FILA_IMPRESSAO_FAT_EXITO` (ATU:3569-3698). Its direct branch:
  - Amount and flags: `VALOR_BASE = VL_ATUALIZADO = CDENVALOR`, currency `CDECMOEDA`, `CONDICAOEXITO = 1`, `FIXO = 'S'`, `DESCONTO = 0` (ATU:3570-3577).
  - Due date: `PROXDIAUTIL(TRUNC(SYSDATE) + SUGVENC…)` when preference `DATAVENCAGENDA = 'N'`, else `CDEDVENCIMENTO` (ATU:3572).
  - When offered: once `TRUNC(SYSDATE) + SUGVENCNAC|SUGVENCINTER ≥ CDEDVENCIMENTO`, while `SITUACAO = 'N'`, with a value set, an active Caso and no open draft (ATU:3598-3626).
  - Approval: required when the Caso's `APROVAR_PARCELAS = 'S'` (ATU:3592).
  - A second branch bills an approved success-fee draft with the draft's discount (ATU:3628-3698).

  The operator picks "Condição Êxito" on the invoice screen (`FAT/Frames/EmissaoFaturaSelecaoFA.pas:327-336`).
- **Amount** is computed as for fixed fees, `vl_atualizado × indicecond`, where `indicecond` is the rate from `CDECMOEDA` to the Caso currency (OBJ:12623-12628, 12810-12815). There is no monetary correction: the correction prompt skips `CONDICAOEXITO <> 0` (`FAT/Units/uFaturamento.pas:578-582`). There is no discount on the direct branch, and no cap: `CALCULARVLDISP = 'N'` (`uFaturamento.pas:440-445`). The invoice line reads "Condicao de Exito" (OBJ:9643).
- **Billed:** `CONDICAOEXITO.SITUACAO = 'F'` (OBJ:11792-11801), with one `SSJR.CONDICAOEXITO_FATURA` row per Payor invoice (value, currency, percentage; OBJ:11817-11833).
- **Cancelled invoice:** back to `'N'`, with the invoice fields nulled, for the Casos in that invoice's `CONDICAOEXITO_FATURA` (`SSJR.FAT_PK_ATUALZ_DADOS.PD_CANCELAFATURA`, `CADOBJ:785-792`; the installed body agrees, STRX). Deleting the Caso's success-fee data (`PD_ApagaExito`) deletes both tables (STRX).
- **Written off:** `'W'` once every split invoice is written off (`RCR.WO_INCLUSAO`, OBJ:3891-3910, 4002-4013).
- **`SSJR.FAT_CONDVENCIMENTOS.EXITO`** is a hidden per-instalment checkbox (`CAD/Frames/CasoVencCondCobFA.dfm:281-291`). "Parcelar" writes 0 (`CasoCondicoesTipoFatFA.pas:209`), and renewal copies it (OBJ:11758-11761). **The fixed queue does not filter on it.** `RCR.VW_FILA_IMPRESSAO_FAT_FIXO` sets `0 CONDICAOEXITO` (OBJ:383), so a flagged instalment is billed as an ordinary fixed-fee instalment. Only the draft branch carries it (`e.exito CONDICAOEXITO`, OBJ:530). PE §6.1 archived these rows as "success-fee conditions"; §6.1 below corrects that.

**Suspects** (for the Parity Run and the Domain Expert; none is copied):
- **S1.** Type 4's limit is stored in `DTCNVALORINICIAL` by SISJURI but read as `ValorFinal` by LegalDesk 12 (`LD/.ia/rules.md:734-760`).
- **S2.** The screen checks the % as an integer, but the table's `DTC_100PC_CC` rejects anything above 100 (STRX), so only the screen's message is wrong.
- **S3.** Correction is computed only for `IGPM`.
- **S4.** The link insert joins `condicaoexito` to the Payor split on the Client only (OBJ:11824-11826, 12087), which can multiply rows when one invoice has two success-fee Casos.
- **S5.** One bill per Caso: the primary key is (`CDENCLIENTE`, `CDENPASTA`) (`CONDEXITO_CLIENTE_PASTA_PK`, STRX).
- **S6.** The direct queue sets `TEMDESPESAS = 'S'` over 1997..today (ATU:3575-3576). A success-fee invoice may sweep open expenses.
- **S7.** The typed amount can contradict the conditions silently.

### 9.2 Platform: Success-fee Conditions (terms, not billed)

Kept per **Matter** (rates and success-fee terms stay on the Matter in every legacy shape, `docs/legacy/billing-arrangements-research.md` §4.5 and table at :255; ADR-0045). Billing owns them (`src/Modules/Billing`, table `success_fee_condition`, cross-module key to `matter`, ADR-0031).

| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| kind | Tipo de condição | Terms type | Tipo de condición | `percent` / `valueBands` / `yearBands` / `percentWithLimit` / `closedValue` (SISJURI 1-5); one kind per Matter |
| bands | Faixas | Bands | Tramos | For the band kinds: from–to (value, or year) and %; ordered, not overlapping (SISJURI checks only order) |
| percent | Percentual | Percentage | Porcentaje | `numeric(7,4)`, 0 < % ≤ 100 (SISJURI's integer check is not copied) |
| limit | Valor limite | Limit | Tope | `percentWithLimit` only |
| closedValue, currency, baseDate | Valor fechado, moeda, data-base | Fixed amount, currency, base date | Monto fijo, moneda, fecha base | `closedValue` only; currency required (SISJURI has none: migrated as the Matter's arrangement currency, Data Issue `success-condition-currency-assumed`) |
| correction, index, periodicity | Correção, índice, periodicidade | Adjustment, index, every (months) | Reajuste, índice, cada (meses) | `closedValue` only; §3.3. Migrated ones get periodicity 1 month, which is what `RCR.FN_IGPM` computes (monthly compounding with no anniversaries, STRX) |
| note | Observação | Note | Observación | ≤ 2,000 |

The Matter's Billing tab shows them with field help. A **"Calcular"** helper turns them into a suggested amount, from a **benefit amount** the User types (*what the Client obtained*; the base is a Domain Expert question, §9.8 question 1). It covers `percent`, `percentWithLimit` (min(benefit × %, limit)) and `closedValue` (corrected to today by §3.3's function, with its trace). The band kinds are offered only after §9.8 question 2 is answered: until then they compute nothing and say why. The result pre-fills a new Success Fee; the User confirms it, and the Success Fee stores the benefit amount, the condition used and the trace. Conditions never bill anything by themselves (SISJURI's model; §9.8 question 1 asks whether to go further).

**Ethics note (Rule Note "Honorários de êxito", Help Reference, approved by the Domain Expert):** under the OAB Code of Ethics (Resolution 02/2015 art. 50, https://www.oab.org.br/leisnormas/legislacao/resolucoes/02-2015), a *quota litis* fee is paid in money. Together with fee-shifting awards, it may not exceed what the Client obtained. The platform cannot know the award or what the Client obtained. So it neither checks nor blocks: the Rule Note explains the rule, and the helper shows the percentage of the benefit the fee represents. Law 8.906/1994 art. 22 (https://www.planalto.gov.br/ccivil_03/leis/l8906.htm) gives the right to the agreed fees. Its §3 (one third at the start, one third at the first-instance decision, the rest at the end, *unless agreed otherwise*) is quoted in the Rule Note, because Users ask why success fees are split into several due dates.

### 9.3 Platform: Success Fees (what is billed)

`success_fee` (Billing): Matter, description (≤ 2,000, printed on the invoice), **amount** (`numeric(18,2)` > 0), **currency**, **due date**, approved (with who and when), reviewer note (≤ 4,000), status *Pending / OnPrebill / Billed / WrittenOff* (the instalment statuses, PE §3.1), the condition and benefit amount it came from with the trace (when the helper was used), legacy key, `IVersioned`, history rows (`Success fee added / changed / approved / approval removed / deleted / written off`).

- **Several per Matter** (a partial win, then the final one; SISJURI's one-per-Caso is Suspect S5, §9.8 question 3).
- Only a *Pending* one can be changed or deleted; otherwise 422 `success-fee-locked` (as instalments, BA §4.1).
- Approval is required when the arrangement covering it has `instalmentsNeedApproval` (SISJURI uses the same Caso flag `APROVAR_PARCELAS` for both, ATU:3592). An unapproved one due in the batch raises `success-fee-not-approved`, naming it (as `instalment-not-approved`, PE §3.4 step 5).
- **Permissions:** `success-fees.view` and `success-fees.edit` (Faturista, Administrador de faturamento and Sócio revisor by default; Tenant Admins assign them, ADR-0036). Every amount also needs `billing.view-amounts`, as for instalments: without it the amount is blank in every response and adding or changing one answers 403 `amounts-not-permitted`.
- **Write-off** ("Baixar sem faturar", `success-fees.edit`, a reason required): *Pending* → *WrittenOff* (SISJURI `'W'`, OBJ:3891-3910).
- **List:** Faturamento › Êxitos (`components/list`): status tabs with counts; list fields `status`, `dueDate`, `currency`, `amount`, `client`, `matter`, `approved` (filter, sort, CSV, advanced filter); amount fields follow the view-amounts rule (`field-not-permitted` on filter or sort). A Matter's tab shows its own.

### 9.4 Emission (PE §3.4)

- **Routing:** a Success Fee is billed by the arrangement whose **successFees** coverage of its Matter includes its **due date's month** (BA §2 rule 3). Uncovered → Coverage Check `not-covered` (kind success fees).
- **When:** the batch's Item Kinds include *Êxito* (PB §3.1) and the Success Fee is *Pending*, approved when required, with **due date ≤ batch "to" + lead days** (the instalments' `billing.instalmentLeadDays` / `…Foreign`, from the same SISJURI `SUGVENCNAC`/`SUGVENCINTER` the queue reads, ATU:3606).
- **Stopped:** `billingStopped.successFees` on the arrangement (BA §4.4) → not billed; it stays *Pending*.
- **Line:** kind `success-fee` (PE §3.1, already named), on its Matter, at its amount converted to the Pre-bill currency (§3.4): `Money.Round(amount × rate)`, one line each. Description "Honorário de êxito – <description>".
- **Money function** (PE §3.6): a success-fee line is part of the Matter's gross in its own **Item Kind subtotal**. Percentage discounts of the arrangement **do not apply** to it, nor caps, nor minimums, as in SISJURI's direct branch (`DESCONTO = 0`, ATU:3575; caps only on hours, M3 §3.4). A fixed-amount discount and the reviewer's invoice discount are spread over all the Pre-bill's lines, success fees included (§9.8 question 4). Payor split as any line (PE §3.6 step 6).
- **One Pre-bill or two:** when the batch bills fees and success fees of the same arrangement, both go on its one Pre-bill (one unit per arrangement, ADR-0047). A firm that wants success fees on their own invoice, as SISJURI always did, covers them with a separate arrangement: a coverage choice, not a special path (§9.8 question 5).
- **Write:** marks it *OnPrebill* in the unit's transaction; cancelling the Pre-bill puts it back to *Pending*; the Invoice (M5) marks it *Billed*.
- **Correction:** none at billing (SISJURI), since the amount is what was agreed when it was entered; a `closedValue` condition is corrected when the helper computes the suggestion (§9.2).

### 9.5 Billing Issues

`success-fee-not-approved` (new), plus the existing `missing-exchange-rate` and `arrangement-not-ready`.

### 9.6 Taxes

None specific. SISJURI sends a success-fee invoice through the common tax and gross-up code (OBJ:9563, 10244-10345). A success fee is revenue from legal services like any fee: ISS under item 17.14 "Advocacia" of the list annexed to Complementary Law 116/2003 (https://www.planalto.gov.br/ccivil_03/leis/lcp/lcp116.htm, current). Withholdings and the IBS/CBS transition are the Regulation Reference's, applied per Invoice (milestone 6), not per item kind.


### 9.7 Drafted pieces from the rest of this Spec

**Glossary rows** (kept in `GLOSSARY.md`, marked deferred):

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Success Fee | Honorário de êxito | Success fee | Honorario de éxito | An amount a **Client** owes when a **Matter** succeeds, with its due date and currency, billed once on a **Pre-bill** of the arrangement covering the Matter's success fees (SISJURI `RCR.CONDICAOEXITO`) |
| Success-fee Condition | Condição de êxito | Success-fee terms | Condición de éxito | What the contract says a **Success Fee** will be: a percentage, a percentage by value or year bands, a percentage with a limit, or a closed value with its correction (SISJURI `RCR.DETALHECONDEXITO`) |

**Stored state:**

| Table (both migrations) | Rows | Columns (main) |
|---|---|---|
| `success_fee_condition` (Billing) | one per band or condition | Matter (FK to `matter`), kind, band from/to (value or year), percent, limit, closed value, currency, base date, correction terms, note, legacy key, `IVersioned` |
| `success_fee` (Billing) | one per Success Fee | §9.3; `amount` nullable while *Pending* (migrated without a value: not billed, as SISJURI's `CDENVALOR IS NOT NULL`, ATU:3598-3626) |

**Billing Issue:**

| Code | When | Fix |
|---|---|---|
| `success-fee-not-approved` | A Success Fee is due but not approved and the arrangement requires approval | The Matter's Success Fees |

**Screens and API:**

- **Success-fee Conditions and Success Fees:** the Matter's "Faturamento" tab, which gets an "Êxito" section, and the list Faturamento › Êxitos. API:
  - `GET/PUT /api/matters/{id}/success-fee-conditions`
  - `GET/POST /api/success-fees`, with keyset paging, list fields and CSV through the worker export (ADR-0048)
  - `PUT/DELETE /api/success-fees/{id}`, `POST …/approve`, `…/unapprove`, `…/write-off`
  - `POST /api/success-fees/suggest`, which runs the helper without saving

**Volumes:**

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `success_fee_condition` | 300 | 50,000 (one in five of 250,000 Matters) | 100,000 |
| `success_fee` | 100 | 20,000 | 60,000 |

**Indexes:**

- `success_fee (matter_id, status, due_date)` for emission, with the Matters in IN lists of 500. `success_fee (status, due_date, id)` for the list keyset. `(legacy_key)` unique.
- `success_fee_condition (matter_id)`.

**Query budgets:**

| Key | Statements | What they are |
|---|---|---|
| `success-fees.list` | 3 | scope, page, counts per status in one grouped query |
| `success-fees.save` | 4 | read, coverage check, write, history |

**Acceptance Examples:**

1. **Success fee, percent.** Matter M1 has the condition "Percentual 20 %".
   - The User types a benefit of R$ 500.000,00 into "Calcular". The suggestion is R$ 100.000,00 ("20 % do benefício"); confirmed, due 15/01/2027.
   - A batch for 12/2026 with *Êxito*, lead days 30, puts it on M1's arrangement Pre-bill as "Honorário de êxito – Sentença procedente" 100.000,00. The arrangement's 10 % discount does not apply to it.
   - Cancelling the Pre-bill puts the Success Fee back to *Pendente*.
2. **Percent with limit.** 15 % limited to R$ 120.000,00. A benefit of R$ 1.000.000,00 gives 150.000,00, so the suggestion is **120.000,00**, with the trace showing the limit.
3. **Success fee in another currency.** A Success Fee of USD 20.000,00 on a BRL arrangement, Pre-bill generated Wednesday 10/03/2027, PTAX of 09/03 5,1234 → line **R$ 102.468,00**, rate shown, "Câmbio da pré-fatura" USD→BRL 5,1234 (09/03/2027, PTAX).
4. **Write-off and approval.**
   - An unapproved Success Fee on an arrangement requiring approval → `success-fee-not-approved` naming it.
   - After "Baixar sem faturar" with reason "Acordo com o cliente", it is *Baixado* and never billed.

**Pre-load mapping**, for when the legacy rows are mapped instead of only archived:

| Source | Becomes | Notes |
|---|---|---|
| `RCR.DETALHECONDEXITO` | `success_fee_condition`, legacy key `rcr.detalhecondexito:<dtcnid>`; kind from `DTCNCONDICAO` 1-5; type 4's **limit from `DTCNVALORINICIAL`** (Suspect S1); type 5 value from `DTCNVALORINICIAL`, base `DTCDDATABASE`, index `DTCCTAXA` | `DTCNVALORCORRIGIDO` archived. Bands out of order or overlapping → kept, Data Issue `success-condition-bands`. % outside (0,100] → kept blank, Data Issue `success-condition-percent`. Currency → the arrangement's, `success-condition-currency-assumed` |
| `RCR.PASTA.EXITO`, `PASNCONDICAOEXITO` | archived | The conditions exist or not. `EXITO = 'N'` with conditions → warning `success-flag-off` |
| `RCR.CONDICAOEXITO` | `success_fee`, legacy key `rcr.condicaoexito:<cliente>/<pasta>`; `SITUACAO` N→Pending, F→Billed, W→WrittenOff; `CDENVALOR`, `CDECMOEDA`, `CDEDVENCIMENTO`, `CDECDESCRICAO`, `APROVADO`, `INSTRUCOES_REVISOR` | `CDENVALOR` null → *Pending* with no amount (never billed until typed, as SISJURI), Data Issue `success-fee-without-amount`. *Pending* without a due date → Data Issue `success-fee-without-due-date` |
| `SSJR.CONDICAOEXITO_FATURA` (valid rows) | the Success Fee's legacy invoice keys (`rcr.fatura:<orgncodig>/<fatura>`, as instalments' `legacy_invoice_key`) | Rows multiplied by Suspect S4 → deduplicated by (invoice, Caso) |
| LegalDesk 12 `CAD_CASO_CONDICAOEXITO` (only `LD_BACKOFFICE = L`) | `success_fee_condition` (`VALOR_FECHADO`, `VALOR_FINAL` for type 4) | No bill table: LegalDesk 12 never billed success fees |

**Preference:**

| Key | Read at | Pilot | Effect |
|---|---|---|---|
| `DATAVENCAGENDA` | ATU:3572 | `S` (the Success Fee's own due date) | The invoice's due date (M5): the Success Fee's own date, or the next business day after the lead days. Mapped then; recorded here |

**Parity:**

| Compared | SISJURI | Ours |
|---|---|---|
| Success-fee invoice (`FATURA.CONDICAOEXITO = 1`; PE's scope excluded these) | `FATPASTA.VALOR_H` per Caso (Σ Payor invoices) | `Money.Round(CDENVALOR × invoice rate)` from the migrated Success Fee |

| Outcome | Kind | Meaning |
|---|---|---|
| `success-fee-with-expenses` | counted as out-of-scope | A success-fee invoice that also billed expenses (Suspect S6) |

**Still to print:** the triggers `SSJR.CAD_TBU_APROVA_EXITO`, `SSJR.FAT_TBEIUD_CONDEXITO_MINUTA` and `SSJR.TBUD_CONDICAOEXITO_FATURA`. The Readiness Scan's counts: `CONDICAOEXITO` rows per `SITUACAO` and with `CDENVALOR` null, `DETALHECONDEXITO` per type, and success-fee invoices in the last 12 months.

**Delivery steps drafted** (not scheduled):

- **Success-fee Conditions and Success Fees** (`feature`): tables, Matter tab, the Êxitos list (list fields, CSV, worker export), the helper (percent, limit, closed value), permissions, Feature Guide and Rule Note "Honorários de êxito"; examples 1-2.
- **Success fees in emission** (`feature`): routing by due date, lead days, approval Issue, the `success-fee` line, discount rule, write-off, cancel; examples 1, 3, 4.
- **Success-fee Pre-load** (`feature`): conditions, Success Fees, invoice links, the second arrangement per §9.8 question 5, `EXITO` instalments; Data Issues.

### 9.8 Open questions kept for the later Spec

1. **Compute success fees from the conditions?** (*Domain Expert*)
   - *Checked:* SISJURI only records conditions and bills a typed amount (§9.1). LegalDesk 12 only records them (`LD/.ia/rules.md:734-760`). Neither defines the base.
   - *Options:* (a) record conditions, offer a "Calcular" helper over a benefit amount the User types, and bill only what the User confirms; (b) compute automatically from an event recorded on the Matter (a judgment, a settlement); (c) record only, as SISJURI.
   - *Recommendation:* (a). It keeps a person accountable for the amount and makes the arithmetic visible. Ask which base firms use: the award, the amount actually received, or the economic benefit.
2. **Bands** (*Domain Expert*).
   - *Checked:* SISJURI stores value bands and "distribution year" bands with a % each (`CasoCondExitoFA.pas:235-315`) and never applies them.
   - *Options:* (a) flat: the whole benefit at the band it falls in; (b) progressive: each slice at its band, like a tax table. Year bands: (a) by the Matter's filing (distribution) year; (b) by the year of the success.
   - *Recommendation:* none until answered. The helper does not compute bands (§9.2).
3. **Several Success Fees per Matter** (*owner*).
   - *Checked:* SISJURI allows one (Suspect S5).
   - *Options:* (a) several, each billed once; (b) one, as SISJURI.
   - *Recommendation:* (a). Partial wins and agreements paid in parts are common, and Law 8.906 art. 22 §3 itself splits fees into stages.
4. **Discounts on success fees** (*Domain Expert*).
   - *Checked:* SISJURI's direct branch bills with `DESCONTO = 0` (ATU:3575); a draft can carry a typed discount (ATU:3628-3698).
   - *Options:* (a) the arrangement's percentage discounts skip success fees, while fixed amounts and the reviewer's invoice discount are spread over everything; (b) every discount applies.
   - *Recommendation:* (a), for parity.
5. **Success fees on their own invoice** (*owner*).
   - *Checked:* SISJURI always issues a separate invoice (own queue, `CONDICAOEXITO = 1`). BA §8 covers success fees with the group's arrangement.
   - *Options:* (a) the same arrangement, so one Pre-bill with fees and success fees when both are billed; the firm can cover success fees with a separate arrangement; (b) the Pre-load creates a second arrangement per group for success fees, as SISJURI; (c) emission always makes a separate Pre-bill for success fees.
   - *Recommendation:* (b) for migrated Tenants with success-fee rows (parity, and what their Clients receive today) and (a) for new arrangements. (c) breaks ADR-0047's one unit per arrangement.

Answered meanwhile: an index "with interest" counts interest until the day the invoice is generated (§3.3).
