# UX v2 for other screens: Revisão por caso, Timesheet, record forms

**Status:** Proposed 2026-12-03. The owner approved extending UX v2 to these screens; the defaults of §5 are proposed defaults, owner to confirm. This is the companion to `docs/specs/prebill-review-ux-v2.md` (approved, PR #275).

The owner approved extending v2 to:

1. *Revisão por caso*;
2. the Timesheet;
3. every other list, under §9 of that Spec;
4. the record forms.

This file covers 1, 2 and 4 in buildable detail. Item 3 is that Spec's step 11.

**Mockups:** two self-contained HTML mockups with fictional data were shared with the owner on 2026-12-03:

- the Timesheet as a spreadsheet;
- the compact Matter form.

The Revisão por caso screen reuses the Pre-bill workspace, which the Pre-bill review mockup already shows. Where a mockup and this Spec differ, this Spec wins.

**Read with:**

- `docs/specs/time-entries.md`
- `docs/specs/timesheet-productivity.md` (Week Grid, Timers, Narrative Shortcuts and Suggestions, copies)
- `docs/specs/timesheet-policies.md` (Cut-off, Time Approval)
- `docs/specs/time-review-by-matter.md`
- `docs/specs/clients-and-matters.md`, `docs/specs/billing-arrangements.md`, `docs/specs/professionals.md`
- ADR-0019 (Layouts)

Nothing here changes a business rule. Every refusal, Permission and state below is the existing one; only the screens change.

---

## 0. Shared building blocks: the v2 kit

The Pre-bill v2 build (its plan steps 1–9) produces these in `web/src/components/workspace/` and `web/src/components/grid/`. The screens below only compose them.

| Component | What it does | Built in Pre-bill v2 step |
|---|---|---|
| `DataPage` | Viewport-filling page: one scroll, a `min-height:0` chain, the header and footer outside the scroll | 1 |
| `StickyPager`, `TotalsRow` | Always-visible position and paging over keyset pages; totals over the filter, aligned with the columns | 1, 3 |
| `Workspace` | Header line, resizable navigator (`[`), centre, side panel (`I`, open by default ≥ 1500 px, remembered) | 2 |
| `Navigator` | Virtualized list of groups (Matters, Professionals, days) with segments and counts, search, sort, Alt+↓/↑, progress bar | 2 |
| `DataGrid` | Virtualized rows; cell focus (arrows, Home/End, PgUp/PgDn, Ctrl+Home/End); densities; sticky header; optional columns; group header rows; per-cell "changed" marker | 3, 5 |
| Cell editors | `TimeCell` (type-to-edit, `1,5` / `1:30` / `90m`, ↑↓ step by the increment, via `duration.ts`), `DateCell`, `TextCell` (single line, with an expander to the panel), `ComboCell` (search, groups, hints, disabled options with a reason) | 4 |
| `useCellCommit` | One request per committed cell, a per-row queue, optimistic display, refusal shown in place, toast with Desfazer (built: `use-cell-commit.ts`, `row-queue.ts`, `cell-edit.ts`, `cell-editors.tsx`; the screen writes the confirmation with Desfazer) | 4 |
| `SelectionBar` | Replaces the toolbar; count and totals; "todas as N do filtro"; act buttons with their keys | 7 |
| `PreviewDialog` | Server preview (counts, before → after, refusals, reason) for acts over > 20 rows or with money impact | 7 |
| `FilterBuilder`, `SavedFilters`, `QuickChips` | Field / operator / value rows with E/OU; saved per User; chips; URL state; one server grammar (`docs/ux/list-parity.md`) | 8 |
| `DetailPanel` | Tabs, "era …" with ↺ per field, paged history | 6 |
| `ShortcutHelp`, `useGridKeys` | The shared key map (`?`); single-letter keys only while the grid has focus; a preference to turn them off | 3 |

**Shared key map.** Every grid screen uses the same keys for the same meaning:

| Keys | Meaning |
|---|---|
| ↑ ↓ ← → | move |
| Enter / F2 | edit |
| 0–9 | type a time |
| Tab | save and go to the next field |
| Esc | cancel |
| Space | select |
| Shift+↑/↓ | extend the selection |
| Ctrl+A | select all in the filter |
| Ctrl+D | fill or copy |
| Ctrl+Z | undo |
| `/` | search |
| `F` | filter |
| `I` | panel |
| `?` | help |
| Alt+↓ / Alt+↑ | next or previous group |
| Ctrl+Enter | the screen's primary act |

Screen-specific letters are listed per screen.

---

## 1. Revisão por caso (time review by Matter, before the Pre-bill)

### 1.1 Today

Today, `web/src/features/time-entries/matter-review-page.tsx` (1,199 lines) has two levels:

- **Level 1:** the Matters list, keyset 50.
- **Level 2:** a Matter's entries, at `/time-entries/matter-review/{matterId}`, keyset 50.

Billable Time is edited inline; the Narrative and billed-as are edited in dialogs; the bulk acts work on the page selection. It is a stacked page with a pager at the bottom, and so has the same faults the owner found on the Pre-bill.

*Revisão de horas* (`review-page.tsx`, team approval) has the same shape: one level, a status tab and keyset pages.

**What LegalDesk 12 does** (`Web/Areas/Faturamento/Views/RevisaoTimesheetPorCaso/_RevisaoTimesheet.cshtml`, `Scripts/RevisaoTimesheetPorCaso/revisao.timesheet.js`):

- **An accordion of Matters.** Each row shows Tipo de cobrança, Total lançado, Total revisado, Total produtivo and Valor revisado as KPI pills, plus a "Resumo" modal.
- **Inside a Matter:** a Kendo grid of 10 rows a page.
  - Columns: checkbox, ⋮, tags (Não cobrável, W.O., Faturado), approval menu, Data, Profissional, Descrição, Tempo lançado, Tempo revisado, Tempo produtivo, Valor (struck through when not billable).
  - Inline edits: Data, Tempo revisado and Tempo produtivo (each with its own permission, and locked once approved).
  - Descrição and Tipo de atividade are edited in a modal.
- **Bulk acts** (cog menu): Transferir caso, Marcar W.O., Lançar timesheet, Revisão ▸ Aprovar / Reprovar / Cancelar, Cobrável? ▸ Sim / Não.
- **A left filter panel** with saved filters: Período (required), Profissional, Cliente, Caso, Descrição, Revisão (default Pendentes), Possui justificativa, Situação da justificativa.
- **A right bar** "Pendentes de Revisão", with totals per Professional.
- **The per-Professional variant** (`RevisaoTimesheet/`) drills from Profissional to Casos to Timesheets.

### 1.2 v2 layout: the Pre-bill workspace, pointed at entries

```
app bar · Tempo › Revisão por caso
header line: Período [01/11/2026 – 03/12/2026 ▾] · Só os meus como sócio responsável ☐ · KPIs: Lançado 1.240,50 h ·
             Revisado 1.198,00 h · Valor revisado R$ 812.400 · Casos 37 · A revisar 22 │ views: Por caso | Por profissional
┌ NAVIGATOR (Matters of my route) ┬ SECTION BAR: ● 0412/0003 Contrato de fornecimento · Horizonte Metalurgia ┬ PANEL
│ A revisar 22│Revisados 15│Todos │  Papel: Sócio responsável · Cobrança: Horas · 214 lanç. · [✓ Marcar todos    │ Lançamento |
│ search · sort Código/Valor/Atenção│  revisados Ctrl+↵] [Aprovar pendentes] [+ Lançar horas] [Mais ▾] [↓ Próximo]│ Caso
│ "Todos os casos" (grouped grid)   │ banner: "3 lançamentos recusados aguardam o profissional" · client notes     │ (Resumo:
│ ● 0412/0003 · você SR             │ TOOLBAR: search · Filtro · ★ Salvos · Situação ▾ · chips · density · Det.  │ lançado,
│   Contrato de fornecimento        │ GRID (DataGrid) …                                                           │ revisado,
│   214 lanç. · 3 recus. · R$ …     │ TOTALS ROW: n lanç. · Σ lançado · Σ revisado · Σ produtivo · Σ valor        │ WIP,
│ …                                 │ PAGER: Lançamentos 1–19 de 214 ⏮ ‹ Página 1 de 3 › ⏭ Ir para               │ faturado…)
```

**Navigator.** It shows the Matters of the User's route in the period. It is level 1 today, moved into the navigator. Each row shows:

- code, title and Client;
- my role (SR = Sócio responsável, RC = Revisor do caso, OR = Outro revisor);
- entries;
- Pending / Reviewed counts, and the rejected count in red;
- ⚑ "acima do trabalhado";
- Valor revisado.

Its segments are **A revisar** (Billing Pending), **Revisados** and **Todos**, with the existing counts. The default is *A revisar*.

**Mass-litigation route.** A route of 300,000 Matters keeps keyset paging inside the navigator: it is virtualized and fetches the next 100 as it scrolls. The rule `narrow-the-filter` (more than 10,000 Matters, a period over 31 days, no filter) shows as an empty state in the navigator, with the Cliente and Período pickers right there. It is not shown as an error.

**"Todos os casos da lista"** pinned at the top opens the grid over every listed Matter, grouped by Matter. That is LegalDesk 12's "Todos" and its per-Professional drill, both in one place.

**"Por profissional" view.** It is the same workspace with the navigator grouped by Professional. LegalDesk 12's `RevisaoTimesheet` variant becomes a view switch, not another screen.

**Section bar** (always visible). Its acts, enabled by route and Permission as today:

- **✓ Marcar todos como revisados** (`Ctrl+Enter`). It is matter-wide (§3.9 of `time-review-by-matter.md`, ≤ 2,000), shows a preview with the count, and then **auto-advances to the next Matter in the navigator**. This is the Concluir of this screen.
- **Aprovar pendentes**, for the quality approval when the User may approve.
- **+ Lançar horas neste caso** (`record-on-review`).
- **Mais ▾:**
  - Desfazer revisão do caso
  - Transferir todos os filtrados…
  - Resumo do caso (LegalDesk 12 "Resumo": lançado, revisado, WIP, faturado, recebido, W.O.; in the panel's Caso tab, with no modal)
  - Observações
  - Revisores do caso
- **↓ Próximo** (Alt+↓).

When the User cannot act, **the reason line** says why, for example "Só leitura: você é Outro revisor e não tem a permissão de marcar revisado".

### 1.3 Grid columns

| Column | Edit | Notes |
|---|---|---|
| ☐ | | |
| marks | | ● changed in review, ✓ Billing-Reviewed, ✉ justification or note, 🔒 on a Pre-bill (with the reason) |
| Data | `DateCell` (`time-entries.edit-day`; Cut-off on both days; not on Approved entries) | LegalDesk 12 edits it inline |
| Profissional | — | sigla · nome. The worker's field |
| Cobrar como | `ComboCell` (`change-billed-as`, interim until the Pre-bill review, then read-only here) | never on own time |
| Cat. | — | from the Professional Period |
| Tipo de atividade | read-only (the worker's, `time-review-by-matter` §3.6) | shown; editing stays with the worker or a team Leader |
| Descrição | `TextCell` (`edit-narrative`; allowed on Approved entries until a Pre-bill) | LegalDesk 12 uses a modal; we edit inline |
| Lançado | — | Worked Time |
| Revisado | `TimeCell` (`edit-billable-time`); `Delete` = follow worked again; justification inline when `justifyBillableCuts` is on | ▲ when above worked |
| Produtivo | `TimeCell` (`edit-productive-time`, when it ships) | |
| Valor | — | the server's valuation; struck through when non-billable (LegalDesk 12) |
| Aprovação | badge; click or keys | Pendente / Aprovado / Recusado (with the reasons in the tooltip) |
| Revisão p/ caso | badge | Pendente / Revisado |

**Keys** (shared map, plus):

| Key | Act |
|---|---|
| `R` | marcar revisado / desfazer |
| `N` | não cobrável / cobrável |
| `P` | aprovar (quality, when the User may) |
| `X` | recusar (the reasons dialog: Rejection Reasons plus a note) |
| `T` | transferir… |
| `W` | write-off (reserved, as the Spec) |
| `Delete` on Revisado | volta a seguir o trabalhado |

**Bulk acts** (`SelectionBar`): Revisado, Desfazer revisão, Não cobrável / Cobrável, Aprovar, Recusar…, Desfazer aprovação, Transferir…, Data…, and Revisado = valor (fill). These are by selection, or "todas as N do filtro" (≤ 2,000 synchronous, as today).

**Filter fields:**

| Field | Kind |
|---|---|
| Data | range |
| Profissional, Cobrar como, Categoria, Tipo de atividade | values |
| Descrição | contains |
| Lançado, Revisado, Produtivo, Valor | number |
| Aprovação, Revisão p/ caso | state |
| Cobrável, Acima do trabalhado | yes/no |
| Com justificativa, Situação da justificativa | LegalDesk 12 filters |
| Em pré-fatura | yes/no |

Saved filters ship with two built-ins: "Pendentes de revisão" and "Acima do trabalhado".

**Panel:**

- **Lançamento tab:** the entry's fields with their originals (the review history's before and after), its approval history with rejection reasons and justification, e-billing codes, and the Pre-bill link.
- **Caso tab:** LegalDesk 12's *Resumo* (lançado, revisado, WIP, faturado, recebido, W.O.); totals per Professional (LegalDesk 12's right bar); Client and Matter notes; reviewers.

### 1.4 Revisão de horas (team approval)

This screen uses the same workspace and grid, with the navigator grouped by **Professional of my Work Groups**. Its segments are Pendentes, Recusados and Todos. Its primary act is **Aprovar pendentes do profissional** (`Ctrl+Enter`, preview, then the next Professional).

The quality acts are `P` and `X`. There are no billing acts: as today, its scope is the team route.

### 1.5 Performance

The queries and indexes of `time-review-by-matter.md` §4 are unchanged. The additions are below.

**Navigator:**

- It reads level 1's existing query, keyset 100 instead of 50.
- **Its budget is unchanged**, since it is the same query with a larger page. Per-row counts already come from the aggregate.
- It stays virtualized in the browser, with ≤ 3 pages kept.

**Grid:**

- It reads level 2's existing keyset with `(matter_id, billing_review_status, worked_on, created_at, id)`.
- The page grows from 50 to 100 rows (≤ 200 allowed).
- A **new totals endpoint** `GET /api/time-entries/matter-review/{matterId}/summary?filter=` is one aggregate over the same index range. That is ≤ 170,000 rows at the largest route-month, < 300 ms. Its new `[QueryBudget("matter-review-summary")]` is 2.
- "Todos os casos" totals over the route reuse level 1's aggregate (free).

**Filter grammar.** The level-2 query gets predicates inside the existing range. Filters on Professional and Activity Type use the range plus a filter, which is acceptable at ≤ 170,000 rows. No new index is needed until measured.

**Cell commits.** Each is one `POST /api/time-entries/billing-review` with 1 entry, the existing budget. They queue per row.

**Browser memory:** ≤ 5 grid pages (≈ 400 KB) plus ≤ 3 navigator pages (≈ 60 KB).

---

## 2. Timesheet: spreadsheet entry

### 2.1 Today

Today, `time-entries-page.tsx` (908 lines):

- a header with **Lançar horas**, which opens `TimeEntryForm` (740 lines, a stacked form) above the list;
- a cut-off banner;
- `WeekNavigator`, `TimeEntriesTable` and a pager;
- other views: the **Week Grid** (`week-grid.tsx`, Matters × days, keyboard-first, typing in a cell asks for Activity Type and Narrative under the grid) and the **Month Calendar**.

Recording one entry takes:

1. open the form;
2. pick the Matter with `matter-picker.tsx` (favourites, recents, search);
3. fill Activity Type, date, time and Narrative;
4. Salvar;
5. the form closes or resets.

That is two scroll contexts and about 8 interactions.

**What LegalDesk 12 does** (`Web/Areas/Timesheet/Views/Home/_Diario*.cshtml`, `Scripts/edit.js`, `diario.dinamica.js`, `semanal.js`):

- **Diária:** a card per entry.
- **Dinâmica:** master–detail with the form inline. Enter in a field runs `onPressEnter`.
- **Semanal:** a read-only matrix; clicking a cell opens the form.
- **Mensal**, and a **Lista** with saved filters.
- **The form:** Data, Cliente, Caso, Tempo (mask `00:00`) and Tipo de atividade on the left; Descrição on the right. Conditional e-billing fields. A language banner, with Tipo de atividade filtered by the Matter's language and practice area.
- **Caso picker:** typing a code resolves it; text searches the User's **favourite Matters**; "Pesquisar" opens a modal.
- **Descrição helpers:** F8 and F9 shortcuts, and AI ghost-text suggestions accepted with Tab.
- **Timers** live in the shell.
- **There is no Enter-creates-a-new-line entry and no multi-select bulk.** v2 goes beyond LegalDesk 12 here.

### 2.2 v2: the "Planilha" view (new default)

The Timesheet mockup shows it:

```
app bar · Tempo › Timesheet ·························· ⏱ 00:17:12 · 0400/0003 [■ Parar]
header: Timesheet [Bruno Lima (você) ▾] (Planilha | Semana | Mês) ······ 30/11 – 06/12/2026 ‹ Hoje › [Copiar semana anterior]
banner (cut-off): "O período de 16 a 30/11 fecha em 04/12 às 12:00…"
┌ SIDE (230 px) ──────────┬ TOOLBAR: filter the week · "Digite o tempo → Tab caso → Tab atividade → Tab descrição → Enter" ┬ PANEL
│ SEMANA                  │ GRID: Tempo | Caso | Tipo de atividade | Descrição | Cobr. | Revisão | ▶                          │ (I)
│ Seg 30/11 7,50/8,00 ▓▓▓ │ ── Seg 30/11 ·························································· 7,50 h de 8,00 h · 94% │
│ Ter 01/12 7,50/8,00     │ 1,50 | 0400/0001 Reclamação… · Horizonte | Reunião | Reunião com o cliente…  | Sim | Aprovado | ▶   │
│ …                       │ …                                                                                                  │
│ FAVORITOS (click = new  │ 0,00 | Caso…  | Atividade… | + nova linha (N)          ← the day's new line, always there         │
│ line with that Matter)  │ ── Ter 01/12 …                                                                                     │
│ ★ 0400/0001 …           │ HINT LINE: narrative helpers, why a row is locked, the new line's day                               │
│                         │ FOOTER: Semana 24,75 h de 40,00 h (62%) · cobráveis · Aprovados/Pendentes/Recusados · ‹ › semana  │
```

**Rows.**

- **Day group headers.** Every day of the selected week is a group header row: day, "hoje", the cut-off badge, the total, "de {Hours Target}" and the %. Days without a target show "sem meta".
- **The day's entries.** Then come that day's entries, sorted by creation as typed. The view order is a User Preference (creation or Matter).
- **A new line per day.** Each day ends with **a new line**, always present, for days the User may record (closed and future days follow the Cut-off and `future-days` rules, and show the reason in the hint line instead of a new line).

**Columns:**

| Column | Edit | Notes |
|---|---|---|
| **Tempo** | `TimeCell`: type `1,5`, `1:30`, `90m` or `1h30`; rounded up to the Billing Increment; ↑↓ step | first, because time is what people know first (the owner's order) |
| **Caso** | `ComboCell`, grouped ★ Favoritos · Recentes · Resultados | the Matter picker's existing data (`matter-lookup`); blocked or closed Matters are listed disabled with the reason; code typed exactly resolves at once (LegalDesk 12) |
| **Tipo de atividade** | `ComboCell` | defaults to the last used on that Matter, else the Professional's last (Week Grid rule); filtered by the Matter's language and practice area when those rules exist (LegalDesk 12) |
| **Descrição** | `TextCell`; Shift+Enter or `I` for the long form in the panel | ↓ on an empty cell lists Narrative Suggestions; Tab or F9 expands a Narrative Shortcut; F8 turns initials into the name (as built). The hint line under the grid says what Tab will write |
| Cobr. | read-only | the billable flag (set in review) |
| Revisão | badge | Pendente / Aprovado / Recusado. A rejected row shows the reasons in the hint line; editing and saving it resubmits |
| ▶ | button | start a Timer on that Matter (`T`) |

**Optional columns:** Data (to move an entry to another day; same rules as the edit), e-billing codes (shown and required when the Matter's profile requires them; then the new line's Tab order goes through them), Escritório, Profissional (when recording for others).

**Entry flow** (keyboard only, no mouse):

1. Focus starts on **today's new line**, in Tempo.
2. Type `1,5`, then **Tab**.
3. In Caso, type `aquisi`, choose with ↓ / Enter or Tab.
4. Tipo de atividade is pre-filled; Tab keeps it.
5. In Descrição, type it (`rcl` + Tab expands it).
6. **Enter saves** with `POST /api/time-entries`. The toast says "1,50 h em 0401/0004 · Elaboração de peça salvo. Dia: 4,25 h", with Desfazer. A new empty line opens on the same day, focused on Tempo.

That is 5 keystroke groups and zero clicks, against about 8 interactions and 2 scroll contexts today.

**Missing fields** on Enter: the focus goes to the first missing field and the toast names them ("Falta: caso, descrição"). Nothing is lost. The draft line stays (tinted) until saved or Esc'd, and drafts survive a week switch in memory.

**Existing rows** are edited cell by cell with `PUT /api/time-entries/{id}` and the version read. Each commit is one request, queued per row. A conflict (409) reloads the row and says so in place.

**Approved rows are read-only.** The hint says "Aprovado: tempo, caso e atividade não mudam mais…", per the Spec's rule.

**Side column:**

- **SEMANA:** a day list with total / target and a bar, coloured by approval: red when any entry is rejected, green at 100 %. Clicking a day jumps to its new line (Alt+↑/↓ does the same).
- **FAVORITOS:** clicking a Matter fills the focused day's new line with that Matter and its last Activity Type and puts the cursor in Tempo. That is the quickest way to record on a favourite.

**Footer** (always visible): the week total against the target and the %, the billable hours, the count, Aprovados / Pendentes / Recusados, ‹ › week (Alt+←/→), and `?`.

**Keys (Timesheet):**

| Keys | Act |
|---|---|
| shared map | (§0) |
| `N` | new line on the focused day |
| Enter (on a new line) | save and open another line on the same day |
| Ctrl+D | copy the line to the next business day ("repeat on business days" dialog with Shift) |
| Ctrl+Shift+D | duplicate on the same day |
| `Delete` | delete, with a toast and Desfazer; not on Approved entries |
| `T` | start or stop a Timer on the row's Matter |
| Alt+←/→ | week |
| Alt+↑/↓ | day |

**Selection and bulk:**

- **Acts:** Copiar para data…, Repetir em dias úteis…, Copiar para casos… (the existing copy dialogs, now on many rows), Mudar atividade, Excluir. They are within the User's own rights and answered per row.
- **Gap filled:** LegalDesk 12 has no multi-select bulk in entry.

**Timer.** The running Timer lives in the app bar (as built). Stopping it fills today's new line with the time and the Matter, and focuses Descrição.

**Other views:**

- **Semana** (the Week Grid) and **Mês** stay as views of the same workspace: the same side column and footer, no page scroll.
- **Lista**, the old table with filters and export, becomes the §9 list with the filter builder.
- **"Lançar horas" from elsewhere** (+ Novo, the Matter, the Timer) opens the Planilha on today's new line with the Matter pre-filled, instead of a stacked form. `TimeEntryForm` stays only as the phone editor and for "Gerenciar timesheets" edge cases.

**Recording for others** (`record-for-others`, team Leaders): the Profissional picker in the header switches the whole sheet. "Gerenciando: Heitor Ramos" stays visible in the header, as LegalDesk 12's chip does.

**Phone (< 760 px):**

- Each entry is a 2-line card (time large; Matter, then Narrative).
- The day header is sticky.
- **+ Lançar** opens a bottom sheet with the same fields in the same order (Tempo first, then Caso, Atividade, Descrição), with Enter or Salvar & novo.
- The week footer stays sticky. There is still one scroll.

### 2.3 Performance

**Reads:**

- The week: `GET /api/time-entries?professionalId=&from=&to=`, as the Week Grid (≤ 200 rows a week, index `(professional_id, worked_on)`), plus `/cutoff/status` and the Hours Target. No new endpoint.
- A User with more than 200 entries in a week (rare) gets keyset paging inside the grid. The footer totals come from the existing summary.

**Pickers:**

- The **Matter combo** uses `matter-lookup` (favourites ≤ 2,000 cached per User, plus server search with a 300 ms debounce, ≥ 2 characters; Matter search budget as built).
- **Activity Types** (≤ 200) are loaded once per session.
- **Narrative Suggestions** are read per Matter on first focus, ≤ 10, and cached in memory for the session.

**Writes:**

- One `POST` or `PUT` per saved line, with the existing budgets.
- Typing never sends anything until Tab or Enter on a whole line (new lines) or on a cell (existing rows).
- Drafts are memory only. There is no autosave of partial entries: an entry is either valid and saved, or a visible draft.

**Browser:** ≤ 200 rows, so plain DOM, with no virtualization needed below 300 rows; `DataGrid` virtualizes above that.

---

## 3. Record forms: compact, two columns, Save always visible

The form mockup shows the Matter form.

### 3.1 Today

| Editor | Lines |
|---|---|
| `clients/client-editor.tsx` | 662 |
| `matters/matter-editor.tsx` | 574 |
| `professionals/professional-editor.tsx` | 844 |
| `billing-arrangements/arrangement-editor.tsx` | 833 |

These are stacked pages. `LayoutForm` renders the Layout's sections as fieldsets (`sm:grid-cols-2`, `gap-4`), with action forms in between. **Salvar sits at the end of the form**, below every section: a long scroll on the Arrangement editor (Payors, Coverage, Discounts, Billing stopped, Fixed fees, History).

**What LegalDesk 12 does** (`.ia/vue/vue-forms.md`, `components/shared/form/DynamicForm.vue`, `legacy.bridge.js`):

- Sections are **wizard steps** in two columns, with labels above the fields.
- A **left step rail** (240 px) marks invalid steps with "!" and jumps to a step on click.
- A **fixed bottom button bar**: Cancelar / Voltar / Próximo / Salvar.
- Salvar validates every step and jumps to the first invalid one.
- Child rows (contatos, participações) are a mini-form above a grid, saved with the parent.
- The steps per form:
  - **Cliente:** Dados, Endereço, Preferências de faturamento / casos / vencimentos, Contatos, Participações, Observações.
  - **Caso:** Informações, Faturamento, Lançamentos, Escritório, Situação, Participações, Observações.
  - **Profissional:** Relacionamento, Profissional, Endereço, Período de vínculo.
  - **Regra de faturamento:** Informações, Regras de cobrança, Casos.

### 3.2 v2 record page

```
app bar
RECORD HEADER (fixed): ← Casos de Horizonte… / 0412/0003 · title [Aberto] [Confidencial] ······ [⏱ Lançar horas] [Bloquear] [Encerrar] [Mais ▾]
┌ SECTION JUMP (190 px, fixed) ┬ FORM (the only scroll) ───────────────────────────────┬ SUMMARY (260 px, ≥ 1100 px) ┐
│ Identificação          1 ⓘ  │ IDENTIFICAÇÃO                                          │ Resumo: horas e valor não   │
│ Pessoas                ●     │ [Cliente (read-only)]        [Caso principal ▾]        │ faturados, última pré-fatura│
│ Faturamento        Alt+3     │ [Número]                     [Aberto em *]             │ Pendências (Data Issues)    │
│ E-billing          Alt+4     │ [Título * ··························· full width]     │ Atalhos                     │
│ Campos personalizados        │ …                                                      │                             │
│ Histórico                    │ PESSOAS E REVISORES … child table inline (Enter = row) │                             │
├──────────────────────────────┴────────────────────────────────────────────────────────┴─────────────────────────────┤
│ SAVE BAR (fixed): "2 alterações não salvas · Falta: Título, Sócio responsável" ············ [Descartar] [Salvar Ctrl+S] │
│              clean: "✓ Tudo salvo às 10:42" ························································ [Salvar] (disabled) │
```

**Rules for every record page**, to add to `docs/ux/reference-patterns.md` §9 as "Record pages":

1. **The header is fixed.** It holds the breadcrumb, the record identity, state badges and record acts (with reasons when disabled). The acts that need a reason (encerrar, bloquear) use the existing inline reason form under the header, which pushes nothing off screen.
2. **Only the form scrolls.** Header, section jump and save bar stay fixed: one scroll, as for lists.
3. **The save bar is always visible.**
   - It shows the count of unsaved changes, and the missing or invalid fields as links that jump to them.
   - **Salvar** (`Ctrl+S`) and **Descartar** (confirmed, `Esc`).
   - Clean: "✓ Tudo salvo às 10:42" with Salvar disabled ("Nada para salvar").
   - Leaving with changes asks first: every in-app move, Back and Forward, plus `beforeunload` (built in F1 without `useBlocker`, whose data router would cost ~17 kB gzip on the entry bundle; `docs/ux/reference-patterns.md`, "Record pages").
4. **Section jump** (left, 190 px):
   - It lists the Layout's sections (ADR-0019: the Tenant's Layout decides them, so the rail is built from `layout.sections`, Custom Field sections included).
   - It shows scroll-spy, an error count (red) or a changed dot (amber) per section, and Alt+↓/↑ outside text fields and comboboxes. No Alt+1…9: those switch browser tabs on Linux and type characters (º, ª) with Option on a Mac.
   - It is not a wizard: every section is on one scrolling page, so search with Ctrl+F still works and nothing hides behind "Próximo". LegalDesk 12's step rail without its step-by-step gating.
   - New records get the same page. Required fields are marked.
5. **Two compact columns:**
   - labels above (11 px, semibold);
   - inputs 28 px high;
   - a gap of 8 px between rows and 18 px between columns;
   - long text and child tables span both columns.
   - Field help stays visible under the field (reference-patterns rule) in 11 px.
   - At < 760 px there is one column, and the section jump becomes a sticky horizontal tab strip.
   - The `LayoutForm` change is in one place: `grid-cols-2 gap-x-[18px] gap-y-2`, a compact `Field` variant, and a `span: full` hint per field kind (longText, list editors).
6. **Changed fields** show an amber ● after the label. This is the same "differs from saved" semantics as the Pre-bill edited marker: typing the old value back clears it.
7. **Child lists are inline tables:**
   - other reviewers, Payors, coverage, contacts, e-mails and phones;
   - edited in the cell, Enter on the last row adds one, ✕ removes;
   - saved with the record, as today.
   - Rows with many fields (a Payor with contacts and terms) open in the side panel instead of a nested form.
8. **Read-only fields** use a dashed border, with the reason in the help line ("O cliente de um caso não muda; transfira os lançamentos").
9. **Validation** happens on blur (`touched`) and on Salvar (everything). On a failed Salvar, focus goes to the first invalid field and its section scrolls into view. Server refusals (422 with field codes) map to the same field messages.
10. **Summary panel** (≥ 1100 px): read-only facts that help decide, such as unbilled hours and value, the last Pre-bill, Data Issues (`DataIssuesNotice` moves here) and shortcuts. It never holds inputs.

### 3.3 Per form

**Matter** (`matter-editor.tsx`), as in the mockup:

| Section | Fields |
|---|---|
| Identificação | Cliente (read-only once saved), Caso principal, Número, Aberto em, Título (full width), Descrição (full width), Área, Escritório, Confidencial |
| Pessoas e revisores | Sócio responsável, Revisor do caso, Outros revisores (inline ordered table: the Pre-bill flow order) |
| Faturamento | a card summarising the Billing Arrangement (`matter-billing-card.tsx`) with "Abrir o arranjo ›"; Idioma da fatura, PO, Lançamentos / Despesas bloqueados |
| E-billing | |
| Campos personalizados | |
| Histórico | paged |

Record acts in the header: Lançar horas, Bloquear lançamentos, Encerrar / Reabrir, Mais.

**Client** (`client-editor.tsx`):

| Section | Fields |
|---|---|
| Identificação | Tipo de pessoa first, CPF/CNPJ with "Buscar dados", Nome, Nome fantasia, IE, IM |
| Contato | e-mails and phones as inline tables (ADR-0035 lists), social profiles |
| Endereço | `place-fields` |
| Relacionamento | Etapa, Sócio responsável, Grupo, Aberto em, Aceita novos casos, Confidencial, Observações |
| Padrões para novos casos | LegalDesk 12 "Preferência para casos", when those fields exist |
| Campos personalizados | |
| Casos | read-only list with counts; a link to the Matters list filtered by this Client |
| Histórico | |

**Professional** (`professional-editor.tsx`):

| Section | Fields |
|---|---|
| Pessoa | via `IPersonDirectory` |
| Profissional | sigla, User, Escritório |
| Períodos | Professional Periods, as an inline table: month from, Category, sócio, horas/dia. The current period is highlighted; future periods are allowed |
| Férias programadas | inline table |
| Grupos de trabalho | |
| Histórico | |

**Billing Arrangement** (`arrangement-editor.tsx`). This is the longest form, and the one that benefits most.

| Section | Fields |
|---|---|
| Geral | name, Client, Fee Type, currency, Rate Table, draftRequired, dates |
| Termos do método | per the Fee Type (`method-terms-editor.tsx`) |
| Pagadores | inline table: Payor, %, PO. The remaining % shows live in the table footer (existing rule). Contacts and terms per Payor in the side panel |
| Cobertura | inline table: Matter, Item Kind, months. Overlaps are flagged in the row before saving (`IBillingCoverage` check on blur, same as the server's) |
| Descontos | inline table |
| Cobrança suspensa | inline table |
| Parcelas fixas | inline table with a total row |
| Histórico | |

The save bar shows "Pagadores somam 90% (faltam 10%)" as a blocking error link.

**Fee Types, Categories, Activity Types, Narrative Shortcuts, Rejection Reasons and other small lookup lists** become **inline-editable §9 lists**: a row is the form. "+ Novo" adds an editing row at the top, and Enter saves. There is no separate page.

### 3.4 Performance

- No new queries. Record reads and writes are as built, with the same budgets.
- The section jump and scroll-spy are client-only.
- The summary panel uses existing endpoints: Matter unbilled totals from the Home Dashboard dataset scope, and the last Pre-bill. These are lazy, after the form renders, so they never delay editing. Each has a 3 s timeout and hides on failure.
- Inline child tables hold what the record already returns, which is bounded by the existing limits (Payors ≤ 500 render virtualized in the table above 100 rows; coverage ≤ a few hundred).

---

## 4. Build plan (PR-sized; each with Feature Guide updates in pt-BR / en / es, tours, and e2e at 1366×768 and 390 px)

The order assumes the Pre-bill v2 kit lands first (its steps 1–4 at least). Each step's eyeball test names the demo User; the password is `DEMO_USER_PASSWORD`.

| # | PR | Scope | Reuses (v2 kit) | Depends on | Eyeball test (demo User → what to do) |
|---|---|---|---|---|---|
| T1 | **Timesheet workspace shell** | `DataPage` + side column (week days with target bars, favourites) + footer (week totals, ‹ ›) + header (Profissional, views Planilha / Semana / Mês). Week Grid and Month move inside it unchanged | DataPage, Workspace, StickyPager footer | PB-1, PB-2 | `bruno.lawyer`: open Timesheet; no page scroll at 1366×768; switch weeks with Alt+←/→; favourites listed |
| T2 | **Planilha grid (read + edit existing)** | day group rows, columns, cell edits of existing entries (`PUT` per cell, version, 409 in place), Approved read-only with the reason, rejected hint, Delete with undo, panel (I) with history and rejection | DataGrid, TimeCell, ComboCell, TextCell, useCellCommit, DetailPanel | T1, PB-3, PB-4 | `bruno.lawyer`: change a Pending entry's time and Matter inline; try an Approved one (reason shown); Ctrl+Z |
| T3 | **New-line entry flow** | the per-day new line, Tempo→Caso→Atividade→Descrição with Tab, Enter saves and opens the next line, drafts, missing-field focus, Activity default, Narrative Suggestions (↓), Shortcuts (Tab/F9/F8) in `TextCell`, Cut-off and future-day reasons in the hint line | same + `matter-lookup`, narrative-shortcut-text | T2 | `bruno.lawyer`: record 5 entries for today without the mouse; record on 30/11 before the cut-off closes; try a blocked Matter |
| T4 | **Copies, Timer, bulk** | Ctrl+D / Ctrl+Shift+D, selection bar (copy to date / business days / Matters, change Activity, delete), Timer `T` and stop-fills-new-line, "Copiar semana anterior" into new lines | SelectionBar, PreviewDialog | T3, PB-7 | `heitor.trainee`: start a Timer, stop it, finish the line; copy yesterday's lines to today |
| T5 | **Record for others + phone** | the header Profissional switch with the "Gerenciando" chip (`lucas.coordinator` for his team); phone cards + bottom sheet; "Lançar horas" from + Novo / Matter / Timer lands on the Planilha; `TimeEntryForm` kept for the phone only | — | T3 | `lucas.coordinator`: record for `heitor.trainee`; on a 390 px phone, `bruno.lawyer` records one entry |
| R1 | **Revisão por caso in the workspace** | the navigator over level 1 (keyset 100, virtualized, segments, `narrow-the-filter` empty state), the section bar (Marcar todos revisados + auto-advance, Aprovar pendentes, Lançar horas, Mais), the grid over level 2 (keyset 100), the `summary` endpoint + budget, the reason line | Workspace, Navigator, DataGrid, TotalsRow, StickyPager | PB-2, PB-3 | `carla.partner`: open Revisão por caso; mark a Matter reviewed with Ctrl+Enter; land on the next one |
| R2 | **Revisão por caso inline edits and keys** | Revisado / Produtivo / Data / Descrição / Cobrar como in cells, justification inline, `R N P X T`, `Delete` = follow worked, changed markers from history | cell editors, useCellCommit | R1, PB-4, PB-5 | `carla.partner`: cut Revisado on 3 lines and Ctrl+D another; reject one with X; Bruno's own time is refused on billed-as |
| R3 | **Revisão por caso filters, bulk, panel, "Por profissional"** | FilterBuilder fields (§1.3), saved filters, Situação chips, SelectionBar acts (≤ 2,000 by filter), panel Lançamento / Caso (LegalDesk 12 Resumo), the view "Por profissional" | FilterBuilder, SelectionBar, PreviewDialog, DetailPanel | R2, PB-6–8 | `marina.manager`: filter "acima do trabalhado", select all of the filter, mark not billable; switch to "Por profissional" |
| R4 | **Revisão de horas (team) on the same workspace** | navigator by Professional, Aprovar pendentes + auto-advance, `P`/`X`, reasons dialog | all of R1–R3 | R3 | `lucas.coordinator`: approve Heitor's pending week with Ctrl+Enter; reject one entry with reasons |
| F1 | **`RecordPage` primitives** | fixed header, `SectionJump` (from `layout.sections`, scroll-spy, error and changed indicators, Alt+↓/↑), `SaveBar` (count, missing links, Ctrl+S, Descartar with confirm, leave guard), compact `LayoutForm` / `Field`, `span: full` per kind, summary panel slot; add "Record pages" rules to `reference-patterns.md` | — (new kit) | PB-1 | `ana.admin`: n/a, covered by F2 |
| F2 | **Matter and Client forms** | Matter (§3.3) incl. the inline "Outros revisores" table and the arrangement card; Client incl. inline e-mail and phone tables; `DataIssuesNotice` moved to the summary | RecordPage | F1 | `elisa.billingadmin`: edit a Matter's title and reviewers, save with Ctrl+S from the bottom section; clear the title and see the save bar link jump to it |
| F3 | **Billing Arrangement form** | sections as §3.3, inline tables for Payors / Coverage / Discounts / Billing stopped / Fixed fees, the live Payor % in the save bar, coverage overlap on blur, Payor details in the side panel | RecordPage, DataGrid (inline tables) | F1 | `elisa.billingadmin`: add a Payor at 10 %, see "faltam 10%", fix it, save without scrolling |
| F4 | **Professional form + lookup lists** | Professional (Periods and vacations as inline tables); Fee Types, Categories, Activity Types, Narrative Shortcuts and Rejection Reasons as inline-editable lists | RecordPage, DataGrid | F1 | `ana.admin`: add a Professional Period for January; add an Activity Type inline in the list |

**PB-n** = step n of the Pre-bill v2 plan (`docs/specs/prebill-review-ux-v2.md` §12).

**Lanes.** Three lanes can run in parallel once PB-1–4 are in:

- Timesheet: T1→T5
- Review: R1→R4
- Forms: F1→F4

The forms lane needs only PB-1, so it can start first.

---

## 5. Open points

1. **Timesheet default view.** **Planilha** becomes the default for everyone; the Week Grid and Month stay one click away, remembered per User. *Proposed default, owner to confirm.*
2. **Enter on a complete new line saves.** Shift+Enter in Descrição inserts a line break. LegalDesk 12 narratives are single-paragraph in practice. *Proposed default, owner to confirm.*
3. **Revisão por caso auto-advance** after "Marcar todos revisados" follows the Pre-bill's approved rule: on, with a preference to turn it off. *Proposed default, owner to confirm* (consistent with the approved §13 of the Pre-bill Spec).
4. **Forms are not wizards.** New records use the same one-page form with the section jump, not LegalDesk 12's Próximo/Voltar steps. *Proposed default, owner to confirm.*
