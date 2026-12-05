# Edit Total: LegalDesk 12's second mode ("cut the most recent")

Research for the product owner's finding (c) from the hands-on test of 2026-12-05. Read-only: legacy code and docs only, no rows, no legacy login.

> **Status when copied here (2026-12-05):** this research was still in progress. Sections 1-6 are what existed at that point; later findings go into `docs/specs/prebill-review.md` (§3.5, §3.6) and its delivery plan, not here.
Abbreviations as `docs/specs/prebill-review.md`: `LD` = /mnt/e/Projetos/_trunk/LegalDesk, `CALC` = `LD/Web/Utils/Faturamento/Calculations.cs`,
`REVJS` = `LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/revisao.js`, `BKO` = `LD/.ia/BackOffice`,
`MODAL` = `LD/Web/Areas/Faturamento/Views/RevisaoPreFaturas/Modal`, `MODJS` = `LD/Web/Areas/Faturamento/Scripts/RevisaoPreFaturas/Modal`.

## 1. Short answer

The owner is right that LegalDesk 12 has a second mode, and it lives in the same dialog. But it is not a cut. It is
**Acumular**: the work above the target is **deferred to the next Pre-bill**, in chronological order, splitting the
boundary entry. Nothing is written off or lost.

- The *Editar Total do Caso* and *Editar total da pré-fatura* dialogs have one radio group, **Operação**, with
  three values: **Redução** (D), **Acréscimo** (A) and **Acumular** (R) (`MODAL/_EditarTotalCasoModal.cshtml`,
  radios `operacao0..2`; `MODAL/_EditarTotalPreFaturaModal.cshtml` has the same labels).
- Redução and Acréscimo are the proportional spread we built (`CALC:3587-3654` `AlteraValorCaso`,
  `CALC:3312-3475` `AlteraValorPrefatura`).
- Acumular runs `AcumularCaso` (`CALC:3806-4130`, dispatched at `CALC:1971-1985`: action R, kind CA) for a Matter,
  and `AcumularPreFatura` (`CALC:3656-3804`) for the whole Pre-bill (`REVJS:2889-2902`: `ret.operacao === 'R'`
  calls `acumularPreFatura`, otherwise `alteraValorPrefatura`).
- The **Professionals** dialog (*EditarTotalProfissionais*, `CALC:1201-1290` `AlteraValorProfissional`,
  `MODAL/_EditarProfissionaisModal.cshtml`) has **no** Acumular. It only spreads in proportion.
- Each operation has its own screen-action permission: `TotalPreFaturaCasoReducao`, `TotalPreFaturaCasoAcrescimo`,
  `TotalPreFaturaCasoAcumular`, and the `TotalPreFatura*` set for the Pre-bill (`REVJS:2815`, `REVJS:2916`). The
  dialog preselects the first one the User holds (`MODJS/editar.total.caso.modal.js:179-180`).

Our spec already has this algorithm as **Defer "above an amount"** (*Acumular acima de*, §3.6), taken from the
BackOffice rewrite (`BKO/10-estados-e-regras.md:90-98`, `BKO/11-calculos.md:296-341`). It is specified but not built:
no code matches it, and plan step 9 (write-off / defer) brings the deferred line state. So "Cortar os mais
recentes" is the same act as §3.6's *Acumular acima de*, offered from the Edit Total dialog, as LegalDesk 12 does.

## 2. The exact algorithm

### 2.1 Classic LegalDesk 12 (`CALC`)

**Universe.**
- Matter (`CALC:3818-3821`): the section's lines with `Faturavel` and `ValorHora > 0`.
- Pre-bill (`CALC:3678-3693`): every section's lines that pass `TimesheetFaturavel`, with `ValorHora > 0`, excluding the
  Matter's `CasoTipoAtividades` exclusions.
- Classic does **not** leave out `ParticipacaoCliente = 'S'` (protected) lines here. The proportional mode does
  (`CALC:3595-3598`). BackOffice fixed this: protected lines stay out of the queue and out of the cap
  (`BKO/11-calculos.md:343-351`, `BKO/12-decisoes.md:59`).

**Order.** `Data` (the entry's day), then `DataInclusao` (when it entered the Pre-bill), then `Id`, ascending
(`CALC:3697-3699`, `CALC:3821-3823`). The queue is never per Professional. For the Pre-bill it is **one queue across
all Matters** (`CALC:3676-3699`; `BKO/11-calculos.md:302`).

**Walk.** The value is summed in that order, against the target converted to the Matter's currency
(`valor / Indice`, `CALC:3676`, `CALC:3815`):
- a line whose running sum stays ≤ target is kept whole;
- the first line whose running sum goes **over** the target is the **boundary** (`CALC:3707-3712`, `CALC:3830-3835`);
- every later line is deferred whole (`Situacao = 'A'`, `CALC:3715-3721`, `CALC:3922-3945`).

**Boundary line.** In classic, `kept value = value − (running sum − target)`:
- If that is 0, the line is deferred whole (`CALC:3731-3738`, `CALC:3967-3989`).
- Otherwise it is **split**:
  - the original keeps `CEILING((kept value / rate × 60) / UT) × UT` minutes. That is **rounded up** to the Billing
    Increment, not to the nearest increment as in the proportional mode;
  - a **new** pre-bill line is created with the excess, also rounded **up** to the increment, with Worked Time 0, deferred (`'A'`), linked to no
    entry yet (`CALC:3741-3787`, `CALC:3990-4060`).
- With fractional time (`TEMPO_FRACIONADO`) the minutes are rounded to 8 decimals instead
  (`CALC:3743-3745`).

**Lowering only.** Acumular can't raise. In the dialog, choosing R resets the value and percentage to 0
(`MODJS/editar.total.caso.modal.js:66-72`). The field validates `Valor final timesheet ≤ ValorTimeSheet` when the
operation is R (`MODAL/_EditarTotalCasoModal.cshtml`, `data-val-maxvalueif-dependentvalue="R"`). On send, a larger
value is clamped to the current total (`MODJS/editar.total.caso.modal.js:203-205`).

**Residue.** The boundary's kept part rounds **up**, so the total reached may be **above** the target by less than one
increment of the boundary line's rate. Nothing absorbs it. BackOffice states it explicitly: "o total pode passar do teto
por causa da UT", with the warning `excessoSobreOTeto` (`BKO/11-calculos.md:475`, `BKO/10-estados-e-regras.md:94`).
Classic also rounds the deferred part up, so kept + deferred minutes can exceed the original. BackOffice and our §3.6
fix that: the new entry gets original − kept.

### 2.2 BackOffice (`BKO/11-calculos.md:296-341`), the version our spec follows

- **Queue:** the same order (day, entry into the Pre-bill, id), in the Pre-bill currency, each line at its own rate.
  Protected lines (`PARTICIPACAO_CLI = 'S'`) are out of the queue and out of the cap, kept whole (§8.2). Lines already
  deferred are out.
- **"Fits" includes equality:** `soma + naPré ≤ teto`.
- **Boundary:** `resto = teto − soma`. With `resto ≤ 0` the line is deferred whole. Otherwise
  `minFica = CEILING(resto ÷ índice ÷ VH × 60 ÷ UT) × UT`. When `minFica ≥` the line's Billable Time, the line stays
  whole and untouched, and the total passes the cap. Productive time is scaled in proportion.
- **Pre-bill vs Matter:** the two are exclusive. A Pre-bill act clears the Matters' caps, and a Matter act clears the Pre-bill's.
  The whole-Pre-bill act needs the Pre-bill in `P`, the User as **sole reviewer** of every Matter, and both screen
  actions `EditarTotalPreFatura` + `TotalPreFaturaAcumular` (`BKO/10-estados-e-regras.md:97`).
- **Concluded Matters:** their split is definitive (a new time sheet). For pending Matters it is reversible
  (`BKO/11-calculos.md:330`).

### 2.3 Our §3.6 *Acumular acima de* (already specified)

It is the same queue: day, then creation, then id; lines kept while the cumulative value ≤ *X*. The boundary is split
with the kept part = the **largest whole number of increments whose value ≤ X − cumulative before**. That rounds
**down**, unlike LegalDesk 12, so the total never passes the target. The new entry has Worked and Productive Time 0 and is
deferred; later lines are deferred whole; protected Activity Types are never deferred; undo merges back. For the
Pre-bill, it runs "per Matter in position order" (§3.6). That differs from LegalDesk 12's single queue across Matters:
see question Q2.

### 2.4 SISJURI (`/mnt/e/Projetos/sisjuriv11`)

- SISJURI's pre-bill value edit has a checkbox **"Alterar Período?"**
  (`BCSFaturamento/Frames/OperacaoPreFaturaAltPreFaturaFA.dfm:185-190`; Matter frame
  `OperacaoPreFaturaAltCasoFA.pas:31, 100-109`).
- Checked, it calls `SSJR.FAT_PD_ALTERAVALOR(..., tipoCalculo = 4)` instead of 1
  (`BCSFaturamento/Units/uFuncoesOperacaoPreFatura.pas:145-170, 436-460`).
- It is allowed **only when lowering**: "Não é possível alterar o período pois o valor novo é maior do que o antigo"
  (`OperacaoPreFaturaAltPreFaturaFA.pas:89-94`).
- The name suggests that it moves the period end back, which would cut the most recent work out of the pre-bill.
  The package body is not in either repository (searched `sisjuriv11` and `LD/Banco de dados`). Confirming it needs
  `make legacy-structure OBJECTS="SSJR.FAT_PD_ALTERAVALOR"`, which only the owner runs.
- So SISJURI has the same idea too: lowering only, by cutting the end of the period. Its exact rule is unread.

## 3. Options

The dialog gets a choice, shown only when lowering (target below the current total). Both choices preview before →
after per line.

| | A. Spread only (today) | B. Add "Adiar os mais recentes" to Edit Total (recommended) | C. Add a true cut ("Cortar os mais recentes") |
|---|---|---|---|
| What happens to the work above the target | Time cut in proportion on every line | Most recent work is **deferred** to the next Pre-bill (LegalDesk 12 Acumular) | Most recent work's Billable Time set to 0 on this Pre-bill and billed never |
| LegalDesk 12 parity | Redução / Acréscimo only | Full: Redução / Acréscimo / Acumular | None: LegalDesk 12 has no such act |
| Build | done | Reuses §3.6 *Acumular acima de* (needs plan step 9's deferred state and the split of ADR-0057 §4) plus a radio in this dialog | New rule, new audit questions (hours silently never billed) |
| Raise | yes | the choice is hidden or disabled when raising, saying why ("Adiar só reduz o total") | the same |

**Recommendation: B.** It matches LegalDesk 12 exactly, it is what our spec already designs (§3.6), and it loses no
work. The radio group in the dialog:

- **Distribuir proporcionalmente** (default): "Reduz ou aumenta o tempo revisado de todos os lançamentos, na proporção do valor."
- **Adiar os mais recentes**: "Mantém os lançamentos mais antigos e passa o que excede o novo total para a próxima
  pré-fatura, do mais recente para o mais antigo. O lançamento na divisa é dividido."

"Adiar" matches our glossary's Defer (*Acumular*). The owner's word "Cortar" would suggest a write-off. If the owner
wants LegalDesk 12's own word, the label can be "Acumular os mais recentes".

Scopes, following LegalDesk 12:
- **Matter section and whole Pre-bill:** yes.
- **Professional:** no in LegalDesk 12. It could be offered, since the queue only filters by Professional, but that
  goes beyond LegalDesk 12 (question Q4).
- **Selection:** a natural extension: defer the most recent of the checked lines.
- **Line:** no (a split of one line is the existing defer).

Effort: one backend act on top of step 9 (deferred state, release on forward, split per ADR-0057 §4, undo by merge),
then this dialog's choice. Do it after step 9, not before.

## 4. Open questions for the Domain Expert

- **Q1. Rounding at the boundary.** LegalDesk 12 and BackOffice round the kept part **up** to the Billing Increment,
  so the total may pass the target (`CALC:3746-3748`; `BKO/11-calculos.md:309-312, 475`). Our §3.6 rounds **down**,
  so the total never passes it. Which one?
  - Checked: both legacy versions.
  - Why it's open: this is a deliberate divergence in our spec, and it has not been confirmed.
- **Q2. One queue or one per Matter for the whole Pre-bill?** LegalDesk 12 and BackOffice run **one chronological
  queue across all Matters** (`CALC:3676-3699`; `BKO/10-estados-e-regras.md:92`). Our §3.6 says "per Matter in
  position order".
  - With one queue, whole Matters of recent work can leave the Pre-bill.
  - With one queue per Matter, each Matter would need its own target, which the single-target dialog doesn't give.
  - Which one?
- **Q3. Protected lines.** Classic Acumular does **not** exclude protected Activity Types (`CALC:3678-3693`, unlike
  `CALC:3595`). BackOffice does (`BKO/11-calculos.md:345`). Our §3.6 follows BackOffice (never deferred).
  Confirm.
- **Q4. Scopes.** Should "Adiar os mais recentes" also be offered for a Professional and for the checked lines? LegalDesk 12
  offers it only for the Matter and the Pre-bill.
- **Q5. Permission.** LegalDesk 12 grants Acumular apart from Redução (`TotalPreFaturaCasoAcumular`). Is
  `prebills.lower-total` enough, or does deferring need its own (§3.13's defer Permission)?
- **Q6. SISJURI "Alterar Período".** Does it move the period end (and with it the most recent entries) out of the
  pre-bill? If the answer matters, the owner can print `SSJR.FAT_PD_ALTERAVALOR` with `make legacy-structure`.

## 5. What "Lançamentos selecionados" does (owner's question d)

The checked lines of the Matter's lines grid become the scope, up to 500. Their total, before discounts and caps,
becomes the typed value:
- The difference is spread **only over those lines**, in proportion to each one's value, each rounded to the
  Billing Increment.
- Lines that aren't checked don't change.
- Checked lines that can't change (a protected Activity Type, marked Reviewed, and the other reasons) are kept and
  listed with their reason.
- Worked Time never changes.
- The act can be undone (Desfazer).

This is BackOffice's per-entry value edit extended to a set (`ALTERAR_VALOR_LANCAMENTO`, spec §3.5 scopes). LegalDesk 12
classic has no selection scope.

## 6. Edit Total at scale: a Professional, a Matter or the whole Pre-bill (plan step 11)

The coordinator asked this on 2026-12-05: why is Edit Total limited to 500 lines, and how can it work on any scope, up to
about 1M lines, with no loss of quality or performance. This is a design only. Nothing below is built.

### 6.1 Why 500 today

The 500 is the limit of the synchronous review path that Edit Total runs through (§3.8.2, `PrebillReviewEdits.MaxLines`):
- **Reads:** every read there is one `IN` list of at most 500 ids, and Oracle refuses more than 1,000 expressions in one `IN`.
- **Writes:** every write is one batched save per table.
- **One transaction:** the sections' locks are held for the whole request (under 100 ms at 500 lines, spec §4 Edit Total).
- **Answer:** at most 500 changed lines, about 120 KB.

None of this is a limit of the arithmetic. The spread in exact fractions costs about 2 µs a line; 200,000 lines take
under a second (`tests/Host.Api.Tests/EditTotalMathTests.cs:106-127`).

### 6.2 The property that makes it scale

For proportional Edit Total, each line's new time is a **pure function** of its own value and rate, the act's *S*, its
*V* and the Billing Increment:

  `minutes_i = round_half_up(value_i × S / V × 60 / (rate_i × inc)) × inc`  (§3.5 rule 3)

So once a preview has fixed (*S*, *V*), any chunk of lines can be applied on its own, in any order, in any number of
transactions, and the result is bit-identical to applying them all at once. The only global quantities are:
- *P* and *V*, which need one pass;
- the total reached and the residue, which need a second pass over the rounded minutes, summed per rounding group.

### 6.3 Preview at scale

The preview becomes **two streaming passes**. They run in the worker when the scope has more than *N_sync* lines
(§6.7), with progress. They run in the API below that.

1. **Pass 1, *P* and *V*.**
   - Read the scope's lines by keyset over `(prebill_id, matter_position, line_ordinal)`, 2,000 at a time.
   - Read their facts with `TotalEditFactsAsync` in two `IN` lists of 1,000 on Oracle, or one array parameter on PostgreSQL.
   - Classify each line as protected (with its reason) or adjustable, and add it to *P* or *V*.
   - Memory is constant: one chunk, about 600 KB.
   - *Faster variant:* copy the line facts that are stable on the Pre-bill (the Activity Type flags, Reviewed) to `prebill_line`. PR #331 already
     adds line filter facts there. Then pass 1 is one aggregate per section over the index, with no read of Time &
     Expense. "Own time" and "section not editable" depend on the actor and the section, so they stay as predicates.
2. **Pass 2, after.** Stream the same chunks and compute `minutes_i`. Accumulate:
   - per rounding group: Σ value after. This feeds `PrebillMath` on the stored groups, in memory, at most 25,000
     groups, about 5 MB, about 20 ms (spec §3.8.4). That gives the exact gross after, the residue, and the net per section and Payor;
   - per section and per Professional row: lines, minutes and value, before and after (at most 500 and 25,000 rows);
   - the count of adjusted lines and the count of protected lines by reason.
3. **The answer is aggregates, not lines:** total before → after, residue, net before → after, per section and per
   Professional before → after (paged by keyset), and protected counts by reason. The per-line detail is a **paged
   read**: `GET …/edit-total/previews/{id}/lines?after=` recomputes a page of 50 from the frozen (*S*, *V*). It
   costs nothing to store, because the function is pure.
4. **What the preview freezes.** It keeps (*S*, *V*, inc, the target, each section's `content_version`, the scope's line count, the
   Billing Increment) in a small `prebill_edit_total_preview` row with a 30-minute expiry. Applying names that row.

### 6.4 Apply: the two options

| | **A. All or nothing: staging table + final swap** | **B. Two-phase claim + per-batch commits with a resumable cursor** (recommended) |
|---|---|---|
| How | Pass 2 writes `(line_id, minutes_after)` into a staging table. A final transaction locks **every** section in position order, re-checks versions, then applies everything: entries, history rows, valuations, lines, groups, per-Professional totals, sections and totals | **Phase 1 (claim):** one short transaction locks the scope's sections in position order (at most 500 rows, milliseconds), compares each `content_version` with the preview's, and marks them *Recalculando* with the job id. If any moved: `stale`, and nothing is written. **Phase 2:** batches of 2,000 lines (one section, or up to 50 small ones), each its own transaction through §3.8.2 steps 2-9, with request key `job:<id>:<batch>`. A cursor `(matter_position, line_ordinal)` is stored with each commit. A section is released as soon as its last batch commits |
| Locks | The final swap holds every section lock while it writes about 4M rows at 1M lines (entries, history, valuations, lines): minutes. Every reviewer of the Pre-bill waits or gets `busy` (5 s `lock_timeout`) | Row locks only for one batch, under 1 s. Between batches the claim (state *Recalculando*, not a lock) keeps other edits out: 409 `recalculating`, as §3.9 already says |
| Consistency | Atomic | Equivalent to atomic: the claimed sections can't change between batches, so no batch can be stale. Each batch is bit-identical to its share of the single act (§6.2). A crash resumes from the cursor; batches are idempotent by request key |
| Partial failure | None | A line refused for its own reason (a valuation problem) keeps its time and is reported. The act completes, and the residue grows by that line's share. *Option:* refuse the whole act in phase 1 by validating in pass 2 |
| Database cost | Long transaction: PostgreSQL bloats and holds back vacuum; Oracle needs undo space for the whole act and risks ORA-01555 for readers | Normal-sized transactions on both databases |
| Concurrent reviewers | Blocked for the whole swap | Blocked only on claimed sections, which shrink as the job advances. Other Pre-bills are not affected |
| Verdict | Only workable up to about 20,000 lines | Scales to 1M |

**Recommendation: B.** The claim is what A's single transaction gave (nobody else changes the scope), without
holding a database lock. The pure function gives what A's atomicity gave (one deterministic result).

**Cancel:** stops after the current batch and releases the claims. The act is then partly applied, so the event and
the banner say "aplicado em 34 de 120 casos" and offer **Desfazer** for what was done. *Default:* no cancel once phase 2
starts, only undo after. Owner to choose.

### 6.5 Undo as one act

- Every entry history row the act writes carries the act's id (`requestKey` = `job:<id>:*`, as now with one key).
- Undo is a job with the same two phases. Claim the sections, then stream the act's history rows by `(request key prefix,
  prebill number)` in batches of 2,000. In each batch:
  - check that no later act changed the entry (entry version against the history row's version after);
  - put back `minutes_before`.
- Conflicts are found **before** anything is written, in a read-only pass after the claim. A conflict is
  `undo-conflict` with the first 50 lines and a count, and the full list is an Export (ADR-0048).
- So the undo is all or nothing too: once the sections are claimed nothing else can change them, and the
  restore batches can't conflict.
- It needs the direction's Permission, as today. Undo is exempt from the cut justification, as today.

### 6.6 Progress UI

- The header shows "Ajustando total: 34.000 de 120.000 lançamentos (28%), cerca de 1 min", from the job's cursor and
  rate.
- Claimed sections show *Recalculando* in the navigator. Their lines are read-only, and their actions are disabled with
  the reason "o ajuste de total está atualizando este caso".
- On completion: the confirmation banner with **Desfazer**, the same as the synchronous act, plus a notification
  (bell) if the User left the page.
- The preview dialog of a background scope says before calculating: "Esta prévia percorre 120.000 lançamentos (cerca
  de 10 s)". Then it shows the aggregates and the paged line detail.

### 6.7 LegalDesk 12's chronological mode (*Adiar os mais recentes*) at scale

- **Boundary.** One queue over the scope ordered by (day, created, id) needs an index
  `prebill_line (prebill_id, kind, state, day, created_at, id)` *new*. The boundary is found with a window function:
  `SUM(value × factor) OVER (ORDER BY day, created_at, id)`, which PostgreSQL and Oracle both support (ADR-0026). It is
  streamed by keyset and stops at the first line whose running sum is above the target. About 100,000 index rows a
  second.
  - Protected lines are left out of the queue (Q3).
  - In one currency the sum is exact. Converted lines use their stored factor per line.
- **Apply.** Lines before the boundary don't change. The boundary line is split (ADR-0057 §4), and every later line is
  deferred. "Defer everything after (day, created, id) in this section" is set-based per section: an
  `UPDATE … WHERE (day, created_at, id) > boundary` per section, plus the entries through `IPrebillItems` in batches
  of 2,000. It uses the same claim, cursor and undo as §6.4-§6.5.
- **Preview.** One aggregate per section of what stays and what is deferred. Cheaper than the proportional mode, because there is
  no per-line arithmetic after the boundary.

### 6.8 Time and memory per 100,000 lines (estimates, to be measured)

The anchors are measured figures in the spec:
- a 500-line Edit Total apply runs 47 commands and holds its locks under 100 ms on PostgreSQL (§4);
- emission writes 950,000 lines in 202 s on the 11 GB laptop (prebill-review.md, Volume measurement of 2026-12-03);
- the §4 floor for bulk acts is ≥ 1,000 lines/s (a 100,000-line write-off in ≤ 100 s).

| per 100,000 lines | PostgreSQL | Oracle |
|---|---|---|
| Preview pass 1 (lines + facts, 50 chunks) | ≈ 2-3 s; ≈ 0.3 s with facts on `prebill_line` | ≈ 3-5 s; ≈ 0.5 s |
| Preview pass 2 + `PrebillMath` | ≈ 2 s | ≈ 3 s |
| Apply (50 batches of 2,000: entries, history, valuations, lines, groups) | ≈ 20-40 s (≈ 3,000-5,000 lines/s) | ≈ 40-80 s (the provider saves each table's rows as a batch of its own) |
| Undo | ≈ the apply | ≈ the apply |
| Server memory | constant, about 5-10 MB (one chunk + group map + per-Professional map) | the same |
| Browser | the aggregates only (≤ 500 sections, a page of 50 Professionals, a page of 50 lines) | the same |

At 1M lines: preview about 30-50 s, apply about 5-7 min on PostgreSQL and about 10-14 min on Oracle. All of it runs in the worker
(`JobLimits(PerTenant: 2)`, §3.9).

### 6.9 Can the synchronous limit go above 500?

**Not measured yet. Measuring needs a performance case, not a unit test.** The case would be in
`tests/Host.Api.Tests/PrebillEmissionPerformanceTests.cs`, which already builds a 1M-line Pre-bill: a section of 2,000
and of 5,000 time lines, with `MaxLines` as a test setting. It would time preview and apply on both databases and record
commands, lock hold time and the answer's size. Expected from the anchors above:
- **2,000 lines:**
  - about 4× the work of 500, so about 300-400 ms with the section locks held for that time;
  - the `IN` lists must be chunked at 1,000 for Oracle, about 15 more commands, so the budget rises (a line in the Spec);
  - the answer is about 480 KB unless the changed lines are paged.
  - Probably acceptable for a Matter section, which is the common case (Pre-bill 9's Matters have about 300 lines).
- **5,000 lines:**
  - about 1 s of locks on PostgreSQL and 2 s on Oracle, close to the 5 s `lock_timeout` under load;
  - the answer is 1.2 MB.
  - Not recommended synchronously.

**Recommendation.**
- Keep 500 synchronous until the performance case runs.
- Then raise it to 2,000 only if PostgreSQL's p95 is under 500 ms and Oracle's under 1 s, with the line detail paged as in §6.3.
- Everything above runs as the background job of §6.4 B. It is the only way to reach 1M with no long locks.

This is independent of the small UX PR (fix/edit-total-ux). That PR keeps the 500 limit and only makes it visible.
