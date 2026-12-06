# Spec: Pre-bill review (edits on the Pre-bill, per-Matter sections, volume design)

**Status:** Proposed 2026-12-02. The defaults below are the product owner's recommendations of 2026-12-02. Each one marked *Default, owner to confirm* stands until the owner answers in §7. Items marked *Owner decision 2026-12-02* are decided:

- **LegalDesk 12 is the reference.** The review's screens, actions, statuses and permissions follow LegalDesk 12's pré-fatura, classic and BackOffice, and this Spec says where it goes beyond them. SISJURI is used only for amount computation (`PrebillMath`, the Parity Run) and migration. Review behaviour that only SISJURI has is left out unless LegalDesk 12 has it too; for example, typing a rate stays out.
- **Every LegalDesk 12 bulk action is brought over and improved** (inventory in §3.4.1).
- **The Exchange Rate at issue is settled** (§3.10).
- **The volume target is confirmed:** about 1,000,000 lines, hundreds of Matters and hundreds of Payors in one Pre-bill, with no compromise on UI/UX or performance.

**Screens: superseded by `docs/specs/prebill-review-ux-v2.md`** (owner approval, 2026-12-03). That Spec replaces §3.15 and amends `edited` in §3.1 (a line is edited when it differs from its originals now). Behaviour, rules, API and volumes stay here.

ADR-0057 records the decisions that bind other Features. This Spec follows:

- ADR-0055 (the snapshot and the one money function, amended by ADR-0057 §7);
- ADR-0053 (two reviews of time; §4 and §7 superseded in part by ADR-0057);
- ADR-0041 (valuation, revaluation and the "values changed" flag);
- ADR-0045 (arrangements, discounts, Billing Issues);
- ADR-0047 (batches; §8 amended by ADR-0057);
- ADR-0036 (Permissions);
- ADR-0026 (portable data);
- ADR-0048 (no OFFSET, exports in the worker).

It continues `docs/specs/prebill-emission.md` (`PE`), `docs/specs/prebill-batches.md` (`PB`), `docs/specs/time-review-by-matter.md` (`TR`), `docs/specs/time-entries.md` (`TE`), `docs/specs/billing-methods-m3.md` (`M3`), `docs/specs/billing-methods-m3b.md` (`M3B`) and `docs/specs/rates-and-valuation.md` (`RV`). Wording follows `GLOSSARY.md` and `docs/terminology.md`. Legacy evidence is cited as `file:line` (ADR-0014).

Abbreviations:

| Abbr. | Path |
|---|---|
| `LD` | `/mnt/e/Projetos/_trunk/LegalDesk` |
| `REVJS` | `LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/revisao.js` |
| `MODAL` | `LD/Web/Areas/Faturamento/Views/RevisaoPreFaturas/Modal` |
| `MODJS` | `LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/Modal` |
| `TSCTRL` | `LD/WebAPI/Controllers/OData/PreFaturaTimesheetViewsController.cs` |
| `CASOCTRL` | `LD/WebAPI/Controllers/OData/PreFaturaCasoViewsController.cs` |
| `CALC` | `LD/Web/Utils/Faturamento/Calculations.cs` |
| `SYNC` | `LD/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql` |
| `I04` | `LD/Banco de dados/Oracle/Instalação LegalDesk 04 - Dados Oficiais.sql` |
| `BKO` | `LD/.ia/BackOffice` |
| `BODDL` | `LD/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql` |
| `S11` | `/mnt/e/Projetos/sisjuriv11` |
| `BF` | `S11/BCSFaturamento` |
| `OPF` | `BF/Forms/OperacaoPreFaturaF.pas` |
| `FPA` | `SSJR.FAT_PD_ALTERAVALOR`, SISJURI's procedure as printed by `make legacy-structure` (code only, no rows) |
| `REVR` | `BF/Frames/OperacaoPreFatRevisaoResumidaFA.pas` |
| `UFOP` | `BF/Units/uFuncoesOperacaoPreFatura.pas` |
| `UFAT` | `BF/Units/uFaturamento.pas` |
| `OBJ` | `BF/Scripts/Atualizacao/02 - Objetos BCSFaturamento Versao Atual.sql` |

## 1. Status and scope

**In:**

- **What a reviewer can change on a Pre-bill, and how.** Edits are written to the Time Entry and the line is recomputed from it (ADR-0057 §1-§2). Per entry, or in bulk over a filter, a reviewer can:
  - change Billable Time, Productive Time, the Narrative, the billed-as Professional, the day, the Activity Type or the billable flag;
  - write off an entry, defer it, remove it back to Unbilled, or transfer it to another Matter;
  - add an entry, or put an entry back to its original values.
- **Edit Total** for a Matter, a Professional or the whole Pre-bill, and reviewer discount lines.
- Instructions and invoice texts.
- **Per-Matter sections:** Section Reviewer, delegation, section states, conclude, send back, and the roll-up to *Revisada* / *Revisada com restrições*.
- **Pre-bill states after review:** forward, recall and the guards on each.
- "Atualizar valores" (the review half of ADR-0041 §5).
- Cancel and regenerate, keeping the review's work.
- Permissions.
- **The volume design:**
  - set-based emission;
  - stored layered totals and incremental recompute;
  - paged screens;
  - background bulk actions;
  - query budgets;
  - the 1,000,000-line performance case.
- **The Exchange Rate at Draft Invoice and Invoice issue** (milestone 5 behaviour, decided here).
- The glossary entries.

**Out:**

- The Productive Time field itself: `TE` owns it (amendment of 2026-12-02); this Spec only edits it.
- Expenses and flat-fee services. They get their own Spec, but every action, table and screen here is designed to take expense lines the same way (§3.12).
- The Draft Invoice and Invoice themselves (M5): §3.10 is the rule they must follow when issuing.
- LEDES.
- Payor shares: never edited in review (§3.4).
- Rates: never typed in review (§3.4).
- Taxes.

**In plain words.** A partner opens the month's Pre-bill for a Client and sees a summary first: totals, Payors, who reviews each Matter and how far each review is. They open their own Matters one by one. On each, they can:

- cut or raise the hours that will be billed;
- polish the descriptions;
- move an entry to the right Matter;
- leave some work for next month;
- write off what the Client won't pay;
- type the amount they want this Matter to come to, and let the platform spread it over the hours.

Every change goes to the time entry itself. If the Pre-bill is cancelled and generated again, nothing is lost. The amounts update at once, for that Matter and its Payors only, so a partner on another Matter never waits or collides. When every Matter is concluded, the Pre-bill is *Revisada*, and the billing team forwards it for a draft invoice or for billing. The same holds for a Pre-bill of a million lines, 500 Matters and 500 Payors: the screen pages everything and never loads it whole.

## 2. Terms

New glossary entries proposed with this Spec, in `GLOSSARY.md` (Billing and Time sections) and `docs/terminology.md`:

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Section Reviewer | Revisor do caso na pré-fatura | Matter reviewer (on the prebill) | Revisor del asunto en la prefactura | The Professional who reviews one Matter section of a **Pre-bill**. Taken at generation from the Matter's route; can be delegated. LegalDesk 12 `FAT_PREFATURA_REVISORES` |
| Edit Total | Editar total | Adjust total | Ajustar total | Typing the amount a Matter, a Professional's work or the whole **Pre-bill** should come to. The platform spreads the difference over the **Billable Time** in proportion to value, rounded to the **Billing Increment** (LegalDesk 12 "Editar total do caso", `CALC:3587-3654`) |
| Defer | Acumular | Hold for later | Diferir | Taking work off a **Pre-bill** for a later one: whole entries, or everything above an amount, splitting the entry at the boundary (LegalDesk 12 "Acumulado", `CALC:3656-3804`) |
| Write-off | Write-off (W.O.) | Write-down | Castigo | Deciding that an unbilled **Time Entry** will never be billed. It becomes Written Off, with a reason and the value it had (LegalDesk 12 `FAT_WO`; SISJURI `WO_INCLUSAO`) |
| Productive Time | Tempo produtivo | Productive time | Tiempo productivo | The minutes of a **Time Entry** that count for productivity reports. Follows **Worked Time** until a reviewer sets it; never above it (LegalDesk 12 `HORA_PRODUTIVA`; owned by `TE`) |
| Item Stage | — | — | — | Internal. A transaction-scoped table of item ids and routing columns, through which one module hands a set of its records to another without either reading the other's tables (ADR-0057 §7) |

Section states, screen words:

| State | pt-BR | en | es |
|---|---|---|---|
| Pending | Pendente | Not started | Pendiente |
| In review | Em revisão | In review | En revisión |
| Returned | Devolvida | Returned | Devuelta |
| Concluded | Concluída | Done | Concluida |
| Concluded with restrictions | Concluída com restrições | Done with exceptions | Concluida con restricciones |

The Pre-bill states *Revisada* / *Revisada com restrições* are en "Reviewed" / "Reviewed with exceptions" and es "Revisada" / "Revisada con restricciones" (`docs/terminology.md`, Billing table).

Other screen words:

| pt-BR | en | es |
|---|---|---|
| Devolver ao revisor | Return to reviewer | Devolver al revisor |
| Delegar | Delegate | Delegar |
| Concluir revisão | Mark done | Concluir revisión |
| Voltar ao original | Restore original | Volver al original |
| Retirar da pré-fatura | Remove from prebill | Quitar de la prefactura |
| Instrução ao faturamento | Billing instruction | Instrucción a facturación |
| Texto da fatura | Invoice text | Texto de la factura |
| Atualizar valores | Update amounts | Actualizar importes |
| Atualizar câmbio | Update exchange rate | Actualizar tipo de cambio |

Spanish UI text uses *tú*; Matter is *asunto*.

## 3. Behaviour

### 3.1 What review changes, and where it is kept

*Default, owner to confirm (§7 O1):* **review edits write back to the Time Entry's billing fields.** On the entry, a reviewer can change:

- Billable Time and Productive Time;
- the Narrative;
- the billed-as Professional;
- the day;
- the Activity Type;
- the billable flag.

On the Matter, a reviewer can transfer the entry to another Matter.

Each change is made by the same operation that *Revisão por caso* uses (`TR` §3.4, §3.6). It applies the same rules and refusals, writes the same history row (kind `prebill`, with the Pre-bill number and before and after), and needs the same per-action Permission (§3.13). The two screens differ in two ways only:

- **Who.** On *Revisão por caso* the Matter route decides. On a Pre-bill, the Section Reviewer or `prebills.review-edit` decides (§3.2).
- **The lock.** An entry on a Pre-bill is editable only through that Pre-bill (ADR-0057 §2).

Changes the entry's record and billing states don't block on a Pre-bill:

- **Approved:** a reviewer on the Pre-bill may change the day and the Activity Type of a quality-Approved entry, and transfer it, without a Cut-off check. ADR-0057 §2b supersedes ADR-0053 §4 (first bullet) and §5 for edits made from the Pre-bill review by its reviewers only. *Revisão por caso* keeps ADR-0053 unchanged. LegalDesk 12 edits the day (`REVJS:4145-4158`) and the Activity Type (`PreFaturaFilaUtil.cs:189-224`) on the pre-bill. The approval stays, and a history row records the change.
- **Billing-Reviewed (LegalDesk 12 rule):** an entry marked Reviewed, on *Revisão por caso* or by *Marcar como revisado* on the Pre-bill, is read-only on the Pre-bill until it is unmarked (`entry-billing-reviewed`). LegalDesk 12 makes a reviewed line non-editable (`REVJS:1752, 1764`). Our improvement is in the refusal itself: it offers "Desfazer revisão e editar" in one step, when the User may undo the review.
- **Conclusion:** concluding a section marks its still-Pending entries Reviewed (`mark-reviewed`, source `prebill-conclude`), as LegalDesk 12 writes the reviewed flag back (`SYNC:32675-32676, 23088`). *Default, owner to confirm (§7 O4).*

**The line is recomputed from the entry.** After an edit, Billing values the edited entries in the request with the valuation engine, the same code the revaluation worker runs (ADR-0041; `RV` "Valuation"). It writes the new current valuation and its history row, then updates the line:

- minutes, billed-as, Category, invoice Category, rate, value, valuation id and fingerprint;
- day, Activity Type, billable state.

Then it recomputes the layers (§3.8). If the new valuation has a problem (no rate for the billed-as Professional's Category, no Professional Period), the edit is refused with the Billing Issue code (`missing-rate`, `missing-professional-period`), and nothing is saved. A Pre-bill never holds an unrated line. The revaluation message that the entry change also publishes finds the fingerprint unchanged and does nothing.

If the line's old valuation already differed from the entry's current one (the "values changed" flag, ADR-0041 §5), the edit takes the current one. The edit doesn't touch the header's `valuesChangedBy`: it lives on the header, which edits never lock (§3.8.8), so *Atualizar valores* (§3.8.5, plan step 14) recounts it.

**Originals on the line.** When an entry joins a Pre-bill (generation or *add*), the line copies the entry's values. These columns never change while the line is on this Pre-bill:

- `original_minutes` (the stored `billable_minutes`, null = followed Worked Time), and `original_billable`;
- `original_billed_as_id`, `original_matter_id`, `original_day`, `original_activity_type_id`;
- `original_value`.

They serve "Voltar ao original" and the "valor original" hint (LegalDesk 12 keeps them side by side, `LD/Model/.../PreFaturaTimesheet.cs:86-152`). The original Narrative is the `before` of the entry's first `prebill` history row since the line joined, so it is not copied onto 1,000,000 lines.

**New and changed Billing tables** (both migrations):

| Table | Change |
|---|---|
| `prebill_line` | Adds:<br>- the originals above;<br>- `activity_type_id`;<br>- `state` (`billable` / `non-billable` / `written-off`);<br>- `edited`: **the line differs from its originals now** (amended by `docs/specs/prebill-review-ux-v2.md` §8, built in its step 5): recomputed in every edit transaction by comparing the entry with the line's originals, so restoring a field, by *Voltar ao original* (whole line or one field, each by its own Permission) or by typing the original value back, clears it; marking reviewed changes no field and never marks it. Times compare as they bill (a stored time equal to the Worked Time it followed is the original). `changed_fields` (bitmask: Billable Time 1, Productive Time 2, billable 4, billed-as 8, day 16, Activity Type 32, Narrative 64) names what differs; the originals (now also the stored Productive Time and the SHA-256 of the Narrative, `original_narrative_hash`) are copied at the first edit and kept; `prebill_matter.edited_lines` counts the section's edited lines in the same transaction (no trigger, ADR-0003); a field kept for want of its Permission keeps the line edited;<br>- `entry_version` (for the set-based link, §4).<br>Drops `override_minutes`, `override_billable`, `override_billed_as_id`, `override_narrative`: always null, never exposed, audit §2.1 |
| `prebill_group` (new) | One row per rounding group (PE §3.6 step 1) and month when split by month. Columns: Matter position, billed-as, rate, invoice Category, rate currency, exchange-rate row, month, `lines`, `minutes`, `value_sum` (exact, `numeric(38,10)`), `amount` (`Money.Round(value_sum × factor)`) |
| `prebill_matter` | Adds:<br>- `reviewer_professional_id`;<br>- `state`;<br>- `concluded_by/at`, `restriction`;<br>- `minutes`, `lines`, `attention` (lines whose valuation changed since generation, lines above worked, open instructions);<br>- `recalculating`;<br>- `content_version` and `amounts_version` (§3.8.2);<br>- `spread_pending` (§3.8.4) |
| `prebill_totals` (new) | One row per Pre-bill: gross, discounts, net, expenses, total, `respread_generation`, `clean_generation`. It is separate from the `prebill` header, so amounts and state never share a row lock (§3.8.8). The header's existing total columns move here (migration copies them) |
| `prebill_payor_total` (new) | One row per Payor of the Pre-bill. Columns: gross, discounts, net, `net_payor_currency` (`M3B` §3.4). Each is the sum of that Payor's split of every section, computed in memory (§3.8.9) |
| `prebill_payor_amount` | **No longer written for Pre-bills under review** (§3.8.9). Payor × Matter amounts are a pure function of the stored section data and the snapshot, computed on read. The Invoice and Draft Invoice slices (M5) materialise them once, at issue, in their own rows. Migration: the rows of open Pre-bills backfill `prebill_payor_total` and are deleted only after the migration checks that `SplitSection` reproduces them exactly. A Pre-bill that differs keeps its rows, which its pages go on reading, and raises the Billing Issue `payor-split-mismatch`; the migration doesn't fail and checks the others. Canceled and issued Pre-bills keep their rows; the table stays for M5's materialisation, or is renamed then. Payor-specific discount lines (`prebill_discount` with a Payor) are dropped the same way and computed on read |
| `prebill_discount` | Source `reviewer` (new): a reviewer discount line (§3.5) |
| `prebill_instruction` (new) | §3.7 |
| `prebill_review_request` (new) | `Idempotency-Key` → outcome (§3.8.3). Kept 7 days |
| `write_off` (new) | §3.6 |
| `prebill` | Adds:<br>- states (§3.3);<br>- `exchange_rate_updated_at` (§3.10).<br>Its total columns move to `prebill_totals`, as do the bulk job's `recalculating` and `progress`, so no write path but a state change locks the header (§3.8.8) |

### 3.2 Sections and who reviews them

**Section Reviewer and the reviewer flow** (LegalDesk 12 `FAT_PREFATURA_REVISORES` with `ORDEM` and `REVISANDO`, `LD/Model/Models/PreFaturaRevisores.cs:16, 64, 97`).

Generation copies an **ordered reviewer flow** for each section: the Matter's **Matter Reviewer**, then its **Responsible Partner**, then its **Other Reviewers** in their stored order (`matter_reviewer.position`), each once (*Owner decision 2026-12-05, Q1*, reversing the 2026-12-02 order that put the Responsible Partner first; it follows SISJURI `NVL(revisor, socio_responsavel)`, `OBJ:9417`, and LegalDesk 12 `SYNC:5177`). When the Matter route gives nobody who may review, the flow comes from the next source of §3.2.1 (ADR-0060). Each must be an active Professional with a User **whose Profiles grant `prebills.review-own` or `prebills.review-edit`** (*Owner decision 2026-12-04*, §7 O11: "a lawyer is usually not able to review a Pre-bill unless they have a reviewer permission for that"); the others are left out, and the next one in the route takes their place. Whether a User holds it is read from all the Profiles they hold, not only the Active Profile, since they may switch to the reviewing one. The first in the flow is the Section Reviewer. A section with nobody in its flow has no reviewer. Only `prebills.review-edit` holders act on it, and the Pre-bill page shows it in the filter *Sem revisor*. The Other Reviewers of the Matter (`TR` §3.1) see the section under "Meus casos" but edit only if it is delegated to them or they hold `prebills.review-edit`. LegalDesk 12 also lets only the current reviewer edit (`REVJS:1794-1799`), and BackOffice does the same (`BKO/10-estados-e-regras.md:50-64`).

**Who may act on a section's lines:**

- its Section Reviewer, while the section is *Pendente*, *Em revisão* or *Devolvida* and the Pre-bill is *Em revisão*, **when their Active Profile grants `prebills.review-own`** at the time of the act (*Owner decision 2026-12-04*; it replaces the 2026-12-02 decision "the Section Reviewer acts without a `prebills.*` grant"). The per-action `time-entries.*` Permission is needed too (*Default, owner to confirm, §7 O1b*). A User whose Profile lost `prebills.review-own` stays the section's reviewer on record but can no longer act on it, nor see it through "Minhas revisões": a `prebills.review-edit` holder acts on it or delegates it (`prebills.delegate`). Flows and delegations read all of a User's Profiles, acting and seeing only the Active one (ADR-0036): a User who holds `review-own` only in another Profile is put in flows but sees and acts only after switching to it, and the refusal (`review-not-permitted`) says to switch Profile (profile menu, top right) or ask a Tenant Admin;
- a holder of `prebills.review-edit`, on any section in those states, with the per-action Permission.

**Own time** (ADR-0053 §6). The Section Reviewer may billing-edit their own entries on their section, because the section is their Matter route. Others may not, with the same codes as `TR` §3.4. Billed-as is never changed on one's own time.

**Moving the review along the flow** (LegalDesk 12 `AtualizarFluxoRevisores`, `CASOCTRL:1326-1432`; logged in `FAT_PREFATURA_LOG`):

- **Passar ao próximo revisor** (`DelegarProximoRevisor`, `REVJS:2524`): the current reviewer hands the section to the next in its flow. Their edits stay.
- **Devolver ao revisor anterior** (`DelegarRevisorAnterior`, `REVJS:2478`): the section goes back one step in the flow.
- **Delegar** (`DelegarRevisao`, `DelegarRevisaoEmLote`, `action.controllers.js:1149, 1160`): the Section Reviewer, or a holder of `prebills.delegate`, hands one section, many sections, or every section matching a filter to any active Professional with a User **who may review** (a Profile granting `prebills.review-own` or `prebills.review-edit`; otherwise refused with `reviewer-not-permitted`, and the dialog lists only those who may). The reason is optional (≤ 500). The new reviewer becomes the Section Reviewer. The previous one keeps read access through "Meus casos" until the Pre-bill is forwarded.
- **Assumir** (`Assumir`, `LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/Modal/acoes.prefatura.modal.js:496`): a holder of `prebills.delegate` who may review takes a section over as its reviewer.
- **Pedir segunda revisão** (*Owner decision 2026-12-04*, which named it *Concluir e pedir segunda revisão*; the label says what it does, since it concludes nothing: *Default, owner to confirm, §7 O11*; new, LegalDesk 12 has no such act): the Section Reviewer, or a holder of `prebills.delegate`, asks someone else who may review (usually a senior lawyer) to review the section again after them. It is offered on an open section and on a concluded one while the Pre-bill is in review. The section goes to *Em revisão* (a concluded one is reopened; the entries its conclusion marked Reviewed stay Reviewed, as on *Reabrir*), the chosen Professional is inserted in the flow right after the current step and becomes the Section Reviewer, so *Devolver ao revisor anterior* goes back to the first reviewer. The reason is optional (≤ 500). Event `second-review-requested` (from, to, by, reason, the state before). The second reviewer concludes the section as usual. The request itself records no conclusion (no `section-concluded` event) and marks no entry Reviewed: on an open section, entries are marked Reviewed only by the second reviewer's conclusion; on a concluded one, those its first conclusion marked stay Reviewed.

Each of these is an event (`delegated`, with from, to, by and reason) and needs no further Permission when it is one's own section moving along its flow. **Passar ao próximo revisor** and **Devolver ao revisor anterior** are refused with `reviewer-not-permitted` when the Professional at that step no longer may review: delegate instead.

**Section states:**

| From | Action | To | Who | Notes |
|---|---|---|---|---|
| Pendente | first edit on the section | Em revisão | automatic | as LegalDesk 12 `RevisaoIniciada`/`EmRevisao`, `TSCTRL:245-258` |
| Pendente, Em revisão, Devolvida, Concluída (±) | **Pedir segunda revisão** | Em revisão, with the chosen reviewer | Section Reviewer or `prebills.delegate` | The new reviewer must hold `review-own` or `review-edit`; event `second-review-requested` |
| Pendente, Em revisão, Devolvida | **Concluir** | Concluída | Section Reviewer or `review-edit` | Refused while the section is *Recalculando* (`recalculating`); LegalDesk 12 refuses while its queue holds rows, `CASOCTRL:485-486` |
| same | **Concluir com restrições** | Concluída com restrições | same | Needs a restriction text (≤ 2,000), which the billing team reads. LegalDesk 12 "Situação de retorno", `SYNC:23490-23493` |
| Concluída (±) | **Reabrir** | Em revisão | the Section Reviewer, while the Pre-bill is not forwarded | |
| Concluída (±) | **Devolver ao revisor** | Devolvida | `prebills.recall` | Needs an instruction (≤ 2,000), shown as a banner on the section until it is concluded again. BackOffice `AF`, `BKO/10-estados-e-regras.md:20-48` |

Concluding acts on **its own section only**: SISJURI's `fnAlteraRevisaoCaso` updates `PRE_FATPASTA` without a Matter filter (`OPF:1636-1639`), and that is not ported. Bulk conclude takes ≤ 500 sections, each answered on its own.

**Visibility.**

- A User whose Professional is the Section Reviewer of any section of a Pre-bill, and whose Active Profile grants `prebills.review-own`, sees that Pre-bill, all its sections read-only and theirs editable, even without `prebills.view`. LegalDesk 12's `byRevisor` filter works this way (`LD/WebAPI/Controllers/OData/PreFaturaViewsController.cs:63-77`). Without `prebills.review-own` (and without `prebills.view` or another review Permission) the Pre-bill is not visible to them, and the menu *Pré-faturas* is hidden.
- The Pre-bills list gets a tab **Minhas revisões**: Pre-bills with a section of mine that is not concluded. It needs `prebills.review-own` (or `prebills.review-edit`); without it the tab counts nothing.
- Amounts still need `billing.view-amounts` (`RV` §3). Without it, a reviewer edits times, texts and states but sees no money, and Edit Total is not offered.

### 3.2.1 Where a section's reviewers come from (owner decisions 2026-12-05, ADR-0060)

*Decided by the product owner on 2026-12-05 (Option B of the reviewer analysis; answers Q1 to Q6).* Each item below is built by the step of §8 named in brackets.

**Resolution order.** At generation each section takes its flow from the **first** source that gives at least one active Professional whose User may review (§3.2). A source whose people may all not review counts as empty, and the next one is tried:

| # | Source | Flow | Reviewer Origin |
|---|---|---|---|
| 1 | The Matter's route | Matter Reviewer → Responsible Partner → Other Reviewers in their stored order | `Matter` |
| 2 | A child Matter's parent Matter's route (Q4) | the same, read from the parent | `ParentMatter` |
| 3 | The reviewer list of the Billing Arrangement whose Pre-bill it is (ADR-0047) | the list's order | `Arrangement` |
| 4 | The Client's Responsible Partner | one step | `Client` |
| 5 | The firm default reviewer, Tenant Setting `billing.defaultPrebillReviewerId` | one step | `FirmDefault` |
| 6 | nobody | *Sem revisor* (§3.2) | `None` |

- **Each source replaces the ones after it; none is appended** (Q2): the arrangement list is used instead of the Matter route, not as a final sign-off after it. *Pedir segunda revisão* (§3.2) covers a sign-off by hand.
- **The origin is stored on the section** (`prebill_matter.reviewer_origin`, CHECK; the values in the table above, PascalCase as stored and as the API returns them) and shown as a chip next to the reviewer, except for `Matter` and `None` ("pelo caso pai", "pela regra de faturamento", "pelo sócio do cliente", "pelo revisor padrão do escritório"; en "from the parent matter", "from the billing arrangement", "from the client's responsible attorney", "from the firm's default reviewer"). Where *Cancelar e gerar de novo* copies the canceled Pre-bill's flows (§3.3), their origin goes with them.
- **Within a source, people who may not review are left out** and the next in that source takes their place (§3.2, unchanged).
- **Delegation, second review, next and previous** work on the copied flow, whatever its origin.

**The firm default reviewer** [R2]. A Tenant Setting of type `Id`: one active Professional with a User who may review (otherwise `reviewer-not-permitted` when saving it). **It is required before the first Pre-bill Batch** (Q3): while it is unset, requesting a Pre-bill Batch, or generating a Pre-bill another way, is refused with `default-reviewer-required` ("Defina o revisor padrão de pré-faturas em Administração › Configurações antes de gerar pré-faturas"), and the Tenant Settings screen explains, next to the field, why it is needed. It can be replaced but never cleared (a change that clears a saved one is refused with `default-reviewer-not-removable`; while none was ever saved, the settings screen shows `default-reviewer-required`). A saved default who later is deactivated, loses the User or loses the Permission stays saved, the settings screen shows a warning, and **it counts as no default** (decision 2026-12-05, under the owner's delegation): requesting a batch is refused with `default-reviewer-ineligible`. `GET /api/prebill-batches/readiness` (`prebill-batches.run`) returns the same refusal, `{refusal: null | {code, message}}`, so *Gerar pré-faturas* disables **Gerar** with the reason up front and *Cancelar e gerar de novo* asks before cancelling anything; re-runs of a batch go through the same check.

**Warn, never block a section** (Q3) [R2]. Generation never skips an arrangement over reviewers. Each section that reached nobody is counted on its unit (`prebill_batch_unit.sections_without_reviewer`): the batch page's summary warns with the total, each unit row shows its count as a link that opens that Pre-bill on *Casos* filtered by *Sem revisor* (`?view=all&show=matters&reviewer=none`; `view=all` keeps a User who reviews a section of that Pre-bill on the list instead of landing on their own section, §5.1), which lists the sections (Matter code and title), and `GET /api/prebill-batches/{id}/units?withoutReviewer=true` lists only those units. The Pre-bill page keeps the filter *Sem revisor*.

**The arrangement's reviewer list** [R3]. An ordered list of up to 10 Professionals on the Billing Arrangement (`billing-arrangements.md` §1.4), each an active Professional with a User who may review (422 `reviewer-not-permitted` on save, `too-many-reviewers` above 10, `duplicate-reviewer`). A saved member who later loses the Permission stays saved and is skipped at generation; the arrangement shows a warning. Changes are history rows of the arrangement.

**Child Matters** (Q4) [R2; the arrangement step R3]. Their own route, then the parent Matter's route, then the arrangement (which is the parent's, `billing-arrangements.md` §2 rule 16), then the Client's Responsible Partner, then the firm default. Only the direct parent is read (a child's parent is never itself a child, rule 16).

**"Quem revisará a pré-fatura" on the Matter** [R4]. The Matter's billing card shows, per arrangement that covers it this month, the flow generation would copy today, with its origin and a warning for each person on the route who may not review ("Bruno não pode revisar pré-faturas: o perfil não tem a permissão"). The Responsible Partner, Matter Reviewer and Other Reviewers pickers mark people who may not review with a badge. A Matter save is never refused over Profiles (ADR-0060 §4).

**Substituir revisor** [R5]. A holder of `prebills.delegate` and `matters.edit` (and `billing-arrangements.edit` for arrangement lists, `configuration.manage` for the default) replaces Professional X by Y in Matter routes (each role), arrangement lists and the firm default. Y must be an active Professional with a User who may review. A preview counts what would change per place ("12 casos como revisor do caso, 3 como outro revisor, 2 regras"), then the change runs: ≤ 500 records inline, more in the Worker in chunks of 500, each chunk one transaction with history rows. Where Y already is on a Matter route in another role, X is only removed. Open Pre-bills are not changed (their flows were copied).

**A reviewer who loses the Permission or leaves** (Q6) [R6]. They stay the reviewer on record on open Pre-bills (§3.2, unchanged). New filter *Revisor sem permissão* on the Pre-bill page: sections whose current reviewer is inactive, has no User, or whose User's Profiles no longer grant `prebills.review-own` or `prebills.review-edit`. Bulk on those sections: *Passar ao próximo que pode revisar* (skips steps who may not review; a section with no such step is left and counted) and *Delegar* (§3.2). The Pre-bills list shows the same count per Pre-bill.

**Pre-load** (Q5) [R7]. §6.

### 3.3 Pre-bill states and transitions

The states follow LegalDesk 12 BackOffice (`P, R, AF, EF, EM, ME, FT, C`, `BKO/10-estados-e-regras.md:5-18`; labels from `docs/terminology.md`):

| State | LegalDesk 12 | pt-BR | en | es | Arrives |
|---|---|---|---|---|---|
| `in-review` | P | Em revisão | In review | En revisión | PE (M2) |
| `reviewed`, `reviewed-with-restrictions` | R (classic: R; SISJURI 8/9) | Revisada / Revisada com restrições | Reviewed / Reviewed with exceptions | Revisada / Revisada con restricciones | **here** |
| `adjusting` | AF | Em ajuste | Returned for changes | En ajuste | **here** |
| `forwarded-draft`, `forwarded-invoice` | EM / EF | Encaminhada para minuta / para faturar | Ready for draft invoice / Ready to bill | Enviada a borrador / a facturar | **here** (and `PB` §3.3 skip review) |
| `canceled` | C | Cancelada | Canceled | Cancelada | PE |
| `draft-issued`, `invoiced` | ME / FT | | | | M5 |

| Transition | From → to | Who | Guards |
|---|---|---|---|
| Roll-up (automatic, in the transaction of the last conclusion) | Em revisão → Revisada (±) | — | Every section Concluída or Concluída com restrições. With restrictions when at least one section is (LegalDesk 12 `PreFaturaAtualizaDados.cs:125-137`; `SYNC:23809-23810`) |
| Back to review (automatic) | Revisada (±) → Em revisão | — | A section is reopened or returned |
| **Solicitar ajuste** | Em revisão, Revisada (±) → Em ajuste | `prebills.recall` | Instruction required (BackOffice `SOLICITAR_AJUSTE`). **Beyond LegalDesk 12:** it may name the sections to reopen. Those become *Devolvida* with the instruction, so each reviewer sees what to fix |
| **Retornar à revisão** | Em ajuste → Em revisão | `prebills.review-edit` | BackOffice `RETORNAR_PARA_REVISAO`, which needs `ALTERAR`. While a Pre-bill is *Em ajuste*, only `review-edit` holders edit it (`BKO/10-estados-e-regras.md:50-64`) |
| **Encaminhar** | Revisada (±) → Encaminhada para minuta / para faturar. With `prebills.review-edit`, also from Em revisão or Em ajuste, after a confirmation that names the sections still open | `prebills.forward` | BackOffice lets the current reviewer of any Matter forward (`BKO/10-estados-e-regras.md:20-48`); here it is a Permission. Guards:<br>- the Pre-bill is not *Recalculando* (LegalDesk 12 refuses while recalculation is pending, `CASOCTRL:485-486`);<br>- no pending `valuesChanged`, unless the forwarder chose "Atualizar valores" or "Manter valores" (event with reason; BackOffice asks the same for pending lines, `BKO/receitas/08-encaminhar-recolher-cancelar.md:40`).<br>An arrangement with `draftRequired` goes to *para minuta* only (`PB` §3.3). The entries' valuations freeze (ADR-0041 §5). Bulk forward of many Pre-bills from the list: `ConcluirRevisaoEmLoteGrid` (`I04:2882`) |
| **Recolher** (recall) | Encaminhada → Em ajuste | `prebills.recall` | Instruction and reason required (≤ 2,000). **Every line and entry stays linked; nothing is released** (BackOffice `RECOLHER_ANTES_EMISSAO`, `BKO/10-estados-e-regras.md:38`). Valuations thaw. Not allowed after `draft-issued`: the Draft Invoice Spec decides that (§7 O9) |
| **Cancelar** | any state up to Encaminhada → Cancelada | `prebills.cancel` | As PE §3.2: reason, entries released, instalments pending, Cap Ledger released. Lines that were deferred or removed (§3.6) are released with their marks. Written-off entries stay Written Off |
| **Cancelar e gerar de novo** | as Cancelar, then a one-arrangement batch | `prebills.cancel` + `prebill-batches.run` | **Beyond LegalDesk 12**, whose re-send deletes unconcluded review work (`SYNC:21828-21851`). Here the edits are on the entries, so the new Pre-bill bills them. Its unit also copies the canceled Pre-bill's:<br>- **reviewer discount lines** and **instructions**, for the Matters it bills again (Pre-bill, Matter, line and Payor level, by Matter and entry id);<br>- **reviewer flows**, as the sections' initial reviewers.<br>The event says "copiado da pré-fatura N". Sections start *Pendente* |

### 3.4 Actions on entries and lines

Every action takes **a list of lines** (≤ 500, synchronous) or **a filter** (any size; background above 500, §3.9). Every action also offers **Prévia**: the count, and the exact change in amounts per section, per Payor and in total, computed without saving (§3.8.6). Each line is answered on its own: `{ lineId, ok, code }`. The passing ones are saved in one transaction per section. Every act can be undone (§3.8.7). Per-action Permission is in §3.13.

| Action | What changes | Effect on the Pre-bill | Refusals (beyond route, Permission, state) | LegalDesk 12 |
|---|---|---|---|---|
| Mark reviewed / undo | entry `billing_review_status` (`TR` §3.4) | a Reviewed line is read-only on the Pre-bill (§3.1) | `entry-rejected` | `MarcarRevisado`; BackOffice `MARCAR_REVISADO`, `MARCAR_REVISADO_LOTE` |
| Billable Time | entry `billable_minutes` (typed, rounded **up** to the Billing Increment, 0–1,440, may exceed worked; `null` = follow). A justification is needed when `timeExpense.justifyBillableCuts` is on. *Zerar* sets it to 0 | line recomputed | `out-of-range`, `justification-required` | `HORA_REVISADA` (`PreFaturaTimesheetHoraProdutiva.cs:281-322`); `ZerarLancamento` (`TSCTRL:848-913`); BackOffice `ALTERAR_TEMPO`, `ZERAR_TEMPO_LOTE` |
| Value of a line | the typed amount is turned into Billable Time: Edit Total with a one-line scope (§3.5) | line recomputed | as §3.5 | BackOffice `ALTERAR_VALOR_LANCAMENTO` (`BKO/11-calculos.md` §4) |
| Productive Time | entry `productive_minutes` (§3.11) | none on amounts | `productive-above-worked` | `_Timesheets.cshtml:266-292`; BackOffice `ALTERAR_TEMPO_PRODUTIVO` |
| Narrative | entry `narrative` (≤ 4,000, not blank) | none on amounts | `blank`, `too-long` | `EditarLancamento`; `SYNC:23537`; BackOffice `EDITAR_DESCRICAO_LANCAMENTO` |
| Billed-as | entry `billed_as_professional_id` (active Professional) | revalued (another Category and rate) | `billed-as-own-time`, `missing-rate` | queue action TP (`PreFaturaFilaUtil.cs:177-181`), re-rated (`SYNC:23060-23109`); BackOffice `TROCAR_PROFISSIONAL` |
| Day | entry `worked_on` | revalued (another month may change the rate); line keeps its section | the new day must be in this Pre-bill's fees period and in a month this arrangement covers for the Matter (`not-in-period`, as LegalDesk 12 `REVJS:4145-4158`). Matter close date. **No Cut-off check** on a Pre-bill (ADR-0057 §2b, which supersedes ADR-0053 §5 for Pre-bill review edits; LegalDesk 12's cut-off rules apply to the entry entity `Timesheet` only, `LD/Rule/Faturamento/TimesheetPeriodoCorteMensal.cs:18`, never to the pre-bill copy) | inline date edit; BackOffice `TROCAR_DATA` |
| Activity Type | entry `activity_type_id` (active) | revalued (a rule may target the Activity Type, ADR-0039). When the new type is non-billable, the line becomes non-billable. When it **zeroes Billable Time** (new Activity Type flag `zeroesBillableTime`, LegalDesk 12 `CAD_TIPOATIVIDADE.ZERA_TEMPO_REVISADO`, `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql:4042`; `LD/Rule/Faturamento/TimesheetAtividadeNaoCobravel.cs:128-138`), Billable Time becomes 0, and time edits on that line are refused (`activity-zeroes-time`; LegalDesk 12 tracks the flag in `edit.timesheet.js:398-424`). This ships the flag that `TR` §1 reserved, with list fields and Pre-load | — | queue action TV (`PreFaturaFilaUtil.cs:189-224`); BackOffice `TROCAR_TIPO_ATIVIDADE` |
| Billable flag | entry `billable`. Marking non-billable optionally takes a reason, which becomes a line instruction. The reason can be made required by the Tenant Setting `billing.reasonForNonBillable`; this also covers LegalDesk 12's *indevido*, §3.4.1 | non-billable: line state `non-billable`, out of the totals, **kept on the Pre-bill** and visible (struck through), entry still linked (`BKO/12-decisoes.md:41`). Billable again: back in | at least one billable line must remain on the Pre-bill (`last-billable-line`: "cancele a pré-fatura", `TSCTRL:786-799`) | `MarcarTimesheetNaoCobravel` (`TSCTRL:385-510, 765-846`); BackOffice `MARCAR_NAO_COBRAVEL`, `VOLTAR_COBRAVEL` |
| Write-off / undo | §3.6 | line state `written-off`, out of totals, kept visible | `last-billable-line` (`BKO/09-wo.md:23`); reason required | `MarcarTimesheetWO`, `WoTimesheetEmLote` (`TSCTRL:571-763`; `REVJS:4745-4841`) |
| Defer (*Acumular*) / undo | §3.6 | line state `deferred`, out of totals, kept visible until the Pre-bill is forwarded or canceled, then released | `last-billable-line` | `MarcarTimesheetAcumulado`, `MarcarAcumuladoTimesheet`, `TotalPreFaturaCasoAcumular`, `TotalPreFaturaAcumular` (`CALC:3656-3804`); BackOffice `ACUMULAR_*`, `DESACUMULAR_LANCAMENTO`, `DESFAZER_ACUMULAR_*` |
| Remove (*Retirar da pré-fatura*) / undo | as Defer, with no date (§3.6) | as Defer | `last-billable-line` | classic "Acumulado" leaves the pre-bill at conclusion (`SYNC:23716-23727`) |
| Transfer | entry Matter, plus e-billing codes when the target's Profile requires them (ADR-0037; `CASOCTRL:898-956`). A set Billable Time is cleared (`TR` §3.2 rule 4) | the target Matter has a section here and this arrangement covers it for the entry's month → the line moves to that section, revalued. Otherwise the line leaves the Pre-bill and the entry is Unbilled on the target | target blocked or closed. A target Matter that bills nothing (no fees coverage, or fees billing stopped) is allowed when the Tenant Setting `billing.allowTransferToNonBillingMatter` is on (default on; LegalDesk 12 `PERMITE_LANC_CASO_NCOBRAVEL`, default `S`, `LD/Banco de dados/Oracle/Atualização LegalDesk 04 - Dados Oficiais.sql:14370`). No Cut-off check (ADR-0057 §2b). `transfer-currency` when the target's Rate Table currency differs from the Pre-bill's groups. Transfer out of the Pre-bill is allowed by default (LegalDesk 12 makes it a preference, `PERMITE_TRANSFERIR_CASOS_PARA_FORA_DA_PREFATURA`, `I04:7282`; *Default, owner to confirm, §7 O8*). LegalDesk 12 also keeps a line only when the target has the same reviewer; here any section of the Pre-bill takes it, and its reviewer sees it marked "transferido" | `TranferirTimesheet` (`CASOCTRL:818-1000`); BackOffice `transferir-caso` (`BKO/receitas/07-transferir.md:49-61`) |
| Add entry | pick Unbilled, billable entries of a section's Matter in months this arrangement covers (any period); or record a new one, or copy a line into a new entry (`time-entries.record-on-review` rules, Cut-off checked as a new entry) | entry linked, valued, new line in the section | entry on another open Pre-bill, not covered, locked | `AdicionarNovosLancamentos`, `IncluirLancamento`, `CopiarLancamento` (`TSCTRL:1045-1063, 108-196`); BackOffice `INCLUIR_LANCAMENTO`, `CRIAR_LANCAMENTO` |
| Back to original | entry fields set back to the line's originals (Billable Time, billable, billed-as, day, Activity Type; Narrative and Productive Time from history), each only when the User holds the Permission that changes it (§3.13); the others stay and the line's answer names them (`kept`). Not the Matter: a transfer is undone by transferring back. For a line, a section, a Professional, a filter or the whole Pre-bill | line recomputed | — | `VoltarValorOriginalCaso`, `VoltarValorOriginalPreFatura` (`CALC:3243-3310`); BackOffice `VOLTAR_LANCAMENTO_ORIGINAL`, `VOLTAR_CASO_ORIGINAL`, `VOLTAR_PREFATURA_ORIGINAL` |

**Never in review** (ADR-0057 §8):

- **Rates.** There is no rate field. A line's value is always its entry's valuation. Neither LegalDesk 12 version lets anyone type a rate (`BKO/12-decisoes.md:42`; classic re-rates, `SYNC:23060-23109`).
- **Worked Time.** Only the worker changes it. The Defer split moves Billable Time only; the original entry keeps its Worked Time (ADR-0057 §4).
- **Payor shares and Payor terms.** These come from the snapshot (`LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/Modal/pagador.modal.js:175-186`; BackOffice's `EDITAR_PAGADOR` has no route, `BKO/07-o-que-nao-esta-pronto.md:22`).

#### 3.4.1 Every LegalDesk 12 pré-fatura action, and how ours is better

This inventory covers:

- the screen actions of `PreFaturaView`, registered in `I04:2514-2662, 2882, 3053, 3191, 3251`;
- the grid and multi-select handlers in `LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/` (`REVJS` = `revisao.js`, `ACT` = `action.controllers.js`, `MOD` = `modal.controllers.js`);
- the BackOffice acts (`BKO/07-o-que-nao-esta-pronto.md:22`, `BKO/03-permissoes.md`, `BKO/receitas/`).

Expense (*Despesa*) and flat-fee service (*Tabelado*) variants of each action come with those item kinds (§3.12). Every action below takes them the same way.

Improvements that apply to **every** row, so they are not repeated in the table:

- **Filter-wide.** An action applies to the selected lines **or to every line matching the grid's filter**, with no size cap. LegalDesk 12 acts on the loaded page; BackOffice caps bulk acts at 20 (`BKO/04-configuracao.md:45-46`).
- **Preview.** It previews the exact amount impact before applying.
- **Undo.** It can be undone (§3.8.7).
- **Progress.** It shows progress for large sets (§3.9).
- **Keyboard.** It is reachable from the keyboard (shortcut list in §3.15).
- **Answers.** It answers per line, saying why a line was refused.
- **Synchronous.** It recomputes synchronously, never through a queue that can lose totals (`CALC:32, 86-96`).

| LegalDesk 12 action (file:line) | Ours | Better because |
|---|---|---|
| `MarcarRevisado` "Revisar todos os timesheets" (`ACT:435`; `I04:2534`); BackOffice `MarcarComoRevisado`, `MarcarTodosComoRevisado`, `MARCAR_REVISADO_LOTE` | Mark reviewed / undo | the same state as *Revisão por caso*, so a line reviewed there arrives reviewed |
| `MarcarCasoComoRevisado`, `MarcarCasoComoRevisadoEmLote` (`ACT:1461, 1180`); BackOffice `MARCAR_CASO_REVISADO` | Mark every line of one or many sections reviewed | many sections in one act |
| `MarcarCasoRevisadoProximo` / `Anterior` (`ACT:1386, 1395`) | "Marcar revisado e ir ao próximo / anterior caso" | keyboard (Alt+↓ / Alt+↑), and it follows the list's sort and filter |
| `ConcluirRevisao` "Enviar para o faturamento" (`REVJS:2236`; `CASOCTRL:457-535`); BackOffice `CONCLUIR_CASO` | Concluir (± restrições) | a restriction is a free text, not a code from a list |
| `ConcluirRevisaoEmLote`, `ConcluirRevisaoEmLoteGrid` (`ACT:1169`; `I04:2590, 2882`) | Bulk conclude sections; bulk forward Pre-bills from the list | each answered on its own |
| `DelegarRevisao`, `DelegarRevisaoEmLote` (`ACT:1149, 1160`); BackOffice `DELEGAR_CASO` | Delegar | sections by filter ("todos os casos do Sócio X") |
| `DelegarProximoRevisor`, `DelegarRevisorAnterior` (`REVJS:2524, 2478`) | Passar ao próximo / Devolver ao anterior (§3.2) | shown with the whole flow and who is on it |
| `Assumir` (`acoes.prefatura.modal.js:496`) | Assumir | audited with a reason |
| `EditarLancamento`, `EditarTimesheet`, `EdicaoInplace` (`REVJS:2047`; `I04:2622-2632`); BackOffice `Update` | Inline edit of Billable Time and Narrative; edit dialog for billed-as, day, Activity Type and Productive Time | each change is a bulk action too (for example, day or Activity Type for 300 lines); the "original" hint on every edited cell |
| `ZerarLancamento` (`REVJS:1256`; `TSCTRL:848-913`); BackOffice `ZERAR_TEMPO_LOTE` | Billable Time 0 (*Zerar*) | no 20-item cap |
| `MarcarTimesheetNaoCobravel`, `MarcarNaoCobravelTimesheet` (`ACT:731`; `I04:2564, 2596`) | Billable flag | the line stays visible out of the totals, as BackOffice, instead of disappearing |
| `MarcarIndevido`, `MarcarTimesheetIndevido` (`REVJS:1139, 1219`; `TSCTRL:393-444`) | Non-billable with reason | One state instead of two. LegalDesk 12's *indevido* differs from non-billable only by the optional observation (`PREFAT_REQUERER_OBSERVACAO_AO_MARCAR_INDEVIDO`), which the setting `billing.reasonForNonBillable` keeps. BackOffice dropped *indevido* (`BKO/12-decisoes.md:9`) |
| `MarcarTimesheetWO`, `WoTimesheetMenu`, `WoTimesheetEmLote` "W.o em todos" (`REVJS:4745-4769`; `TSCTRL:571-763`) | Write-off / undo | over the filter (not only "all"), with a preview of the amount, and undoable while in review. LegalDesk 12 runs a 30-minute transaction in chunks of 1,000 (`TSCTRL:596, 610-614`); ours runs in batches with progress |
| `MarcarTimesheetAcumulado`, `MarcarAcumuladoTimesheet`, `MarcarAcumulado` (`ACT:483, 619`; `I04:2542, 2570, 2594`); BackOffice `ACUMULAR_LANCAMENTO`, `DESACUMULAR_LANCAMENTO` | Defer / undo | an optional "adiar até" month; stays visible until forward |
| `TotalPreFaturaCasoAcumular`, `TotalPreFaturaAcumular` (`I04:2634, 2640`; `CALC:3656-3804`); BackOffice `ACUMULAR_CASO`, `ACUMULAR_PREFATURA`, `DESFAZER_ACUMULAR_*` | Acumular acima de (section, Pre-bill, or a Professional) | a preview lists the lines kept, split and deferred. The split moves Billable Time only: the original keeps its Worked Time (ADR-0057 §4) |
| `TranferirTimesheet` (`ACT:1057`; `CASOCTRL:818-1000`); BackOffice `transferir-caso` | Transfer | by filter; the target picker shows whether the line stays on this Pre-bill and at what amount before confirming |
| `AdicionarNovosLancamentos`, `IncluirLancamento`, `CopiarLancamento` (`MOD:893`; `REVJS:2063, 2089`); BackOffice `INCLUIR_LANCAMENTO`, `CRIAR_LANCAMENTO` | Add entry: pick, record new, copy | candidates paged and filtered, picked by filter ("todas as horas de dezembro deste caso") |
| `EditarTotalCaso`, `EditarTotalPreFatura`, `EditarTotalProfissionais` with directions `TotalPreFatura[Caso]Reducao/Acrescimo` (`REVJS:2814, 2915, 2925`; `I04:2636-2644`); BackOffice `ALTERAR_VALOR_CASO`, `ALTERAR_VALOR_PREFATURA`, `ALTERAR_VALOR_LANCAMENTO` | Edit Total for a line, section, Professional (in a section or across the Pre-bill) or the Pre-bill; `lower-total` / `raise-total` | a preview per line before applying, with the residue shown |
| `VoltarValorOriginalCaso`, `VoltarValorOriginalPreFatura` (`REVJS:2173, 2203`); BackOffice `VOLTAR_*_ORIGINAL` | Back to original | also per line, Professional or filter |
| `ClickInstrucoesRevisao/Caso/Lancamento/ParcelasFixo`, `InstrucoesRevisao/Caso/Lancamento/ParcelasFixo` (`MOD:108, 141, 178, 219`; `I04:2518-2532`); `EditarInstrucaoAdiantamento` (`REVJS:3013`); BackOffice `REGISTRAR/EDITAR/EXCLUIR_INSTRUCAO` | Instructions at Pre-bill, section, line, Payor and instalment level (§3.7) | an instruction can be added to every line of a filter; open instructions count in the section's "atenção". The advance (*adiantamento*) instruction comes with advances (Receivables) |
| `ComporRedacao`, `ComporRedacaoCaso` (`ACT:1107, 1117`) | Invoice text: "Compor a partir das descrições" | the composed text is previewed and edited before saving |
| `ReplicarRedacaoCaso`, `ReplicarRedacaoPreFatura` (`ACT:1302, 1312`) | Invoice text: "Replicar para os casos" / "Salvar no caso" | applies to sections by filter |
| `FraseServico`, `ClickFraseServico` (`MOD:561, 570`) | Invoice text of kind `service-phrase` (§3.7) | printed by the Service Tax Invoice slice (M5), which reads it from the Pre-bill |
| `TraduzirLancamento` (`REVJS:899`) | Narrative edit in the invoice language | **Machine translation deliberately left out for now.** It would send Client narratives to an outside service, which needs a provider approved for data residency (ADR-0011) and licence (CLAUDE.md). Until one is approved, the reviewer edits the Narrative |
| `Pagador`, `ClickPagador` (`MOD:506, 515`) | Pagadores tab: each Payor's terms, contacts and amounts; Payor-level instructions | paged for 500 Payors. Payor shares stay read-only, as in LegalDesk 12 (`pagador.modal.js:175-186`). The Payor's due date is set when the Draft Invoice or Invoice is issued (M5), as LegalDesk 12 only carries it to SISJURI's issue |
| `VisualizarResumoProfissionais` (`MOD:1036`) | Profissionais tab | across all sections, paged, and each row opens the lines filtered by that Professional |
| `Acompanhamento` (`index.js:99`) | Histórico tab | paged, and filtered by section, User or action |
| `ResumoPosicaoFinanceiraCaso` (`MOD:1158`) | link to the Matter's financial position | arrives with Receivables (`PLAN`); until then the link is not shown |
| `ObservacaoClienteCaso` (`I04:2538`) | the Client's and the Matter's billing notes shown in the section header | read from Legal, never copied |
| `DocContrato` (`ACT:1126`), `RecuperarDocumento` (`I04:2558`) | link to the arrangement's documents | arrives with documents on the arrangement; until then not shown |
| `Report` (`I04:2608`) | Print the Pre-bill (PDF) | built in the worker and downloaded by signed link (ADR-0048); same layout as the `PB` §3.3 PDF package |
| `AlterarVisualizacaoTempo` (`I04:2626`) | hh:mm or decimal hours | a User Preference, remembered |
| `ExibirTotalPorMoeda` (`I04:3191`) | Pre-bills list: totals per currency | shown in the list's summary |
| `MarcarRevisadoParcelasFixo`, `MarcarParcelasFixoAcumulado`, `EditarTotalParcelasFixo` (`ACT:1008`; `REVJS:1069, 2970`) | instalment lines: mark reviewed, defer, Edit Total over instalments | the same actions as time lines. Edit Total on instalments changes the instalment's billed value on this Pre-bill only (the arrangement's terms stay frozen, ADR-0057 §8), with `lower-total` / `raise-total` |
| `Revisar` (`index.js:81`) | Open the Pre-bill | "Minhas revisões" tab |
| Expense and flat-fee variants: `MarcarDespesa*`, `MarcarTabelado*`, `TranferirDespesa/Tabelado`, `WoDespesa/TabeladoEmLote` (`I04:2544-2580, 2598-2600, 2616-2618, 2652-2662`) | the same actions on those line kinds | with their Specs (§3.12) |
| BackOffice `SOLICITAR_AJUSTE`, `RETORNAR_PARA_REVISAO`, `RECOLHER_ANTES_EMISSAO`, encaminhar, `CancelarPreFatura` | §3.3 | per-section return, and cancel-and-regenerate that keeps the review |
| BackOffice "revalorizar pendente" (`BKO/receitas/09-revalorizar-pendente.md`) | Atualizar valores (§3.8.5) | covers every line whose valuation changed, not only unrated ones |
| BackOffice `EDITAR_PAGADOR` (no route) | **Left out on purpose** | Payor shares are the arrangement's terms, frozen by the snapshot (ADR-0057 §8). LegalDesk 12 classic doesn't edit them either |

**Beyond LegalDesk 12** (kept because the owner asked on 2026-12-02):

- **Reviewer discount lines (§3.5).** LegalDesk 12 shows discounts read-only in review (`rightbar.revisao.js:101-128`). Edit Total, not the discount, is the Tenant default (§3.5, decided 2026-12-02).
- **Exchange-rate update at issue (§3.10).**
- **Generic undo of any act (§3.8.7).**

### 3.5 Edit Total and reviewer discount lines

Both ship. **Decided 2026-12-02 (product owner, for the Domain Expert): Edit Total is the Tenant default.** It redistributes Billable Time in proportion to value, rounded to the time unit, with protected Activity Types left alone. Reviewer discount lines are also available. The Tenant Setting `billing.reviewTotalAdjustment` takes three values:

- `time`: the default; the screen offers Edit Total first, and the discount line in its menu;
- `discount`: the discount line is offered first;
- `both`: the reviewer chooses each time.

**Hour auditing.** Edit Total changes the hours the Client sees. The entry's history keeps the original and the revised time of every line (§3.1 originals, §3.16), so a later e-billing export (LEDES, ADR-0038) can show both when a Client audits hours.

The evidence behind the decision:

- **Both LegalDesk 12 versions redistribute time:**
  - classic: `CALC:3587-3654` for a Matter, `CALC:1201-1290` for a Professional;
  - BackOffice: `BKO/11-calculos.md:192-271`.
- **Neither lets a reviewer type a discount:**
  - classic discounts are read-only in review (`LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/rightbar.revisao.js:101-128`);
  - BackOffice left the "política de desconto" out (`BKO/12-decisoes.md:42`).
- **SISJURI has a reviewer discount:** a per-Matter "Desc./Acrésc." (`OPF:1508-1517`) and "A/D Perc" (`REVR:706-735`). Under the owner's rule (LegalDesk 12 first, §Status), the reviewer discount line goes **beyond LegalDesk 12**. It is kept only because the owner listed it on 2026-12-02.

On the Client's invoice, the two give different results. Edit Total changes the hours shown at their rates. A discount line keeps the hours and shows a discount.

**Edit Total** (`POST …/edit-total`). Inputs:

- the scope:
  - one line (BackOffice `ALTERAR_VALOR_LANCAMENTO`: a typed value turned into time);
  - a Matter section;
  - a Professional, within one Matter or across the Pre-bill (`EditarTotalProfissionais`);
  - the Pre-bill;
  - the instalment lines of a section (`EditarTotalParcelasFixo`). These change the instalment's billed value on this Pre-bill only, spread over the instalments in proportion with `Allocation.Spread`. Times are untouched (rule 8);
- a target amount *T* in the Pre-bill currency, compared with the scope's **time fees gross**, before discounts and caps;
- `preview: true` computes without saving.

Rule (as BackOffice `BKO/11-calculos.md` §4-§6, in exact decimals):

1. **Universe.** The billable time lines of the scope. A line is **protected** when:
   - its Activity Type is flagged *Não ajustar ao editar total* (new Activity Type field `protectedFromTotalEdit`, default off). This is LegalDesk 12's `ParticipacaoCliente`, a field of the Activity Type (`LD/ViewModel/Cadastro/BackOffice/Basico/DefaultBackOfficeTipoAtividadeView.cs:14`; used at `CALC:3595`; §7 D2);
   - or its entry is marked **Reviewed** (read-only on the Pre-bill, §3.1);
   - or it is the acting User's **own time** and they may not billing-edit it (§3.2 own time);
   - or its Activity Type zeroes Billable Time (§3.4, `ZERA_TEMPO_REVISADO`);
   - or its rate is 0.
   
   The preview lists the protected lines with the reason for each.
2. *P* = Σ values of the protected lines, *V* = Σ values of the others, *S* = *T* − *P*. *V* = 0 → `nothing-to-adjust`. *S* ≤ 0 → every adjustable line goes to 0 minutes, never negative.
3. **Each adjustable line** *i* gets the share *q_i* = value_i × *S* / *V*. Then:
   - minutes_i = **round half up** (*q_i* × 60 / (rate_i × inc)) × inc, where inc is the Tenant's Billing Increment, decided in exact fractions as BackOffice does (`BKO/11-calculos.md` §4);
   - the entry's Billable Time = minutes_i.
   
   Rounding to the nearest increment, not up, is what makes the total land near *T*. Typed Billable Time still rounds up (`TR` §3.2). See §7 D2.
4. **Values** follow from the minutes: rate × minutes / 60, per the Tenant's rounding mode (`RV` step 6). The rounding groups re-round and the layers recompute (§3.8). The result shows the **residue**: the amount reached − *T*, caused by whole increments ("Total obtido 2.040,00; alvo 2.050,00: o tempo anda em unidades de 6 minutos"). Nothing absorbs the residue. *Default, owner to confirm (§7 D2b).*
5. **Direction.** *T* below the current gross needs `prebills.lower-total`; above it needs `prebills.raise-total`. LegalDesk 12 also splits the grant by direction: `DIRECAO_NAO_PERMITIDA`, `BKO/11-calculos.md` §5.
6. **Converted lines.** Each line's share is in its own currency: *q_i* is computed on value × factor, and the factor cancels out per line (`BKO/11-calculos.md` §6). Lines in one rounding group share one factor (`PE` §3.6).
7. **Caps, the minimum and Misto.** *T* is compared with the time fees gross, before the arrangement-level steps (§3.8.4). The preview runs the whole `PrebillMath` and shows the **net** before and after, and says when a step binds:
   - "O limite do contrato está atingido: o líquido não muda";
   - "O valor mínimo cobre a diferença: o líquido fica em 5.000,00";
   - "A franquia absorve as horas: excedente 0,00".
   
   Applying is still allowed, because hours are what the Client sees, but the dialog asks for confirmation when the net doesn't move.
8. **Instalment lines.** Edit Total over instalments sets an **override on this Pre-bill's instalment lines** (`billed_value`, with the original kept). The arrangement's terms and the `fixed_fee_instalment` rows don't change. *Cancelar e gerar de novo* **does not carry it**: the instalment goes back to *pending* with its own value, and the new Pre-bill bills that value. An instalment override is a decision about one Pre-bill, not about the work, and the arrangement is where a lasting change of an instalment belongs. The cancel dialog warns "2 parcelas tinham valor alterado na revisão; a nova pré-fatura usará o valor da regra".
9. **Scale.** Any scope of up to 500 lines is one synchronous request. Any scope above 500 lines (a Matter, a Professional across the Pre-bill, or the whole Pre-bill) runs in the worker (§3.9); until then it is refused with `too-many-lines` (design: §8 step 11, owner 2026-12-05). Checked lines are at most 500, so always synchronous.
   *As built (plan step 10, 2026-12-04):* every scope runs synchronously up to 500 billable time lines, in one transaction through the review edit path (§3.8.2), all or nothing; a larger scope is refused with `too-many-lines` ("narrow it to a Matter, a Professional or a selection") until the background bulk of plan step 11 takes it. Lines a User can't edit (a concluded section, another reviewer's section without `prebills.review-edit`) are kept like protected lines, with the reason `section-not-editable`. The instalment scope (rule 8) comes with step 11. Undo (§3.8.7) ships for Edit Total: `POST …/acts/{eventId}/undo` puts back each entry's Billable Time before the act, from its history rows by request key and this Pre-bill's number (an Idempotency-Key is unique only per Pre-bill), and needs the act's direction's Permission. Undo is exempt from `timeExpense.justifyBillableCuts`: it restores the time the entries had before the act (§3.8.7, "applies the act's `before` values"), so it cuts nothing that wasn't already there; the act's own justification, if any, is kept with it. Its refusals keep their codes: `undo-conflict` only when a later act changed one of the entries, `undo-refused` with each line's own code otherwise (a concluded section, a valuation problem), and `stale`, `busy` or `prebill-not-in-review` as any act. Every section of the scope (those with a changed line and those whose lines are all protected or unchanged, since they fed *P*) is locked and checked against the version the preview returned; a section with no changed line is only checked (`SectionEdit.CheckOnly`): nothing of it is written, so its `content_version` and `amounts_version` stay and other reviewers aren't made stale; the preview reads the sections' versions before the lines. The web disables Edit Total on a section, a Professional's row or the Pre-bill whose stored line count is above 500, and says why. *Eyeball fixes (2026-12-05):* the reason is readable without hovering. In a menu (the section's *Mais*, a Professional's row) it is written under the action; on the Pre-bill header's button, which has no room for a note, a click opens it in a popover (the button stays focusable, `aria-disabled`). The scope's line count is in the reason ("Aqui há 90.000 lançamentos…"). The dialog opens with the **current total**, the server's figure for every scope (the browser never adds amounts up: a line's value is in its rate's currency, and the Pre-bill rounds per rounding group): `POST …/edit-total/current` takes Edit Total's own body without a target (a POST because a selection's 500 line ids don't fit a URL; it saves nothing) and answers the preview's `grossBefore` in the Pre-bill's currency. A Matter section and the whole Pre-bill sum their stored rounding groups (`prebill_group`, each group summed over its months and rounded once) without reading a line; a line, a selection and a Professional's row read their ≤ 500 lines and group them as the preview does. Above 500 lines it answers the count and no gross, and the dialog shows the same reason as the menus (the count may have grown since the page loaded). It needs `billing.view-amounts` (403 `amounts-not-permitted`); a Matter not on the Pre-bill is 404. The dialog's opening text says, per scope, which lines share the difference (for a selection: only the checked lines; the others don't change).

**Reviewer discount line** (`POST …/discounts`):

- a Matter section (or the Pre-bill, spread over the Matters by gross with `Allocation.Spread`, PE §3.6 step 4);
- a percentage or an amount, and a label in the invoice language (default "Desconto concedido na revisão" / "Courtesy discount" / "Descuento otorgado en la revisión");
- it takes its place in ADR-0045 §5's order **after** the arrangement's discounts, as the reserved "invoice discount" of PE §3.6. It never takes a Matter below zero (`discounts-exceed-amount`);
- needs `prebills.lower-total`. A surcharge (negative discount, SISJURI "Acrésc.") needs `prebills.raise-total`;
- removable while the Pre-bill is in review;
- optional justification policy: LegalDesk 12 `PREFAT_POLITICA_DESCONTO` asks for a justification above a threshold (`REVJS:2275-2283`), §7 D4.

### 3.6 Write-off, defer, remove, transfer: details

**Write-off.**

- The entry becomes `billingStatus = WrittenOff` and leaves `on_pre_bill`. A `write_off` row records:
  - entry, Pre-bill and Matter;
  - minutes and value at the time (the line's), and currency;
  - reason (≤ 2,000, required);
  - by and at.
- The line stays on the Pre-bill in state `written-off`, out of the totals, shown struck through with "W.O." (LegalDesk 12 line W, `TSCTRL:571-763`).
- The entry's valuation freezes (ADR-0041 §5).
- **Undo** ("Desfazer write-off") is possible while this Pre-bill is in review: the entry goes back to Unbilled and on this Pre-bill, revalued. After the Pre-bill is forwarded or canceled, the write-off stands (*Default, owner to confirm, §7 O7*). BackOffice keeps the non-billable flag on cancel (`BKO/10-estados-e-regras.md:77-82`).
- The reserved `time-entries.write-off` (`TR` §3.10) ships here and gates write-off on both screens. *Revisão por caso*'s write-off uses the same operation without a Pre-bill.

**Defer** (*Acumular*). In both LegalDesk 12 versions a deferred line stays on the pre-bill, marked, until the review ends: classic releases it at conclusion (`SYNC:23716-23727`), and BackOffice makes it reversible (`DESACUMULAR_LANCAMENTO`). Here:

- the line stays visible in state `deferred`, out of the totals, and the entry stays linked;
- *Desfazer* brings it back;
- when the Pre-bill is **forwarded** (or canceled), its deferred lines are released in the same transaction.

Two forms:

- *Whole lines.* On release, the entries become Unbilled with `deferred_until` = the first day of the month after this Pre-bill's fees period. The reviewer may change that date, or clear it ("Adiar até").
  - A batch selects a deferred entry only when its period ends on or after `deferred_until`.
  - From then on, it selects the entry **whatever the batch's `from`**: a deferred entry is pending work of its arrangement, as LegalDesk 12's "acumulado" is picked up by the next pre-bill (`SYNC:23716-23727`).
  - Coverage still routes it by its own day.
  - This adds a predicate to the unit's item query (PE §3.4 step 3). `time_entry.deferred_until` is a new nullable column in Time & Expense, in both migrations; it goes in the Time entries list's fields (filter, sort, export "Acumulado até").
- *Above an amount* (*Acumular acima de*; owner decisions 2026-12-05). LegalDesk 12's **Acumular**, the third operation of its *Editar total* dialogs (radios Redução / Acréscimo / Acumular, `MODAL/_EditarTotalCasoModal.cshtml`, `MODAL/_EditarTotalPreFaturaModal.cshtml`; `CALC:3656-3804` `AcumularPreFatura`, `CALC:3806-4130` `AcumularCaso`). It is offered in the Edit Total dialog (§3.5) as a second choice next to **Distribuir proporcionalmente**, the default:
  - **Adiar os mais recentes** (en *Hold recent work for later*, es *Diferir lo más reciente*): "Mantém os lançamentos mais antigos e adia o que passa do novo total para a próxima pré-fatura, do mais recente para o mais antigo. O lançamento na divisa é dividido."
  - **Only when lowering.** With a target at or above the current total the choice is disabled and says why ("Adiar só reduz o total"). LegalDesk 12 allows only lowering too (`MODJS/editar.total.caso.modal.js:66-72, 203-205`).
  - **Scopes:** a Matter section, the whole Pre-bill and the checked lines (only they queue; the others don't change). Not a Professional's row: LegalDesk 12's Professionals dialog has no Acumular (`CALC:1201-1290`).
  - **Permission:** its own, `prebills.defer-total` (§3.13), as LegalDesk 12 grants Acumular apart from Redução (`TotalPreFaturaCasoAcumular`, `TotalPreFaturaAcumular`; `REVJS:2815, 2916`). It also needs `time-entries.edit-billable-time`, as every defer.
  - The reviewer types *X*, the scope's new time fees gross, in the Pre-bill's currency.
  - **One queue** for the whole scope, across Matters for the Pre-bill (LegalDesk 12 `CALC:3676-3699`; BackOffice `BKO/11-calculos.md:302`). Recent work of whole Matters can leave the Pre-bill; the preview shows it per Matter.
  - **Order:** day, then when the entry joined the Pre-bill, then id, ascending (`CALC:3697-3699`, `CALC:3821-3823`).
  - Lines are kept while their cumulative value ≤ *X* (equality fits, `BKO/11-calculos.md:296-341`). The cumulative value sums each line's value **converted to the Pre-bill's currency** (value × factor; a line's value is in its rate's currency), as LegalDesk 12 divides by the index (`CALC:3676`, `CALC:3815`).
  - The first line that crosses *X* is **split** (ADR-0057 §4). Only **Billable Time** is split:
    - **The original entry** keeps its Worked Time, Productive Time and everything else. Its Billable Time becomes the kept part, **rounded up** to the Billing Increment: the smallest whole number of increments whose value ≥ *X* − the cumulative value before it, that remainder converted back to the line's rate currency (÷ factor) and turned into minutes at its rate before the ceiling (LegalDesk 12 `CEILING`, `CALC:3746-3748`; `BKO/11-calculos.md:309-312`). When that is at least the line's Billable Time, the line stays whole and untouched. So the total reached may pass *X* by less than one increment of the boundary line; the preview shows it as the residue, measured on the scope's gross per rounding group as every Edit Total's residue (§3.5; "o tempo anda em unidades de *n* minutos"), as BackOffice's `excessoSobreOTeto` does (`BKO/11-calculos.md:475`).
    - When nothing of the boundary line fits (*X* − the cumulative value before it ≤ 0), it is deferred whole.
    - **A new entry** gets Worked Time **0** and Productive Time 0, with Billable Time = the original Billable Time − the kept part (not rounded up again, unlike classic LegalDesk 12, so the two add up to the original). Its Professional, day, Matter, Activity Type, billed-as, Narrative, internal note and e-billing codes are copied. Its approval and Billing Review states are copied too: the work was already checked. It is deferred like a whole line.
    - **Totals:** daily totals, the 24-hour rule, the Daily Hour Limit and productivity reports are unchanged, because Worked Time and Productive Time moved nowhere. Billable Time adds up to the original.
    - **Cut-off:** not checked. It is a billing action (§3.4 Day, ADR-0057 §2b), and the new entry carries the original's day.
    - **Legacy key:** the new entry has none. Its history row `split-from` names the original. A Pre-load re-run matches legacy rows by legacy key only, so it never overwrites or recreates the new entry. For a migrated original, the re-run's mapping of `HORA_REVISADA` is skipped once a `prebill` or `split` history row exists (Data Issue `billable-time-changed-after-preload`, never an overwrite).
  - **Protected Activity Types** (§3.5) are never deferred: they stay out of the queue and out of *X*'s sum, kept whole (BackOffice `BKO/11-calculos.md:343-351`; SISJURI too). Classic LegalDesk 12 queued them (`CALC:3678-3693`), which BackOffice fixed.
  - Every later line is deferred whole.
  - The cut work **stays on the Pre-bill as deferred** until forward, as every defer, and the Pre-bill's period is unchanged.
  - The original's history says `split` with the new entry's id, and the new entry's says `split-from`. Undo (§3.8.7) deletes the new entry and gives its Billable Time back to the original, and brings the deferred lines back.
  - **SISJURI** has the same act as *Alterar Período?* (`BF/Frames/OperacaoPreFaturaAltPreFaturaFA.dfm:185-190`, refused when raising at `OperacaoPreFaturaAltPreFaturaFA.pas:89-94`; it calls `SSJR.FAT_PD_ALTERAVALOR` with `vpiCalculo = 4`, `BF/Units/uFuncoesOperacaoPreFatura.pas:145-170, 436-460`). The procedure's body was read from its exported code, 2026-12-05 (`FPA`, line numbers of that export: universe `FPA:200-229`, order `FPA:212`, split `FPA:528-548`, release `FPA:558-563`, period end `FPA:552-554`). Known divergences, kept on purpose:
    - SISJURI splits the boundary entry **exactly** by value, with fractional time, so its total equals the target. Ours moves in whole Billing Increments and rounds up, as LegalDesk 12.
    - SISJURI's queue order is day, lawyer, entry number (within the Client). Ours is LegalDesk 12's.
    - *Not adopted:* SISJURI **releases** the cut work at once (the entries leave the pre-bill, back to unbilled) and, for the whole pre-bill, moves the pre-bill's hours period end to the boundary entry's day. Ours keeps the work visible as deferred until forward, undoable, and leaves the period as generated (a period edit would change what a re-run selects).
  - **Above 500 lines** it runs as plan step 11's background act (§8 step 11).

**Remove** (*Retirar da pré-fatura*). As Defer with no date: the line shows "Retirado" until forward, then the entry is Unbilled and the next batch for its period takes it again.

**Last line.** Write-off, defer, remove, non-billable and transfer out all refuse to take away the last billable line: `last-billable-line`, "Para tirar tudo, cancele a pré-fatura" (`TSCTRL:786-799`; `BKO/09-wo.md:23`).

**Sections that empty.** A section left with no lines after a transfer is removed from the Pre-bill with an event. A section whose lines are all deferred or removed is removed when they are released. A section whose lines are all non-billable or written off stays, at 0,00. LegalDesk 12 has `PREFAT_MANTER_CASO_COM_VALOR_ZERADO` for this (§6).

### 3.7 Instructions and invoice texts

`prebill_instruction` holds `prebill_id`, the level, the kind, the text (≤ 4,000) and created/edited by/at.

- **Level:** the Pre-bill, a Matter section, a line (by `source_id`), a Payor (by position) or an instalment line. These are LegalDesk 12 `FAT_PREFATURA_INSTRUCAO`'s five levels (`PreFaturaInstrucao.cs:45-102`).
- **Kind:**
  - `instruction` (*Instrução ao faturamento*): internal, read by the billing team and shown on forward;
  - `invoice-text` (*Texto da fatura*): printed on the Invoice for the Pre-bill or the Matter. LegalDesk 12 "redação": `ComporRedacao`, `ComporRedacaoCaso`, `ReplicarRedacao*`, `ACT:1107-1117, 1302-1312`. It comes with two actions:
    - *Compor a partir das descrições*: builds the text from the section's Narratives in day order, previewed and edited before saving;
    - *Replicar*: copies the Pre-bill's text to sections by filter, or saves a section's text on the Matter as its default.
  - `service-phrase` (*Frase de serviço*, `FraseServico`, `MOD:561-570`): read by the Service Tax Invoice slice (M5).
  
  "Copiar da última fatura" waits for M5 invoices.
- **Bulk:** an instruction can be added to every line matching a filter.

Anyone who may edit the section writes at Matter and line level. Pre-bill level needs `prebills.review-edit`. Each change is a Pre-bill event. Open instructions count in the section's `attention`. They are carried by "Cancelar e gerar de novo" (§3.3).

**Details (plan step 13, first half, 2026-12-03):**

- **Where each kind goes.** An `instruction` may sit at any level, any number per target. A text that prints (`invoice-text`, `service-phrase`) sits at Pre-bill or Matter level only, **one per target**: a unique `text_key` (Pre-bill, kind, Matter) enforces it on both databases, and a second one is 409 `text-exists` with the existing id, so the screen edits that one.
- **Foreign keys.** `prebill_id`, the section (`prebill_matter.id`) and the line (`prebill_line.id`), each `ON DELETE CASCADE`; the line's `source_id` is copied so "Cancelar e gerar de novo" finds the entry again. A Payor is its snapshot position.
- **Who.** Pre-bill and Payor level need `prebills.review-edit`. Matter, line and instalment level need "may edit the section": `prebills.review-edit`, or being the current Section Reviewer of every section written while it is open (plan step 7). *Replicar* stays `prebills.review-edit`. Reads follow `prebills.view` or Section Reviewer visibility (§3.2).
- **Limits.** Text trimmed, 1–4,000 characters; ≤ 500 lines per request (one row per line, one event); ≤ 5,000 rows per Pre-bill (`too-many-instructions`). Writes only while the Pre-bill is *Em revisão* (409 `prebill-not-in-review`). The 5,000 cap is a volume guard: re-checked under the locks below, it can be passed only by requests on different sections committing together (each ≤ 500 rows).
- **Compose** has two sources: the section's Narratives in day order joined by ". " (SISJURI `OperacoesPreFatRedacaoF.pas:85-104`), read 200 lines at a time and stopped at 4,000 characters (`truncated`); or the arrangement's *Redação* (LegalDesk 12 `ComporRedacaoFromCaso`, `PreFaturaCasoViewsController.cs:246-268`; SISJURI "da pasta"). Never saved. "Copiar da última fatura" waits for M5.
- **Replicate** copies the Pre-bill's text of a kind to the chosen sections or to all, at most 500 per request (counted before anything is read); a section with its own text keeps it unless `overwrite`. "Salvar no caso" saves the section's text as its arrangement's *Redação* (owner decision 2026-12-03, §7 O10 (a)): the per-Matter *Redação* now lives on the arrangement, shared by its Matters, so saving it there is an arrangement change (`billing-arrangements.edit`, recorded in the arrangement's history), not a review act; without that permission the action is disabled and says why. *Compor* reads the arrangement's *Redação* as before.
- **Events.** One `Instruction` event per request: action (`added`, `edited`, `deleted`, `replicated`), level, kind, counts and a 300-character excerpt before and after. No amounts.
- **Locks** (§3.8.8, row *Instruction*). Each write is one transaction: Matter, line and instalment level lock their own sections (level 3, position order); Pre-bill and Payor level, and *Replicar*, lock every section, as the state changes that end editing do. Then the header's state is re-read without a lock (`prebill-not-in-review`), and the 5,000 count, the one-text-per-target rule and the row's version are re-read before saving. A change at Matter, line or instalment level bumps the section's `content_version` (§3.8.2), so an edit sent against the old content is `stale`.
- **Idempotency.** A POST's `Idempotency-Key` is stored on the rows it creates (unique `request_key`, the first row with the key and the others numbered); a retry answers them in the order they were created. PUT and DELETE carry the row's `version` (required); PUT with the same text answers the row; DELETE of a deleted row is 204.
- **Not yet:** the `attention` count (with plan step 7's section list), the lines filter `hasInstruction` (with plan step 3's lines endpoint; the `(line_id)` index serves it), and carrying on "Cancelar e gerar de novo" (second half of plan step 13).

### 3.8 Recompute: layers, concurrency, idempotency

#### 3.8.1 Layers

| Layer | Rows at target | Computed from | Rounded |
|---|---|---|---|
| line | 1,000,000 | entry + valuation | value per the Tenant's mode (`RV` step 6) |
| `prebill_group` | ≈ 25,000 | Σ line values (exact) | `Money.Round(Σ × factor)` once (PE §3.6 step 1) |
| `prebill_matter` | 500 | `PrebillMath` on the Matter's groups, instalments, discounts in the snapshot, reviewer discounts | as PE §3.6 |
| Payor × Matter (not stored, §3.8.9) | computed on read: 250,000 at the target, only the requested page | `Allocation.Spread` of each Matter amount and discount line by share, plus Payor discounts and overrides from the snapshot | each part, leftover cent per Matter (PE §3.6 step 6) |
| `prebill_payor_total` | 500 | Σ of the Payor's rows | never re-rounded |
| `prebill` totals | 1 | Σ sections | never re-rounded |

#### 3.8.2 A local edit (the usual case)

**Two versions per section.**

- `content_version` covers what reviewers edit: the section's lines, its own reviewer discounts, its instructions and its state. Edits check it, and it is bumped only by acts that change those things.
- `amounts_version` covers the derived amounts: section totals and arrangement-level lines (Payor amounts follow from them, §3.8.9). Every recompute bumps it, and edits never check it.

So a re-spread over all sections (§3.8.4) never turns another reviewer's edit into `stale`. The answer carries both versions. The screen uses `amounts_version` only to know when to refresh the numbers it shows.

One request, one transaction, statements in this order:

1. Check the request's `Idempotency-Key`: a replay returns the stored outcome (§3.8.3).
2. **Locks, in the global order of §3.8.8.** An edit never locks the Pre-bill header and never locks a section it doesn't edit. It locks only its own sections, in position order, and compares each `content_version` with what the client sent. A mismatch answers 409 `stale` with the new version, and nothing is saved.
3. Write to the entries through `IPrebillItems` (Time & Expense's contract, same connection): the per-entry version check and the history rows. Then revalue them (§3.1).
4. Update the lines. Adjust each touched group's `value_sum` by the difference of exact values (`new − old`) and re-round its `amount`. This is O(edited lines + groups), never the Matter's lines.
5. Run `PrebillMath` **for the touched Matters only**. Its input is their groups, instalment lines, snapshot discounts, reviewer discounts and Payors, and for a Pre-bill split by month, the Matter's months. It gives the new section amounts and discount lines; the Payor split follows from them (§3.8.9).
   - **When the arrangement has arrangement-level steps** (§3.8.4), the edit computes only the section's own hours, lines, groups and gross, which are always current. It marks the section's spread amounts *recalculando* (`spread_pending = true`) and **does not re-spread inline**. Step 8 bumps the dirty generation instead.
6. Write the section and its discount lines (delete and insert). No Payor × Matter rows are stored (§3.8.9). Without arrangement-level steps, the edit splits the section's old and new amounts over the Payors in memory (≤ 500 parts, microseconds) to get each Payor's difference for step 8.
7. Write the Pre-bill event (act, request key, counts, each touched section's totals before → after) and the request's outcome.
8. **Last, just before commit:**
   - when there are no arrangement-level steps, add the difference per Payor to `prebill_payor_total` in one statement, which locks its rows in Payor-position order;
   - then one `UPDATE` of the Pre-bill's **totals row** (`prebill_totals`, one row per Pre-bill, separate from the `prebill` header): the differences in gross, discounts and net, and `respread_generation = respread_generation + 1` when a re-spread is needed.
   
   Row locks last until commit. These come last, so they are held only for that final `UPDATE` and the commit.
9. Commit and answer: per-line outcomes, the touched sections (amounts and both versions, state), the header totals, and the Payor totals that changed (≤ 500).

The answer never carries other sections. Reviewers on different Matters never conflict. When two edits on the same section are in flight, the second gets `stale`, and nothing of it is saved. What the screen does next depends on the act:

- **One cell on one line** (an inline edit, or its Desfazer): the screen sends it once more, by itself, with the `content_version` the answer names. That is safe because the request still carries the entry's own version: if that entry changed, the line is refused as `stale` and the cell shows the conflict, with the line read again. A second `stale` is not re-sent.
- **Any other act** (the action bar and its dialogs on several lines, Ctrl+D fill-down, *Restaurar original*): the screen re-reads the lines of the act, counts how many changed since the User opened them (another entry version, or gone), and asks: "N lançamento(s) mudaram desde que você abriu o caso; reaplicar?". It re-applies, with the lines as now read, only if the User confirms; otherwise nothing is saved.

#### 3.8.3 Idempotency

Every write carries `Idempotency-Key` (a UUID per user action, as `PB` §11). `prebill_review_request (prebill_id, key)` is unique and stores the outcome, so a retried request answers the same without acting twice. A key reused with a different body answers 422 `idempotency-key-reused`. Rows older than 7 days are purged by a nightly job. Instructions (§3.7) need no `prebill_review_request` row: their POST stores the key on the rows it creates (`request_key`, unique), which is the outcome, and PUT and DELETE are made safe to repeat by the row's `version`.

#### 3.8.4 Amounts that span Matters (arrangement-level steps)

Some steps of `PrebillMath` work on the whole Pre-bill and then spread the result over the Matters:

| Step | Spread over the Matters by | Spec |
|---|---|---|
| Misto allowance and excess: one `ExcessAllowance` line ("Franquia do contrato") per Excess Period and Matter | hours | `M3` §3.2 |
| Valor mínimo top-up: one `MinimumAdjustment` line per Minimum Period and Matter (on the lead Matter when there are no hours) | fees | `M3` §3.3 |
| Overall cap ("Excedente do limite do contrato") and its Cap Ledger reservation | fees | `M3` §3.4 |
| Per-invoice cap and Carried Balance (cut, draw) | fees | `M3` §3.5 |
| Fixed-amount arrangement discounts | base | PE §3.6 step 4 |
| The reviewer's (invoice) discount at Pre-bill level | gross | §3.5 |

**Rule.** When the arrangement has **any** of these steps, every edit that changes an amount re-spreads **every section**. A change in one Matter's hours or fees moves its share of the allowance, the minimum, the caps or the fixed discount, and therefore everyone else's share, by one cent or more.

**How.**

- `PrebillMath` runs over the whole Pre-bill in memory, from the stored `prebill_group` sums and instalment lines of every section (≤ 25,000 groups, ≈ 5 MB, ≈ 20 ms). Lines are never read.
- It compares the result with the stored section amounts and arrangement-level lines, and writes **only the rows that changed**, sections in position order.
- It splits every section over its Payors **in memory** (§3.8.9; 500 × 500 = 250,000 decimal parts, a few ms), sums them per Payor, and writes only the `prebill_payor_total` rows that changed (≤ 500).
- It re-reserves the cap in its final transaction: this Pre-bill's Cap Ledger reservation row is updated under the arrangement's lock (`M3` §3.6), in the order of §3.8.8.
- It bumps `amounts_version`, never `content_version`.

**Where it runs: always in the background, never inline.** An edit only bumps `prebill_totals.respread_generation` (§3.8.2 step 8). A single-flight job, `prebill-respread`, one per Pre-bill (a lease on its `prebill_totals` row; a second job finds it held and leaves, and the holder looks at the generation again after releasing it), coalescing, works as follows:

1. Read `respread_generation` *g*, without locking.
2. Read every section's groups and instalments (≈ 25,000 group rows) and run `PrebillMath` over the whole Pre-bill in memory.
3. In **one fenced transaction**, in the order of §3.8.8: lock the arrangement row (when the terms have a cap or Minimum/Excess Periods), then **every** section, in position order (≤ 500 rows, `FOR UPDATE`). If any section's `content_version` or the dirty generation moved since step 2 read them, roll back and go back to step 1. Otherwise write the changed sections' arrangement-level lines and amounts, the changed `prebill_payor_total` rows, this Pre-bill's Cap Ledger reservation (the ledger read again under the arrangement's lock), the periods' billed amounts, and last the `prebill_totals` row with `clean_generation = g`; commit. `spread_pending` is cleared only on the sections this pass computed. The locks are held for the write only: ≈ 0.5 s at 500 sections × 500 Payors (measured 2026-12-02, laptop, PostgreSQL); an edit that arrives meanwhile waits at most that long.
4. A lease on the `prebill_totals` row, with a token, keeps one job per Pre-bill: renewed between passes, released only by its holder. A job that ends still dirty (its passes kept finding edits) queues the next one after a short backoff (2 s doubling, at most 60 s), so forwarding never waits for the nightly check; at most 10 in a row without reaching clean (`prebill_totals.respread_requeues`, reset by every clean pass), then the chain stops with an error log. It starts again (counter reset, a new job) whenever nothing is queued or running for the Pre-bill and an edit leaves it dirty, or an act is refused with `recalculating`; else the nightly check starts it. Only a Pre-bill in review counts as dirty: a job that finds it left review (canceled) clears its sections' `spread_pending` and its generation, and queues nothing; the nightly check's rebuild of the groups bumps the generation in the same transaction.
5. If `respread_generation` > *g*, go back to step 1. The job never takes the Pre-bill header.

**What the screens show while it is behind.**

- Each section's own hours, lines and gross are always current.
- The spread amounts, the section and Pre-bill net, and the Payor split of a section with `spread_pending` show "recalculando". The same goes for everything that depends on them: the Misto allowance, the minimum top-up, caps, fixed discounts, the Pre-bill discount and the Payor totals.
- The screen refreshes when `amounts_version` moves.

**Budget (asserted by the weekly performance suite at 500 sections × 500 Payors):**

- **End to end, < 1 s:** reading the ≈ 25,000 groups (≈ 150 ms), computing the whole Pre-bill and the 250,000 Payor parts in memory (≈ 30 ms), and writing ≤ 500 section rows, their arrangement-level lines and ≤ 500 Payor totals (≈ 300 ms).
- **Edit-to-settled latency, < 1 s** at the target, plus the job's start (≤ 200 ms on the worker queue).

The suite measures each phase separately and fails above budget.

**Refusing while it is behind.** Forward, the conclusion of the last open section, and issue lock the header (§3.8.8) and then answer 409 `recalculating` while `respread_generation` ≠ `clean_generation`. The screen says "Recalculando valores; tentaremos de novo" and retries every 2 s. Edits are never refused for this.

- **No such steps** (a plain hourly arrangement with percentage discounts only): there is no job. The edit writes its section and the Payor and Pre-bill totals by difference (§3.8.2), which is the < 100 ms path. With steps, the edit itself is the same < 100 ms path, and the spread follows within the budget above.

**Correctness rule.** After any sequence of acts, the stored layers equal a full `PrebillMath` run over the stored lines, to the cent. A property test replays random act sequences and compares, Misto, minimum and caps included (§4 "How it is tested"). A nightly check compares the layers of open Pre-bills and repairs drift with an alert. It should never find any.

#### 3.8.5 "Atualizar valores" (ADR-0041 §5)

When the Pre-bill is flagged "values changed", *Atualizar valores* (`prebills.review-edit`, or the Section Reviewer for their sections) takes the current valuation of every line whose fingerprint differs, then recomputes as above. It is background above 500 lines. *Manter valores* records that the review chose to keep the generated values (event with reason) and clears the forward guard.

#### 3.8.6 Preview

Every action, single or bulk, can be sent with `preview: true`. The answer is the count and the exact change in gross, discounts and net per touched section, per Payor (first 50, keyset for more) and in total. It saves nothing.

- **Actions that take lines out of the totals** (write-off, defer, remove, non-billable): the change is computed from one aggregate of the matching lines' values per rounding group, and `PrebillMath` runs in memory over the touched sections' adjusted groups.
- **Actions that change minutes or rates** (Billable Time, Zerar, Edit Total, billed-as, day, Activity Type): the new value per line is computed in the same aggregate. Billed-as, day and Activity Type need the valuation engine, so their preview values the matching entries in memory, in pages of 2,000.
- **Time:** ≤ 1 s for 500 lines, and ≤ 10 s for the whole target Pre-bill.
- **Large previews:** a preview over more than 100,000 lines runs as a job with progress, like the action itself.

LegalDesk 12 previews only the single-line value edit (`PreverValorLancamento`, `BKO/11-calculos.md` §4).

#### 3.8.7 Undo

Every act on a Pre-bill in review can be undone: single, bulk, Edit Total, defer with its split, write-off or transfer. **Desfazer** sits on the act's confirmation banner and on its row in the Histórico tab.

- **How:** the undo applies the act's `before` values. These come from the entry history rows and the line changes the act wrote, all of which carry its request key. It runs as a new act, with progress when large, and is itself undoable.
- **Defer split:** undoing it merges the two entries back into one, keeping the original id.
- **Conflicts:** an undo is refused, as `undo-conflict` listing the lines, when a later act changed one of the same lines. The User can undo that later act first.
- **Window:** while the Pre-bill is *Em revisão* or *Em ajuste*.

LegalDesk 12 has only "back to original", which drops every edit rather than one act.

#### 3.8.8 Lock order (every write path)

**One global order.** Every row lock a write path takes follows this order:

1. the Billing Arrangement row;
2. the Pre-bill header (`prebill`);
3. sections (`prebill_matter`), in position order;
4. Time Entries, through `IPrebillItems`, in id order, then their valuations (`time_entry_valuation`, Billing's rows keyed by the entry; a review edit writes them after the entries, the revaluation worker only for entries no section lock covers);
5. rows owned by the locked sections: lines, groups, discount lines and arrangement-level lines;
6. `prebill_payor_total`, in Payor-position order;
7. the Cap Ledger row of this Pre-bill;
8. the `prebill_totals` row;
9. the Invoice Numbering Series rows (`invoice_series`), in (billing office, document, kind) order (*amended 2026-12-03 by `docs/specs/invoices.md` §3.3-§3.4*).

Level **2a**, between 2 and 3: the Pre-bill's Draft Invoice and Invoice rows, in number order (amended the same day). A path that needs one of them after the header takes it at 2a; a path that starts at an Invoice (approve a Draft, send, regenerate a PDF) takes 2a alone or then 9, never 1 or 2 afterwards.

The header (level 2) holds state, version and people. Its amounts live in the separate `prebill_totals` row (level 8), so no path needs "the header" twice. Each path takes an **increasing sequence** of these levels, skipping the levels it doesn't need. Within a transaction it never goes back to a lower level.

| Path | Levels, in order |
|---|---|
| Single edit | 3 (its own sections only), then **re-reads the header state without locking it** and refuses with `prebill-not-in-review` if it changed; 4, 5, 6 (only without arrangement-level steps), 8 |
| Bulk batch (§3.9) | 3 (the batch's sections), then the same header re-read (`prebill-not-in-review` ends the job; batches already committed stay), 4, 5, 6 (as above), 8; one transaction per batch |
| Background re-spread (§3.8.4), one transaction | 1 (only with a cap or Minimum/Excess Periods), 3 (every section, position order), 5, 6, 7, 8 (the clean generation in the same transaction) |
| Instruction (§3.7): Matter, line or instalment level | 3 (its own sections), then the same header re-read (`prebill-not-in-review`); its rows in `prebill_instruction` and the sections' `content_version` |
| Instruction: Pre-bill or Payor level; *Replicar* | 3 (**all** sections, position order, ≤ 500), then the same header re-read; its rows |
| Conclude, reopen, return a section | (2), 3 (that section), 4 (conclude only: its entries marked Reviewed), 8 (the open and restricted section counters). Level 2 only when the act changes the roll-up: an unlocked read predicts it; an act that finds out at level 8, re-reading the header's state there, rolls back and runs again from level 2. A roll-up to *Revisada* is refused with `recalculating` while the generation is dirty |
| Delegate, *Assumir*, next or previous reviewer | 3 (that section) |
| Forward, recall, *Solicitar ajuste* (state changes that end or pause editing) | 2, then 3 for **all** sections in position order (≤ 500 rows, `FOR UPDATE`). Forward refuses with `recalculating` while dirty |
| *Retornar à revisão* (opens editing) | 2, then 3 for the sections whose state changes, in position order |
| Issue, with or without an exchange-rate update (§3.10) | 1, 2 (refuses with `recalculating` while dirty), 3 (all, position order), 5, 6, 7, 8 (the rate update, `docs/specs/invoices.md` §3.4 step 2) |
| Issue start (`invoices.md` §3.4 step 1: state *Emitindo*) | 2, 3 (all, position order) |
| Issue commit (`invoices.md` §3.4 step 6: numbers, states, Cap Ledger `Consume`) | 2 (no level 1: the arrangement is not locked, `invoices.md` §3.4.4, amended 2026-12-05), 2a (when issuing from Draft Invoices: those Drafts, number order, re-checked *Aprovada* under the lock, else `draft-not-approved`), 3 (all), 7, 8, 9 (≤ 3 series rows, held ≤ 1 s). The new Invoice rows are inserted, not locked |
| Reemitir (`invoices.md` §3.7.1, §3.7.5) | 2, 2a (the Invoice; the cancel guards run holding it), 9 (one series row). The new Invoice is inserted after the old one's cancel is flushed, not locked |
| Cancelar e corrigir / Cancelar e liberar lançamentos (`invoices.md` §3.7.2-§3.7.3) | 1, 2, 2a (all the Pre-bill's Invoices, number order; the cancel guards run holding them), 3 (all), 8 (amended 2026-12-05, `invoices.md` §3.7.5: no level 7; the Cap Ledger rows are inserted and the running sums updated under level 1). The item status changes after commit, one generation at a time (`invoices.md` §3.4.1); no level 4 in the transaction |
| Cancel the Draft Invoices and recall (`invoices.md` §3.1) | 2, 2a (all its Drafts), 3 (all) |
| Approve / undo approval of a Draft; send; regenerate | 2a (that one document) |
| Item-status acknowledgement (`invoices.md` §3.4.1) | 2 (header only) |
| Cancel | 1, 2, 3 (all, position order), 4 (release, per 500 ids), 7, 8 |
| Emission unit (new Pre-bill) | 1, then its own new rows; it touches no existing Pre-bill's rows |

**Every section of a large Pre-bill.** A Pre-bill- or Payor-level write (a Pre-bill-wide discount, a Payor's share, *Replicar*) and every path above that takes "3 (all)" lock every section, in position order, in statements of 500 rows (Oracle allows at most 1,000 values in an IN list). That is safe (the order holds across statements) and brief: the locks are held only for the write that follows, ≈ 0.5 s at 500 sections × 500 Payors.

**Order within a statement on Oracle.** PostgreSQL locks the rows of `ORDER BY position FOR UPDATE` as they leave the sort, so one statement takes them in position order. Oracle locks the rows a `FOR UPDATE` selects when it executes, in no guaranteed order. Two paths that each lock several of the same sections can therefore meet out of order on Oracle: each waits at most 5 s (`WAIT 5`), and Oracle's deadlock detection (ORA-00060) ends one of them first; both answer `busy` (409) and the caller retries, nothing saved. Edits lock only their own sections (usually one), so this needs two multi-section writes on the same sections at once; locking one row per statement would make it impossible, at up to 500 statements per write, so it is not done.

**Why no cycle exists.** A deadlock needs two transactions, each holding a lock the other is waiting for. Here every transaction acquires locks in strictly increasing level order, and within a level in increasing key order (section position, entry id, Payor position). Take any two transactions: the one holding the higher lock never waits for a lower one. So the wait-for graph has no cycle. A section act that finds at level 8 that it must change the roll-up never reaches back for level 2: it rolls back, releasing everything, and starts again from level 2.

**The roll-up is exact.** Every section act changes the open-section counter on `prebill_totals` under that row's lock, and every roll-up writes the header while it still holds that lock. So exactly one of two concurrent last conclusions sees 0, and an act that re-reads the header's state after its counter update sees every roll-up committed before it; none can commit until it does.

The two cases the review found are now impossible:

- **Re-spread against edit.** The re-spread job never takes level 2, and an edit never takes levels 1 or 2. Both reach level 8 last.
- **Edit against forward or conclude.** Forward and conclude take level 2 before level 3, and an edit takes level 3 then level 8. They meet at the sections, which both lock in position order.

The invoice paths added on 2026-12-03 keep the argument: each row above is an increasing sequence of levels (2 < 2a < 3 < … < 9), the Draft Invoices and Invoices are taken in number order and the series rows in (office, document, kind) order. Two issue commits of different Pre-bills on the same office meet only at level 9, which both take last and in the same order, so one waits for the other's commit (≤ 1 s) and neither holds anything the other needs next. A Reemitir and an issue commit of the same office meet at 9 the same way; a Reemitir and a cancel of the same Pre-bill meet at 2 first. A document-only path (2a alone) never takes a lower level afterwards.

**Approval against issue.** An issue from Draft Invoices locks those Drafts at 2a and re-reads their state before it writes anything; *Desfazer aprovação* locks the same Draft at 2a. Whichever locks first commits first: if the undo commits first, the issue's re-read sees *Aguardando aprovação* and refuses with `draft-not-approved` (nothing issued, no number taken, the Pre-bill back to *Minuta emitida*); if the issue commits first, the undo's re-read sees *Faturada* and refuses with `invalid-state`. So no Invoice is ever issued from a Draft that was not *Aprovada* at its commit. No cycle: the issue takes 2 before 2a and the undo takes 2a alone.

**No edit commits on a Pre-bill that has left review.** Edits never lock the header, so the state check works as follows:

- every state change that ends or pauses editing locks the header and then **all** sections, in position order, before it writes the new state. This covers forward, recall, *Solicitar ajuste*, cancel and issue. It uses plain `FOR UPDATE` on ≤ 500 rows, which is portable; Oracle has no `FOR SHARE`;
- every edit path, once it holds its own section locks, **re-reads the header's state** under READ COMMITTED and refuses with `prebill-not-in-review` unless it allows editing.

There are two orders the two transactions can run in:

- **The edit takes its section lock first.** The state change waits on that section until the edit commits, so the edit lands while the Pre-bill is still in review, and the state change then sees it.
- **The state change takes the section first.** It holds that lock until it commits the new state, so the edit's lock is granted only after that commit. The edit's re-read then sees the committed state and refuses.

Either way, no edit commits after the state changed. *Not yet (2026-12-03):* of these state changes only Cancel exists, and it locks 1, 2 and every section (3) as above; forward and recall shipped with invoices.md plan step 3a and take 2 then every section (*Retornar à revisão* takes 2 only), *Solicitar ajuste* arrives with plan step 14 and does the same; plan step 7 (#259) adds conclude, reopen and return as in the table. Conclude of the last section, which rolls the Pre-bill up to *Revisada*, doesn't end editing, so it locks the header only to write the roll-up.

Edits don't serialize on a Pre-bill-wide row either. They share only level 8, which is held for one `UPDATE` and the commit (a few ms).

**Timeouts.** `lock_timeout` is 5 s on PostgreSQL and `FOR UPDATE WAIT 5` on Oracle, a safety net for long jobs and not part of the design. When one expires, the request answers 409 `busy`, "outro revisor está salvando; tente de novo", and nothing is saved.

#### 3.8.9 Payor × Matter amounts are computed, not stored

The split of a Matter over the Payors is **local to that Matter**. It is computed with `Allocation.Spread` of each of the section's stored amounts and discount lines by the snapshot's shares, with the leftover cent inside the Matter (PE §3.6 step 6), plus the Payor-specific discounts and overrides in the snapshot. So it is a pure function of the section's stored rows and the snapshot. `PrebillMath` exposes it as `SplitSection(section, arrangementLines, snapshot)`, and the emission, the re-spread, the Payor totals and the read endpoints all call it (one money path).

- **Stored:** the sections (with their arrangement-level lines and discount lines), the ≤ 500 `prebill_payor_total` rows, and `prebill_totals`. Nothing per Payor × Matter.
- **On read:**
  - a section's Payors view splits that one section (≤ 500 parts);
  - the Pagadores tab lists the stored Payor totals;
  - a Payor's Matters page splits the page's 50 sections and keeps that Payor's part.
  
  This costs microseconds per section and never reads lines.
- **At issue** (Draft Invoice, Invoice; M5): the split is materialised once into the issued documents' rows, so an issued amount never depends on a later code change.
- **Tests:** a property test checks that the on-read split of every section, summed per Payor, equals the stored `prebill_payor_total` and equals a full `PrebillMath` run, to the cent, over the random act sequences of §4.

### 3.9 Bulk by filter, in the background

A bulk action carries either `lineIds` (≤ 500, synchronous) or a **filter** with `expectedCount`. The filter is the lines grid's: section(s), Professional, day range, Activity Type, line state, edited, above worked, has instruction.

- **Count check:** the server counts the filter. If the count differs from `expectedCount`, it answers 409 `counts-changed` (as `TR` §3.9 does for the matter-wide action).
- **≤ 500 lines:** synchronous, as §3.8.2.
- **More than 500:** 202 with a job id. The job (`prebill-bulk`, worker, `JobLimits(PerTenant: 2)`) does the following:
  1. Snapshots the matching line ids once into `prebill_bulk_item (job_id, seq, line_id)`, ordered by section and line. This is a Billing table kept until the job ends. The Item Stage cannot hold it, because it lives only for one transaction.
  2. Processes them in batches of 2,000 lines per transaction. Each batch belongs to one section, or to ≤ 50 small sections, and runs §3.8.2 steps 2-9 with the job as the actor and the request key `job:<id>:<batch>`. Before acting, each batch **re-checks the filter on every line**. A line that no longer matches, because another reviewer changed it after the snapshot, is skipped and reported as `no-longer-matches`.
  3. Marks the touched sections *Recalculando* until their batch commits, and shows progress on the header (`recalculating`, `progress` %, ETA).
- A batch that meets a refusal records it per line and continues. The job ends with counts per outcome and a downloadable list of refusals: an Export, ADR-0048.
- Edits on a section that is *Recalculando* answer 409 `recalculating`, "a revisão em lote está atualizando este caso; tente em alguns segundos". Other sections stay editable.
- Cancel the job: batches done stay done (each is a complete act); the event says how many.

### 3.10 Exchange rate at Draft Invoice and Invoice issue (milestone 5 behaviour)

**Owner decision 2026-12-02:** the most flexible sensible option.

- The arrangement setting "Data do câmbio" gives the default.
- The issuer chooses, per issue, whether to update or keep the rate. The default is on from a Pre-bill and off from an approved Draft Invoice, and the issuer can always change it.

**Decided 2026-12-02 (product owner, for the Domain Expert):** "Data do câmbio" offers only the Pre-bill date and the issue date. There is no due-date option. Any adjustment for the rate on the day the Client pays belongs to Receivables (M7), not to billing. Only the warning age is still open (§7 D3).

1. **The rate on a Pre-bill is provisional.** The Pre-bill freezes the rates it used (`prebill_exchange_rate`, `M3B` §3.4), dated the day before its unit ran. Review edits use them.
2. **Arrangement setting "Data do câmbio"** (`exchangeRateDate`: `prebill-date` / `issue-date`; default `issue-date`). It sets the reference date proposed at issue. The rate date stays "the day before the reference date, with the 5-business-day look-back" (`M3B` §3.4). It is a new arrangement field, so the Billing Arrangements list gets it as a filter, sort and export column.
3. **At issue** (Draft Invoice from a Pre-bill, or Invoice from a Pre-bill or from an approved Draft Invoice), the issue dialog shows *Atualizar câmbio*:
   - **on** by default when issuing from a Pre-bill;
   - **off** by default when issuing from an approved Draft Invoice, because the Client approved those amounts;
   - **always changeable by the issuer**, either way.
   
   With it on, the platform looks up `IExchangeRates.RateFor` for the reference date of the arrangement setting and shows, before confirming:
   - per pair, the old → new rate with its dates and source;
   - per Payor, the old → new gross, discounts and net (and the net in the Payor's currency when overridden);
   - the old → new total.
   
   A missing rate blocks the update ("sem cotação para 03/01/2027"), and the user may issue with the frozen rate.
4. **Recompute.** Confirming writes the new rates to the Pre-bill's `prebill_exchange_rate` rows. The old rows are kept in the event, with before → after. It sets each line's factor and recomputes everything with `PrebillMath`:
   - groups re-rounded with the new factor;
   - instalments, minimums, allowances converted again;
   - caps converted and **re-reserved** in the Cap Ledger (the difference as a reservation adjustment under the arrangement's lock);
   - Payor split with the leftover cent;
   - `net_payor_currency`.
   
   This is a whole-Pre-bill recompute. Confirming writes the new rates and line factors and re-rounds the groups, in the order of §3.8.8. It then bumps the dirty generation, and the re-spread job (§3.8.4) recomputes the rest. Issue completes when the generation is clean: < 1 s up to 20,000 Matters × Payors, ≤ 6 s at the target.
5. **One rate per issue.** All of the Pre-bill's Draft Invoices or Invoices issued together use the same rates. A Pre-bill split into several Payor Invoices never mixes rates.
6. **Old rate warning.** Keeping a frozen rate older than *N* days shows a warning, "câmbio de 12 dias atrás", and asks for confirmation. *N* is the Tenant Setting `billing.exchangeRateAgeWarningDays` (default 7; 0 = never).
7. **Audit.** Event `exchange-rate-updated`, with the rates and totals before and after, who and when. The Invoice copies the final rates (`M3B` §3.4).

`M3B` §3.4 carries a note pointing here.

### 3.11 Productive Time (owned by `TE`)

`productive_minutes` is a new column on `time_entry`, nullable, where null follows Worked Time. `TE` owns it (amendment of 2026-12-02: the field, the list fields, the Pre-load of `HORA_PRODUTIVA`, and the Timesheet display rule `timeExpense.showProductiveTime`). This Spec only edits it, on the Pre-bill and on *Revisão por caso*, with the reserved `time-entries.edit-productive-time`. The value is typed, rounded up to the Billing Increment, 0 ≤ value ≤ Worked Time (`productive-above-worked`; BackOffice `TEMPO_PRODUTIVO_MAIOR_QUE_TRABALHADO`; §7 D5). It never changes an amount. The column shows on the Pre-bill only when the Tenant Setting is on (LegalDesk 12 `EXIBIR_TEMPO_PRODUTIVO_PREFAT`, `BKOVUE/PreFaturaTimesheet/Index.vue:123-125`).

### 3.12 Expenses: designed in, not built

Expense lines arrive with the expenses Spec. Nothing here assumes time:

- A line has a `kind`, and every action declares the kinds it accepts.
- The layers sum per Item Kind (sections and Payor totals keep a column per kind, and the on-read split takes the kind).
- The lines grid has a kind tab (*Horas* / *Despesas*).
- Bulk filters take the kind.
- Write-off, remove, defer and non-billable are kind-neutral.
- Edit Total applies to time only.
- For expenses, the value is never raised and is lowered only if the expenses Spec decides so: BackOffice allows no value edit (`BKO/12-decisoes.md:93-94`); SISJURI allows lowering only (`REVR:620-657, 1639-1680`).

### 3.13 Permissions

New keys join `Permissions` (`Identity.Contracts`) with labels in three languages. Each is named once and never renamed (ADR-0036 §4). An edit Permission implies `prebills.view` ("view follows edit", `access-by-permission.md` §3.5).

| Permission | pt-BR | en | es | Lets a User |
|---|---|---|---|---|
| `prebills.review-own` (new, *Owner decision 2026-12-04*) | Revisar pré-faturas dos meus casos | Review my matters on prebills | Revisar mis asuntos en prefacturas | enter a section's reviewer flow at generation, be delegated to or asked for a second review; as the Section Reviewer, act on the section's lines, instructions and states (conclude, reopen, pass on, delegate, ask for a second review), with the per-action Permission; see the Pre-bills one reviews (*Minhas revisões*) |
| `prebills.review-edit` (new) | Revisar qualquer pré-fatura | Review any prebill | Revisar cualquier prefactura | act on every section's lines, instructions and states (conclude, reopen), with the per-action Permission; Pre-bill-level instructions; Atualizar / Manter valores. Also enters reviewer flows and may be delegated to |
| `prebills.lower-total` (new) | Reduzir total na revisão | Reduce totals in review | Reducir totales en la revisión | Edit Total downward; reviewer discount lines |
| `prebills.raise-total` (new) | Aumentar total na revisão | Increase totals in review | Aumentar totales en la revisión | Edit Total upward; surcharge lines |
| `prebills.defer-total` (new, owner 2026-12-05) | Adiar os mais recentes na revisão | Hold recent work for later in review | Diferir lo más reciente en la revisión | Edit Total's *Adiar os mais recentes* (§3.6 *Above an amount*). Built-in grants (owner, 2026-12-05): the same as `lower-total`: Sócio revisor, Faturista, Administrador de faturamento |
| `prebills.delegate` (new) | Delegar revisão de outros | Reassign reviews | Delegar revisiones de otros | delegate sections reviewed by someone else, and *Assumir* (one's own section, and moving it along its flow, need `prebills.review-own` or `prebills.review-edit` instead, *Owner decision 2026-12-04*) |
| `prebills.forward` (new) | Encaminhar pré-faturas | Release prebills | Enviar prefacturas | forward a reviewed Pre-bill for draft invoice or billing |
| `prebills.recall` (new) | Recolher e devolver pré-faturas | Recall and return prebills | Retirar y devolver prefacturas | recall a forwarded Pre-bill; *Solicitar ajuste*; return a section to its reviewer |
| `time-entries.change-activity-type` (new) | Alterar tipo de atividade na revisão | Change activity type in review | Cambiar tipo de actividad en la revisión | Activity Type on review screens (also *Revisão por caso*, Matter route) |
| `time-entries.write-off` (reserved → ships) | Marcar write-off | Write down time | Castigar horas | write-off and its undo, on both screens |
| `time-entries.edit-productive-time` (reserved → ships) | Editar tempo produtivo | Edit productive time | Editar tiempo productivo | Productive Time on both screens |
| `time-entries.edit-billable-time`, `.set-billable`, `.edit-narrative`, `.change-billed-as`, `.transfer`, `.edit-day`, `.record-on-review` (exist) | as `TR` §3.10 | | | the same action on the Pre-bill. Defer and remove need `edit-billable-time`. Back to original needs any one of the fields' Permissions and puts back only those fields: Billable Time with `edit-billable-time`, the billable flag with `set-billable`, billed-as with `change-billed-as`, the day with `edit-day`, the Activity Type with `change-activity-type`, the Narrative with `edit-narrative`, the Productive Time with `edit-productive-time` (owner 2026-12-03); add entry needs `record-on-review` to record a new one, `edit-billable-time` to pick existing |
| `prebills.cancel`, `prebills.view` (exist) | as PE §3.12 | | | unchanged |

**Built-in grants** (*Default, owner to confirm, §7 O5*). One migration, `PrebillReviewPermissions`, both providers, rows whose `built_in_key` exists, history by `system`. The Administrador has everything.

| Profile | review-own | review-edit | lower-total | raise-total | delegate | forward, recall | change-activity-type, write-off, edit-productive-time | other `time-entries.*` review actions |
|---|---|---|---|---|---|---|---|---|
| Sócio revisor | **yes** (2026-12-04) | no (own sections only) | yes | yes | no | no | yes | already (`TR` §3.10) |
| Gerente jurídico, Coordenador | **yes** (2026-12-04) | no | no | no | no | no | no | unchanged (none: they see no amounts and edit times only with a Profile that adds the per-action Permissions) |
| Faturista | no (review-edit covers it) | yes | yes | no | yes | yes | yes | **new:** `billing-review`, `edit-billable-time`, `edit-narrative`, `transfer`, `edit-day`, `record-on-review` (they act only on Pre-bills, since a Faturista has no Matter route and no `billing-review-any`) |
| Administrador de faturamento | no (as Faturista) | yes | yes | yes | yes | yes | yes | **new:** as Faturista |
| Advogado, Paralegal, Estagiário, Secretariado, Somente consulta, Administrador financeiro | **no** (2026-12-04) | no | no | no | no | no | no | unchanged |

`prebills.review-own` comes in its own migration (`GrantPrebillsReviewOwn`, Identity, both providers), with the same rules as the others: built-in Profiles only, by `built_in_key`, only what is missing, one `access_change` row by "system". A Tenant that wants its lawyers to review adds it to Advogado, or gives them another Profile. A Workflow Template chosen per firm type may later change these defaults.

The grant to Faturista mirrors LegalDesk 12, where billing clerks make review edits for partners (about 60 per-Profile actions on `PreFaturaView`, `LD/Web/Scripts/modules/mixins/manager.js:378-400`). The Readiness Scan reports, per LegalDesk 12 Profile, which of those actions it had, so the Tenant Admin can align its Profiles (ADR-0036; not mapped automatically).

### 3.14 API

All under `prebills.view`, or Section Reviewer visibility with `prebills.review-own` (§3.2). Amounts need `billing.view-amounts`, as PE §3.11. Every write carries `Idempotency-Key`. Problems are 422 `{ path, code, message }`, 403 for permission or route, 409 `stale` / `recalculating` / `counts-changed` / `invalid-state`.

| Method and path | Notes |
|---|---|
| `GET /api/prebills/{id}` | **Changed:** header, totals, states, section counts per state, top 10 Payors by net, Billing Issues of its unit, `recalculating` / `progress`, `valuesChanged`. **No Payor × Matter rows** (audit §1.5) |
| `GET /api/prebills/{id}/professionals?after&pageSize` | per Category, billed-as Professional and rate (prebill-review-ux-v2 §3.1): lines, Billable and Worked Time, their values, share, and the Pre-bill's totals; from `prebill_professional_total`; opaque cursor, ≤ 100 |
| `GET /api/prebills/{id}/matters?sort=position\|net\|minutes\|attention&dir&state&reviewer=me\|{id}\|none&q&after&pageSize` | sections: code, title, reviewer, state, lines, minutes, gross, discounts, net, attention, version; keyset on (sort key, position), 25–100; `q` searches code and title in the section index |
| `GET /api/prebills/{id}/matters/{matterId}` | one section: amounts, discount lines, instructions, state history, versions, and its split over the first 50 Payors (`payorsNext` cursor), **computed on read** (§3.8.9) |
| `GET /api/prebills/{id}/matters/{matterId}/payors?after` | the section's split over the Payors, computed on read for the whole section (≤ 500 parts, in memory) and returned 50 at a time in Payor order |
| `GET /api/prebills/{id}/lines?matterId&professionalId&from&to&activityTypeId&state&kind&edited&aboveWorked&hasInstruction&sort=day\|professional\|value&dir&after&pageSize` | ≤ 200 per page (web asks 100); with each entry's Narrative, Activity Type, Worked, Billable and Productive Time, both review states, originals, `edited` |
| `GET /api/prebills/{id}/lines/count?<same filter>` | the count for "selecionar todos os N" |
| `GET /api/prebills/{id}/payors?sort=position\|net&after` / `…/payors/{position}/matters?after` | Payor totals, keyset 50; one Payor's Matters, keyset 50 |
| `POST /api/prebills/{id}/review` | `{ action, sectionVersions: {matterId: v}, lineIds? \| filter + expectedCount, params }` → 200 per-line outcomes + touched sections + header totals + changed Payor totals, or 202 `{ jobId }`. Actions: `mark-reviewed`, `undo-review`, `set-billable-time` (0 = *Zerar*), `set-value` (one-line Edit Total), `set-productive-time`, `edit-narrative`, `set-billed-as`, `set-day`, `set-activity-type`, `set-billable`, `write-off`, `defer`, `defer-above`, `remove`, `transfer`, `restore-original`, `add-instruction`. `preview: true` on any of them (§3.8.6) |
| `POST /api/prebills/{id}/acts/{eventId}/undo` | §3.8.7; 409 `undo-conflict` (a later act changed an entry) or `undo-refused` (each line's own code), with the lines |
| `POST /api/prebills/{id}/{request-adjustment\|return-to-review}` | §3.3 |
| `POST /api/prebills/{id}/print` | PDF in the worker, signed link (ADR-0048) |
| `POST /api/prebills/{id}/lines` | add: `{ matterId, sourceIds \| newEntry, contentVersion }` |
| `GET /api/prebills/{id}/candidates?matterId&from&to&after` | Unbilled entries that may be added, keyset 50 |
| `POST /api/prebills/{id}/edit-total` | `{ scope, matterId?, professionalId?, target, sectionVersions, preview }` → the per-line minutes and the result with its residue (preview never saves) |
| `POST/DELETE /api/prebills/{id}/discounts[/{discountId}]` | reviewer discount lines |
| `POST /api/prebills/{id}/sections/{matterId}/{conclude\|reopen\|return\|delegate\|second-review}` and `POST /api/prebills/{id}/sections/{bulk-action}` | §3.2; bulk ≤ 500 sections. `second-review` takes `professionalId` and an optional `reason`; 422 `reviewer-not-permitted` when that Professional may not review |
| `GET /api/professionals?status=Active&withLogin=true&reviewsPrebills=true&search=` | the Delegar and second-review dialogs' picker: only Professionals whose Profiles grant `prebills.review-own` or `prebills.review-edit` (applied last, to the rows the search and the other filters left, so a keystroke reads only the few Users it matches: the Tenant's Profiles once and those Users, chunked by 500; the Professionals list is already read whole, `professionals.md`) |
| `POST /api/prebills/{id}/{forward\|recall\|refresh-values\|keep-values}` | §3.3, §3.8.5; `{ version }` of the header |
| `GET/POST/PUT/DELETE /api/prebills/{id}/instructions` | §3.7; list keyset 50 |
| `GET /api/prebills/{id}/jobs/{jobId}` | progress, counts, refusal export link |
| `GET /api/prebills/{id}/history?after&pageSize` | **now paged**, keyset (at desc, id), 50 |
| `GET /api/prebills?tab=mine-to-review…` | the list gains the tab *Minhas revisões* |

Exports: `prebill-lines` adds the new line columns, and a new source `prebill-sections` (sections with reviewer and state).

### 3.15 Screens (web `features/prebills`, Feature Guide and Guided Tour per page)

> **Superseded by `docs/specs/prebill-review-ux-v2.md`** (owner approval, 2026-12-03): one viewport-filling workspace per Pre-bill (navigator of sections, pinned section bar with the reviewer actions, a dense grid edited in its cells, a detail panel, an always-visible pager), at `/prebills/:id` and `/prebills/:id/matters/:matterId`. The summary cards, the Casos tab and the stacked section page below are replaced as that Spec's build steps land; the Feature Guide topics listed at the end of this section still apply. The text below is kept as the record of the first build.

Per `docs/ux/reference-patterns.md`.

**`/prebills/:id` (Pre-bill page), summary first:**

- **Header:** number, Client, arrangement, period, state, the actions allowed (each disabled with its reason), and the banners:
  - *Valores mudaram* with *Atualizar valores* / *Manter valores*;
  - *Recalculando 40%*;
  - *Devolvida: <instrução>*.
- **Cards:**
  - totals (gross, discounts, net);
  - sections by state (*Pendentes 120 · Em revisão 30 · Concluídas 350*), clickable as a filter;
  - top Payors;
  - "Meus casos: 4 pendentes".
- **Tabs:**
  - **Casos** (default): the paged section list, 50 per page. Chips: estado, revisor (*Meus casos*, *Sem revisor*, a Professional), busca. Sort by código, valor, horas or atenção. Row actions: *Abrir*, *Concluir*, *Delegar*, *Devolver ao revisor*. Checkboxes allow bulk conclude and bulk delegate.
  - **Profissionais:** the per-Professional summary.
  - **Pagadores:** Payor totals, paged. A row opens that Payor's Matters, paged.
  - **Instruções**.
  - **Histórico** (paged).

**`/prebills/:id/matters/:matterId` (section page, new route):**

- **Section header:** reviewer, state, totals, discount lines, Payor split collapsed (computed on read when opened, paged, §3.8.9), and the actions *Concluir* (and *com restrições*), *Editar total*, *Desconto*, *Acumular acima de*, *Instruções*, *Adicionar lançamentos*.
- **The lines grid:**
  - virtualized (`@tanstack/react-virtual`, MIT; new dependency, OSI licence), fetching keyset pages of 100 as the user scrolls;
  - at most 5 pages kept; pages furthest from the viewport are dropped and fetched again on return;
  - about 40 rows in the DOM.
- **Columns:** day, Professional (billed-as, with the worker when different), Activity Type, Narrative (inline edit), Worked, Billable (inline edit, "acima do trabalhado"), Productive (when the setting is on), rate, value with an "original" hint when edited, state badges (both reviews, W.O., não cobrável), instruction icon.
- **Selection:** a checkbox per row, "selecionar página" and "selecionar todos os N que atendem ao filtro" (the count comes from `/lines/count`); bulk actions on the selection or on the filter.
- **Keyboard** (LegalDesk 12 is click-to-edit only; this goes beyond it):
  - ↑/↓ moves between rows; Enter edits the focused cell; Esc cancels;
  - Space selects the row; Shift+↑/↓ extends the selection;
  - Alt+↓ / Alt+↑ goes to the next or previous section;
  - R marks reviewed; N marks non-billable; W writes off; A defers; Ctrl+Z undoes the last act;
  - "?" lists the shortcuts.

  Every shortcut is also a button, and focus is always visible (WCAG 2.2 AA). Every save confirms visibly, with *Desfazer* on the banner ("Tempo revisado salvo; caso: 12.340,00 → 12.100,00").
- **Edit Total dialog:** scope, target, preview table (per line: minutes before → after, value), the residue, then *Aplicar*.
- **Rate-at-issue dialog** (§3.10) belongs to the M5 issue screens.

Screens never compute an amount: every amount shown is the server's (PE §3.13).

The Feature Guide sections (pt-BR, en, es) cover:

- why edits change the time entry, and that cancelling keeps them;
- who reviews which Matter, and delegation;
- what *Concluir com restrições* means;
- Edit Total versus a discount, with the rounding to the time unit and the residue;
- write-off, defer and remove, and how each comes back;
- why Payor shares and rates are not editable here;
- the exchange rate at issue (with M5).

Each section gets Help Assistant golden cases. Tours: `/prebills/:id` and `/prebills/:id/matters/:matterId`.

### 3.16 Audit

- **Per entry:** every change is a `time_entry_approval_history` row of kind `prebill`, with `changes` (before → after), the Pre-bill number and the act's request key. A *new* index `(request_key)` on that table (partial, `WHERE request_key IS NOT NULL`, on PostgreSQL) lets undo (§3.8.7) find an act's rows without scanning.
- **Per Pre-bill:** `prebill_event` per act: generated, edited (action, counts, sections with totals before → after), concluded, reopened, returned, delegated, forwarded, recalled, values refreshed or kept, exchange rate updated, canceled.
- **Per write-off:** the `write_off` row.
- **Per split:** both entries' history.

Together these answer "who changed what, from what, on which Pre-bill" without copying lines (ADR-0055 §5). The section's state history comes from its events.

## 4. Volumes and performance

**Expected volumes** (largest firm planning case as PE §4; **target Pre-bill: 1,000,000 lines, 500 Matters, 500 Payors**, confirmed by the product owner 2026-12-02 with no compromise on UI/UX or performance; to be confirmed by the pilot's Readiness Scan counts of `FAT_PREFATURA_TIMESHEET` per pre-bill):

| Table | Typical Pre-bill | Target Pre-bill | Tenant now (largest) | Tenant in 5 years |
|---|---|---|---|---|
| `prebill_line` | 30 | 1,000,000 | 300,000 a month | 15,000,000 (PE) + a few target Pre-bills |
| `prebill_group` | 3 | ≈ 25,000 (500 Matters × ≈ 50 Professional-rate groups) | 30,000 a month | 1,500,000 |
| `prebill_professional_total` (ux-v2 §3.1) | 2 | ≤ 25,000 (500 Matters × ≈ 50 Professional-Category-rate rows; never more than the groups, which also split by month) | 20,000 a month | 1,000,000 |
| `prebill_matter` | 1.3 | 500 | 26,000 a month | 1,600,000 |
| `prebill_payor_amount` | not written while in review (§3.8.9); materialised at issue (M5) | — | as PE | as PE, issued Pre-bills only |
| `prebill_payor_total` | 1–3 | 500 | | 2,000,000 |
| `prebill_event` | 5–20 | ≈ 50,000 (one per act) | | 30,000,000 |
| `time_entry_approval_history` (kind `prebill`) | 5 per Pre-bill | up to 1,000,000 per bulk act over all lines | | +20,000,000 |
| `prebill_instruction` | 0–3 | ≤ 5,000 | | 3,000,000 |
| `prebill_review_request` | per act, 7 days | | ≤ 200,000 alive | ≤ 200,000 alive |
| `write_off` | 0–1 | ≤ 1,000,000 | 5,000 a month | 750,000 |

**Queries and indexes** (both migrations; new ones marked *new*):

- *Sections and reviewers* (plan step 7): a section act is O(its section's lines) and touches one section; the summary adds one grouped count over `prebill_matter (prebill_id, state)` (≤ 500 rows; "Meus casos" counts the Professional the screen passes, which it read once from `GET /api/professionals/me`); the sections page and the section add their reviewers' names (2 queries; the User's Professional only for `reviewer=me`), so the summary's budget rises from 6 to 7, the sections page's from 3 to 5 and the section's from 6 to 8. A conclusion runs 22 commands, a delegation 15. Each section row carries its review (about 200 bytes), so a page of 100 sections may reach 45 KB uncompressed; the restriction and return instruction come only with the section. Concluding a section of 30,000 lines marks its entries in 60 statements of 500 plus their history rows: a few seconds, synchronous; bulk conclude marks at most 30,000 lines in one request (422 `too-many-lines`, "conclude fewer sections"); more belongs to the background bulk of step 11.

- *Review edits* (plan step 8, `POST /api/prebills/{id}/review`, ≤ 500 lines): constant in the number of lines, never reading another section's lines. Measured at 40 to 42 commands for one line or many: the idempotency check and the lines' sections (2), the signed-in User's Professional (1), the sections' locks with the header re-read (4), the lines under the lock (1), the entries, their Activity Types and Professionals, and their save with the history rows and the revaluation outbox (≈ 6), the synchronous valuation (the rate context of the Matters, the Professionals' periods, the stored valuations and their save, ≈ 10), the incremental recompute of §3.8.2 (≈ 10), the section's state, the event and the request (2), and the edited lines as the grid shows them (3). The 14 first estimated left out the synchronous valuation and the lines read back; the budget is 42. A many-line act costs the same: every read is an IN list of ≤ 500 and every write is one batched save per table, so `POST …/review (200 lines, one section)` has the same budget (43 on Oracle, whose provider saves each table's rows as a batch of its own), asserted on both databases. The line's originals are copied at its **first edit** (the entry can't change while on the Pre-bill except through it, so they are still the line's and the entry's), so emission writes nothing more per line. An edit never reads or changes `valuesChangedBy`, which lives on the header that edits never lock (§3.8.8): *Atualizar valores* (plan step 14) counts it again. A line marked non-billable stays on the grid out of the totals, so the section's page adds one index-only count of its lines over `(prebill_id, matter_position, line_ordinal)` for the grid's length: its budget rises from 8 to 9.

- *Edit Total* (plan step 10, `POST /api/prebills/{id}/edit-total`, ≤ 500 time lines): first the scope's sections, their versions and its size from the stored rows (a section: its `prebill_matter` row; a Professional: its `prebill_professional_total` rows with the request's Matter, Category and rate, grouped by position, then those sections by `(prebill_id, position)`; the Pre-bill: `prebill_totals.line_count`, then its sections; a selection: its lines' positions by id), so a large Pre-bill's lines are never scanned, to refuse it or to find a scope; then the scope's lines by `(prebill_id, matter_position, line_ordinal)` with `matter_position` = the section's or `IN` the Professional's positions (≤ 501 rows, `LIMIT`); a Professional across the Pre-bill reads its `prebill_professional_total` rows by `(prebill_id, matter_position)` with a filter on the Professional, at most the Pre-bill's ≈ 25,000 narrow rows, the same read as the Profissionais tab; the entries' facts and Activity Type flags (`TotalEditFactsAsync`, IN ≤ 500), the User's Professional, the Billing Increment, the Matter codes and Professional names (one call each); the spread in memory in exact fractions (≈ 2 µs a line; 200,000 lines in well under a second, asserted); then the review edit path of 500 lines (§3.8.2). Measured 2026-12-04 on PostgreSQL: 43 commands for a preview and 47 to apply (one fewer than the first build, since the section's row now gives its position, size and version at once). The estimate of 16 left out the review path it runs through (≈ 40, as *Review edits* above); the budget is 47 (50 on Oracle, measured there at 46 for a preview and 50 to apply). A preview runs the act and rolls it back, so it is exactly what applying gives, holding its sections' locks for that one transaction (< 100 ms). Memory: ≤ 500 lines × ≈ 300 B and the answer (≤ 500 changed lines, ≈ 120 KB uncompressed at the limit). *Synchronous limit* (`EditTotalSyncLimitPerformanceTests`, Performance workflow suite `edit-total`, on demand). A 500-line section cut by half, every line changed and the target met exactly (entries of 12 to 60 minutes), three runs each in each of two workflow runs, 2026-12-05 and 2026-12-06 (ranges cover both). The times are in-process (TestServer, no network or TLS) on a shared 4-vCPU GitHub runner with the database in a container on the same runner, not production latencies.

| | Preview | Apply | Undo | Answer |
|---|---|---|---|---|
| PostgreSQL | 433–496 ms | 480–610 ms | 459–553 ms | 160 KB |
| Oracle | 643–1,365 ms | 785–1,716 ms | 752–1,728 ms | 153 KB |

**Target per database** (decision 2026-12-05): **PostgreSQL 1 s, Oracle 2 s** for 500 lines, for each of preview, apply and undo, on the shared 4-vCPU runner. The case asserts the best of three runs against its database's target. Oracle varies about twofold between runners (the second run's best was under 1 s, the first's 1.2 to 1.4 s), which is why its target has the headroom. The Oracle target is temporary: a follow-up (#367) profiles and speeds up the Oracle write path to bring it under 1 s, and the target is never raised again without the owner. Why Oracle is slower, as far as known (not yet profiled): the command count is about the same on both databases (*Edit Total* above: 47 commands to apply on PostgreSQL, 50 on Oracle), so the difference is per round trip and per write. Known: the Oracle provider saves each table's rows as a batch of their own (§4 *Review edits*), and the Oracle Database Free container shares the runner's CPUs with the test host. Suspected, for the profile to confirm: the 500 entries', lines' and valuations' updates run as one statement per row inside those batches, where array binding or a set-based update would make one. The preview pays the same writes, since it runs the act and rolls it back. The limit stays 500. Above it the synchronous path can't run: Time & Expense takes ≤ 500 entries per act (`PrebillEntryEdits.MaxEntries`) and the review path reads in IN lists of ≤ 500. At ≈ 1 ms (PostgreSQL) to ≈ 3 ms (Oracle) a line, 2,000 lines would take ≈ 2 to 6 s per request. Larger scopes are plan step 11's background act. *Current total* (`POST …/edit-total/current`, 2026-12-05): a Matter section or the whole Pre-bill, 3 commands: the Pre-bill visibility check; the header's currency with the section's row or `prebill_totals.line_count` (one query); and the scope's `prebill_group` rows summed per rounding group by `(prebill_id, matter_position, …)`, run only when the scope has ≤ 500 lines, so ≤ 500 groups. It never reads `prebill_line`. A line or a selection, 3: the visibility check, the header's currency and terms, its ≤ 500 lines by primary key. A Professional's row, 5: the visibility check, the header, its `prebill_professional_total` positions and size, their sections, and its ≤ 501 lines by `(prebill_id, matter_position, line_ordinal)`, as the preview reads them. Budget 5. Memory: ≤ 501 narrow rows; the answer is under 200 bytes.

- *Summary* (`GET /api/prebills/{id}`, 5 queries):
  - header by key;
  - section counts per state over `prebill_matter (prebill_id, state)` *new* (≤ 500 rows);
  - top 10 Payors from `prebill_payor_total (prebill_id, net desc, payor_position)` *new*;
  - unit Issues;
  - the access snapshot (cached).
  
  The per-Professional card reads `prebill_group (prebill_id, billed_as_id)` *new*: an aggregate over ≤ 25,000 rows, < 30 ms. The `/professionals` tab reads `prebill_professional_total (prebill_id, matter_position)` (ux-v2 §3.1, 2026-12-04): the same size and cost, with the Category and Worked Time the groups don't keep, maintained by difference under the section's lock like the groups.
- *Sections page:* a Pre-bill has ≤ 500 sections (the target), so the page reads them all by `(prebill_id, position)` (exists). It filters and sorts them in memory (≤ 500 rows, ≈ 150 KB, < 5 ms), and returns the requested page with a cursor (sort key, position). There are no extra sort indexes. Matter names for the page come through `IMatterDirectory` (one call, ≤ 100 ids). `q` searches the section's copied `matter_code` / title, a *new* column copied at generation, with an index `(prebill_id, matter_code)`.
- *Lines page:* **filter by `matter_position`** (from the section) instead of `matter_id`, and page the default order by keyset on `line_ordinal`: the line's place in its section, dense at generation (by day, then item), a line added later taking the next after the section's highest, gaps left by removals. `prebill_line (prebill_id, matter_position, line_ordinal)` *new, unique* serves a pure range read, and a scrollbar jump seeks `line_ordinal > N` (one index seek however deep in a 1,000,000-line section; never OFFSET, ADR-0048). The jump is approximate where lines were removed; the grid shows the rows it gets. Other sorts load by keyset only, with no random jump: the scrollbar is sized from the count and a far drag fetches forward with a visible "carregando". This fixes the audit's §1.2 caveat: each page cost the lines of every section before it. A transfer inside the Pre-bill updates the line's `matter_position`. Sort by Professional uses `(prebill_id, matter_position, billed_as_id, day, id)` *new*. Sort by value sorts the section's range with `LIMIT 101`: the largest section is ≤ 100,000 lines at the target (≈ 80 ms top-N). Filters (Professional, day range, Activity Type, state, edited) are predicates on that range. Entry texts come through `IPrebillItems.TextsAsync` (IN ≤ 200), Professionals through `IProfessionalDirectory` (one call). Total: 4 queries.
- *Payors tab:* `prebill_payor_total (prebill_id, payor_position)` *new* (unique), and the net index above. A Payor's Matters are computed on read (§3.8.9): one page of 50 sections by `(prebill_id, position)` with their stored amounts and arrangement-level lines, split in memory, taking that Payor's part (≈ 2 queries, < 50 ms).
- *Local edit:*
  - the lines by `(prebill_id, source_kind, source_id)` (exists, unique);
  - the groups by their key: unique index `(prebill_id, matter_position, group_key_hash, month)` *new*;
  - the section by `(prebill_id, position)`;
  - entries by primary key.
  
  About 12 statements for one line, about 16 for 500 lines.
- *Set-based emission* (ADR-0057 §7), per unit:
  1. Time & Expense fills the Item Stage with the eligible entries. The stage has a **unique key on `id`**, so an entry matched by both inserts below, or by overlapping ranges, is refused at once rather than billed twice: the second insert adds `AND NOT EXISTS (SELECT 1 FROM item_stage …)`, and a violation is a bug that fails the unit. The first insert is `INSERT INTO item_stage SELECT id, version, matter_id, worked_on, billed_as, billable_minutes, activity_type_id … FROM time_entry WHERE (matter_id, worked_on) in the unit's ranges AND billable AND Unbilled AND NOT on_pre_bill AND NOT locked AND (deferred_until IS NULL OR deferred_until <= :to)`, by the existing `(matter_id, worked_on)` index, ranges OR-ed in chunks of 100 Matters.
     Then a second `INSERT … SELECT` takes the **deferred entries before the period** (§3.6: picked up whatever the batch's `from`): `… WHERE matter_id IN (the unit's Matters) AND deferred_until IS NOT NULL AND deferred_until <= :to AND worked_on < :from AND <the same billable / Unbilled / not on a Pre-bill / not locked predicates>`. Its ranges are the months before `from` that this arrangement covers for each Matter's fees, ended coverage included (an entry deferred from this arrangement's Pre-bill stays its pending work after the Matter moves on), up to the day before the first day the unit reads anyway; an entry of a month another arrangement covered is that one's. The item-by-item path reads the same ranges. This uses the *new* index `time_entry (matter_id, deferred_until)`: partial `WHERE deferred_until IS NOT NULL` on PostgreSQL; on Oracle the function-based `IX_TIME_ENTRY_DEFERRED` on `(CASE WHEN deferred_until IS NOT NULL THEN matter_id END, deferred_until)`, which the query filters by with that same expression (a test reads the index's expression back from the data dictionary and checks the plan uses it). So it stays as small as the number of deferred entries. A deferred entry of a Valor mínimo or Misto arrangement dated before its fixed reference start or after its end (no Minimum or Excess Period can bill it) raises `deferred-outside-period` and the unit bills nothing; one dated in a period already billed bills as a late entry (billing-methods-m3.md §3.3). Every section's lines are numbered by the database once they are in, on both paths, by day and then the item's id as canonical text (`ItemStage.LineOrder`), so line ordinals match across paths and databases.
  2. Billing aggregates the groups: `SELECT matter_id, billed_as, rate, invoice_category, rate_currency, month, COUNT(*), SUM(minutes), SUM(value) FROM item_stage JOIN time_entry_valuation … GROUP BY …` (≈ 25,000 rows).
  3. `PrebillMath` runs on the groups.
  4. Lines go in with `INSERT INTO prebill_line SELECT … FROM item_stage JOIN time_entry_valuation`.
  5. Groups, sections, discounts and the ≤ 500 Payor totals go in by multi-row insert. No Payor × Matter rows are written (§3.8.9).
  6. The link is one `UPDATE time_entry SET on_pre_bill = 1, version = version + 1 WHERE id IN (SELECT id FROM item_stage s WHERE s.version = time_entry.version)`; an affected count below the staged count is `concurrent-change` and the unit retries (ADR-0047 §5).
  
  **≈ 30 statements, whatever the size.** On Oracle, `item_stage` is a global temporary table `ON COMMIT DELETE ROWS`. On PostgreSQL it is `CREATE TEMP TABLE … ON COMMIT DROP`, created by the contract at the start of the transaction. Statistics: an `ANALYZE` of the temp table after filling, on PostgreSQL only; Oracle uses dynamic sampling.

**Pagination:**

- sections keyset 25–100;
- lines keyset ≤ 200 (web 100);
- Payors and a Payor's Matters keyset 50;
- history keyset 50;
- candidates keyset 50.

No OFFSET anywhere. Bulk jobs walk the Item Stage snapshot in batches of 2,000.

**Memory per request:**

- *Server:*
  - summary < 200 KB;
  - a page of ≤ 200 lines < 300 KB;
  - a local edit holds the touched sections' groups (≤ a few hundred) and their in-memory Payor split (≤ 500 × months parts), < 2 MB;
  - a cross-Matter re-spread holds every group (25,000 × ≈ 200 B = 5 MB) and the 250,000 Payor parts, summed per Payor as they are computed (≈ 25 MB at most if held), < 40 MB;
  - an emission unit at the target holds the groups (5 MB), the snapshot with 500 Payors and contacts (≈ 1 MB) and ≤ 500 Payor totals. **Budget ≤ 100 MB at any size** (lines never enter the worker's memory), against ADR-0047 §8's 64 MB for ≤ 10,000 lines. A unit above 10,000 lines may use up to 100 MB; the per-installation worker cap applies.
- *Responses (uncompressed; target sizes asserted by tests):* summary ≤ 50 KB; sections page of 50 ≤ 30 KB; lines page of 100 ≤ 80 KB; Payors page of 50 ≤ 15 KB; edit answer ≤ 100 KB with ≤ 500 changed Payor totals.
- **Response compression:** Host.Api turns on `UseResponseCompression` (Brotli, then gzip) for `application/json` and `application/x-ndjson` above 1 KB. It is never applied to responses that echo user input next to secrets. None of these do: tokens travel in headers.
- *Browser:* summary + one sections page + ≤ 5 line pages (≤ 500 lines, ≈ 400 KB) + one section's Payor page. About 40 rows in the DOM. The page never holds another section's lines: opening a section drops the previous one's pages.

**Time and timeouts** (p95 on the staging database at the target volume):

| Request | Target |
|---|---|
| summary | < 300 ms |
| sections page | < 200 ms |
| lines page | < 200 ms |
| Payors page | < 150 ms |
| local edit + recompute (≤ 500 Payors) | **< 100 ms** |
| bulk ≤ 500 lines synchronous | < 1 s |
| background re-spread at 500 × 500, end to end (read ≈ 25,000 groups, compute with 250,000 Payor parts, write ≤ 500 sections and ≤ 500 Payor totals) | **< 1 s** |
| a section's Payor split on read (500 Payors) / a Payor's Matters page (50 sections) | < 50 ms |
| bulk job | ≥ 1,000 lines per second on both databases (1,000,000 lines ≤ 17 min). The weekly suite measures it, and the target rises only when measured |
| emission of the target Pre-bill (worker) | ≤ 5 min |

Locks and sizes for the target emission:

- The link `UPDATE` holds row locks on the 1,000,000 staged entries until commit. A timekeeper cannot edit those entries anyway once they're billed. The ones still unlinked wait at most `lock_timeout` 5 s, then get `entry-locked` with "tente em alguns minutos".
- Oracle undo for 1,000,000 updates is about 300 MB. The Readiness Scan checks `UNDO_RETENTION` and the tablespace (PE §4).
- Request timeouts stay under the 60 s proxy limit. Everything above 2 s runs in the worker.

**Load on others:**

- **Edits** lock only their own sections and the rows those sections own, then the Payor totals (plain arrangements only) and the `prebill_totals` row last, in the order of §3.8.8. They never lock the header.
- **Twenty reviewers** editing different sections at once serialize only on the `prebill_totals` row (one `UPDATE` and the commit, a few ms each), with or without arrangement-level steps. The re-spread runs in the background (§3.8.4).
- **Bulk jobs** commit every 2,000 lines. They hold no lock between batches and run ≤ 2 per Tenant.
- **Emission** holds locks as above. A 1,000,000-line unit counts as weight 1,000,000 in the batch's largest-first order (ADR-0047 §8), so it starts first.

**Query budgets** (`tests/budgets.json`, `[QueryBudget]` tests with `MeasuredAsync`; access snapshot excluded):

| Key | Budget |
|---|---|
| `GET /api/prebills/{id}` | 6 |
| `GET /api/prebills/{id}/matters` | 3 |
| `GET /api/prebills/{id}/lines` | 4 |
| `GET /api/prebills/{id}/payors` | 2 |
| `GET /api/prebills/{id}/history` | 2 |
| `POST …/review` (1 line or ≤ 500, valued synchronously; see *Review edits* above) | 42 |
| `POST …/sections/{m}/conclude` | 5 |
| `POST …/sections/{m}/delegate` | 17. Raised from 15 on 2026-12-04 (owner decision O11): the new reviewer must be a User who may review, read once per request through `IUserDirectory.MayEverAsync` (the Tenant's Profiles, a few hundred rows, and that User's Profiles: 2 commands). A bulk delegation reads it once for all its sections. *Assumir* and the second review pay the same; generation pays it once per Pre-bill whose Matters have a route, not per section |
| `POST …/edit-total` (one section) | 47 (Oracle 50); see *Edit Total* below |
| `Pre-bill emission, per unit` | 43 (Oracle 39, no temporary table or `ANALYZE`), **replaces** the per-2,000-lines budget. Raised by 4 on 2026-12-04 (O11, from 39 and Oracle 35): the budget scenario now gives a Matter a route with a User, as real Tenants have, so it measures the reviewer flow's reads for a routed Matter, which it skipped before, among them the new read of who may review (`IUserDirectory.MayEverAsync`: the Tenant's Profiles and the route's Users, 2 commands); all of them run once per unit, not per section. Raised by 1 on 2026-12-03 when step 7 merged: the unit copies each section's reviewer route (`PrebillReviewerFlows.AssignAsync`, §3.2), one statement. Measured when built (2026-12-03): the ≈ 30 statements of the set-based path above, the arrangement read once in full under its lock, and the unit's own bookkeeping |

Response size budgets are asserted alongside (the bytes above).

**How it is tested:**

- **Conformance and property tests:**
  - `PrebillMath` conformance vectors gain Edit Total, Defer split and rate-update cases.
  - A property test runs 3,000 seeded Pre-bills × random act sequences (edit, write-off, defer, transfer, edit total, discount, rate update) and asserts that the incremental layers equal a full `PrebillMath` run to the cent after every act.
  - A second property test asserts that set-based emission gives exactly the lines (with their line ordinals) and amounts of the item-by-item path, on seeded random firms over every method mix (hourly with discounts and several Payors, per-invoice cap with a Carried Balance, overall cap, Valor mínimo, Misto, fixed instalments, a missing rate, a missing exchange rate, deferred entries): 300 seeds in CI on PostgreSQL and 100 on Oracle (300 take ≈ 22 min there), 1,000 in the weekly suite (`PrebillSetBasedPropertyTests`). Deferred pickup with the batch's "from" set (into a covered month, into a month another arrangement covered, not yet due) and a deferred entry no Minimum Period can bill (`deferred-outside-period`) have their own cases.
- **Integration tests on PostgreSQL and Oracle (CI):**
  - every action and refusal;
  - concurrency: two sections in parallel both succeed; the same section gives `stale`;
  - idempotent replay;
  - `recalculating` refusals;
  - cancel and regenerate carrying instructions and discounts;
  - permissions and the amount gate.
- **E2E** for the two pages, inline edit, bulk by filter and the tours.
- **Weekly performance suite** (PostgreSQL; Oracle monthly): a synthetic Pre-bill of 1,000,000 lines, 500 Matters and 500 Payors (generated deterministically, ADR-0047 §8). It asserts:
  - emission ≤ 5 min and ≤ 100 MB;
  - the p95 targets above over 200 sampled requests;
  - a bulk write-off of 100,000 lines ≤ 100 s (the ≥ 1,000 lines/s floor);
  - the background re-spread at 500 × 500, end to end < 1 s and phase by phase (reading ≈ 25,000 groups, computing, writing), and the edit-to-settled latency while 20 simulated reviewers edit;
  - response sizes.
  
  A regression fails the job.

### 4.1 Reviewer resolution (§3.2.1, ADR-0060)

| Table | Typical | Target / largest | Tenant in 5 years |
|---|---|---|---|
| `matter_reviewer` (+ `position`) | 0–2 per Matter | ≤ 20 per Matter | ≈ 600,000 (300,000 Matters) |
| `billing_arrangement_reviewer` (arrangement, position, Professional) | 0–2 per arrangement | ≤ 10 | ≤ 4,000,000 (2,000,000 arrangements); index (`professional_id`) for *Substituir revisor* |
| `prebill_matter.reviewer_origin` | one text column per section | | as `prebill_matter` |

- **Generation, per Pre-bill** (the stress case is 25,000 sections; 500 is the target Pre-bill): Matter routes 2 queries per 500 Matters (`IMatterDirectory.ReviewersAsync`, `ORDER BY matter_id, position, professional_id`, primary key); parents' routes 2 per 500 parents, only when child Matters are present; the arrangement's list 1 query; the Client's Responsible Partner 1, read only when some section's own and parent routes give nobody (plus 1 Professional read and 1 read of who may review when that partner is not already among the people read); the firm default 0 (`ITenantSettings`, cached); Professionals 1 per 500 distinct people; who may review 1 Identity read. ≈ 105 indexed queries for 25,000 sections, ≈ 1–2 s on PostgreSQL, inside the unit's transaction. Memory: routes ≈ 200 B per Matter, ≈ 5 MB at 25,000. No query per section.
- **Writes:** one `prebill_reviewer` row per flow member (≈ 2 per section), batched by EF, as today.
- **Matter save** gains no query for the order (the rows are loaded with the Matter, ≤ 20). The arrangement editor gains at most 1 query (its list, ≤ 10 rows). Budgets: `[QueryBudget("Pre-bill reviewer resolution, per Pre-bill")]` measures one resolution (`PrebillReviewerFlows.AssignAsync`, settings already cached and the Matters' summaries already read by the unit's emission, which the sections' names reuse through `UnitMatterSummaries`, prebill-review-ux-v2 §11 step 8b2c) in its worst case (a child Matter whose own route gives nobody, so the parents are read, and a Client Responsible Partner on no route, so the arrangement's reviewer list, the Client, that Professional and who may review are read: 12 commands on PostgreSQL; R3 raised it from 11 by the one read of the arrangement's list, made only when a section's own and parent routes give nobody) and fixes its commands per Pre-bill up to 500 Matters; a batch request adds 2 reads (the default's eligibility, ADR-0060 §3), not per unit; the existing "Pre-bill emission, per unit" budget still bounds the whole unit unchanged, since the Client is read only for sections whose routes give nobody.
- **"Quem revisará a pré-fatura":** one request per Matter page, ≤ 8 queries (the Matter's route, parent, covering arrangements this month, their lists, the Client, Professionals, who may review).
- **Batch warnings:** the sections that reached nobody are counted while assigning (no extra query) and stored on the unit as a count; the list is the Pre-bill's own *Sem revisor* filter (keyset-paged), so nothing grows with the batch.
- **Substituir revisor:** preview = 4 counting queries on indexed `professional_id` columns (`matter`, `matter_reviewer`, `billing_arrangement_reviewer`, the setting); the change runs in chunks of 500 keyed by id (keyset, never OFFSET), ≤ 500 inline (≤ 5 s), more in the Worker.
- **Filter *Revisor sem permissão*:** the set of Professionals who may review is read once per request (≤ a few thousand ids), then the sections filter is `reviewer_id NOT IN (…)` chunked by 500, on the existing (`prebill_id`, `reviewer_id`) index.
- **Tests:** a Host.Api test per source of the table in §3.2.1; the query budget above; Oracle in CI.

## 5. Acceptance Examples

Synthetic data. Billing Increment 6 minutes, raw rounding mode, BRL unless said. Amounts are hand-checked.

1. **Edit Total on a Matter (lower).** Section M3, Pre-bill 7001:

   | Line | Professional | Time | Rate | Value | Notes |
   |---|---|---|---|---|---|
   | A | Ana | 120 min | 600,00 | 1.200,00 | |
   | B | Bruno | 90 min | 400,00 | 600,00 | |
   | C | Bruno | 60 min | 400,00 | 400,00 | Activity Type "Reunião com o cliente", flagged *Não ajustar ao editar total* |

   - Gross 2.200,00. Carla (Sócio revisor, Section Reviewer, `lower-total`) types target 2.000,00.
   - *P* = 400,00, *V* = 1.800,00, *S* = 1.600,00.
   - A: *q* = 1.200 × 1.600 / 1.800 = 1.066,67 → 1.066,67 × 60 / (600 × 6) = 17,78 increments → 18 → **108 min**, 1.080,00.
   - B: *q* = 600 × 1.600 / 1.800 = 533,33 → 533,33 × 60 / (400 × 6) = 13,33 → 13 → **78 min**, 520,00.
   - C: unchanged, 400,00.
   - New gross **2.000,00**, residue 0,00. Entries A and B have Billable Time 108 and 78; Worked Time stays 120 and 90. Each entry has a history row `billable-time` (source Pre-bill 7001, `edit-total`).
2. **Edit Total with a residue.** Same section, target 2.050,00: *S* = 1.650,00.
   - A: 1.100,00 → 18,33 → 18 → 108 min, 1.080,00.
   - B: 550,00 → 13,75 → 14 → 84 min, 560,00.
   - Gross **2.040,00**. The dialog shows "Total obtido 2.040,00; alvo 2.050,00 (−10,00): o tempo anda em unidades de 6 minutos".
   - Target 2.300,00 by Carla → raises, needs `raise-total` (Sócio revisor has it). The same target by a Faturista → 403 `raise-total-not-permitted`.
3. **Edit Total below the protected.** Target 300,00 → *S* = −100,00 → A and B go to 0 minutes; gross 400,00. Target on a section whose only line is protected → 422 `nothing-to-adjust`.
4. **Write-off with Payors.** Section M1, two Payors 50 % / 50 %, arrangement discount 10 %:
   - Before: Ana 120 min at 450,00 = 900,00; Bruno three entries of 30 min at 300,00 = 150,00 each (group 450,00). Gross 1.350,00, discount 135,00, net 1.215,00. Payors: gross 675,00 / 675,00, discount 67,50 / 67,50, net 607,50 / 607,50.
   - Diego (Faturista, `review-edit`, `write-off`) writes off one Bruno entry, reason "cortesia".
   - After: Bruno's group 300,00; gross 1.200,00, discount 120,00, net 1.080,00. Payors 600,00 / 600,00, 60,00 / 60,00, 540,00 / 540,00. Header and Payor totals move by −150,00 gross, −15,00 discount, −135,00 net.
   - The entry is Written Off. The `write_off` row has 30 min, 150,00, "cortesia". The line shows "W.O." struck through.
   - "Desfazer write-off" before forwarding restores the totals exactly.
   - Writing off all four lines one by one: the fourth is refused, `last-billable-line`.
5. **Defer above an amount (split).** Section M2, Bruno at 500,00:

   | Entry | Day | Time | Value |
   |---|---|---|---|
   | E1 | 03/11 | 60 min | 500,00 |
   | E2 | 10/11 | 90 min | 750,00 |
   | E3 | 20/11 | 30 min | 250,00 |

   - Gross 1.500,00. *Acumular acima de* 1.000,00.
   - E1 kept (cumulative 500,00).
   - E2 crosses 1.000,00. Room left 500,00 → whole increments with value ≤ 500,00: 60 min (10 increments, 500,00). E2 keeps Worked 90 and gets Billable Time **60 min**. A new entry E2′ gets Billable Time **30 min** with Worked 0, the same day, Narrative and review states, and is deferred until 01/12.
   - E3 deferred whole.
   - The section bills **1.000,00**. E2′ and E3 show *Acumulado*, out of the totals. Bruno's day of 10/11 still sums 90 Worked minutes: E2 holds them all.
   - *Desfazer* now deletes E2′ and gives its 30 minutes back to E2's Billable Time (90 min) and brings E3 back: 1.500,00 again.
   - Re-applied, then the Pre-bill is forwarded: E2′ and E3 are released, Unbilled with `deferred_until` 01/12. A batch for November run again does not pick them. The December batch does, even with `from` = 01/12.
6. **Transfer inside and out.** Bruno's entry F (30 min, 300,00/h, 150,00) on section M1 of Pre-bill 7001:
   - Transferred to M2, which has a section on 7001 and whose terms give Bruno 350,00/h → the line moves to M2 at **175,00**. M1 −150,00, M2 +175,00, and both sections' Payor rows are recomputed. Had a reviewer set F's Billable Time to 24 min, it clears and follows the 30 worked (`TR` §3.2 rule 4).
   - Transferred to M9, which is not on 7001 → the line leaves 7001. F is Unbilled on M9 and revalued with M9's terms. M1 −150,00.
   - Transferred to a Matter whose Rate Table is in USD while 7001's groups are BRL → `transfer-currency`.
7. **Exchange rate updated at issue (M5).** Arrangement in USD, Rate Table in BRL, two Payors 60 % / 40 %, discount 10 %. Pre-bill frozen at PTAX 5,0000 BRL per USD (factor 1 / 5 = 0,2):

   | | Total | Payor A (60 %) | Payor B (40 %) |
   |---|---|---|---|
   | Gross (BRL group 10.000,00) | 2.000,00 | 1.200,00 | 800,00 |
   | Discount 10 % | 200,00 | 120,00 | 80,00 |
   | Net | 1.800,00 | 1.080,00 | 720,00 |

   Issuing the Invoice from the Pre-bill, *Atualizar câmbio* is on, and the arrangement's "Data do câmbio" is the issue date: 04/01/2027 → rate of 03/01, PTAX 5,2000, factor 1 / 5,2 = 0,1923076923…

   | | Total | Payor A | Payor B |
   |---|---|---|---|
   | Gross | Round(10.000 × 0,1923076923…) = **1.923,08** | 1.923,08 × 0,6 = 1.153,848 → **1.153,85** | 1.923,08 × 0,4 = 769,232 → **769,23** |
   | Discount | Round(192,308) = **192,31** | 115,386 → **115,39** | 76,924 → **76,92** |
   | Net | **1.730,77** | **1.038,46** | **692,31** |

   The Payor sums check: 1.153,85 + 769,23 = 1.923,08; 115,39 + 76,92 = 192,31; 1.038,46 + 692,31 = 1.730,77. The dialog shows 5,0000 → 5,2000 and per Payor 1.080,00 → 1.038,46 and 720,00 → 692,31. On confirm, event `exchange-rate-updated`.
   - Issuing instead from an approved Draft Invoice: the toggle is off and the Invoice bills 1.080,00 / 720,00 at 5,0000. With the toggle off and the frozen rate dated 15 days ago (setting 7) → warning "câmbio de 15 dias atrás" and confirmation.
8. **Concurrency and idempotency.**
   - Carla edits a line on M1 (section version 4) while Elisa edits M2 (version 9). Both succeed: M1 → 5, M2 → 10, and the header totals add both differences.
   - Diego edits M1 with version 4 after Carla's save → 409 `stale` with version 5.
   - Carla's browser retries the same request (same `Idempotency-Key`) after a timeout → the same answer, and one history row only.
9. **Sections and roll-up.** Pre-bill 7002 with three sections:
   - Carla concludes M1, Bruno concludes M2. Delegating M3 from Marina to Bruno is refused for Marina without `prebills.delegate`, but she may delegate her own section.
   - Bruno concludes M3 *com restrições* ("aguardar aprovação do cliente para 2 horas") → the Pre-bill becomes **Revisada com restrições** in the same transaction.
   - Diego (`recall`) returns M2 with "rever narrativa da audiência" → M2 is *Devolvida* and the Pre-bill is back to *Em revisão*.
   - Concluding M1 changes only M1: SISJURI's all-Matters tick is not reproduced.
10. **Forward and recall.**
    - 7002 is Revisada and flagged "values changed −40,00" → *Encaminhar* is disabled: "Valores mudaram desde a geração: atualize ou mantenha os valores".
    - Diego chooses *Manter valores* (reason) and forwards for billing → *Encaminhada para faturar*, valuations frozen.
    - He recalls it with an instruction and a reason → *Em ajuste*. Every entry is still on 7002, and nothing is released.
    - Elisa (`review-edit`) fixes one line and chooses *Retornar à revisão* → *Em revisão*. Sections M1–M3 are still concluded, so the Pre-bill rolls up to *Revisada* again at once.
11. **Cancel and regenerate keeps the review.** On 7001, Carla cut A to 108 minutes, wrote an invoice text for M3 and added a reviewer discount of 50,00 on M1. Diego chooses *Cancelar e gerar de novo* → Pre-bill 7015 bills A at 108 minutes, from the entry, with M3's text and M1's discount copied ("copiado da pré-fatura 7001"). All sections are *Pendente*.
12. **Own time and permissions.**
    - Carla, Section Reviewer of M1, changes the Billable Time of her own entry on M1: allowed. She changes its billed-as: `billed-as-own-time`.
    - Bruno (Advogado), not a Section Reviewer, opens 7001 from a link: 403 without `prebills.view`.
13. **Who may review** (*Owner decision 2026-12-04*). Matter M4's route is Bruno (Advogado, Responsible Partner), then Carla (Sócio revisor, Matter Reviewer), then Lucas (Coordenador, Other Reviewer).
    - Generation: M4's flow is Carla → Lucas; Bruno is skipped, since no Profile of his grants `prebills.review-own`. A Matter whose route has only lawyers gets no reviewer and shows under *Sem revisor*.
    - Carla delegates M4 to Bruno: 422 `reviewer-not-permitted`; the dialog never listed him.
    - Carla concludes M4 and asks Lucas for a second review: M4 is *Em revisão*, Lucas is its reviewer, the flow is Carla → Lucas, event `second-review-requested`. Lucas concludes it.
    - A Tenant Admin removes `prebills.review-own` from Coordenador while Lucas reviews: Lucas's next conclude is 403 `review-not-permitted`, and Diego (`review-edit`) concludes or delegates it.
    - Diego (Faturista) without `billing.view-amounts` would not see amounts. Faturista has it (`RV` §3).

## 6. Pre-load

There are no review records to migrate: open legacy pre-bills are not migrated (ADR-0055 §6), and their entries arrive Unbilled with their revised time (`TR` §6). Instructions and invoice texts (`FAT_PREFATURA_INSTRUCAO`, `PRE_FATPASTA` redação) belong to those pre-bills, so none are migrated; the per-Matter *Redação* (`CAD_CASO.REDACAO`, SISJURI `PASTA.REDACAO`) is already migrated to the arrangement's *Redação* (`billing-arrangements` Pre-load), where *Compor* reads it. The Pre-load does the following:

- **Activity Types:** `protectedFromTotalEdit` from LegalDesk 12's client-participation flag (`ParticipacaoCliente`, read by `CALC:3595`). *As built:* the column is `LDESK.CAD_TIPOATIVIDADE.PARTICIPACAO_CLI`, `NOT NULL DEFAULT 'S'` in the LegalDesk 12 installation script (`Instalação LegalDesk 01 - Estrutura Dados.sql:4039`; the model's `[Column("PARTICIPACAO_CLI")]`, `Model/Models/TipoAtividade.cs:60`), so the time-entries step reads it with the other Activity Type columns; only `'S'` protects, as `Calculations.cs:4413` reads it. SISJURI feeds it from `RCR.ATIVIDADE.PART` (`Sync com Sisjuri.sql:4449`). Because the default is `'S'`, a Tenant migrated as is gets most types protected, as in LegalDesk 12 (§7 D2).
- **Preferences** (Readiness Scan reports, mapped where a setting exists):

  | Preference | Treatment |
  |---|---|
  | `PREFAT_POLITICA_DESCONTO` | → §7 D4 |
  | `PERMITE_TRANSFERIR_CASOS_PARA_FORA_DA_PREFATURA` (`I04:7282`) | reported; the platform allows it by default (§7 O8) |
  | `FAT_SITUACAO_RETORNO_PREFATURA` (`I04:7288`) | dropped: restrictions are a free text |
  | `EXIBIR_TEMPO_PRODUTIVO_PREFAT` | → `timeExpense.showProductiveTime` (`TE`) |
  | `PERMITE_LANC_CASO_NCOBRAVEL` (`Atualização LegalDesk 04 - Dados Oficiais.sql:14370`) | → `billing.allowTransferToNonBillingMatter` |
| `CAD_TIPOATIVIDADE.ZERA_TEMPO_REVISADO` (`Estrutura Dados.sql:4042`) | → the Activity Type flag `zeroesBillableTime` (§3.4) |
| `PREFAT_MANTER_CASO_COM_VALOR_ZERADO` | dropped: a section at zero stays (§3.6) |
  | `PREFAT_TAMANHO_PAGINACAO_*` (`I04:4775-4787`) | dropped: UI page sizes are not settings |
  | `PREFAT_REQUERER_OBSERVACAO_AO_MARCAR_INDEVIDO` | dropped: no *indevido* state (BackOffice dropped it too, `BKO/12-decisoes.md:9`) |

- **Arrangement reviewer lists** (§3.2.1, Q5; owner decision 2026-12-05): each migrated arrangement's list is seeded with LegalDesk 12's rule billing partner (`CAD_REGRA_FATURAMENTO.ID_PROFISSIONAL_RESP`, `BODDL:4123`) when that Professional was migrated, is active and has a User who may review; otherwise the list stays empty. A rerun replaces only a seeded entry, never one added on the platform. The Migration Report counts `arrangement-reviewers` seeded and skipped by reason (`professional-not-migrated`, `inactive`, `no-user`, `may-not-review`), with arrangement codes and legacy ids only (ADR-0025). Since Profiles are aligned after the Pre-load, the step can be run again once they are. The Readiness Scan counts Matters whose route has nobody who may review and how many of them the seeded list, the Client's Responsible Partner or the firm default would cover.
- **Other Reviewers' order**: the Pre-load keeps LegalDesk 12's `ORDEM_REVISAO` (numeric values in numeric order, then other text, then none), then the legacy id, as `matter_reviewer.position`; rows added on the platform follow the migrated ones.
- **Reviewer flows** (`FAT_PREFATURA_REVISORES`): none are migrated, since they belong to the open legacy pre-bills, which are not (ADR-0055 §6). The flows of the platform's Pre-bills are copied at generation from the migrated Matter routes (Matter Reviewer, then Responsible Partner, then the Other Reviewers in their stored order, which the Pre-load fills from `ORDEM_REVISAO`), keeping only Users who may review (§3.2, ADR-0060 §1). So a migrated reviewer can never be dropped from a migrated flow; a route member who may not review is left out of each new flow, and a section left with nobody shows under *Sem revisor* for the billing team. *Next step* (not built; owner to confirm): the Readiness Scan, once Profiles are aligned, lists the Matters whose route has no User who may review, so the Tenant Admin fixes Profiles before the first Pre-bill Batch; a Data Issue is not used, because the record is valid and only the Profile decides.
- **Profiles:** the Readiness Scan lists, per LegalDesk 12 Profile, its `PreFaturaView` actions (`EditarTotalCaso`, `MarcarTimesheetWO`, `DelegarRevisao`, …) next to the platform Permissions that match, for the Tenant Admin (ADR-0036).
- **Exchange rate setting:** "Data do câmbio" for migrated arrangements is `issue-date` (SISJURI's issue-date rule, `M3B` §3.4).

## 7. Open questions

Product owner (each a default above; former O3 and O6 were settled by the owner's rule that LegalDesk 12 is the reference: Reviewed lines are read-only on the Pre-bill, and a day change stays inside the period):

- **O11.** *Owner decision 2026-12-04:* reviewing needs a Permission. Only Users whose Profiles grant `prebills.review-own` (new) or `prebills.review-edit` enter a section's flow, receive a delegation or a second review, and act as Section Reviewer, checked at the time of each act. Built-in grants: Sócio revisor, Gerente jurídico and Coordenador; Advogado and the others no. This reverses "the Section Reviewer acts without a `prebills.*` grant" (2026-12-02, §8 step 7). Also decided: a second review, named by the owner *Concluir e pedir segunda revisão* (§3.2). Defaults taken with it, for the owner to confirm: whether a User holds the Permission is read from all their Profiles at generation and delegation, and from the Active Profile when they act; a section whose reviewer lost the Permission keeps them on record and is acted on by `review-edit` holders (it is not moved to *Sem revisor*); a second review doesn't mark entries Reviewed until a conclusion does; so the act is labelled **Pedir segunda revisão** / *Request a second review* / *Pedir segunda revisión* and concludes nothing (on an open section no conclusion is recorded; a concluded one is reopened), rather than concluding first; a User whose Active Profile lacks the Permission but who holds it in another Profile is still put in flows and receives delegations, and is told to switch Profile (profile menu, top right) when refused.
- **O1.** Review edits write back to the Time Entry, with cancel and regenerate keeping them, rather than staying on the line (ADR-0057 §1).
  - Legacy disagrees: SISJURI writes back at once (`REVR:1325-1330`); LegalDesk 12 classic at conclusion (`SYNC:23700-23727`); BackOffice never (`BKO/10-estados-e-regras.md:84-88`).
  - **O1b.** Does the Section Reviewer also need the per-action `time-entries.*` Permission, or nothing at all, as BackOffice (`BKO/10-estados-e-regras.md:50-64`)? Default: the per-action Permission.
- **O2.** **Answered 2026-12-05 (owner, ADR-0060):** Matter Reviewer, then Responsible Partner, then Other Reviewers in their stored order, with the fallbacks of §3.2.1. The original question follows, for history. The reviewer flow follows LegalDesk 12 (`FAT_PREFATURA_REVISORES.ORDEM`, `PreFaturaRevisores.cs:16, 64, 97`; next and previous, `REVJS:2478, 2524`). The order proposed here (Matter Reviewer or Responsible Partner first, then Other Reviewers in their order) is an assumption: the repository shows how LegalDesk 12 walks the list, but not where the list's order is filled from (no insert into `FAT_PREFATURA_REVISORES` in `LD/Banco de dados/Oracle`). Confirm the order with a LegalDesk 12 user.
- **O4.** Concluding a section marks its Pending entries Reviewed (`SYNC:32675-32676, 23088`).
- **O5.** The built-in grants of §3.13, notably Faturista with `review-edit`, `lower-total`, `forward` and the time-entry review actions.
- **O7.** A write-off stands after the Pre-bill is canceled. BackOffice keeps "não cobrável" on cancel (`BKO/10-estados-e-regras.md:77-82`) but has no write-off release yet (`BKO/09-wo.md:9-27`).
- **O8.** Transfer out of the Pre-bill is allowed by default (LegalDesk 12 makes it a preference, `I04:7282`).
- **O9.** Recall after a Draft Invoice is issued: SISJURI cancels the open drafts (`OPF:744-773`). Deferred to the Draft Invoice Spec. Taken up in `docs/specs/invoices.md` §3.1 and §7 O2. **Answered 2026-12-03 (owner, O2 (a)):** cancel the Draft Invoices and put the Pre-bill *Em ajuste*, review kept.
- **O10.** "Salvar no caso" (LegalDesk 12 `ReplicarRedacaoCaso`): should a section's invoice text be saved as the arrangement's *Redação* (one per arrangement, shared by its Matters), or does the platform need a per-Matter default text? Default was: not offered until decided; *Compor* reads the arrangement's. **Answered 2026-12-03 (owner, (a)):** "Salvar no caso" saves into the arrangement's *Redação* (§3.7).

Domain Expert (researched; why the code does not settle it):

- ~~**D1.**~~ **Decided 2026-12-02:** Edit Total is the default, and reviewer discount lines are also available (§3.5). The original question follows, for history: should the Tenant default be **Edit Total** (redistribute Billable Time) or a **reviewer discount line**?
  - Evidence: §3.5. Both LegalDesk 12 versions redistribute time (`CALC:3587-3654`, `BKO/11-calculos.md:192-271`) and show discounts read-only in review (`rightbar.revisao.js:101-128`). SISJURI offers both (`OPF:1508-1517`, `REVR:706-735`).
  - Why the code doesn't settle it: the choice changes what the Client's invoice shows (fewer hours versus a discount line), and firms' practice is a business rule.
- **D2.** Two questions on Edit Total:
  - Is LegalDesk 12's "participação do cliente" the right protection? It is a field of the Activity Type (`DefaultBackOfficeTipoAtividadeView.cs:14`), used at `CALC:3595` and BackOffice `PARTICIPACAO_CLIENTE` (`BKO/11-calculos.md` §5). What the code doesn't say is what it means to firms, and so whether every firm wants those lines kept out of Edit Total.
  - Is rounding each line to the nearest increment, half up (`BKO/11-calculos.md` §4), correct, given that typed Billable Time rounds up (`TR` §3.2)?
  
  Classic LegalDesk 12 rounds to `UT_QUANT_MINUTOS` (`PreFaturaTimesheetHoraProdutiva.cs:281-322`), and the SISJURI procedure is not in the repository (`FAT_PD_ALTERAVALOR`).
  - **D2b.** Should the residue be left (default), or closed on the largest line, as BackOffice does in fractional mode (`BKO/11-calculos.md` §5)?
  - *Evidence added 2026-12-04 (plan step 10):* (1) classic LegalDesk 12 rounds differently per scope: the Matter rounds half away from zero (`CALC:3630-3631`, `MidpointRounding.AwayFromZero`), the Professional rounds **up** (`CALC:1215-1216`, `Decimal.Ceiling`), and the Professional, when all its adjustable lines are worth 0, splits the target equally among them (`CALC:1241-1251`) where the Matter returns without change. The platform applies the Matter's rule (half up, `nothing-to-adjust`) to every scope, as BackOffice §4-§6 does. (2) Both classic and BackOffice close the residue only in fractional mode (`PermitirTempoFracionado`, `CALC:3639-3653`); with whole increments they leave it, which is the platform's case (whole minutes in increments, ADR-0034), so the default matches LegalDesk 12. (3) `PARTICIPACAO_CLI` defaults to `'S'` (§6), so a firm that never set it has every type protected and Edit Total adjusts nothing there, in LegalDesk 12 and, migrated as is, here.
  - *For the owner and the Domain Expert, from the review of the first build (2026-12-04). The current behaviour stays the default until answered:*
    - **D2c. A Professional's rounding.** Classic LegalDesk 12 rounds a Professional's share **up** (`Decimal.Ceiling`, `CALC:1215-1216`), and when the Professional's adjustable value is 0 it splits the target equally among the lines (`CALC:1241-1251`). The platform uses the Matter's rule for every scope (half up, `CALC:3630-3631`; BackOffice §4-§6), and refuses with `nothing-to-adjust` when the adjustable value is 0. Should a Professional's scope round up and split equally, as classic does? *Default: the Matter's rule.*
    - **D2d. `PARTICIPACAO_CLI` default and what else it locks.** The LegalDesk 12 table defaults to `'S'` (`Instalação LegalDesk 01 - Estrutura Dados.sql:4039`), but the SISJURI form defaults a new type to `'N'` (`BCSCadastro/Frames/TipoAtividadeFA.pas:43-44`; the field is "Participação Direta do Cliente?", `TipoAtividadeFA.dfm:79-90`), and LegalDesk 12 takes the flag from SISJURI `RCR.ATIVIDADE.PART` (`Sync com Sisjuri.sql:4449`). So "most types protected after migration" may not hold for a firm that came from SISJURI. To confirm from the Pre-load's redacted aggregates (how many types have `'S'`). Also: SISJURI's pre-bill review locks the Billable Time and the Professional of such lines (`BCSFaturamento/Frames/OperacaoPreFatRevisaoResumidaFA.pas:2105-2109, 2617-2621`); should the platform also lock them in review, not only keep them out of Edit Total? *Default: the flag is read as migrated ('S' protects) and only keeps the line out of Edit Total.*
    - **D2e. Lowering can raise a single entry.** With round half up, a line whose Billable Time isn't a multiple of the increment (typed before the increment changed, or migrated) can round **up** while the total goes down, and a User with only `prebills.lower-total` then raises that entry. Is that acceptable, or should a lowering never raise an entry (round such lines down)? *Default: the rule as is; the direction is the scope's, not each line's.*
    - **D2f. Undo after a rate change.** Undo puts back the entries' Billable Time; the amounts are valued at the rates in force at the undo, so they equal the amounts before the act only if no rate changed in between. Should undo restore the amounts too? *Default: the time, valued at current rates, as every review edit is (§3.8.2).*
- **D3.** The due-date option is **decided** (no; Pre-bill date or issue date only; a later adjustment belongs to Receivables, M7). Still open: ***N*** for the old-rate warning. Default 7 days; no legacy system warns about an old rate, so the code cannot answer it.
- **D4.** Should a reviewer discount above a threshold need a justification, as LegalDesk 12 `PREFAT_POLITICA_DESCONTO` (`REVJS:2275-2283`)? If so, the threshold is a percentage of what?
- **D5.** Productive Time ≤ Worked Time (BackOffice), and does it follow Worked Time until set? LegalDesk 12 edits it freely on the pre-bill (`_Timesheets.cshtml:266-292`), and SISJURI shows it nowhere (`ATU:12524` log only).

## 8. Delivery plan (PR-sized)

Each step ships both migrations where it touches the schema, its Feature Guide sections and tour steps, its query budgets, and its list fields.

1. **This Spec and ADR-0057** *(internal)*.
2. **Productive Time and `deferred_until` on the Time Entry** *(feature, Time & Expense)*. Per `TE` amendment: columns, list fields, Pre-load of `HORA_PRODUTIVA`, setting `timeExpense.showProductiveTime`, the *Revisão por caso* edit with `time-entries.edit-productive-time`. Example: §3.11.
3. **Pre-bill read side at scale, server** *(feature)*:
   - summary header without Payor × Matter;
   - `prebill_payor_total`, backfilled by the migration from `prebill_payor_amount`. The migration first recomputes every **open** Pre-bill's Payor × Matter split with `SplitSection` and asserts that it equals the stored rows exactly, to the cent; a Pre-bill that differs keeps its rows (its pages read them, so they never show a split other than the one generated) and raises the Billing Issue `payor-split-mismatch` naming it; the migration doesn't fail and goes on with the others. Only matching Pre-bills' rows are deleted, and only for open Pre-bills. Canceled and issued Pre-bills keep theirs. Emission stops writing them;
   - **Payor × Matter computed on read** (§3.8.9) with `PrebillMath`'s split function: the section's Payors endpoint and a Payor's Matters endpoint, page by page; the property test on-read = full run;
   - sections, Payors and professionals endpoints;
   - lines filtered by `matter_position`, plus the new indexes;
   - paged history;
   - response compression;
   - query and size budgets.
   
   The current page keeps working: the header's Payor × Matter rows stay until step 4 ships, marked deprecated, now computed on read for the sections shown. This fixes audit §5 items 2, 3, 8 and 10.
4. **Pre-bill read side at scale, web** *(feature)*: the summary-first page, the Casos, Profissionais, Pagadores and Histórico tabs, the section page route with the virtualized grid (`@tanstack/react-virtual`), the Feature Guide and tours, and e2e. It then removes the deprecated header rows.
5. **Stored groups and incremental recompute** *(internal)*:
   - `prebill_group` (filled at generation, backfilled for open Pre-bills);
   - `prebill_matter.content_version`, `amounts_version` and `spread_pending`; `prebill_totals` (totals and generations, split from the header); the `prebill-respread` job; the lock order of §3.8.8, with a concurrency test per pair of paths in its table;
   - `PrebillRecompute` (local and cross-Matter, §3.8);
   - `prebill_review_request`;
   - the property test incremental = full;
   - the nightly layer check.
   
   No UI.

   *As built (2026-12-02):*
   - **The terms are kept.** `prebill.math_terms` (JSON, written once at generation) holds the money function's input but the time: discounts in force per month, Matter discounts, Payors, the cap as the unit found it, instalments, and for Valor mínimo / Misto the periods with their terms and, for a late period, what earlier Pre-bills billed. The recompute never reads the arrangement. Pre-bills generated before it have no terms: their groups are backfilled by the nightly check, and they are never recomputed (`prebill-terms-missing`; cancel and generate again).
   - **One money path.** Emission itself now runs `PrebillMath` on the groups (`PrebillLayers.Compute`); a property test shows groups compute exactly as lines. The Valor mínimo and Misto adjustments are computed by one function (`PeriodAdjustments`) for emission and recompute, so a change of hours moves the top-up or the allowance as a new emission would.
   - **Groups are kept per month** even when the Pre-bill isn't split by month (a group is summed over its months before it is rounded); `prebill_group.amount` is the row's part of its group's rounded amount, for display. The group key includes the Minimum Period.
   - **`prebill_totals` also keeps the live line count and minutes** (the header keeps them as generated: only state changes lock it).
   - **`prebill_line.line_value` and `rate` are `numeric(24,10)`**, as the valuation keeps them (a raw value has up to 10 decimals), so the lines add up to their groups exactly.
   - **Cancel follows §3.8.8**: arrangement, header, every section in position order, then entries and Cap Ledger. The re-spread's final transaction re-reads the state under the arrangement's lock and skips a canceled Pre-bill.
6. **Set-based emission and the 1,000,000-line performance case** *(internal)*. Item Stage (Platform; both providers), `IPrebillItems.StageAsync` / `LinkStagedAsync`, the aggregate and `INSERT … SELECT` path, the set-based = item-by-item property test, the emission budget per unit, and the weekly suite.

   *As built (2026-12-02):*
   - The Item Stage is `item_stage`: a temporary table created in the unit's transaction on PostgreSQL, a global temporary table from Time & Expense's Oracle migration. It carries the entry's month (`worked_month`) and, for Valor mínimo and Misto, the period it is rounded in, so the groups are one `GROUP BY` and the lines one `INSERT … SELECT` that reads its section's position from the section just written.
   - The deferred entries before the period are staged only within the months the arrangement covers for that Matter (its Fees coverage rows before the range), so an entry of a month another arrangement billed is never picked up here.
   - The item-by-item path stays, behind `EmissionOptions.ItemByItem` (tests only), for the set-based = item-by-item test; its page query also waits for a deferral to end. The money function is the same on both (`PrebillLayers.Compute` on the groups).
   - The performance case seeds its entries and valuations set-based from a template entry valued by the engine (PostgreSQL only for now: `generate_series`); Oracle monthly is left for when the seed is portable.
   - First measurement (2026-12-02, a laptop under load, PostgreSQL in Docker): emission of 1,000,000 lines, 500 Matters, 500 Payors in 157 s with the worker's live heap +51 MB; a local edit 88 ms; the re-spread at 500 × 500 end to end 1.11 s (read 25,000 groups 0.30 s, compute with 250,000 Payor parts 0.28 s, writes ≈ 0.5 s): above the 1 s target. Until the follow-up that batches the re-spread's section and Payor-total writes (one `UPDATE … FROM (VALUES …)` per 500 rows instead of EF's batched updates) lands, the weekly suite asserts 1.2 s; then it goes back to 1 s.
7. **Sections and reviewers** *(feature)*:
   - section reviewer, state and restriction;
   - the reviewer flow: next and previous reviewer, *Assumir*;
   - conclude, reopen, return and delegate (single, bulk and by filter);
   - roll-up states;
   - *Minhas revisões*;
   - Section Reviewer visibility;
   - Permissions `review-edit`, `delegate`, `recall` and the grants migration;
   - the sections list's `q` (search by code and title, with `matter_code` copied at generation and its index), `state`, `reviewer` and `attention` filters, deferred from step 3.
   
   Examples 9, 12.

   *As built (2026-12-03):*
   - **Owner decisions 2026-12-02:** the flow order above; concluding marks the section's Pending entries Reviewed (`IPrebillItems.MarkReviewedAsync`, history `mark-reviewed` with source `prebill-conclude:<number>`); the Section Reviewer acts without a `prebills.*` grant (**reversed 2026-12-04**, §7 O11: the Section Reviewer needs `prebills.review-own`, and only its holders enter flows; built in Sócio revisor, Gerente jurídico, Coordenador; *Pedir segunda revisão* added).
   - *As built (2026-12-04, O11):* `PrebillReviewerFlows` reads once per Pre-bill which Users of its routes may review (`IUserDirectory.MayEverAsync`, one query for the Pre-bill's distinct logins, not one per section) and leaves the others out. Section acts, line edits and section instructions check the actor's Active Profile for `prebills.review-own` before treating them as the Section Reviewer. Delegation, *Assumir*, the second review and next/previous check the receiving User the same way (one query for one login). *Minhas revisões* and Section Reviewer visibility need `prebills.review-own`. The second review is a new section act (`second-review`) and a new event kind (`SecondReviewRequested`, Billing migration `PrebillSecondReview`, both providers). The grants migration (`PrebillSectionReview`, both providers) gives `review-edit`, `delegate` and `recall` to the Faturista and the Administrador de faturamento; the Sócio revisor gets none of them. The time-entry review grants of §3.13 ship with step 8, which needs them.
   - **Storage.** `prebill_matter` gains `state`, `reviewer_professional_id`, `reviewer_flow` (ids, comma-separated, ≤ 40 steps), `reviewer_step`, `concluded_by/at`, `restriction`, `return_instruction`, `returned_by/at`, with indexes `(prebill_id, state)` and `(reviewer_professional_id, state, prebill_id)`. `prebill_reviewer (prebill_id, matter_position, professional_id)` records everyone who was in a flow or reviewed a section, for visibility (index `(professional_id, prebill_id)`); written under the section's lock, so writers never race. `prebill_totals` gains `open_sections` and `restricted_sections`.
   - **Roll-up and locks.** Each act locks its section (level 3) and changes the two counters on `prebill_totals` by difference, last (level 8). The counters are the one row every act meets, so exactly one of two concurrent last conclusions sees 0 open sections. The header (level 2) is locked first only when the act changes the roll-up: an unlocked pre-read predicts it, and an act that finds out at level 8 rolls back and runs again with the header. Pre-bills generated before this step have no flows: their sections show *Sem revisor* until a `prebills.delegate` holder assigns them.
   - **Reopening doesn't undo Reviewed.** The entries a conclusion marked Reviewed stay Reviewed when the section is reopened or returned; a reviewer undoes the review per entry.
   - **Minhas revisões** lists the open Pre-bills where the User is, or was, in a section's flow or its reviewer (`prebill_reviewer`), concluded or not, so a reviewer who concluded still finds them until forwarding.
   - **Bulk conclude** marks at most 30,000 lines per request (`too-many-lines`); the background bulk of step 11 lifts it.
   - **Delegation** (LegalDesk 12 `AtualizarFluxoRevisores`): to a Professional already in the flow, the section moves to that step; otherwise the new reviewer replaces the current step. The section keeps its state and its content version (who reviews isn't what is reviewed); a concluded section must be reopened first. *Assumir* needs `prebills.delegate` and a Professional with a User. Moving along the flow needs no grant for the current reviewer.
   - **Visibility.** Reads under `/api/prebills/{id}` and section acts need `prebills.view` or a review Permission, or a `prebill_reviewer` row of the User's Professional. The list without those shows only *Minhas revisões*.
   - **API.** `POST /api/prebills/{id}/sections/{matterId}/{conclude|reopen|return|delegate|next-reviewer|previous-reviewer|assume}` (`contentVersion`, `restriction`, `instruction`, `professionalId`, `reason`; `Idempotency-Key`), and bulk `POST /api/prebills/{id}/sections/{conclude|reopen|return|delegate}` with `matterIds` (≤ 500) or `state` / `reviewer` filter and `expectedCount`. `GET …/matters` takes `state` (a state or `open`) and `reviewer` (`me`, `none`, an id) and each row carries `review`; the section adds `flow`; the summary adds `sectionStates`; the list takes `tab=mine-to-review` and counts `reviewed` and `mineToReview`.
   - **Not yet:** the *Pendente → Em revisão* move on the first edit comes with step 8's edits; the `prebill-sections` export, and `q` on the sections list, come with the web page's search.
8. **Edits written to the entry** *(breaking: ADR-0053 §4/§7 change)*:
   - `IPrebillItems.ReviewEditAsync`, with the lock exception for the Pre-bill's reviewers;
   - synchronous revaluation;
   - the line's originals, dropping `override_*`;
   - actions Billable Time, Productive Time, Narrative, billed-as, day, Activity Type (`time-entries.change-activity-type`), billable flag, back to original;
   - history kind `prebill`;
   - the Activity Type flag `zeroesBillableTime` (list fields; Pre-load from `ZERA_TEMPO_REVISADO`), and ADR-0057 §2b (no Approved freeze or Cut-off on Pre-bill edits);
   - *Revisão por caso* keeps `set-billed-as` (`TR` step 9 cancelled).
   
   Examples 6 (first part), 8, 11, 12.

   As built: also *Marcar como revisado* and its undo on the Pre-bill, so a Reviewed line can be unmarked and edited (§3.1); the line's state holds `billable` / `non-billable` (written off, deferred and removed come with step 9); the originals are copied at the line's first edit (§4 *Review edits*); `prebill_line.activity_type_id` and `entry_version` wait for the step that reads them (the lines grid reads the Activity Type from the entry, and no filter by it ships yet); the built-in grants of `time-entries.change-activity-type` (Sócio revisor, Faturista, Administrador de faturamento) and, for Faturista and Administrador de faturamento, the six time-entry review actions of §3.13 (mark reviewed, Billable Time, Narrative, transfer, day, record on review), ship as the `GrantPrebillReviewEdits` migration (write-off with step 9). Deferred, with the step that brings them: the reason given when marking non-billable becoming a line instruction, and the Tenant Setting `billing.reasonForNonBillable` (step 13, with instructions); the lines grid's filters by state, *alterado* and Activity Type (step 11, with the filter-wide actions they feed); the Activity Type change on *Revisão por caso* (`TR`, with its next slice: the Permission ships here and is checked only on the Pre-bill). Every write requires an `Idempotency-Key` (422 `idempotency-key-required` without one), kept per User, and a replay is answered only after the Permission check.
9. **Remove, defer, write-off, transfer, add** *(feature)*:
   - `write_off` and `time-entries.write-off` on both screens;
   - Defer with split and `deferred_until` in the unit's item query;
   - Edit Total's **Adiar os mais recentes** (§3.6 *Above an amount*, owner 2026-12-05): the dialog's second choice, only when lowering, for a Matter, the Pre-bill and the checked lines, ≤ 500 lines synchronous; its Permission `prebills.defer-total`, granted to the Sócio revisor, Faturista and Administrador de faturamento (owner 2026-12-05) and added next to `prebills.lower-total` in the Workflow Templates (`src/Platform/Configuration/WorkflowTemplates/centralized-billing.json`, `small-firm.json`, `interview.json`);
   - transfer in and out;
   - candidates and add;
   - `last-billable-line`.
   
   Examples 4, 5, 6.
10. **Edit Total and reviewer discount lines** *(feature; D1 decided, after D2)*:
   - `lower-total` and `raise-total`;
   - the Activity Type flag `protectedFromTotalEdit` (list fields) and its Pre-load;
   - setting `billing.reviewTotalAdjustment`.
   
   Examples 1–3.
11. **Bulk by filter in the background, preview and undo** *(feature)*: job `prebill-bulk`, count check, progress, `recalculating`, refusal export, `preview` on every action (§3.8.6), act undo (§3.8.7), keyboard shortcuts. A performance case for a 100,000-line write-off.
   - **Edit Total above 500 lines** (owner 2026-12-05): proportional on a Professional's row, a Matter or the whole Pre-bill; *Adiar os mais recentes* on a Matter or the whole Pre-bill (never a Professional's row, §3.6; checked lines are ≤ 500, always synchronous):
     - the spread is a pure function of the scope's lines, computed in two streaming passes (Σ values, then the shares), so the preview needs no lock: totals, per-Matter before → after, and the line detail paged;
     - applying **claims** the scope's sections with a version check against the preview (a claimed section refuses other acts with `busy`, without holding a database lock), then writes in **batches of 2,000 lines with a resumable cursor**, each batch its own transaction, so a worker restart resumes where it stopped (inside a batch, the review path and Time & Expense take ≤ 500 entries at a time, `PrebillEntryEdits.MaxEntries`, and Oracle's IN lists ≤ 1,000);
     - **undo is one act**: it puts back every entry's time before, by the act's id, through the same batches;
     - progress on the header (`recalculating`, "aplicado em *n* de *m* casos"), released claims at the end;
     - *Adiar os mais recentes* at scale: the queue is read in order with a keyset cursor (day, joined, id), so the boundary is found in one pass;
     - **cancel** (*Default, owner to confirm*): allowed between batches. The batch in progress finishes, the claims are released, and the act stays partly applied ("aplicado em *n* de *m* casos"); its undo reverts the completed batches as one act.
12. **Demo data at scale** *(internal, owner decision 2026-12-02)*. `make seed-volume`, opt-in, so that `make seed` stays fast. It adds synthetic Pre-bills to the demo Tenant for the owner to eyeball-test, built by set-based SQL inserts (`INSERT … SELECT` over `generate_series` on PostgreSQL, `CONNECT BY` on Oracle), never row by row:
    - **Large:** one Pre-bill with about 300 Matters, about 300 Payors and about 200,000 entries;
    - **Deep:** one Pre-bill with a single Matter of about 30,000 entries.
    
    Both use synthetic Professionals, Activity Types and Narratives.
    
    **Valuations** for the 230,000 entries are produced set-based, not through the engine per entry. The synthetic Rate Table has no Rate Rules, so a valuation is just the Category rate × Billable Time / 60. The seed computes it with one `INSERT INTO time_entry_valuation SELECT …` joining the entries with the synthetic Professional Periods and rates. The fingerprint is the engine's formula applied in SQL to the same inputs, and the cause is `seed`. A follow-up check runs the real engine on a sample of 1,000 entries and fails the seed if any value differs. That takes ≈ 10 s, against ≈ 4 min for the engine per entry.
    
    The two Pre-bills are then generated by the real emission unit, so the layers and the Item Stage are exercised (≈ 60 s for the 200,000-entry unit, by §4's targets). Target: ≤ 3 min on a laptop, idempotent (it skips when the Pre-bills exist; `make seed-volume RESET=1` rebuilds them). `docs/ONBOARDING.md` gets a line on it.

    *As built (2026-12-03):*
    - **Profiles** (`PROFILE=`): `small` ≈ 10,000 entries; `medium`, the default, ≈ 100,000 (Volume: 200 Matters, 50 Payors, Matters of 20,000 and 10,000 entries; Deep: 10,000); `large` ≈ 1,000,000 (Volume: 500 Matters, 300 Payors, Matters of 50,000, 30,000 and 20,000; Deep: 50,000). Plus four small Pre-bills on every profile: a USD arrangement with a USD Rate Table and two Payors (its 150 entries recorded through the service and valued by the engine; converting a BRL table into a USD arrangement is M3b and today raises `missing-exchange-rate`), a per-invoice cap that binds, a Valor mínimo above the month's time, and deferred entries (picked up into the month and left out).
    - **Valuations** are the engine's own results, not a formula in SQL: the engine runs once per distinct input of the bulk entries (billed as, Matter, month, Billable Time, billable flag; ≈ Professionals × Matters × 2 at the seed's two durations), and one `INSERT … SELECT` joins every entry to its result, with the engine's rate, value, trace and fingerprint. A later revaluation (nightly, a rule or rate change) therefore finds nothing changed: `DemoVolumeTests` runs the nightly revaluation after the seed and asserts no valuation change and no Pre-bill flagged *Valores mudaram*. This replaces the sampled engine check above. Durations are 30 or 60 minutes, rounded up to the Tenant's Billing Increment.
    - **Emission** is a real Pre-bill Batch (requested by `diego.billing`) that the worker runs; the seed waits for it and prints each Pre-bill's link. Section Reviewers come from the Matters' Responsible Partner and Other Reviewers (Carla then Bruno, Marina, Bruno, Lucas; one in ten without reviewer).
    - The bulk time is recorded by synthetic Professionals without a User ("Profissional Volume NN Exemplo"), and the insert skips the timesheet rules, so at volume each of them has hundreds of hours a day; the Professionals tab and the team widgets show it. Spreading the time to ≤ 10 hours a day would need thousands of Professionals in one month (or many months, which multiplies the groups past §4's target), so it was not done. The demo Users' days are unchanged. Re-runs top up missing entries per Matter and skip an arrangement with an open Pre-bill; `RESET=1` cancels those Pre-bills through the service first. The verb refuses to run outside the Development environment, as `seed` does. PostgreSQL only (`generate_series`); Oracle's `CONNECT BY` variant was not built.
    - Measured (2026-12-03, the 11 GB laptop, PostgreSQL in Docker, alongside the running stack): `medium` 89 s end to end (reference records 47 s, 100,810 entries and their engine valuations 26 s, the batch 15 s); `large` 7 min 55 s (reference records 2 min 32 s, 1,000,730 entries and valuations 2 min, the batch 202 s, its 950,000-line unit included; measured before the valuations came from the engine, which at `medium` cost the same). Pages of the large Volume Pre-bill (950,000 lines, 500 sections, 300 Payors; 20 requests each, p95, Brotli): summary 52 ms, sections page 11 ms, lines page of a 50,000-line section 20 ms (a jump to line 15,000 18 ms), Payors page 9 ms, a section 21 ms and its Payor split 18 ms, a Payor's Matters 29 ms, history 7 ms. **The Professionals tab took 1.3 s**: it aggregated `prebill_line` instead of `prebill_group` (§4 "Summary"); fixed by reading stored totals (`prebill_group`, then `prebill_professional_total` since ux-v2 §3.1), never the lines.
13. **Instructions and invoice texts; cancel and regenerate carries review work** *(feature)*. Example 11 (rest).
14. **Forward, request adjustment, recall, Atualizar / Manter valores** *(feature)*: `prebills.forward`, the guards, valuation freeze and thaw. Example 10. *Partly shipped (2026-12-03) with invoices.md plan step 3a (§3.4.2):* `prebills.forward`, *Encaminhar para minuta* (from *Revisada* ±, refused `recalculating` and `values-changed`), *Recolher* to *Em ajuste* with an instruction and *Retornar à revisão*, locking 2 then every section; forward *para faturar*, *Solicitar ajuste* by a Section Reviewer, valuation freeze and thaw and *Atualizar / Manter valores* stay here.
15. **Exchange rate at issue** *(feature, milestone 5, with the Draft Invoice / Invoice slices)*: arrangement "Data do câmbio" (list fields), `billing.exchangeRateAgeWarningDays`, the issue dialog, the recompute with caps re-reserved. Example 7.

**Reviewer resolution (ADR-0060, §3.2.1), owner decisions 2026-12-05.** Each step ships both migrations, its guide sections in pt-BR, en and es, tour steps, budgets and e2e.

- **R1. Ordered Other Reviewers and the Q1 order** *(fix)*: `matter_reviewer.position`, read in order everywhere; the Pre-load keeps the legacy order; the Matter editor reorders them; flows put the Matter Reviewer first. This Spec section and ADR-0060.
- **R2. The fallback chain and the firm default** *(feature)*: parent-Matter, Client's Responsible Partner and firm default steps, `billing.defaultPrebillReviewerId` required before the first batch (`default-reviewer-required`), `reviewer_origin` and its chip, batch warnings, demo seed with no *Sem revisor* sections.
- **R3. The arrangement's reviewer list** *(feature)*: table, API, 422 for ineligible people, the arrangement screen's section, the arrangement step.
- **R4. "Quem revisará a pré-fatura" on the Matter** *(feature)*, with the pickers' badges.
- **R5. Substituir revisor** *(feature)*, with a preview.
- **R6. Filter *Revisor sem permissão* and bulk move** *(feature)*.
- **R7. Readiness Scan counts and Pre-load seeding** *(feature)*.
