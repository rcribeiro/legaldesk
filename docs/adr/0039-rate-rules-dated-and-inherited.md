# Rate Rules: one dated model, inherited from the Rate Table to the Client, Matter and child Matter

> **Note (2026-11-30):** SISJURI's printed `CAD_PK_HISTORICO` and `FAT_VW_VALORHORAADVG` confirm §6.1, §7, §11 and the §12 migration of personal rates, which must be computed month by month (a personal rate is dropped in the month a Professional's Category change is inserted). Evidence: `docs/legacy/rate-exceptions-research.md` §6.

SISJURI v11 lets a billing clerk change a Professional's hourly rate on one Matter with **hourly-rate exceptions** ("Exceção Tab. Honor."): by Category or by Professional, as a fixed value, an amount, a percentage or "use the Category rate", stacked on or replacing each other, by month (`docs/legacy/rate-exceptions-research.md`). Firms rely on them, and LegalDesk 12 never implemented them (BKO 11 §3). They are also the most hated screens in billing: they exist only per Matter, live in four grids, rot when people change Category or leave, carry fixed values that age every year, and give no preview of what they change. The product owner approved "keep the power, cut the maintenance" (2026-11-29).

This ADR decides the model. How values are computed, stored and kept correct when rules change is ADR-0041.

## Decision

1. **One Rate Rule model** (glossary: Rate Rule) in the **Billing** module, next to the **Rate Tables** and each Matter's **Matter Rate Terms** (rate table and optional flat hourly rate or maximum hourly rate, by month; they stay on the Matter, whichever Billing Arrangements cover it, ADR-0045). Billing reads Professionals, their Periods and Time Entries through `TimeExpense.Contracts`, and Clients and Matters through `Legal.Contracts` (ADR-0007); its tables reference theirs with cross-module foreign keys (ADR-0031), so Billing registers after Legal and Time & Expense.
2. **Scope, from the farthest to the nearest:** a **Rate Table** (applies to every Matter that uses the table in that month), a **Client** (every Matter of the Client), a **parent Matter** (its child Matters, when they inherit), a **Matter**. A child Matter inherits its parent's rules unless its terms say it doesn't (`inheritParentRules`, default yes for new Matters; migrated child Matters get no, because SISJURI applies only a child's own exceptions, `CasoExcessaoProfFA.pas:186-216`). Inheritance follows the **legal Parent Matter** only (ADR-0024), never a Billing Arrangement's invoice presentation (ADR-0045 §6). SISJURI's mother/child (`pastamaefilho`) is migrated both as the legal Parent Matter and as an arrangement presented as one Matter (ADR-0045 Pre-load); migrated children still don't inherit Rate Rules by default. At Rate Table scope a rule can only target a Professional: a Category's value at that scope *is* the table.
3. **Target:** a **Category** or a **Professional**. A Professional rule matches time billed as that Professional (the Time Entry's billed-as Professional, as SISJURI's `cod_advg`).
4. **Adjustment:** **fixed rate**, **add an amount** (may be negative), **add a percentage** (may be negative, at least −100%), or, for a Professional only, **use the Category rate** (ignore the Professional's personal rate and earlier Professional rules; SISJURI rule `C`). Amounts carry the currency of the rule, which must be the rate table's currency for the rule to apply.
5. **Combination is explicit.** An amount or percentage either **stacks** on the value computed so far or **replaces** the earlier adjustments of its kind, applying to the value before them (SISJURI "Cumulativa?" S/N). A fixed rate and "use the Category rate" ignore the value so far, so they have no combination.
6. **Evaluation order** (exactly SISJURI's `fat_fn_calculavalorhora_CAD`, generalised to more scopes):
   1. **Base:** the Category's value in the Matter's rate table for the month (the Category from the billed-as Professional's Professional Period, ADR-0033), adjusted by the Rate Table's rule for that Professional (the table's personal rate, SISJURI `DETALHETABHONOR`).
   2. **Matter flat hourly rate** (SISJURI/LegalDesk 12 tariff `F`, "Único") replaces the base.
   3. **Category rules**, farthest scope first (Client, parent Matter, Matter). "Replace" applies to the value after step 2.
   4. **Professional rules**, farthest scope first. "Replace" applies to the value after step 2; "use the Category rate" restarts from the value after step 3 computed without the table's personal rate.
   5. **Matter maximum hourly rate** (tariff `L`, "Limite") limits the rate, then a **floor at zero**. It is not the Billing Arrangement's overall or per-invoice cap, which limits billed amounts at Pre-bill time (ADR-0045).
   Rates are exact decimals and are not rounded (SISJURI and LegalDesk 12 do not round the rate, BKO 11 §3).
7. **Dated by month.** A rule has a start month and an optional end month. Two rules with the same scope and target can't overlap (refused on save; the save locks the scope's row so concurrent saves can't both pass). History is the past rules themselves; there is no second "current" grid.
8. **Keep rules fresh, don't make the user hunt for them.** The Rate Rules screen and a Tenant-wide **Rules to review** list flag:
   - a **fixed rate older than the table**: an open fixed rate that started before the rate table's latest version in effect (suggests converting it to a relative adjustment);
   - a **stale Professional rule**: the Professional left, or their Category changed after the rule started;
   - a **currency mismatch**: an amount or fixed rate in a currency other than the Matter's table, so it doesn't apply.
   Relative adjustments are the default in the editor.
9. **Bulk tools:** apply a rule to all or some of a Client's Matters, copy rules from one Matter to others, end rules in bulk (filtered list → end month), export and import CSV (dry run first, row-level problems, all or nothing).
10. **Explain and preview.** "Explain this rate" shows, for a Matter, Professional and month, every step of item 6 with the rule or table row that produced it. Before a rule is saved, the editor previews its impact on Unbilled Time Entries and open Pre-bills (count, minutes, value before and after, by Matter and Professional). Billed entries are never affected (ADR-0041).
11. **Invoice Category.** A Professional rule may name the Category printed for that Professional on the Matter's Pre-bills and Invoices (SISJURI "Categoria Nova"); it never changes the rate.
12. **Migration, one to one:** `SSJR.CAD_EXCHONCATEG_HIST` and `SSJR.CAD_EXCHONPROF_HIST` become Matter-scope rules, keeping `F`, `V`, `P` and `C`, `CUMULATIVO` (S stack, N replace), months and the invoice Category; per-Professional rate table values that differ from the Category value (`DETHONOR_ANOMES`) become Rate Table rules (fixed). Every column is also archived (ADR-0029). Legacy overlaps are resolved month by month as SISJURI does (`MAX` of each column) and raise a Data Issue (ADR-0028).

## Considered options

- **Keep SISJURI's per-Matter exceptions as they are.** Rejected: it migrates the maintenance cost with the data; a rate 10% lower for a Client with 40 Matters stays 40 × N rows.
- **Drop exceptions, as LegalDesk 12 did.** Rejected: firms bill with them; dropping them changes invoices at Cutover.
- **Rules as CEL Formulas** (ADR-0023). Rejected for rates: arbitrary formulas can't be previewed, explained step by step, bulk-edited or checked for staleness, and billing must be auditable. A small closed set of adjustments covers every legacy case.
- **Nearest scope always wins, no stacking.** Rejected: SISJURI firms stack Professional rules on Category rules today ("Cumulativa?"), and a Client-wide rate reduction plus a Matter-specific premium need stacking.
- **Daily effective dates.** Rejected: rate tables, Matter terms, Professional Periods and legacy exceptions are all monthly; a day-level rule would value two entries of one month differently for no business reason.

## Consequences

- Billing owns rates and valuation; Time & Expense never stores a rate (ADR-0033 item 7 said "rates and valuation" were out of its scope).
- A Client-wide rule replaces dozens of Matter rows; migrated rules stay Matter-scoped until the Tenant consolidates them (a bulk "promote to Client" is a later tool).
- The meaning of the legacy `C` rule is settled from the code (research §5.1), and the stacking of "Cumulativa" over a Category `F` too (§5.2). The Domain Expert confirms the Spec; one question about `C` with a different Category remains, and only matters for Tenants whose Readiness Scan finds such rows.
- **Rate Rules are not discounts.** They change the hourly rate itself. A discount the Client must see on the bill is a Billing Arrangement discount, itemised on the Pre-bill and Invoice (ADR-0045 §5); a Tenant that wants the reduction visible uses that instead.
- Hour bands (SISJURI `CAD_TABELAHORA`, LegalDesk 12 rate table bands) and currency conversion work at Pre-bill time on top of these values; they are not Rate Rules.
