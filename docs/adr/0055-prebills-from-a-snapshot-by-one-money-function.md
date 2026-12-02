# Pre-bills: a snapshot of the arrangement, lines linked to items, one money function; open legacy pre-bills are not migrated

**Status:** Proposed 2026-12-01 for milestone 2 of the billing baseline. Builds on ADR-0045 (Billing Arrangements, discounts, Billing Issues), ADR-0047 (Pre-bill Batches), ADR-0041 as amended by ADR-0053 §8 (valuations from Billable Time) and ADR-0053 (Billing Review, hold setting). Extends ADR-0045 §5's rounding rule (product owner decision 35) to Payor splits. Behaviour, examples, Pre-load, Parity Run and plan: `docs/specs/prebill-emission.md` ("Spec").

> **Amended by ADR-0057 (proposed 2026-12-02):** §2's reserved line overrides are replaced by edits written to the Time Entry; §4's sums per rounding group may be taken by the database in set-based emission, every money rule staying in `PrebillMath`; the Context's description of LegalDesk 12 BackOffice is corrected (one open revision per review cycle, not a copy per change).

## Context

ADR-0045 decided that Pre-bills are emitted per Billing Arrangement, keep a snapshot of it, and itemise every discount; ADR-0047 decided how a batch runs them. What a Pre-bill **is** (its rows, what it copies, how it changes), **how its amounts are computed** and **what happens to the legacy pre-bills at Cutover** were left to this slice. The legacy systems answer them differently:

- SISJURI v11 deletes and re-inserts a pre-bill on every change (`pdGeraPreFatura`, `02 - Objetos BCSFaturamento Versao Atual.sql:9367-9372`), computes it in per-user working tables, rounds each Payor's share on its own (`:11888-11893`) and never applies the remainder of a spread discount (Suspect 7). Its fees are summed per "rounding group" (Caso, Professional, rate, Category, currency, index: `SSJR.FAT_VW_FATURAMENTO_TS_RESADVG`, `00 - Atualizacao.sql:2243-2254`).
- LegalDesk 12 BackOffice keeps a revision table and copies the whole composition (Matters, Payors, items) into each revision (`FAT_PREFAT_REV_BKO`, `FAT_PREFAT_ITEM_BKO`, `BackOffice LegalDesk 01 - Estrutura Dados.sql:7698-7859`), and reproduces SISJURI's rounding groups in its engine (`.ia/BackOffice/11-calculos.md` §2).

## Decision

1. **A Pre-bill is a header, Matter sections, lines, discount lines and Payor amounts, plus an immutable snapshot.** The snapshot (JSON) holds the arrangement's terms as the unit read them: Fee Type, currency, languages, office, attorney, presentation, Payors in order with shares, Invoice Contacts and per-Payor overrides **resolved to effective values**, discounts in force, fixed-fee terms, the coverage rows used. The Invoice reads Payors and contacts from it, never from the arrangement (ADR-0045 §9).
2. **Lines link to the items they bill and copy only what decides an amount**: the Billable Time, the valuation used (id, fingerprint, rate, currency, value, Category) and the conversion factor. Text that cannot change while the item is on the Pre-bill (Narrative, Activity Type, codes) is read from the item, which is locked (ADR-0053 §4). Review overrides (Billable Time, billable, billed-as, Narrative on the line) are nullable columns reserved for the Pre-bill review Spec.
3. **Items are linked through Time & Expense's contract inside the unit's transaction**, by locking the items read (per 500, `SELECT … FOR UPDATE`) and comparing versions before setting `on_pre_bill`; a mismatch retries the unit (ADR-0047 §5, §7). Which Pre-bill holds an item is answered by Billing's line index; Time & Expense keeps only its flag.
4. **One pure money function**, `PrebillMath` in `Billing.Domain`, computes every amount from the lines, the instalments and the snapshot: rounding groups as SISJURI and LegalDesk 12 do, then discounts in ADR-0045 §5's order, then Payor splits. **One rounding rule**, `Money.Round` (2 decimals, midpoint away from zero), applied only per rounding group, per discount per Matter and per spread part; totals are sums of rounded amounts. **One spreading routine**, `Allocation.Spread`, for discounts over Matters, amounts over Payors and (later) amounts over e-billing lines: each part rounded, the remainder whole to the largest part after conversion, ties to the earliest (lowest Matter code; first Payor). Emission, Pre-bill review, Check only and the Parity Run all call it; it is tested by conformance vectors (`tests/conformance/prebill-math.json`).
5. **History is an event log**, one row per change with before and after; lines are updated in place, never copied per revision.
6. **Open legacy pre-bills are not migrated as Pre-bills.** Their tables are archived (ADR-0029/0030); their items migrate Unbilled and not on a Pre-bill, with a Data Issue naming the legacy pre-bill, so the first platform batch rebuilds them from the migrated entries (whose review edits, Billable Time included, are already on the entries). Draft Invoices already sent to a Client and not yet invoiced or canceled are a Problem that blocks the Cutover.
7. **A Pre-bill Parity Run** replays SISJURI's invoices of the last twelve closed months through the same function, with the items, frozen values and Payor percentages of each invoice, and reports each comparison unit as equal, explained (Intentional Divergences: Payor cent, discount remainder, value typed on the print queue, terms changed since) or flagged (item missing, grouping differs, differs), in the Migration Report (ADR-0028).

## Considered options

- **Recompute the Pre-bill from the arrangement each time it is shown** (no snapshot). Rejected by ADR-0045 §9: a change to the arrangement would silently change open Pre-bills.
- **Copy the whole Pre-bill per revision** (LegalDesk 12). Exact history, but a reviewed 1,000-line Pre-bill becomes tens of thousands of rows; an event log with before and after values answers the same questions.
- **Copy every field of the item onto the line.** About three times the bytes per line for text that cannot change while the item is locked.
- **Compute amounts in SQL** (SISJURI's working tables). Untestable as a unit, provider-specific (ADR-0026), and business logic in the database (ADR-0003).
- **Round each Payor's share independently** (SISJURI). Payor Invoices would not add up to the Pre-bill; rejected for the same reason as decision 35.
- **Migrate open pre-bills** with their situations. SISJURI's eleven situations and LegalDesk 12's revisions have no faithful image without their review history, and SISJURI's totals live in per-user working tables; regenerating from the migrated entries is correct and explainable.

## Consequences

- New Billing tables (both migrations): `prebill`, `prebill_matter`, `prebill_line`, `prebill_discount`, `prebill_payor_amount`, `prebill_event`, `fixed_fee_instalment` (from `BA` §4.1), `prebill_parity`; and ADR-0047's `prebill_batch*` tables in their minimal M2 form.
- New contract `IPrebillItems` in `TimeExpense.Contracts`; `TimeEntriesPreload` stops marking entries of open legacy pre-bills as on a Pre-bill.
- New Permissions `prebills.view` and `prebills.cancel`; new Billing Issue codes `instalment-not-approved` and the temporary `billing-method-not-available`; new Tenant Settings `billing.instalmentLeadDays` and `billing.fixedFeeConsumesTime`.
- Glossary: **Fixed-fee Instalment**.
- Milestone 3 methods (Misto, Valor mínimo, caps, success fees, correction, conversion) plug new line kinds and steps into `PrebillMath` at the places the Spec reserves; each removes its `billing-method-not-available` case.
