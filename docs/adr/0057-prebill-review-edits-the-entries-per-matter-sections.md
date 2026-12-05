# Pre-bill review edits the Time Entries, per Matter section, on stored layered totals

**Status:** Proposed 2026-12-02. It rests on the product owner's recommendations of 2026-12-02, each a default for the owner to confirm and listed in the Spec's open questions, and on the owner's decisions of the same day:

- **LegalDesk 12's pré-fatura, classic and BackOffice, is the reference to enhance.** SISJURI is used only for amount computation and migration.
- Every LegalDesk 12 bulk action is brought over and improved.
- The rate at issue follows §9.
- The volume target is confirmed.

**Supersedes:**

- **ADR-0053 §4, last bullet:** an entry on a Pre-bill is frozen for everyone (§1, §2).
- **ADR-0053 §4, first bullet** (Approved freezes the record: day, Activity Type, Matter) **and ADR-0053 §5** (day changes and transfers are Cut-off checked), **for edits made from the Pre-bill review by its reviewers only** (§2b). *Revisão por caso* keeps ADR-0053 as it is.
- **The "target" half of ADR-0053 §7:** billed-as moves to the Pre-bill line (§3).

**Also:** amends **ADR-0053 §1** (a Defer split divides an entry's times), **ADR-0055 §2** (the reserved line overrides), **ADR-0055 §4** (where the sums are taken) and **ADR-0047 §8** (statements per unit). Corrects ADR-0055's Context and "Considered options" about LegalDesk 12 BackOffice. Keeps ADR-0055 §1 (the snapshot), §3, §4's single money function and rounding rule, and §5 (an event log, never a copy per revision). Behaviour, screens, permissions, volumes, examples and plan: `docs/specs/prebill-review.md` ("Spec").

## Context

A Pre-bill cannot be changed today. Its entries are locked (`TimeEntry.Locked`, ADR-0053 §4), the reserved override columns on its lines are always null (ADR-0055 §2), and the only way to correct one is to cancel it, edit the entries on Revisão por caso and generate it again. That loses the Pre-bill number and splits its history across two Pre-bills. Every legacy system lets the reviewer change a pre-bill in place (research for the Spec, `research-prebill-review-legacy` §2). The three do it in three ways:

- **SISJURI v11** writes the change to the time entry at once (`UPDATE rcr.time_sheet SET complemento`, `BCSFaturamento/Frames/OperacaoPreFatRevisaoResumidaFA.pas:1325-1330`). It then regenerates the whole pre-bill from the entries, keeping notes and flags (`uFuncoesOperacaoPreFatura.pas:489-584`; `02 - Objetos BCSFaturamento Versao Atual.sql:9331-9444`). Edits are never lost, because the entry holds them.
- **LegalDesk 12 classic** edits its own copy of the line. When the Matter is concluded, it writes the revised time, Narrative and billed-as back to the entry (`LD/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql:23537, 23700-23727`). Its asynchronous recalculation queue lost totals (`LD/.ia/superpowers/specs/2026-11-25-prefatura-fila-encaminhamento-servidor-design.md:80-94`). Re-sending a pre-bill to review deletes every review edit that was not concluded (`…Sync com Sisjuri.sql:21828-21851`).
- **LegalDesk 12 BackOffice** never touches the entry. It keeps **one open revision per review cycle**, edited in place (`FAT_PREFAT_REV_BKO`: `REVISAO_ABERTA`, `CICLO_REVISAO`, `CONGELADA_EM`; `LD/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql:7698-7731, 12955-12961`). It logs every act (`FAT_PREFAT_ATO_BKO`, :11122-11160) and every field before and after (`FAT_PREFAT_CAMPO_BKO`, :11197-11240). Each act recomputes synchronously under an optimistic version, with an idempotent request id (`LD/.ia/BackOffice/01-fluxo-e-contrato.md:66-83`).

**Correction to ADR-0055.** ADR-0055's Context and its option "Copy the whole Pre-bill per revision" say that BackOffice copies the whole composition into each revision, so that a 1,000-line pre-bill reviewed ten times becomes 10,000 line rows (also `docs/specs/prebill-emission.md` §3.2). The DDL cited above shows otherwise. BackOffice has one open revision per review cycle, edited in place, plus frozen milestones and a field-level act log. It is not a copy per action. ADR-0055 §5 still stands, because an event log is the lighter way to keep the same audit, but its size comparison overstated the legacy cost.

Every legacy system reviews a pre-bill **Matter by Matter**: a reviewer per Matter, delegation, "concluded" per Matter, and the pre-bill becomes *Revisada* (or *Revisada com restrições*) when the last one is concluded (`LD/Rule/Faturamento/PreFaturaAtualizaDados.cs:125-137`; `…Sync com Sisjuri.sql:23809-23810`).

The product owner also set a volume target: one Pre-bill with **1,000,000 lines, 500 Matters and 500 Payors**. Emission today reads and writes per 2,000 items. The Pre-bill page sends every Payor × Matter amount with the header. At that size the first takes hours and the second sends hundreds of megabytes (audit of 2026-12-02, §1.5).

## Decision

1. **Review edits are written to the Time Entry** (supersedes ADR-0053 §4, last bullet, and ADR-0055 §2's overrides). The billing fields a reviewer changes on a Pre-bill are written to the entry. They are Billable Time, Productive Time, Narrative, billed-as Professional, day, Activity Type and the billable flag. The Pre-bill line is then recomputed from the entry and its valuation. Each change is a history row of the entry, with the value before and after and the Pre-bill it came from. The line keeps the entry's **original** values from when it joined the Pre-bill, for "back to original" and the original-value hint. The reserved `override_*` columns are dropped. *Revisão por caso* and the Pre-bill review run **the same edit operations**, with the same rules, history rows and per-action Permissions, on two screens. Cancelling and generating again therefore keeps every edit, as in SISJURI.

2. **The entry lock follows the Pre-bill's reviewers** (supersedes ADR-0053 §4, last bullet). An entry on a Pre-bill stays `entry-locked` for its timekeeper and on every other screen. The Pre-bill's reviewers may still edit it through the Pre-bill, which writes to the entry inside Billing's transaction through a Time & Expense contract (`IPrebillItems`). Those reviewers are the section reviewer of its Matter and holders of `prebills.review-edit`. This holds while the Pre-bill is *Em revisão* and the section is not concluded, and while it is *Em ajuste* for `prebills.review-edit` holders (BackOffice `ALTERAR`). An entry marked Reviewed is read-only on the Pre-bill until its review is undone (LegalDesk 12, `revisao.js:1752`). Such an edit may change the day and Activity Type of a quality-Approved entry. The approval stays, and the edit is a history row of kind `prebill`. The reviewers may also **transfer** the entry to another Matter. If that Matter has a section on the same Pre-bill, the line moves there; otherwise the line leaves the Pre-bill and the entry is Unbilled on its new Matter. From *Encaminhada* on, nobody edits the entry until the Pre-bill is recalled to *Em ajuste*. Billed and Written Off entries stay frozen, as today.

   **2b. Approval and the Cut-off don't block a Pre-bill reviewer** (supersedes ADR-0053 §4, first bullet, and §5, for edits made from the Pre-bill review by its reviewers only). On the Pre-bill, a reviewer may change the day and the Activity Type of a quality-Approved entry, and transfer it to another Matter, and none of these is Cut-off checked. The approval stays, and each change is a history row of kind `prebill` with before and after.

   *Why.* By the time a Pre-bill exists, the month is usually closed, and correcting what the Client will be billed is billing work, not a change to the timekeeper's record. Refusing it would bring back the cancel → edit → regenerate loop this ADR removes. This is how LegalDesk 12 behaves:
   - its cut-off rules are business rules of the entry entity `Timesheet` only (`LD/Rule/Faturamento/TimesheetPeriodoCorteMensal.cs:18`; likewise `TimesheetPeriodoCorteData.cs:19`, `…NDias.cs:22`, `…Semanal.cs:21`);
   - the pre-bill review edits its own copy, `PreFaturaTimesheet`: the date in place (`LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/revisao.js:4145-4158`), the Activity Type (`LD/WebAPI/Utils/PreFaturaFilaUtil.cs:189-224`) and the Matter (`LD/WebAPI/Controllers/OData/PreFaturaCasoViewsController.cs:818-1000`);
   - those edits then reach the entry by trigger (`…Sync com Sisjuri.sql:32655-32709`), with no cut-off and no approval check.
   
   The guards that remain: the day must stay inside the Pre-bill's fees period, and the Matter's close date applies.

3. **Billed-as stays on the entry** (supersedes the "target" half of ADR-0053 §7). ADR-0053 §7 planned to move billed-as to the Pre-bill line. With write-back, the entry keeps it, and `time-entries.change-billed-as` changes it on both screens. The planned switch-over (`time-review-by-matter.md` plan step 9) is cancelled. The own-time refusal (`billed-as-own-time`) stays.

4. **A Defer split divides an entry's Billable Time only** (amends ADR-0053 §1). A reviewer may defer the part of a Matter's work above an amount to a later Pre-bill (LegalDesk 12 "acumular", `LD/Web/Utils/Faturamento/Calculations.cs:3656-3804`; `LD/.ia/BackOffice/11-calculos.md:296-370`).

   - **The original entry** keeps its Worked Time and Productive Time. Its Billable Time becomes the kept part.
   - **A new entry** carries the deferred part as Billable Time, with **Worked Time 0** and Productive Time 0. It copies the original's day, Professional, Matter, Activity Type, billed-as, Narrative, note, e-billing codes and both review states. It has no legacy key, so a Pre-load re-run never touches it. Each entry's history names the other.
   - **Totals:** daily totals, Hours Targets and productivity are unchanged. Worked Time still changes only by the worker. ADR-0053 §1 is amended only in that an entry may now have Worked Time 0 when it is the deferred half of a split.
   - **Cut-off:** not checked (§2b).

5. **Review is per Matter section, with LegalDesk 12's statuses.** Each section has a **Section Reviewer**, the current step of an ordered reviewer flow copied at generation from the Matter's route (LegalDesk 12 `FAT_PREFATURA_REVISORES`; *amended by ADR-0060*: Matter Reviewer first, and the Billing Arrangement, the Client and the firm default when the route gives nobody who may review). The review can be passed to the next or previous reviewer, delegated or taken over. Each section also has a state: pending, in review, returned, concluded, or concluded with restrictions. The Pre-bill takes BackOffice's states (`BKO/10-estados-e-regras.md:5-18`): in review, reviewed (with or without restrictions), *Em ajuste*, forwarded, and canceled. Deferred and removed lines stay visible on the Pre-bill, out of the totals, until it is forwarded, so they can be brought back, as in both LegalDesk 12 versions. Every act can be undone while the Pre-bill is in review, because the entries' history rows carry each act's values before it. The Pre-bill becomes *Revisada*, or *Revisada com restrições*, only when every section is concluded. A concluded section can be sent back to its reviewer with an instruction. A forwarded Pre-bill can be recalled to review, and recall keeps every line and entry linked. Concluding one section changes only that section. SISJURI's bug, where ticking one Matter marks every Matter (`BCSFaturamento/Forms/OperacaoPreFaturaF.pas:1636-1639`), is not ported.

6. **Totals are stored in layers and recomputed incrementally, with one global lock order.** The stored layers are the rounding group, the Matter section and the Payor total, plus a separate `prebill_totals` row. **Payor × Matter amounts are not stored** while the Pre-bill is under review: each Matter's split over its Payors is local to that Matter, a pure function of the section's stored amounts and the snapshot. It is computed on read for the requested page, through the same `PrebillMath` function, and materialised once when the Draft Invoice or Invoice is issued. The totals row is kept apart from the `prebill` header, which only state changes lock.

   - **An edit** recomputes, in the request, only what it touches: its rounding groups, its Matter (with `PrebillMath`, the one money function of ADR-0055 §4) and, by difference, the totals. Every total is a sum of stored rounded amounts, so the difference is exact. The edit locks only its own sections, in position order, then the totals row last. It is checked against the **section's content version**, so reviewers on different Matters never collide, and keyed by an **idempotent request id**.
   - **Amounts that span Matters** are never re-spread inline. These are the Misto allowance, the minimum top-up, caps, fixed-amount discounts and the Pre-bill-level discount. An edit only bumps a dirty generation, and one coalescing background job per Pre-bill re-spreads every section. The job never takes the header, and it runs again while the generation moves. Until it catches up, the screens show those amounts as *recalculando*, while each section's own hours and gross stay current. Forward, the last conclusion and issue lock the header and refuse while the generation is dirty.
   - **Bulk actions over a filter** run in the worker, in batches, with progress.
   
   Every path takes locks in the order arrangement → header → sections by position → entries → section rows → Payor totals → Cap Ledger → totals row, so the wait-for graph has no cycle (Spec §3.8.8). There is no lossy asynchronous queue of the kind behind LegalDesk 12 classic's wrong totals. The background job is idempotent, re-runs on a newer generation, and is checked nightly.

7. **Emission is set-based** (amends ADR-0055 §4 and ADR-0047 §8). A unit lets the database sum the exact values per rounding-group key. The rounding groups are taken over Billing's valuations joined with the unit's eligible items. The unit then runs `PrebillMath` on the groups and writes the lines with `INSERT … SELECT`. The database only **adds exact decimals and groups them**. Every money rule stays in `PrebillMath`, which receives group sums instead of single values and returns the same results: rounding, discounts, caps, Payor splits, the leftover cent and conversion. This is not business logic in the database (ADR-0003), and the conformance vectors still decide the amounts.

   The eligible items cross from Time & Expense to Billing through an **Item Stage**: a transaction-scoped table of ids and the few routing columns, filled by Time & Expense and read by Billing. It is a global temporary table on Oracle and a temporary table on PostgreSQL. Neither module reads the other's tables. Linking is one set-based `UPDATE` with a version check against the stage. Statements per unit become constant, about 30 whatever the size, instead of 20 plus 6 per further 2,000 items. Worker memory is bounded by groups and Payor totals, not by lines: about 100 MB at the target volume.

8. **The arrangement's terms stay frozen** (ADR-0055 §1 unchanged). The snapshot keeps the arrangement's terms frozen, and a review never changes it: Payors and shares, discounts, caps, currency and contacts. Review changes only the entries' billing fields and what the Pre-bill itself holds. That covers its lines, its reviewer discount lines and its instructions. Payor shares are not edited in review, as in every legacy system (`LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/Modal/pagador.modal.js:175-186`). Rates are not typed in review, as in both LegalDesk 12 versions (`LD/.ia/BackOffice/12-decisoes.md:42`). A line's value always comes from its entry's valuation.

9. **The Exchange Rate frozen on the Pre-bill is provisional.** When a Draft Invoice or an Invoice is issued (milestone 5), the user may update it to the rate for the date the arrangement's "Data do câmbio" setting names: the Pre-bill date or the issue date. There is no due-date option: a later adjustment belongs to Receivables (M7). The update is on by default when issuing from a Pre-bill and off when issuing from an approved Draft Invoice, and the issuer can always change it. Before confirming, the user sees the old and new rates and the old and new totals per Payor. One rate per issue. `PrebillMath` recomputes everything, re-reserving caps. (Owner decisions 2026-12-02.)

10. **Edit Total is the default review adjustment** (owner decision 2026-12-02, for the Domain Expert). It redistributes Billable Time in proportion to value, rounded to the time unit, with protected Activity Types left alone. Reviewer discount lines are also available. The entries' history keeps original and revised time, so e-billing can later show both when hours are audited.

## Considered options

- **Lines carry overrides; the entry never changes** (ADR-0055 §2 as reserved; BackOffice). The edits would be lost on cancel and regenerate, unless they were copied into the next Pre-bill by item, which is a second source of truth. Every report of billed time would also have to read Pre-bill lines instead of the entry's Billable Time. Rejected: the owner wants one place for billing fields, and SISJURI already works this way.
- **Write back at conclusion** (LegalDesk 12 classic). Two copies would disagree while the Matter is under review, and there would be a write-back step that can fail on its own. LegalDesk 12's lost-update incidents came from that seam.
- **Recompute the whole Pre-bill on every edit** (SISJURI "Refazer"). Simple, but a 1,000,000-line Pre-bill takes minutes per click.
- **An asynchronous recalculation queue** (LegalDesk 12 classic). Fast clicks, but wrong totals when notifications were lost.
- **One version for the whole Pre-bill.** Two partners on different Matters would refuse each other's saves all day.
- **Item by item emission at 1,000,000 lines.** 500 pages of 2,000, about 3,000 statements and hours of locks. The set-based unit does the same work in about 30 statements.
- **Let Billing join Time & Expense's table directly.** That breaks ADR-0007's isolation. The Item Stage carries only ids and routing columns, and each module touches only its own tables.

## Consequences

- **Time & Expense:**
  - new `productive_minutes` on `time_entry` (owned by `docs/specs/time-entries.md`);
  - `IPrebillItems` gains the review-edit, transfer, split, add and stage operations;
  - history kind `prebill`;
  - `TimeEntry.Locked` lets the Pre-bill's contract through.
- **Billing:**
  - new tables `prebill_group`, `prebill_payor_total`, `prebill_instruction`, `prebill_review_request` and `write_off`;
  - new columns on `prebill_matter` (reviewer, state, version) and on `prebill_line` (originals, Activity Type, state);
  - the `override_*` columns are dropped;
  - `prebill_payor_amount` is no longer written for Pre-bills under review (for open Pre-bills its rows backfill `prebill_payor_total` and are deleted after the migration asserts `SplitSection` reproduces them exactly; canceled and issued Pre-bills keep theirs); M5 materialises Payor × Matter at issue;
  - the line reads by section use `matter_position`.
- **Platform:** the Item Stage.
- **Permissions:**
  - new `prebills.review-edit`, `prebills.lower-total`, `prebills.raise-total`, `prebills.delegate`, `prebills.forward`, `prebills.recall` and `time-entries.change-activity-type`;
  - the reserved `time-entries.write-off` and `time-entries.edit-productive-time` ship.
- **Arrangement:** new setting "Data do câmbio".
- **Activity Type:** new flag "não ajustar ao editar total".
- **Tenant Setting:** `billing.exchangeRateAgeWarningDays`.
- **Glossary:** Section Reviewer, Edit Total, Defer, Write-off, Productive Time, Item Stage.
- `time-review-by-matter.md` plan step 9 is cancelled, and `billing-methods-m3b.md` §3.4 points to the Spec for the rate at issue.
