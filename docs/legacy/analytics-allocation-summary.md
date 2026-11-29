# Revenue allocation and cost distribution in SISJURI (Alocação e Rateio): summary for Analytics

Summary of three SISJURI v11 documents the product owner provided on 2026-11-29. The product owner decided **not** to commit the source files; they stay outside Git (`docs/analytics/` is git-ignored), and this summary is the reference.

| Source (not in Git) | What it is |
|---|---|
| *Sistema de Alocação de Faturamento e Recebimento* (Word, dated 2014-09-25) | The allocation methodology, the formula, a two-month example and the default answers a firm chose for its first rollout |
| *Conceitos Alocação* (Excel, 8 sheets) | One illustrative Matter billed under different fee forms, the allocation computed month by month for each, an example with a non-reimbursed third-party expense, and SISJURI's list of fee types |
| *Relatórios Gerenciais – Parametrização Alocação e Rateios* (Excel, 1 sheet) | An export of SISJURI's allocation and cost-distribution parameter table: name, description and value of 45 parameters, each valid for a range of months |

**Personal and customer data.** The methodology and the concepts workbook use only illustrative data (professionals named A to E, round amounts, "Cliente X – Caso Y"). The parameter export holds one installation's configured values; this summary lists the parameters and their options only, not those values. Every number in the examples below is made up for this document.

**Where it goes.** This is the basis for the future **Analytics** module (the PLAN's "Later" column: Controllership and management KPIs, embedded Metabase OSS reports). Splitting a fixed fee shared by several Matters among those Matters for reports is an Analytics concern, not a billing one (ADR-0045 §8; `docs/specs/billing-arrangements.md` §10 question 1): the invoice doesn't change, and the allocation below already answers "how much of this fee did each Matter, professional and partner produce". SISJURI's Junção de Alocação (`CAD_CASOJUNCAOALOCACAO*`, research §5 of `billing-arrangements-research.md`) is part of the same reporting world.

## 1. Purpose

SISJURI's **allocation** (*alocação*) computes, automatically and as fairly as possible, **how much of the firm's billed revenue (or of what was received) each professional produced on each Matter**, whatever the Matter's fee type: hourly, fixed, instalments, success fee, capped, mixed. The firm uses it for **partner variable compensation** and for **management reports**: revenue, production, cost, margin and result per professional, practice group, office, partner, Client and Matter.

The second half, **cost distribution** (*rateio*), spreads the firm's costs (professionals' cost, indirect costs, administrative expenses, investments, budgets) over professionals and then over Clients and Matters, so the reports can show margin and result next to the allocated revenue.

## 2. Concepts and definitions

| Term (SISJURI) | Meaning |
|---|---|
| **Faturamento / Recebimento** (billing / receipts) | The value to allocate on a Matter: invoices issued minus invoices cancelled, or invoices received. Either basis can be allocated |
| **VFc** | The Matter's total billed (or received) value, **accumulated since the Matter opened** (or since the implementation cut-off month) |
| **Tp** | A professional's time on the Matter, accumulated: worked (*trabalhado*, as typed), revised (*revisado*, after the partner's cuts or additions) or productive (*produtivo*) |
| **Pp** (weight, *peso*) | A professional's relative weight: the hourly rate of their Category in the firm's **standard fee table** (the same for every Matter) or in the **Matter's own fee table**. A partner at 600 an hour weighs twice an associate at 300 |
| **P×T** | Weight times time: the value of the professional's work at the weight table |
| **Allocation** | `VFp = VFc × (Tp × Pp) / Σ(Ti × Pi)`: the Matter's value split in proportion to each professional's P×T |
| **Monthly partial closing** | Allocation is recomputed every month on the accumulated figures; the month's allocation is **accumulated allocation now minus what was allocated in earlier months**, so it can be **negative** for a professional whose share fell. A Matter's allocation is final only when the Matter is closed, when SISJURI also blocks new time entries and invoices on it |
| **Work up to the previous month or the current one** | Which months of time count for the proportions of a given month's allocation |
| **Allocation limit** (*fator de alocação*, `PERC_ALOCACAO`) | An optional ceiling per professional: allocation never exceeds P×T times a factor. With factor 1 a professional never receives more than their work is worth at the weight table; a very large factor means no limit |
| **Unallocated value / reserve** (*valor não alocado*, *reserva*) | What the limit holds back: billed value above the work's worth. It goes to a fictitious professional that represents the firm (`PROF_ESC`, shown as "ESC" or **"Não Alocados"**) |
| **Success fee** (in this sense) | At the Matter's closing, the reserve either stays with the firm (and is read as the firm's success fee) or is distributed to the professionals (`RESERVA_ENC_CASO`; the workbook applies a separate closing factor) |
| **Realization** (*% realização*) | Allocated value divided by the work's worth at the weight table: 80% means the Matter paid 80% of the standard value of the hours |
| **DNR** (*despesa não reembolsada*) | A Matter expense the client doesn't reimburse, for example a third-party specialist paid out of the fee. It is subtracted from each professional's allocation in the same proportion, giving **production** (*produção*). A reimbursed expense doesn't affect production |
| **Practice group** (*grupo jurídico*) | The level allocations are summed to; taken from the professional's history, from the time entry, or split among groups (`ALOCACAO_GRUPO_JUR`, `GRUPOJURIDICO_ALOCACAO`) |
| **Cost distribution** (*rateio*) | Spreading costs and expenses to professionals **per capita**, **by weight** or **by payroll** (*folha*), and from professionals to Clients and Matters by time |
| **Manual distribution** (*BCSRateio*) | A module where the firm types the split by hand, as it did in spreadsheets; reports can use it instead of the computed allocation (`TIPO_RECEITA`) |

**Levels** the reports sum to: office (*escritório*), practice group, partner (including the Matter's responsible partner and the "participations" of each partner in a Client or Matter), professional (by Category), Client, Matter. Unallocated values are kept in the practice group of the firm's professional, of the Matter's responsible partner, or of a participation type the firm chooses (`ALOCACAO_NALOC`, `ALOCACAO_NALOC_TIPOORIG`).

**Periods.** Everything is monthly (year-month). Each parameter is valid for a range of months (`ANO_MES_INICIAL` to `ANO_MES_FINAL`), so a firm can change a rule from a given month without rewriting history. Cut-off months mark where the routine starts (§5).

**SISJURI's fee types** (sheet "Plan3", the same list as `tipocob` in ADR-0045 §8): 1 Time Sheet (hourly by fee table), 2 Partido Fixo (periodic fixed fee), 3 Final do Caso (hourly, billed only at the end), 4 Valor Limite (hourly with a cap), 5 Parcelas pré-definidas (agreed instalments), 6 Não faturar (no charge), 7 Parcela por ocorrência (instalments billed when events happen), 8 Misto (fixed monthly fee up to a value or hours limit, excess billed on top).

## 3. The rules, in the order they run

For every Matter with movement in the month (an invoice issued, cancelled or received; a time entry posted or revised), until the Matter is closed:

1. **Value to allocate.** Sum the Matter's billed value (or receipts) from its start (or the cut-off month) to the month, converted to the reporting currency at the invoice's rate or the issue date's rate (`CONV_FAT`), and for receipts at the receivable's rate or the receipt date's rate (`CONV_RECEB`). A success fee counts at the firm's chosen percentage (`PERC_EXITO`).
2. **Time.** Sum each professional's time on the Matter from its start to the previous month (default) or the current month (`MES_TRABALHO`), worked, revised (default) or productive (`TEMPO_PROF`).
3. **Weights.** Take each professional's weight from the standard fee table (the methodology's default) or the Matter's table (`TABELAHON`); compute P×T and each one's percentage.
4. **Accumulated allocation** per professional = percentage × value to allocate, **limited** to P×T × the allocation factor when a limit is set.
5. **Reserve.** Value to allocate minus the sum of step 4 goes to the firm's professional ("Não Alocados").
6. **This month** = step 4 minus what each professional was allocated in earlier months (positive or negative). Optionally the proportions are only redone when there is new value to allocate (`ALOCACAO_NOVOSVAL`).
7. **Closing.** When the Matter closes, the reserve stays with the firm or is distributed to the professionals (`RESERVA_ENC_CASO`).
8. **Levels.** Each allocation is attributed to the professional's practice group, office, partner and so on (§2, Levels).
9. **Production.** Subtract each professional's share of non-reimbursed expenses.
10. **Costs.** Take professionals' cost and the firm's entries (indirect costs, direct and indirect expenses) from SISJURI's finance, the controllership module or Protheus (`ORIGEM_CUSTO`, `ORIGEM_LANC`); spread them to professionals per capita, by weight or by payroll (§4); spread administration entries to every fee earner, to the fee earners of the office the entry belongs to, or keep them unallocated (`RATEIO_ADM`); then spread each professional's cost to Clients and Matters by worked, revised or available time (`TEMPO_RATEIOPROF`), sending the time a professional didn't spend on Matters to an adjustment Client and Matter (`RATEIO_CLIENTE`, `RATEIO_CASO`).
11. **Results.** Revenue (allocated, or the manual distribution) minus costs gives margin and result at every level, compared with the firm's targets (§4).

## 4. Parameters a firm configures

All are per installation and valid by month range. Grouped by purpose (SISJURI parameter names in code font):

**Allocation**

- `PROF_ESC`: the professional that represents the firm and receives reserves and unallocated values.
- `PERC_ALOCACAO`: the allocation limit factor (no limit when very large).
- `RESERVA_ENC_CASO`: distribute the whole reserve to the professionals when the Matter closes (yes/no).
- `TEMPO_PROF`: time used for the proportions: worked, revised or productive.
- `MES_TRABALHO`: work up to the previous month or the current month.
- `TABELAHON`: weights from the standard fee table or the Matter's fee table.
- `PERC_EXITO`: percentage of success fees considered.
- `ALOCACAO_NOVOSVAL`: redo proportions only when there are new values to allocate.
- `ALOCACAO_GRUPO_JUR`, `GRUPOJURIDICO_ALOCACAO`: where a professional's practice group comes from (time entry, professional's history, allocation, or split among groups).
- `ALOCACAO_NALOC`, `ALOCACAO_NALOC_TIPOORIG`: which practice group keeps unallocated values (the firm's professional, the Matter's responsible partner, or a participation type).
- `CONV_FAT`, `CONV_RECEB`: exchange rate for billed values and receipts.
- `TIPO_RECEITA`: revenue in the reports comes from the allocation or from the manual distribution.

**Cost distribution**

- `ORIGEM_CUSTO`, `ORIGEM_LANC`: where professionals' cost and the other entries come from (SISJURI finance, controllership, Protheus).
- `RATEIO_CUSTO`: professionals' cost spread per capita or by weight.
- `RATEIO_DESP`, `RATEIO_INVEST`, `RATEIO_RECEITA`, `RATEIO_ORC_DESP`, `RATEIO_ORC_INVEST`: administrative expenses, investments, the revenue and obligations budget, and the expense and investment budgets, each per capita, by weight or by payroll.
- `RATEIO_TEMPO`: time used by weight-based distribution: worked, available, or the hours target. `RATEIO_HORASUTEIS`: account for each professional's hours per day.
- `RATEIO_ADM`: administration entries kept unallocated, spread to all fee earners, or to the fee earners of the entry's office.
- `TEMPO_RATEIOPROF`: time used to spread a professional's cost to Clients and Matters: worked, revised or available.
- `RATEIO_CLIENTE`, `RATEIO_CASO`: the adjustment Client and Matter for a professional who didn't work in the month or whose time doesn't fill the available time.
- `TIPO_RATEIO`: changes considered in the current month or in the entry's own month (accrual).
- `BASE_ALOCACAODESP`: expenses allocated by time entries or by revenue.

**Reports**

- `META_MARGEM`, `META_RESULTADO`: target margin and target result as a percentage of revenue.
- `FORMA_APURACAO_LUCROS`: the firm's income-tax regime (actual or presumed profit) used in the management reports.
- `UTILIZA_PDD`: include the allowance for doubtful accounts in the result-over-billing report.
- `PERCIMPNAC_CKL`, `PERCIMPINTER_CKL`: expected tax percentage to check the taxes of domestic and international invoices.
- `DATA_PROCESSO`: date that filters lawsuits on the dashboard (entry or distribution).

**Implementation cut-offs** (the month the routine starts from): `CORTE_LANC` (time entries and expenses), `CORTE_LANCWIP` (the same for work in progress), `CORTE_CASO` (Matters opened), `CORTE_FATEMI` and `CORTE_FATCANC` (invoices issued and cancelled), `CORTE_REC` and `CORTE_RECEMI` (receipts, and receipts of issued invoices).

**The defaults the methodology recommended** for a first rollout: revised time; work up to the previous month; the standard fee table as weight; a limit at the value the work would have been billed by the hour at the standard table, the excess kept as "valor não alocado"; and, at closing, the reserve stays unallocated as the firm's success fee. The methodology also advises recomputing past months after setup to compare with what partners were actually paid, warns that time entries on fixed-fee Matters are often incomplete (which distorts the split), and says parameters can be set down to the single Matter, at the cost of more upkeep.

## 5. Management reports it feeds

The documents name these uses; the report layouts themselves are not in them:

- partner **variable compensation** (the methodology's first deliverable);
- billed and received **revenue and production** per professional, Category, practice group, office, partner, Client and Matter, including the firm's unallocated reserve;
- **realization** (allocated value against the standard value of the hours);
- **cost, margin and result** per level, against the margin and result targets, and a **result over billing** report (optionally with the allowance for doubtful accounts);
- **budget** distribution (revenue and obligations, expenses, investments);
- a **tax check** of invoices against expected percentages;
- **work in progress** (its own cut-off);
- a **dashboard** with lawsuit counts filtered by entry or distribution date.

## 6. Worked examples (made-up numbers)

Three professionals work on one Matter. Weights from the standard table: **P1** partner 800, **P2** associate 400, **P3** paralegal 100.

### 6.1 Allocation without a limit, two months

Month 1: the Matter has billed **60.000,00** in total. Time up to the previous month: P1 20 h, P2 30 h, P3 40 h.

| | Weight | Hours | P×T | % | Allocated (accumulated) | This month |
|---|---|---|---|---|---|---|
| P1 | 800 | 20 | 16.000 | 50,0 | 30.000,00 | 30.000,00 |
| P2 | 400 | 30 | 12.000 | 37,5 | 22.500,00 | 22.500,00 |
| P3 | 100 | 40 | 4.000 | 12,5 | 7.500,00 | 7.500,00 |
| Total | | 90 | 32.000 | 100 | 60.000,00 | 60.000,00 |

Month 2: nothing new is billed (still 60.000,00). P1 worked 10 more hours, P2 40 more.

| | Hours (acc.) | P×T | Allocated (accumulated) | Earlier months | This month |
|---|---|---|---|---|---|
| P1 | 30 | 24.000 | 25.714,29 | 30.000,00 | **−4.285,71** |
| P2 | 70 | 28.000 | 30.000,00 | 22.500,00 | **+7.500,00** |
| P3 | 40 | 4.000 | 4.285,71 | 7.500,00 | **−3.214,29** |
| Total | 140 | 56.000 | 60.000,00 | 60.000,00 | 0,00 |

No money moved, but P2's share grew and the others' shrank: the month's allocation is negative for P1 and P3. Whatever the fee form (paid up-front, in instalments, a retainer plus success fee, hourly with a cap), the **final** split at closing depends only on the accumulated P×T; the fee form changes only **when** the value is allocated. The concepts workbook shows this for one illustrative Matter billed five ways, all converging to the same final split.

### 6.2 The same Matter with a limit (factor 1)

Each professional's allocation is capped at their P×T.

| | Month 1 share | Cap | Allocated | Month 2 share | Cap | Allocated |
|---|---|---|---|---|---|---|
| P1 | 30.000,00 | 16.000,00 | 16.000,00 | 25.714,29 | 24.000,00 | 24.000,00 |
| P2 | 22.500,00 | 12.000,00 | 12.000,00 | 30.000,00 | 28.000,00 | 28.000,00 |
| P3 | 7.500,00 | 4.000,00 | 4.000,00 | 4.285,71 | 4.000,00 | 4.000,00 |
| **Não Alocados** | | | **28.000,00** | | | **4.000,00** |
| Total | | | 60.000,00 | | | 60.000,00 |

In month 1 the Matter billed far more than the work done so far was worth, so 28.000,00 stays in reserve; in month 2 most of it is released as the work catches up. If the Matter closes with 4.000,00 still in reserve, it stays with the firm (default) or is distributed in the same proportions.

Realization in month 2: P1 receives 24.000,00 for work worth 24.000,00 (100%). Without the limit, P1's realization would be 25.714,29 / 24.000 = 107%.

### 6.3 A non-reimbursed expense

A Matter's fee is **50.000,00**, out of which the firm paid a third-party expert **10.000,00** that the client doesn't reimburse. Allocation shares: P1 60%, P2 40%.

| | Fees allocated | DNR share | Production |
|---|---|---|---|
| P1 | 30.000,00 | 6.000,00 | 24.000,00 |
| P2 | 20.000,00 | 4.000,00 | 16.000,00 |
| Total | 50.000,00 | 10.000,00 | 40.000,00 |

Had the contract been 40.000,00 of fees with the 10.000,00 reimbursed by the client, production would be the same 24.000,00 and 16.000,00: what the professionals produced doesn't depend on how the expense was charged.

### 6.4 Distributing an administrative expense (inferred from the parameters)

The documents describe the options but give no worked example; this one shows what the options mean. An administrative expense of **26.000,00** in a month, three fee earners with the same available hours:

| | Weight | Per capita | By weight | By payroll (salaries 20.000 / 10.000 / 2.500) |
|---|---|---|---|---|
| P1 | 800 | 8.666,67 | 16.000,00 | 16.000,00 |
| P2 | 400 | 8.666,67 | 8.000,00 | 8.000,00 |
| P3 | 100 | 8.666,66 | 2.000,00 | 2.000,00 |

(Here payroll happens to match the weights; in general it doesn't.) Each professional's share then goes to the Clients and Matters they worked on in proportion to their time, and their idle time to the adjustment Matter. How SISJURI rounds the cents is not in the documents and must be researched in its code before Analytics is specified.

## 7. What Analytics will need to decide

These are notes for the future Analytics Spec, not decisions:

- Allocation reads Time Entries (worked or reviewed time; ADR-0034, ADR-0042), Professional Periods for Category and hours per day (ADR-0033), Rate Tables for weights (ADR-0039), and Invoices, cancellations and receipts (Billing, Finance). It adds no field to any of them.
- The month-by-month accumulated recalculation, the negative monthly amounts and the reserve must be reproducible and auditable: decimal arithmetic and one rounding rule, as for billing.
- The parameters map naturally to Tenant settings valid from a month (as ADR-0044's Tenant Settings), not to per-customer code (ADR-0009).
- A migration must decide whether past allocations are migrated as history or recomputed; a Parity Run against SISJURI's allocation tables would prove either.
- SISJURI's allocation code and tables were not read for this summary; the Analytics research must read them (`/mnt/e/Projetos/sisjuriv11`) before the Spec.
