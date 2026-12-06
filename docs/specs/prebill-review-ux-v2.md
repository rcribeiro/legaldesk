# Spec: Pre-bill review, UX v2 (one workspace, LegalDesk 12 density or better)

**Status:** Approved by the product owner on 2026-12-03, with every recommendation of §13. It supersedes `docs/specs/prebill-review.md` §3.15 (Screens) and amends the definition of `edited` in its §3.1 (§8 here). Behaviour of each act (rules, refusals, recompute, Permissions, API) stays as `docs/specs/prebill-review.md` defines it; this Spec decides where each act lives on the screen and how it is reached. The platform-wide list rules of §9 are in `docs/ux/reference-patterns.md`.
**Mockup:** a self-contained HTML mockup with fictional data (persona switch for Bruno, Carla and Diego; `?` lists the shortcuts), shared with the owner on 2026-12-03. Where the mockup and this Spec differ, this Spec wins.
**Companion:** `docs/specs/ux-v2-other-screens.md` applies this design to Revisão por caso, the Timesheet and the record forms, reusing the components built here.
**Inputs:**
- the owner's test of Pre-bill 9 (90,000 lines, 2026-12-03);
- the owner's UX rules of 2026-12-03 (one scroll level, pager always visible, LegalDesk 12 density, few clicks to edit);
- LegalDesk 12's code (§1); legacy evidence is cited as `file:line` under `/mnt/e/Projetos/_trunk/LegalDesk` (ADR-0014);
- the build of `web/src/features/prebills` as of 2026-12-03.

"Spec §n" below means `docs/specs/prebill-review.md` §n.

---

## 0. What the owner found, and the answer to each

| Owner's finding | Cause in our build | v2 answer |
|---|---|---|
| Two scroll levels (the page and the grid) | The section page stacks the header, review panel, totals cards, Payors, instructions and a `h-[60vh]` grid | **One viewport-filling workspace.** The page never scrolls. Only the grid (and the navigator list) scroll inside it (§2) |
| The next-page button is at the bottom of a long page | The pager lives below the stacked content | **The pager bar is always visible** at the bottom of the grid, together with the totals row (§2.5) |
| Much less information on screen than LegalDesk 12 | 8 columns; 32 px rows; summary cards take the first screen | **14 columns at 24 px rows.** At 1366×768, 19 entries are visible with every field. The navigator shows 30 Matters with their amounts. The Pre-bill totals sit in a single header line (§3) |
| Too many clicks to change Activity Type, Productive Time or billed-as (dialogs) | `LineEditDialog` handles 6 fields | **Every editable field is edited in its cell.** A combobox opens in the cell, and Tab saves and moves on, as in a spreadsheet. Dialogs are left only for acts that need a preview or a reason (§4) |
| No advanced filtering of entries | Only a fixed set of filters | **Filter builder:** field, operator and value, joined by E/OU. Filters can be saved, and quick "Situação" chips are offered. The same filter drives "selecionar todas do filtro" and the bulk acts (§6) |
| No way to reorder entries or restore the original order | Not built | **Invoice order**, changed by drag or Alt+Shift+↑/↓, or by "use this sort as the invoice order", with **↺ Restaurar ordem original**. A column sort only changes the view and says so (§7) |
| "Restore to original" still shows the line as edited | `edited` = "any change since joining" (§3.1) | **Edited means the line differs from its original now.** The marker shows per field, and restoring clears it (§8) |
| Carla and Bruno could not find Concluir / Delegar / Passar ao próximo revisor | The actions were inside a review panel under the header, which scrolls away | **The section bar is pinned above the grid.** It shows the reviewer flow (Marina › **▶ Bruno** › Lucas), Concluir (primary, Ctrl+Enter), "Passar a Lucas ›", Delegar, Mais, and "↓ Próximo". A blue banner says "É a sua vez neste caso…". When a disabled button can't act, the bar says why in words (§5) |
| The Minhas revisões count doesn't come back after clearing a filter | `prebills-page.tsx` keeps one counts object keyed by the filter. The answer for the cleared filter carries no `counts`, so `shownCounts` stays `null` | Counts are requested whenever the count key changes, and the counts of the last 5 keys are kept, so returning to an earlier filter shows its counts at once. This is a fix in plan step 1 (§10) |
| He loved the keyboard shortcuts | — | Kept, and extended to a spreadsheet-like model: cell focus, type-to-edit, Tab, Ctrl+D fill, W/A/O, reorder, Ctrl+Enter conclude (§4.4) |

---

## 1. What LegalDesk 12 actually has (research summary)

There are two LegalDesk 12 screens:

- the **BackOffice Vue** review: `/mnt/e/Projetos/_trunk/LegalDesk/Web/Areas/BackOffice/Scripts/Vue/PreFatura/Detail.vue`
- the older **Faturamento** review: `Web/Areas/Faturamento/Views/RevisaoPreFaturas/_Timesheets.cshtml` and `Scripts/RevisaoPreFaturas/revisao.js`

The owner's users know both.

**Layout (BackOffice):** three columns.

- **Left drawer:** the Matter navigator. It is pinnable, and its state is remembered per User (`PREFAT_DRAWER_MODO`).
  - "Informações da pré-fatura" (Período, Regra, Sócio responsável, N Instruções).
  - A "Meus casos / Demais casos" radio, and a search box (at least 3 characters).
  - A "Todos os casos" card, then one card per Matter. Each card shows its revisor and tags: N Instruções, Observações, Pendente/Revisado, Caso Mãe, Confidencial.
  - The selected card expands to Timesheet / Tabelado / Fixo / Despesa hours and amounts.
- **Centre:** tabs **Timesheets | Despesas | Fixo | Pagadores | Valores**, with a Kendo grid and a Kendo pager.
- **Right bar:** "Filtros aplicados", as chips per field.

**Density, measured from the code:**

- The BackOffice timesheet row is **about 145 px per entry**: a 40 px grid row plus an always-open detail row. The detail row holds the description, clamped to 3 lines, the status tags, and a sticky totals card (Trabalhadas · Produtivas · Revisadas · Valor).
- The columns are wide (Data 150, Profissional 300, then Categoria, Caso, Escritório, Grupo Jurídico, Tipo de Atividade and Caso Principal at 220 each), so the grid scrolls sideways.
- What makes LegalDesk 12 feel information-rich is **everything about an entry being visible at once**: the whole description, every classification, the three times and the value. It is not row height.

v2 keeps "everything visible at once" and drops the 145 px:

- one 24 px row carries all 14 fields;
- the description is a single line, with the full text in the tooltip and the side panel;
- the Confortável density wraps the description to 2 lines, for those who want it.

**Inline editing in LegalDesk 12:**

- Revisadas and Produtivas use an HH:MM mask. ↑/↓ or the mouse wheel step by the time unit, and the field saves on blur.
- Data is edited in its cell.
- Tipo de atividade, the description, "cobrar como" and the value are **not** editable inline (the "Editar" menu item is a placeholder).

**The edited marker in LegalDesk 12:**

- The "Editado" tag shows when Profissional revisado ≠ trabalhado, or Revisado ≠ Trabalhado, or the entry was transferred. That is, a comparison with the original, so it clears on restore.
- Restoring goes through "Histórico de edição" (Atual vs Original cards → "Sim, restaurar").

**Filters in LegalDesk 12:**

- Saved screen configurations.
- "Filtrar pela descrição", with the match highlighted.
- A **Situação** multi-select: Acumulado, Pendente, Indevido, Cobrável/Não, Revisado/Não, Transferido/Não, Zerado/Não, W.O. Options on one field are OR'd; different fields are AND'd. The default is Cobrável + Não Transferido + Não Zerado.
- An advanced search: Profissional (several), Categoria, Caso, Escritório, Grupo Jurídico, Tipo de Atividade, Data between.
- A filter row under each column header.

**Ordering in LegalDesk 12:** multi-column sort by clicking headers. There is no manual reorder and no restore order in either screen (BackOffice docs list "reordenar" as out of scope).

**Review workflow in LegalDesk 12:**

- **Delegar** and **Enviar para o Faturamento** sit in the grid's pager row, at the bottom right. That explains why reviewers look for them at the bottom.
- After sending, a dialog asks "Revisar a próxima pré-fatura / Ir para a lista", with "Lembrar da minha decisão" (`PREFAT_ACAO_CONCLUSAO`).
- BackOffice has no per-Matter "concluir". The classic screen had `ConcluirRevisao` and `MarcarCasoRevisadoProximo`.

**Bulk actions in LegalDesk 12:**

- BackOffice Vue has selection but no bulk acts yet. Its row "⋮" menu has Editar / Copiar / Traduzir and the toggles Cobrado, Indevido, Transferido, Zerado and W.O.
- The classic screen has a real bulk menu: Todos / Nenhum / Inverter seleção, and Incluir timesheet, Revisar todos, Indevido, Zerar, Transferir caso, Marcar W.O., Acumulável? S/N, Marcar como revisado? S/N, Cobrável? S/N.

**Keyboard in LegalDesk 12:** Enter, Esc and Tab in cells only, and ↑/↓ steps a time value. There are no global shortcuts.

**Totals in LegalDesk 12:** a totals bar above the pager for the whole filtered set (Trabalhadas · Produtivas · Revisadas · Valor), per-Matter totals in the drawer card, and a "Valores" tab with the Pre-bill total and a Professionals summary.

**Conclusion.** LegalDesk 12's strengths are:

- the Matter navigator with "Meus/Demais" and "Todos os casos";
- every field of an entry visible at once;
- the Situação multi-filter;
- totals over the filtered set;
- the reviewer actions next to the pager.

Its weaknesses are:

- 145 px rows;
- sideways scrolling;
- edits limited to times and day;
- no bulk acts (BackOffice);
- no reorder;
- no keyboard model.

v2 takes the strengths and fixes each weakness.

---

## 2. Layout: one workspace, no page scroll

```
┌ app bar 36 px: LegalDesk · Faturamento › Pré-faturas › Minhas revisões › Nº 9 ············ user ┐
├ Pre-bill header ~44 px (one line, wraps at <1100 px): Pré-fatura 9 [Em revisão] Cliente · Período│
│   · Honorários · Descontos · Linhas · Horas revis. · Casos concluídos 9/30 │ tabs │ [Encaminhar] │
├──────────────┬─────────────────────────────────────────────────────────────┬────────────────────┤
│ NAVIGATOR    │ SECTION BAR (pinned): ● 0412/0001 title [Em revisão]         │ DETAIL PANEL       │
│ 264 px       │  Fluxo: Marina › ▶Bruno › Lucas   [✓ Concluir Ctrl+↵]        │ 320 px, toggle I   │
│ search       │  [Passar a Lucas ›] [Delegar…] [Mais ▾] [↓ Próximo]          │ tabs: Lançamento | │
│ Meus│A rev.│ │ banners: "É a sua vez…", Devolvida, client billing notes     │ Caso               │
│ Concl.│Todos │ TOOLBAR: search · Filtro(n) · ★ Salvos · chips · Ordem da    │ originals per field│
│ my progress  │  fatura: original [↺ Restaurar] · density · Detalhes · +Lanç. │ with ↺, narrative  │
│ Todos os     │  (replaced by the SELECTION BAR when rows are selected)      │ editor, instruct., │
│ casos        │ ┌ GRID: sticky header ───────────────────────────────────┐   │ line history;      │
│ ● code  you  │ │ virtualized rows (24 px compact)                       │   │ Caso: totals,      │
│ title        │ │ …                                                      │   │ Payors split,      │
│ lines · R$   │ ├ sticky totals row: n linhas · Δ vs original · Σ times · Σ│   │ notes, flow,       │
│ …            │ └────────────────────────────────────────────────────────┘   │ invoice text       │
│ (scrolls)    │ PAGER (always visible): Linhas 1–19 de 214 ⏮ ‹ Página 1 de 3 › ⏭ Ir para linha │
└──────────────┴─────────────────────────────────────────────────────────────┴────────────────────┘
```

**Rules:**

- The workspace is `height: 100dvh` under the app shell. It is a CSS grid with `min-height: 0` all the way down, so **only the grid body and the navigator list scroll**.
- The left app menu collapses to its icon rail on this route (remembered per User, as the shell already does).
- **Widths:**
  - The navigator is resizable (200–400 px) and collapses with `[`.
  - The panel is 320 px. It is open by default at ≥ 1500 px wide and closed below, and remembered per User.
  - With the panel open below 1500 px, the optional columns (Cat., Taxa) hide first, so the grid never scrolls sideways at 1366.
- **The current tabs become workspace views.** "Revisão" is the default; Profissionais, Pagadores, Instruções and Histórico follow the same rule (one scroll, sticky pager).
  - The old summary cards fold into the header line.
  - Sections-by-state moves into the navigator segments.
  - "Meus casos: 4 pendentes" moves into the navigator progress bar.
- **Routes:** `/prebills/:id` opens the workspace on "Todos os casos", or on the first own open section for a reviewer. `/prebills/:id/matters/:matterId` opens the workspace on that section. Both keep the URL in sync (section, filter, sort) so a link reproduces the view.

### 2.1 Navigator (left)

- **Segments with live counts:**
  - **Meus**: sections whose current reviewer is me and are not concluded;
  - **A revisar**: not concluded;
  - **Concluídos**;
  - **Todos**.
- The default is *Meus* for a reviewer, and *A revisar* for `prebills.review-edit` holders.
- **My progress:** "Suas revisões nesta pré-fatura: 3 de 7 feitas", with a bar. "Feitas" counts sections I concluded or passed on.
- **Sort:** Código, Valor, Linhas or Atenção. Search covers code, title and Client.
- **A row** has 2 lines, about 38 px:
  - the state dot, the code, and the current reviewer ("● você" in brand colour);
  - the title, then `n lin. · k ed. · ⚑ attention`, and the amount right-aligned.
- **"Todos os casos da lista"** is pinned at the top. It shows every line of the listed sections in one grid, grouped by section with header rows, which is LegalDesk 12's "Todos os casos". It is the place for Pre-bill-wide filters and bulk acts ("every Reunião over 3 h in the whole Pre-bill").
- **Keyboard:** Alt+↓ / Alt+↑ moves to the next or previous section in the navigator's order. Concluding moves to the next own section by itself (§5).

### 2.2 Section bar (pinned): reviewer actions always visible

The bar has one line at 1366 px:

- **The Matter:** state dot, code, title and state badge.
- **The reviewer flow:** past reviewers struck through; the current one highlighted (▶ Bruno); the next ones plain. Hovering a name shows the name and Category.
- **Concluir** (primary, `Ctrl+Enter`).
- **Passar a {next} ›**. When there is no next reviewer it is disabled, with the tooltip "Você é o último revisor do fluxo". It asks first (button or Ctrl+Shift+Enter), naming who gets the Matter, because the User can't take it back (Desfazer exists only for Concluir).
- **Delegar…**: to a Professional, with an optional reason, and the option "delegar também os meus outros N casos desta pré-fatura".
- **Mais ▾:**
  - Concluir com restrições…
  - Devolver a {previous}
  - Editar total do caso…
  - Acumular acima de…
  - Instrução ao faturamento…
  - Voltar o caso ao original…
  - Marcar todas como revisadas
  - Compor texto da fatura
- **↓ Próximo**, which is Alt+↓.

**When the User cannot act**, the buttons are disabled and **one line under the bar says why**: "Somente leitura: o revisor atual é Carla Souza. Você pode ver tudo; editar só quando for a sua vez."

**Concluded sections** show "✓ Concluída" and **Reabrir**.

**Banners** sit under the bar, one line each, and never scroll away:

- **"É a sua vez"**: "Você tem 7 casos para revisar nesta pré-fatura · depois: 0412/0002 (Alt+↓). Ao concluir, o próximo abre sozinho."
- **Devolvida: {instrução}**, in red.
- **The Client's and the Matter's billing notes** (`ObservacaoClienteCaso`).
- **Recalculando 40%.**
- **Valores mudaram**, with Atualizar / Manter. This one sits on the header, because it concerns the whole Pre-bill.

### 2.3 Toolbar and selection bar

**The toolbar** has:

- quick search (`/`), over narrative, Professional and Activity Type, with the matches highlighted in the narrative as LegalDesk 12 does;
- **⚲ Filtro (n)** (`F`), which opens the builder;
- **★ Filtros salvos ▾**;
- the active filter chips, joined by "e"/"ou", with "Limpar filtros";
- **Situação ▾**, LegalDesk 12's multi-select, as a quick filter that adds chips: Cobrável, Não cobrável, W.O., Acumulado, Retirado, Revisado, Não revisado, Editado, Transferido, Zerado, Com instrução, Acima do trabalhado. Options on one field are OR'd and different fields AND'd, as in LegalDesk 12;
- on the right: "Ordem da fatura: original | personalizada", **↺ Restaurar ordem original**, density, Colunas ▾, Detalhes (I), and **+ Lançamento** (pick Unbilled / new / copy).

**When rows are selected, the selection bar replaces the toolbar** (brand background). It shows:

- "12 selecionadas · 3,50 h · R$ 2.100,00";
- **"Selecionar todas as 4.812 do filtro"**;
- the acts: ✓ Revisado `R`, Não cobrável `N`, W.O.… `W`, Acumular `A`, Tipo de atividade ▾, Cobrar como ▾, Zerar, Transferir…, Voltar ao original `O`, and Mais ▾ (Data…, Produtivo = revisado, Editar total das selecionadas…, Instrução…, Retirar da pré-fatura, Copiar como novo lançamento);
- ✕ (`Esc`).

### 2.4 Detail panel (right, `I`)

**Lançamento tab:**

- Each field shows its current value, and **"era {original}" with a ↺ button per field** when it differs. The panel replaces LegalDesk 12's "Histórico de edição" modal.
- The full Narrative, in a textarea (`Ctrl+Enter` saves), and "↺ Voltar a linha ao original".
- Line instructions, with an add button.
- The line's history, paged: who changed what, from and to, on which Pre-bill.
- Approval state and Billing-Reviewed state.

**Caso tab:**

- the section totals (gross, discounts, net), the lines with their edited count, and the hours;
- the Client's and Matter's billing notes;
- the Payors split, computed on read and paged;
- the section instructions and the invoice text;
- the reviewer flow, with history;
- the discount lines.

**As built (step 6):** in the section view the panel sits to the right of the grid when the workspace (measured) leaves the grid at least 700 px beside it; then it is remembered per User in the preference `prebills.detail-panel` (`on`/`off`; unset: open at ≥ 1500 px), the navigator folds while it is open (until the User shows it with `[`), and the grid's columns give way by its measured width until they fit, never scrolling sideways: the optional columns, then Cat. and Taxa, then Trab. and Situação (the panel shows them for the focused line; a non-billable line stays struck through), then narrower text columns. Narrower than that, the panel is a modal dialog on the right (focus inside and trapped, Esc, focus back to Detalhes), opened for the visit only, so a choice made on a wide screen never covers a small one. `I` (single-key shortcuts on) and the toolbar's **Detalhes** toggle it; Esc or × close it and focus returns to Detalhes. The Lançamento tab follows the focused line and reuses the grid's save queue (the Narrative saves on Ctrl+Enter or when the box loses focus, as a grid cell does; a draft survives another User's save of the line; the ↺ works as the ● does, and the ● list stays in the grid too). The history names who changed what when they are a Professional (else their sign-in name). The Caso tab replaces the old "Totais, pagadores e instruções" region; each Payor row names its billing office (#310). Not built: the Client's and Matter's billing notes (Legal has no such field yet; it needs a Legal field and its Pre-load mapping first), and the panel on Todos os casos (no inline editing there).

### 2.5 Totals row and pager: always visible

**The totals row** is sticky at the bottom of the grid, aligned with the columns. It covers **the whole filtered set**, not the rendered rows:

- "214 linhas (de 31.512)";
- "Valor original 283.052,00 · −3.039,00", the difference against the originals;
- Σ Trab., Σ Revis., Σ Prod. and Σ Valor.

A total is never cut by its column: each total's cell spans the empty columns beside it in the totals row (a number, end-aligned, to its left, claimed first; a text to its right), so "1.000.000 lançamentos em 200 casos", 1.234.567,50 h and 987.654.321,00 fit at 1280 px in every density without widening the line columns (`totalsCells` in `grid-model.ts`; e2e `prebill-inline.spec.ts` with a summary of a million lines).

**The pager bar** sits under the grid and is always visible:

- "Linhas 1.201–1.219 de 31.512 (filtradas de …)";
- ⏮ ‹ **Página 13 de 316** › ⏭, with pages of 100, which are the keyset pages (§11);
- "Ir para a linha [#]";
- "Linha focada: #1.207";
- a `?` hint.

PgUp/PgDn move by a screen, Ctrl+Home/End go to the first and last line, and ‹ › move by keyset page. Scrolling stays continuous (virtualized). The pager is a **position indicator and a jump control**, never the only way forward.

### 2.6 Small screens

- **Tablet (760–1100 px):** the navigator collapses to a drawer button (☰ Casos), the panel is closed, and the optional columns hide.
- **Phone (< 760 px):**
  - **Each line becomes a 3-line card:** day and value, then billed-as and Revisado, then the Narrative.
  - The section bar keeps Concluir, Passar, Delegar and Mais.
  - The pager stays at the bottom. There is still **one scroll**: the card list.
  - The navigator opens full-screen from "☰ Casos".
  - Editing opens the panel as a bottom sheet (tap a card).
- The mockup shows the phone layout at 390 px.

---

## 3. Grid columns

Compact density is 24 px rows at a 12 px font. The order and default widths are below; the total is about 1,010 px plus the description, which fits 1366 with the navigator.

| # | Column (pt-BR header) | Width | Content | Edit | LegalDesk 12 |
|---|---|---|---|---|---|
| 1 | ☐ | 26 | selection | Space, Shift+↑/↓, click, Ctrl+click | ☐ |
| 2 | **#** | 52 | the invoice position, with the drag handle ⠿ | drag, Alt+Shift+↑/↓ | — (new) |
| 3 | marks | 34 | ● edited (amber) · ✓ Billing-Reviewed (green) · ✉ instruction (blue) · ⚑ attention | — | "Editado" tag, status tags |
| 4 | **Data** | 62 | dd/mm/aa | type a day ("15") or a date, or pick it in the calendar under the cell (↓ moves into it; days outside the fee period disabled, the period said); the editor floats over the cell as wide as dd/mm/aaaa; `not-in-period` refused | Data (inline) |
| 5 | **Cobrar como** | flex ≥118 | `SIGLA Nome`, plus a small "por HTR" when the billed-as differs from the Professional who worked | **combobox in the cell** (search, ↑↓, Enter, Tab) | Profissional (read-only) |
| 6 | **Cat.** | 50 | Category from the Professional Period of the month (abbreviated; full name in the tooltip) | — | Categoria |
| 7 | **Tipo de atividade** | flex ≥118 | name. Hints in the combobox: "zera o revisado", "não cobrável" | **combobox in the cell** | Tipo de Atividade (read-only) |
| 8 | **Descrição** | flex ≥170 | one line (Confortável: 2 lines). Search matches highlighted | Enter opens an inline editor; the panel holds the long form | detail row, 3 lines |
| 9 | **Trab.** | 50 | Worked Time, in decimal hours or hh:mm (User Preference, `AlterarVisualizacaoTempo`) | — | Trabalhadas |
| 10 | **Revis.** | 54 | Billable Time; ▲ in red when above worked | type: `1,5`, `1:30`, `90m`, `1h30`. Rounded **up** to the Billing Increment. ↑/↓ while editing steps by the increment (LegalDesk 12) | Revisadas |
| 11 | **Prod.** | 50 | Productive Time (when the setting is on) | same; never above worked | Produtivas |
| 12 | **Taxa** | 62 | the rate (read-only, ADR-0057 §8) | — | Valor/hora (Valores tab) |
| 13 | **Valor** | 80 | the server's value. Struck through when out of the totals | — (Edit Total for a value) | Valor |
| 14 | **Situação** | 70 | Cobrável (muted) or a badge: Não cobr., W.O., Acumulado, Retirado, Transferida | via shortcuts and the selection bar | status tags |

**Optional columns** (Colunas ▾, remembered per User):

- Caso (useful in "Todos os casos"), Escritório, Grupo jurídico, Caso principal;
- Profissional que trabalhou, Categoria de fatura;
- Aprovação, Revisão de faturamento;
- Valor original, Lançado em, Lançado por, ID.

These bring every column LegalDesk 12 shows, plus ours.

**Row states:**

- **Out of the totals:** non-billable, W.O., deferred or removed. The Descrição, Revis. and Valor cells are struck through, as BackOffice does.
- **Read-only** (not my turn, or the section is concluded): muted text. Edit keys explain why in a toast.
- **Billing-Reviewed:** the green ✓ mark. Edits are refused with "Desfazer revisão e editar" (§3.1 of the Spec).

**Densities** are a User Preference, chosen with ☰ in the toolbar:

| Density | Row | Font | Description | Rows visible at 1366×768 |
|---|---|---|---|---|
| **Compacta** (default) | 24 px | 12 px | 1 line | 19 |
| Normal | 30 px | 13 px | 1 line | 15 |
| Confortável | 44 px | 13 px | 2 lines | 10 |

LegalDesk 12 BackOffice shows 3 to 4 entries at 145 px.

### 3.1 The Profissionais view (per-Professional summary)

*Owner, 2026-12-04 eyeball test:* "In the Timekeeper tab we don't have the rate fee, only the entries and hours; I think we have more in LD12." The rate and value were there for a User with `billing.view-amounts` (a Faturista), hidden for an Advogado; LegalDesk 12 shows more, so the view now follows its detailed summary.

**What LegalDesk 12 shows** (paths under `_trunk/LegalDesk`):

- Right bar of the review, per Matter, title "Profissionais" (`Web/Areas/Faturamento/Views/RevisaoPreFaturas/_RightbarRevisao.cshtml:896-927`): "Prof." (initials; a click filters the timesheets), "VL / H", "Tempo" (revised), "Valor", and a footer "Honorários:" with the currency and the sum. Rows from OData `PreFaturaProfissionalViews` ordered by `ProfissionalSigla, ValorHora` (`Scripts/RevisaoPreFaturas/revisao.js:4064-4072`).
- Modal "Resumo dos Profissionais" (`Views/RevisaoPreFaturas/Modal/_ResumoProfissionaisModal.cshtml`; columns in `Scripts/RevisaoPreFaturas/Modal/resumo.profissionais.modal.js:147-153`), tab Categoria, grouped by "Categoria" with a "Total:" footer per group: "Profissional" (`Sigla - Nome`), "Valor/Hora (moeda)", "Tempo Revisado" (Σ), "Total Revisado (moeda)" (Σ), "Tempo Trabalhado" (Σ), "Total Trabalhado (moeda)" (Σ); "Tempo Produtivo" and "Total Produtivo" only with the preference `EXIBIR_TEMPO_PRODUTIVO_PREFAT` (`:170-173`). Two more tabs group by Office and legal group when `ALOCACAO_GRUPO_JUR` is H or T (`:231-364`). Opening it is the action `VisualizarResumoProfissionais` (`modal.controllers.js:1036, 1048`).
- Storage `FAT_PREFATURA_PROFISSIONAL`, one row per Pre-bill, Matter, Professional and rate (unique index `fat_prefatura_prof_UK2`, `Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql:11912`): a Professional with two rates has two rows; amounts in the rate table's currency (`:11893`, no conversion). Filled by `PD_PREFATURA_RESPROF_SSJR` (`Instalação LegalDesk 05 - Sync com Sisjuri.sql:22537-22634`): `tempo` = Σ revised time, `valor_total` = Σ the entries' values, `tempo_trabalhado` = Σ worked time, `valor_total_trabalhado` = Σ worked time / 60 × `valor_hora` (`:22542-22543`); tabled items (`id_lanctab <> 0`) left out.
- No discount, write-off or share column in either place; no grand total in the modal (group footers only).
- SISJURI v11 (`BCSFaturamento/Frames/OperacaoPreFaturaAltProfissionalFA.dfm:256-320`, query `DMs/OperacaoPreFaturaDM.dfm:1302-1338`): per Matter, Professional and rate, revised time only ("UT Rev.", "Hora Rev."), "Valor Hora", "Valor Total (Hon.)" in the table currency and "Valor Total (Pré-Fat)" in the Pre-bill's. Context only (the Spec follows LegalDesk 12).

**What we show** (`GET /api/prebills/{id}/professionals`, web `features/prebills/professionals-tab.tsx`), across the whole Pre-bill (LegalDesk 12's right bar is per Matter; our section's own totals live in the panel):

| Column (pt-BR) | Content | LegalDesk 12 |
|---|---|---|
| Categoria | the line's Category (frozen with its valuation), its name; "Sem categoria" when none | Categoria (group) |
| Profissional | billed-as, `initials · name` | Profissional |
| Valor-hora | the line's rate, in the rate's currency (amounts only) | Valor/Hora |
| Lanç. | billable lines | — |
| Trabalhado | Σ the lines' Worked Time | Tempo Trabalhado |
| Total trabalhado | rate × Worked Time / 60 of the lines valued at their rate, × the frozen exchange rate, rounded once per row and exchange rate (amounts only) | Total Trabalhado |
| Revisado | Σ Billable Time | Tempo Revisado |
| Total revisado | Σ the lines' values × exchange rate, rounded once per row and exchange rate, as before (amounts only) | Total Revisado |
| % do valor / % das horas | the row's share of the total billed value (amounts) or of the Billable Time (without), two decimals | — (enhancement) |
| **Total** row | every row of the Pre-bill, sent with each page | group "Total:" footers; right bar "Honorários:" |

- **Rows:** one per Category, Professional and rate with amounts; one per Category and Professional without (neither a row nor the cursor tells a rate). Sorted by Category name (none last), Professional name, rate descending. A Professional who changed Category or rate in the period has a row for each, as in LegalDesk 12.
- **Which lines:** billable time lines (Time and Time in a Fixed Fee) with a billed-as Professional. Non-billable lines are out, as they are out of the totals. A fixed fee's consumed time counts its hours and adds 0,00 to both values (its line is 0,00; LegalDesk 12 leaves tabled items out entirely).
- **Frozen values:** Category and rate are the line's (set at generation or by the line's last edit through the valuation), never the Professional's or the Rate Table's today. Worked Time is copied onto the line when it joins the Pre-bill (`prebill_line.worked_minutes`, through the Item Stage); a review never changes an entry's Worked Time. Existing lines are backfilled from their entries by the migration.
- **Stored, like LegalDesk 12:** `prebill_professional_total`, one row per section, billed-as Professional, Category, rate and exchange rate (LegalDesk 12 keeps `FAT_PREFATURA_PROFISSIONAL` per Pre-bill, Matter, Professional and rate for the same reason): lines, Billable Time, Worked Time, the Worked Time of Time lines (priced), and the exact Σ of the values. Written from the lines in one `INSERT … SELECT … GROUP BY` at generation; changed by difference by every review edit in the edit's own save, under the section's lock, as `prebill_group` is (per section, so two edits of different sections never write the same row); compared with the lines by the nightly layer check and rebuilt under every section's lock when they differ. *Why not on `prebill_group`:* the groups keep neither Category nor Worked Time, and the Category is not a function of the group key (a valuation made before a Professional Period changed keeps the old Category at the same rate and month), so adding it to the key could split a rounding group; the money function stays untouched.
- **How it reconciles with the Pre-bill's fees.** Σ *Total revisado* is not the fees total: the view counts time lines only, so instalments of a fixed fee, Minimum and Excess adjustment lines, cap lines and discounts are outside it (they show in the section totals); and it rounds once per row (Professional, Category, rate, exchange rate), while the fees round per rounding group (Matter, month, Minimum Period, invoice Category…). With an exchange rate other than 1, or the Tenant's raw valuation rounding, the two can differ by cents. Both are in the guide.
- **Worked vs billed by a cent.** With the default valuation rounding each line's value is rounded to the cent (`ValuationEngine`, rate × minutes / 60), and *Total revisado* is Σ of those; *Total trabalhado* is rate × Σ Worked Time / 60, rounded once per row. Three 10-minute lines at 350,00 give 174,99 billed and 175,00 worked with the same time. LegalDesk 12 does the same (`Sync com Sisjuri.sql:22541-22543`: `sum(a.valor)` against `Σ tempo / 60 × valor_hora`). In the guide.
- **Not shown, and why:** discounts and write-offs are per section and per Pre-bill, not per Professional (LegalDesk 12 has none here either); spreading them would invent a rule. Productive Time is not on the line yet: it follows when the grid's filtered totals (step 8) store it. The per-Office and legal-group tabs follow Work Groups.
- **Permission:** rate, both values and the value share only with `billing.view-amounts`; without it the view says so in one line ("Seu perfil não permite ver valores…") and shows the share of hours.
- **Export:** *Exportar profissionais* (`prebill-professionals`, `prebills.view`): the same rows and order; money columns empty without `billing.view-amounts`.
- **Next:** a row opens the grid filtered by that Professional (LegalDesk 12's click on "Prof.") once the grid's Professional filter (step 8) lands; Edit Total per Professional (`EditarTotalProfissionais`) stays in the Edit Total step.

---

## 4. Inline editing of every editable field

### 4.1 The model

The grid works like a spreadsheet. **A focused cell** (a 2 px outline) lives inside **a focused row** (a 1 px brand outline).

- **Enter** or **F2** edits the cell. On Tipo de atividade and Cobrar como it opens the combobox.
- **Typing a digit** on Revis., Prod. or Data starts editing with that digit (type-to-edit). Letters are never type-to-edit, so single-letter shortcuts stay safe.
- **Double-click** edits the cell.
- **Tab** / **Shift+Tab** save and move to the next or previous editable cell (Data → Cobrar como → Tipo de atividade → Descrição → Revis. → Prod. → next row). Enter saves and moves down one row (Shift+Enter: up). Esc cancels.
- **The combobox** filters by accent-insensitive "contains" and by code prefix. It shows the current option with ✓ and hints such as "zera o revisado", "não cobrável", and the Category and rate for billed-as. ↑↓ and Enter choose; Tab chooses and moves on.
  - The options come from one cached load per Pre-bill: active Activity Types, and the Professionals allowed as billed-as. They are kept in a `BoundedCache` on the server and in memory in the browser.
  - **Built (step 4):** `GET /api/prebills/{id}/edit-choices` answers the active Activity Types (name, "zera o revisado") and the active Professionals (initials, name, and their Category in the month the Pre-bill's fees end). The browser shows the Category as the billed-as hint; the rate is not shown in the list (it depends on the Matter's rate terms) and appears on the line once saved. A choice that became inactive meanwhile is refused by the edit, in the cell.
- **Ctrl+D (fill)** copies the focused cell's value to every selected row: Revis., Prod., Data, Activity Type, billed-as or Narrative. Above 20 rows it opens the **preview** first (§5.3).

### 4.2 Saving

**Each committed cell is one review request** (`POST /api/prebills/{id}/review`, one line, `Idempotency-Key`).

- **Optimistic display:** the cell shows the typed value in italics with a small spinner. The server's answer replaces it with the recomputed line (value, Category, rate) and the section's and Pre-bill's new totals.
- The confirmation toast says what changed and the money impact, and offers **Desfazer**: "Tempo revisado salvo · caso 0412/0001: R$ 280.997,00 → R$ 280.191,00 [Desfazer]".
- **Refusals** are rolled back in the cell with the reason, using the Spec's codes in words:
  - `productive-above-worked`: "produtivo acima do trabalhado (2,00 h)";
  - `billed-as-own-time`;
  - `activity-zeroes-time`;
  - `not-in-period`;
  - `missing-rate`: "Sem taxa para a categoria de X neste caso".
- **Requests queue per line**, so fast Tab-typing never reorders writes. A commit while the previous one is in flight is sent after it, with the new `entryVersion`.
- **`justification-required`** (`timeExpense.justifyBillableCuts`): a cut opens a one-line justification input under the cell instead of a dialog. Enter saves both.

### 4.3 What stays a dialog, and why

Only acts that need **a preview of the money impact, a reason, or a target**:

| Act | Why it stays a dialog |
|---|---|
| W.O. | needs a reason, and previews the amount |
| Editar total | target value, and a preview of the spread and the residue |
| Acumular acima de | a preview of the lines kept, split and deferred |
| Transferir | the target Matter, and whether the lines stay on this Pre-bill |
| Concluir com restrições | the restriction text |
| Delegar | the person and a reason |
| Any bulk act over more than 20 lines | the preview |

Every dialog is keyboard-complete: Enter applies, Esc cancels.

### 4.4 Keyboard map

Single-letter keys are active only while the grid has focus (never in inputs). This satisfies WCAG 2.1.4. The Help panel also offers "Atalhos de uma tecla: ligados/desligados" as a User Preference. Every shortcut is also a button.

| Group | Keys | Action | New in v2? |
|---|---|---|---|
| Navigate | ↑ ↓ | row | — |
| | ← → | cell | new |
| | Home / End | first / last cell of the row | new |
| | PgUp / PgDn | a screen | new |
| | Ctrl+Home / Ctrl+End | first / last line | new |
| | Alt+↓ / Alt+↑ | next / previous section (navigator order) | — |
| | `/` | search | new |
| | `F` | filter builder | new |
| | `[` | navigator on/off | new |
| | `I` | detail panel | new |
| | `?` | shortcuts | — |
| Edit | Enter / F2 / double-click | edit the cell (combobox on Activity Type and billed-as) | extended |
| | 0–9 | type-to-edit times and day | new |
| | Tab / Shift+Tab | save and move to the next / previous field | new |
| | Enter / Shift+Enter (in the editor) | save and move down / up | new |
| | Esc | cancel | — |
| | ↑/↓ inside a time editor | step by the Billing Increment (LegalDesk 12) | new |
| | Ctrl+D | fill the selected rows from the focused cell | new |
| Select | Space | toggle the row | — |
| | Shift+↑/↓, Shift+click | extend | — |
| | Ctrl+click | add | new |
| | Ctrl+A | all in the filter (server-side "all matching") | new |
| | Esc | clear | — |
| Act | `R` | Billing-Reviewed / undo | — |
| | `N` | non-billable / billable | — |
| | `W` | write-off (reason dialog) | Spec'd, now built |
| | `A` | defer / undo | Spec'd, now built |
| | `O` | back to original (the line, or the selection) | new |
| | `Delete` | Zerar (Billable Time 0), with a toast and Desfazer | new |
| | Alt+Shift+↑/↓ | move the row(s) in the invoice order | new |
| | Ctrl+Z | undo the last act (also section acts: conclude, restore order) | Spec'd, now built |
| Review | Ctrl+Enter | Concluir, and open my next section | new |
| | Ctrl+Shift+Enter | Passar ao próximo revisor | new |

---

## 5. Reviewer flow: Minhas revisões straight to the work

1. **From the Pre-bills list, Minhas revisões tab**, opening a Pre-bill lands in the workspace with the navigator on **Meus**, the **first own not-concluded section** open, and focus in the grid.
   - The list row also offers "Revisar meus N casos ›", a deep link to the same place. N is the row's `mineOpen` (the User's open sections, one grouped count over the page's ≤ 100 Pre-bills, on this tab only); the link hides when N is 0, and "Ir para a próxima pré-fatura com revisões minhas" skips those rows.
   - Rows on this tab are sorted by "my pending sections, oldest Pre-bill first".
2. **The banner "É a sua vez"** names how many sections are left and which comes next.
3. **Concluir** (or Passar / Devolver / Delegar) confirms with a toast ("Caso 0412/0005 concluído. Abrindo 0412/0008.", with Desfazer) and **opens my next section by itself**.
   - When none is left: "Você terminou suas revisões nesta pré-fatura", with the actions "Ir para a próxima pré-fatura com revisões minhas" and "Voltar a Minhas revisões".
   - LegalDesk 12's "O que gostaria de fazer agora?" dialog becomes this banner, with no modal. The choice can be remembered (`PREFAT_ACAO_CONCLUSAO` equivalent, a User Preference).
4. **Progress** shows in the navigator ("3 de 7 feitas") and in the list tab count. The count refreshes on return (§0 fix).
5. **Read-only visitors** see the same workspace with the reason line, and can still filter, select and export.
6. **The Faturista** (`prebills.review-edit`) lands on "A revisar". **Encaminhar** is in the header and stays disabled with "faltam N casos" until the roll-up. Holders of `review-edit` can forward early, after a confirmation that names the open sections (Spec §3.3).

### 5.3 Preview and undo (every bulk act)

**Any act over more than 20 lines**, or any W.O., Acumular, Transferir, Editar total or Voltar ao original over several lines, opens a **preview**:

- the line count and the number of sections;
- Valor antes → depois and the difference;
- the sections touched (the first 4, then "e mais N");
- the lines that will be refused, with their reasons;
- the reason input, when required.

The preview is the server's `?preview=true` (Spec §3.8.6). Applying it shows a toast with Desfazer. **Filter-wide acts** above 500 lines run in the background, with progress in the section bar (Spec §3.9).

---

## 6. Advanced filter of entries

**The builder** (`F`, or ⚲ Filtro) is a dialog of rows: **[Onde / E / OU] [field] [operator] [value] [✕]**, then "+ Condição" and "★ Salvar como…". One level of E/OU is enough for review; nested groups are left out for now, since nobody asked for them and they hurt clarity.

| Field | Type | Operators |
|---|---|---|
| Data | date | entre, =, antes de, depois de, dia da semana é |
| Cobrar como, Profissional que trabalhou, Categoria, Tipo de atividade, Escritório, Grupo jurídico, Caso (Todos os casos) | enum (multi) | é um de, não é um de |
| Descrição | text | contém, não contém, começa com, está vazia |
| Tempo trabalhado / revisado / produtivo (h), Valor (R$) | number | >, ≥, <, ≤, =, ≠, entre |
| Situação | enum (multi) | é um de, não é um de |
| Editada (any field, or a given field), Marcada como revisada, Revisado acima do trabalhado, Com instrução, Transferida, Valores mudaram, Aprovação (pendente / aprovado / reprovado) | bool or enum | é |

**Behaviour:**

- **Saved filters** are per User (User Preferences), usable in any Pre-bill. Tenant Admins can publish shared ones later, which is P2. Three built-ins ship:
  - "Revisado acima do trabalhado";
  - "Não revisados" (needs the Time Entry's review flag: step 8b2);
  - "Editadas".
- **The URL keeps the filter.** Chips show each condition and remove it one by one.
- **The scope is the open section, or "Todos os casos"** (every listed section). The navigator's segment also scopes "Todos os casos" (for example *Meus* → all my sections' lines).
- **The filter drives every number on the screen:** the totals row, the pager count, "selecionar todas do filtro", and the bulk acts by filter (Spec §3.9). What you see is what the act touches.
- **Server side:** one grammar `filter=[{f,op,v}]` with `join=and|or`, validated against a whitelist of line fields, and the same grammar as the platform's "Filtro avançado" for lists (`docs/ux/list-parity.md`). No SQL comes from the client.


### Other grids (owner decision 2026-12-04)

The Matters navigator, the **Profissionais** (Timekeeper) tab and the Payors view on the **Caso** tab can also be sorted by column and filtered. No existing feature is lost. It ships in step 8 (§12).

- **Sort:** click a column header to sort by it; click again to reverse, and a third time to clear. **Shift+click** on a second header adds it as a second sort column, as LegalDesk 12's multi-column sort does. The headers show the order (arrow and number).
- **Filter:** the same filter bar with chips as the entries' grid (above), with these fields:

| Grid | Fields |
|---|---|
| Navigator (Casos) | Cliente, Sócio responsável, Revisor, Estado da seção, Editada, Valor (faixa) |
| Profissionais | Profissional, Categoria, Taxa, Cobrar como, Horas (faixa), Valor (faixa) |
| Payors (aba Caso) | Pagador, Parcela (%), Escritório de cobrança |
| Pagadores (aba) | Pagador, Parcela (%), Desconto próprio, Escritório de cobrança; with amounts Bruto, Descontos, Líquido (step 8c) |
| Instruções (aba) | Nível, Tipo, Texto (contains), Escrita por; sorted by Data, Tipo, Nível or Escrita por (step 8c) |
| Histórico (aba) | Evento, Por; sorted by Data e hora, Evento or Por (step 8c) |

**Rules:**

- Sorting and filtering run on the server over the whole Pre-bill, never only over the rendered page.
- They are view only. They never change the invoice order (§7) or the stored totals.
- A filter on the navigator narrows "Todos os casos da lista" and drives its bulk acts, as the entries' filters do (the list shown is the list the act touches).
- On the Profissionais tab, a row click filters the entries to that Professional (with the entries' filter, step 8b).
- As built (step 8a): a Profissionais row is a billed-as Professional (§3.1), so *Profissional* and *Cobrar como* are one field there; *Horas* is the Billable Time. The Payors' *Escritório de cobrança* filters but does not sort (§11). The navigator's filter narrows Todos os casos › Lançamentos (its grouped lines); the Casos view keeps its own state and reviewer filters for its bulk acts until the filter-wide acts of step 8b. On a large Pre-bill the filter's Cliente and Sócio responsável choices are those of the sections read so far.
- The state (sort and filter) lives in the URL.
- Keyboard and accessibility follow §9.

---

## 7. Reorder and the invoice order

There are two separate concepts, and the screen always says which one is in force:

1. **The invoice order** (*Ordem da fatura*): the order in which lines print on the Pre-bill PDF, the Draft Invoice and the Invoice. It is the original order (day, then item, the `line_ordinal`) until a reviewer changes it.
   - The toolbar shows "Ordem da fatura: **original** | **personalizada**".
   - The # column shows the invoice position.
2. **The view sort:** clicking a column header sorts the screen only.
   - Shift+click adds a key; a third click removes it.
   - A banner says so: "Ordenado por Valor só na tela. A fatura segue a ordem original. [Usar esta ordem na fatura] [Tirar ordenação]".

**Ways to reorder:**

- **Drag** the ⠿ handle. A selection drags together. A blue line shows the drop point. The grid auto-scrolls near its edges.
- **Alt+Shift+↑/↓** moves the focused row, or the selection, one step.
- **"Mover para…"** (row menu): to the top, to the bottom, or after line #N.
- **"Usar esta ordem na fatura"**: apply the current view sort (for example by Professional, then day) as the invoice order. It runs in one act, in the background above 500 lines.
- **↺ Restaurar ordem original**: one act, with undo.

**Rules:**

- Reordering is a review edit. It needs the section's edit right and sets the section to *Em revisão*.
- Reordering is disabled while a view sort is active, with the reason "tire a ordenação por coluna".
- Reordering is allowed under a filter. The moved lines land before the target line in the full order.
- A line added later goes to the end.
- A transferred line goes to the end of its target section.

---

## 8. The edited marker

**Definition** (amends Spec §3.1 `edited`): **a line is edited when, now, any of its fields differs from the line's originals**:

- Billable Time, Productive Time, billable / state, billed-as, day, Activity Type, Narrative;
- or the line was transferred into this section.

**Restoring every field to its original clears the marker.** Setting a field back by hand to its original value also clears it, as in LegalDesk 12, where the tag is a comparison.

**Visual:**

- **Row:** a 3 px amber bar on the left edge, and an amber ● in the marks column.
- **Cell:** an amber tint and a corner triangle on each changed cell. The tooltip says "Original: 2,50 h".
- **Valor:** the cell is tinted whenever the value differs from the original value, including revaluations that follow an edit.
- **Panel:** "era …" with a per-field ↺.
- **Navigator:** the edited count per section ("47 ed.").
- **Totals row:** "Valor original X · −Δ".

**Server:**

- The line DTO carries `changedFields` (a bitmask computed by comparing the line with its originals; the Narrative compares with the original from history only when the narrative-changed flag is set) instead of a sticky `edited`.
- `prebill_line.edited` stays a stored flag for filtering, but it is **recomputed in every edit transaction** as `changedFields != 0 || transferred`.
- `prebill_matter.edited_lines` (a new counter) is maintained in the same transaction and feeds the navigator.
- "Voltar ao original" sets the fields back and therefore clears both.

**As built (step 5):**

- `prebill_line.changed_fields` stores the bitmask (Billable Time 1, Productive Time 2, billable 4, billed-as 8, day 16, Activity Type 32, Narrative 64); the line DTO sends it as `changedFields`, plus 128 when, with amounts, the value differs from the original value. The DTO also carries every original of an edited line (`originalBillable`, `originalBilledAs`, `originalDay`, `originalActivityTypeId`, `originalProductiveMinutes`) for the "Original: …" hints. `changedFields` and these originals are left out of the JSON on a line that isn't edited, so a 100-line page stays inside its 80 KB response budget (it would grow by ~17 KB of zeros and nulls otherwise).
- Times compare as they bill: a Billable or Productive Time typed equal to the Worked Time it followed is the original. The Narrative compares by its SHA-256 (`original_narrative_hash`, copied at the first edit with the other originals), so no history is read in an edit; the original text is still never copied.
- The originals are copied at the first edit and kept (they never change); the old *Voltar ao original* dropped them.
- Per-field ↺: `restore-original` takes `fields` (`billableMinutes`, `productiveMinutes`, `billable`, `billedAsProfessionalId`, `workedOn`, `activityTypeId`, `narrative`), each still by its own Permission; a field not asked for is left alone and not reported as kept.
- Until the detail panel (step 6), the ● in the marks column opens the list of changes ("Data — era 05/10/26", one ↺ per field, and "Voltar o lançamento inteiro ao original", `O`); the panel will reuse it.
- **Migration (`PrebillLineChangedFields`, both databases):** the new columns are added with a constant default (metadata only on PostgreSQL 11+ and Oracle 12c+). Only lines marked edited are compared again, in keyset batches of 10,000 by id (one pass over `prebill_line`'s primary key; the batches bound each statement's work and memory, but the migration is one transaction, so the lines it changes stay locked until it commits, before the Tenant is served): their stored originals against the Time Entry, and the Narrative and Productive Time bits from the entry's Pre-bill history (conservative: a text typed back by hand stays marked until *Voltar ao original*); a line only marked reviewed, or typed back, is no longer edited. Then each section's `edited_lines` in one grouped statement. A line whose originals predate the hash keeps its Narrative and Productive Time bits until every field is back, which starts its comparison.
- **Navigator:** "k ed." per section and the sort **Mais editados**. The **Atenção** sort and the ⚑ count are not built yet: they need "Billable above Worked" stored per line, which both generation paths (the draft and the set-based `INSERT … SELECT`) would have to write; they come with step 8's Situação filter *Acima do trabalhado*, which needs the same fact.

---

## 9. Platform rule set for list and data pages

Owner decision, 2026-12-03. These rules are recorded for every screen in `docs/ux/reference-patterns.md` ("One scroll level" and "Dense data pages"); the list below is the source they were taken from:

1. **One scroll level.**
   - A data page fills the viewport under the app shell (`100dvh`, `min-height: 0` chain).
   - The page itself never scrolls; only the list or grid body (and side lists such as a navigator) scroll.
   - Page header, filter bar, column header, totals row and pager are outside the scroll, or sticky.
   - A form page may scroll as a whole, but **never** contain a scrolling list inside a scrolling page.
2. **The pager is always visible.** "Linhas a–b de N", ⏮ ‹ Página x de y › ⏭, "por página", and "Ir para" where the order allows a seek. Sticky at the bottom of the list, never after content.
3. **Totals over the filtered set** (money lists): a sticky totals row aligned with the columns, computed by the server for the whole filter, not for the rendered page.
4. **Dense by default.**
   - Work lists use compact rows (24–28 px, 12–13 px font).
   - Normal and Confortável are a User Preference, per list kind.
   - Numbers are right-aligned and tabular.
   - A long text is one line with the full text in the tooltip or the side panel.
   - Before declaring a page done, compare its visible information at 1366×768 with LegalDesk 12's equivalent screen: equal or better.
5. **Edit in place.**
   - Frequent fields are edited in the cell: text, number, date, combobox.
   - Tab saves and moves on; Esc cancels.
   - Dialogs are only for acts that need a preview, a reason or a target.
   - Every save confirms visibly with the impact, and offers Desfazer where the act is reversible.
6. **Keyboard.**
   - ↑↓ rows, Enter edit, Space select, Shift extends, Ctrl+A all in the filter, `/` search, `F` filter, `?` help.
   - Single-letter keys are active only with list focus, and can be turned off.
   - Every shortcut is also a button.
7. **Selection:**
   - The selection bar replaces the toolbar, with count and totals.
   - "Selecionar todas as N do filtro" acts by filter on the server.
8. **Detail beside, not instead.** Opening a row's details uses a side panel (or a bottom sheet on a phone) that keeps the list's place, focus and selection. A separate page is used only for a record that is itself a workspace.
9. **Tab counts are independent of transient UI state.** Status-tab counts are recomputed when the filter key changes and restored when a filter is cleared. A count is never left blank after a state change.
10. **View sort ≠ stored order.** Where a list has a meaningful stored order (an invoice, a list of instalments), header sorting says it is view-only, and changing the stored order is an explicit act with a "Restaurar ordem original".
11. **Phones:** columns become cards (2–3 lines). There is still one scroll, and the pager stays sticky at the bottom.
12. **The edited marker is a comparison with the original**, never "was ever touched". Restoring clears it.

**Apply to** (audit and fix in plan step 11):

- Clientes, Casos, Profissionais;
- Lançamentos de horas / Timesheet, Revisão por caso;
- Pré-faturas list, Lotes, Arranjos;
- Pendências (Data Issues);
- Relatório de migração.

---

## 10. Every LegalDesk 12 pré-fatura action mapped to v2

The behaviour of each act is Spec §3.4.1. This table says **where it lives in v2** and how it is reached.

| LegalDesk 12 (screen › control) | v2: where and how |
|---|---|
| BKO row ⋮ › Editar | the cell itself (inline), and the panel |
| BKO row ⋮ › Copiar; classic `CopiarLancamento` | selection bar › Mais › Copiar como novo lançamento |
| BKO row ⋮ › Traduzir; `TraduzirLancamento` | left out on purpose (Spec §3.4.1); edit the Narrative inline |
| BKO ⋮ Cobrado S/N; classic "Cobrável? S/N"; `MarcarTimesheetNaoCobravel` | `N` toggle, or selection bar › Não cobrável |
| BKO ⋮ Indevido; classic "Indevido" | Não cobrável with a reason (setting `billing.reasonForNonBillable`) |
| BKO ⋮ Transferido; classic "Transferir caso"; `TranferirTimesheet` | selection bar › Transferir… (target picker shows whether lines stay, at what amount) |
| BKO ⋮ Zerado S/N; classic "Zerar"; `ZerarLancamento` | `Delete`, or type `0` in Revis., or selection bar › Zerar. Undo restores the previous value |
| BKO ⋮ W.O.; classic "Marcar W.O."; `WoTimesheetEmLote` | `W` (reason dialog with preview), or the selection bar; filter-wide via "selecionar todas do filtro" |
| classic "Acumulável? S/N"; `MarcarTimesheetAcumulado` | `A` toggle, or the selection bar (with "adiar até") |
| `TotalPreFaturaCasoAcumular` / `…Acumular` | section bar › Mais › Acumular acima de…; Pre-bill header › Mais › Acumular acima de… |
| classic "Marcar como revisado? S/N", "Revisar todos os timesheets"; `MarcarRevisado` | `R` on the selection; section › Mais › Marcar todas como revisadas; Ctrl+A then `R` |
| `MarcarCasoRevisadoProximo` / `Anterior` | Ctrl+Enter (Concluir and next) / Alt+↓ / Alt+↑ |
| classic "Incluir timesheet"; BKO "Novos lançamentos"; drawer ⋮ "Adicionar timesheet" | toolbar **+ Lançamento** (pick Unbilled / new / copy) |
| classic selection "Todos / Nenhum / Inverter" | Ctrl+A / Esc / selection bar › Mais › Inverter seleção |
| BKO pager **Delegar** (modal with list of my pending Matters) | section bar **Delegar…**, with "também os meus outros N casos"; Pre-bill › Casos view bulk delegate |
| BKO pager **Enviar para o Faturamento**; `ConcluirRevisao` | section bar **Concluir** (per section) and header **Encaminhar** (whole Pre-bill, Spec §3.3) |
| "O que gostaria de fazer agora?" after sending | auto-open of my next section, and the "terminou" banner (§5) |
| `DelegarProximoRevisor` / `DelegarRevisorAnterior` | section bar **Passar a {nome} ›** / Mais › Devolver a {nome} |
| `Assumir` | section bar › Mais › Assumir (`prebills.delegate`) |
| BKO "Histórico de edição" › Salvar (restaurar) | panel ↺ per field, "Voltar a linha ao original", `O` |
| `VoltarValorOriginalCaso` / `…PreFatura` | section › Mais › Voltar o caso ao original… / header › Mais |
| `EditarTotalCaso` / `…PreFatura` / `…Profissionais` | section › Mais › Editar total…; selection › Mais › Editar total das selecionadas; Profissionais view row |
| drawer ⋮ Observação do Cliente/Caso; `ObservacaoClienteCaso` | banner under the section bar, and the panel's Caso tab |
| drawer ⋮ Compor redação / Replicar redação; `ComporRedacao*`, `ReplicarRedacao*` | panel › Caso › Texto da fatura (Compor / Replicar para os casos) |
| N Instruções tags and modal (all scopes) | ✉ mark in the row, the panel (line / Caso), the header tab Instruções (Pre-bill / Payor); selection › Mais › Instrução… |
| `FraseServico` | panel › Caso › Texto da fatura (kind service phrase) |
| Pagador tab; `Pagador` | header tab Pagadores (read-only shares) and panel › Caso › Pagadores |
| Valores tab, `VisualizarResumoProfissionais` | header KPIs, and the Profissionais view (§3.1: Category, rate, worked and revised time and values, share, totals; a row opening the grid filtered by that Professional follows step 8) |
| `Acompanhamento` | Histórico view, and the line history in the panel |
| `ResumoPosicaoFinanceiraCaso` | panel › Caso link (with Receivables) |
| `Report` / Gerar relatório; Recuperar documento | header › Mais › Imprimir pré-fatura (worker PDF); Recuperar documento in the same menu |
| `AlterarVisualizacaoTempo` | Help/Preferences: hh:mm or decimal (User Preference) |
| list ⋮ (Cancelar, Gerar, Acumular valores…) | header › Mais (Cancelar, Cancelar e gerar de novo, Solicitar ajuste, Recolher), per Spec §3.3 |
| Tabs Despesas / Fixo / Tabelado | a view switch above the grid: **Horas · Parcelas · Despesas · Tabelados**, each with its own counts. Same grid, same rules; Despesas and Tabelados arrive with their Specs (§3.12) |

---

## 11. Volumes and performance

The volumes are those of `docs/specs/prebill-review.md` §4: up to about 1,000,000 lines and 500 sections (Matters) in one Pre-bill, hundreds of Payors. Everything below stays inside that Spec's budgets. Additions are marked **new**.

**Grid:**

- `@tanstack/react-virtual` (already a dependency) renders about 40 to 60 rows in the DOM at any density.
- Keyset pages of 100 lines (≤ 80 KB each); at most 5 pages are kept and the farthest are dropped.
- **The pager's "Página x de y" is the keyset page:**
  - in the default or invoice order, a jump seeks by position (`(prebill_id, matter_position, position) > (…)`, one index seek at any depth; never OFFSET, ADR-0048);
  - in a view sort, ‹ › fetch the neighbouring keyset page, and a far jump fetches forward with a visible "carregando";
  - "Ir para a linha #N" seeks by position in the invoice order.
- **The navigator** reads a Pre-bill's sections in a **new compact projection**: code, title, state, current reviewer id, lines, value, attention, edited lines. That is about 190 B per section before the names (≈ 250 B with them, measured), ≤ 100 KB a page of 400, one query over `(prebill_id, position)`, plus names through the directories. It is refreshed incrementally: every edit answer already returns the touched sections' totals and states (Spec §3.8.2), and the navigator patches those rows; a section act patches its row from the act's answer and reads the list again only on a large Pre-bill or when a reviewer it doesn't name yet appears.
  - **Endpoint (new):** `GET /api/prebills/{id}/sections/nav[?after=&segment=&q=]`, keyset pages of at most 400 sections by position (never OFFSET, ADR-0048). Nothing caps the sections of a Pre-bill (`prebill-emission.md` allows larger ones, e.g. mass litigation), so:
    - **Up to 400 sections** (almost every Pre-bill) the first page is the whole list (`next` null): the segments' counts, "my progress", the sort and the search run in the browser over it.
    - **Above 400**, the first page carries `next` (the last position) and `counts` (all, Meus, A revisar, Concluídos, my done / my total) for the whole Pre-bill, computed in one streamed pass that keeps only the page (constant server memory, the same query count as a small Pre-bill). The segments are then answered by the server (`segment=mine|open|done`, predicates on the same index), the list grows a page at a time when the User scrolls to its end ("Carregar mais casos"), and it keeps the Pre-bill's order (the sort is disabled, with the reason). The browser holds only the pages shown.
    - **Search on a large Pre-bill** (`q`) reads the Matters' names 400 sections at a time and stops after 5,000 sections read or 400 matches, answering with `next` to go on: ≤ 15 queries a request, never the whole Pre-bill at once.
  - Budget: `[QueryBudget("GET /api/prebills/{id}/sections/nav")]` of 8, the same for every page of a 1,200-section Pre-bill as for 300 sections (`PrebillReadScaleTests`), on PostgreSQL and Oracle; the search path is outside the budget and bounded as above. Server memory per request ≤ 100 KB; no cache (it changes with every review act).
- **Totals over a filter (new endpoint `GET …/lines/summary?filter=`):**
  - With no filter (built in step 3): `GET …/lines/summary?positions=1,2,…` (≤ 500 positions; none: every section). The sums (lines in the totals, Billable Time, gross fees) come from the stored section totals, one query over `(prebill_id, position)`; each section's number of line rows (non-billable lines included, which the stored totals leave out, and which the grouped view needs to place its header rows) comes from one index-only count grouped by section over `(prebill_id, matter_position, line_ordinal)`, ≈ 50–150 ms for 1,000,000 lines. Budget: `[QueryBudget("GET /api/prebills/{id}/lines/summary")]` of 3 (the Pre-bill's visibility check, the totals, the counts), whatever the size. Worked and Productive Time and the original value are not stored per section, so the no-filter totals row shows Σ Revis. and Σ Valor only; the filtered aggregate of step 8 adds the other sums.
  - With a filter on one section (step 8): one aggregate over the section's range with the predicates (≤ 100,000 rows, ≈ 50–100 ms).
  - With a filter over "Todos os casos" (≤ 1,000,000 rows): ≈ 0.5–1.5 s. It runs asynchronously: the totals row shows "calculando…", and the answer is cached in a `BoundedCache` keyed by Tenant, Pre-bill, filter hash and `content_version`. A statement timeout of 5 s leads to "totais indisponíveis para este filtro; refine". Budget: a new `[QueryBudget("prebill-lines-summary")]` of 2 queries.
- **Line numbers and unfiltered paging (built in step 3):** a section's line ordinals run 1..n with no gap, so the grid reads page p of a section as one seek (`at = p × 100`) and "Ir para a linha" N lands exactly on line N. A respread that removes arrangement lines renumbers the section's later lines in the same transaction, under the section lock it already holds: two set-based statements over those lines only (negative first, so the unique index never sees one number twice), on both databases. The `PrebillLineOrdinalsDense` migration renumbers the sections older respreads left with holes (only those). Todos os casos › Lançamentos reads neighbouring small sections together: one keyset page across sections from a section's first line (`GET …/lines?fromPosition=p&pageSize=≤200`, the same index range), so a screen of one-line Matters is one request, not one per Matter. It groups at most the list's first 400 Matters (one navigator page) and says so above the grid when the list holds more.
- **Filtered paging over "Todos os casos":** keyset over `(matter_position, position)` with predicates. A very selective filter may scan far before filling a page. Pages are therefore capped by rows scanned (a "procurando… 300.000 linhas verificadas" indicator plus a 5 s timeout per page). Above 10,000 matches, the selection bar's filter-wide act goes to the background job (Spec §3.9).

**Profissionais view (§3.1, new 2026-12-04):**

- `GET /api/prebills/{id}/professionals?after&pageSize` is one `GROUP BY (billed_as_id, category_id, rate, rate_currency, factor)` over the Pre-bill's stored `prebill_professional_total` rows by `(prebill_id, matter_position)` *new* (≤ ≈ 25,000 at the target, the same size as `prebill_group`, < 30 ms; never the lines, so the 1.3 s of `prebill-review.md` §11 does not come back), then the Professionals' names (one call) and the Categories (one query, ≤ a few hundred rows). The result is at most a few thousand rows (Professionals × Categories × rates), kept in memory to sort and page by an opaque cursor (Professional, Category, place among their rows), 25–100 a page; the totals are computed from those rows and sent with each page. No cache: every review edit changes it.
- Budget: `[QueryBudget("GET /api/prebills/{id}/professionals")]` rises from 3 to 4 (the Categories' names), the same for every page and size (`PrebillReadScaleTests`). A page of 50 rows with the totals is ≤ 25 KB (was 15 KB: Category, Worked Time, both values and the share).
- Writes: generation adds one `INSERT … SELECT … GROUP BY` over the unit's own lines (no line in memory; ≈ 1 s on a 1,000,000-line unit, against minutes for the unit): the Pre-bill emission budget goes 38 → 39 on PostgreSQL and 34 → 35 on Oracle. A review edit that changes what a line counts (minutes, value, billable, billed-as) adds one read of its sections' rows (≤ a few hundred) and saves their changes in the edit's existing save: `POST /api/prebills/{id}/review` 42 → 43 and the "Pre-bill edit, one line" work 17 → 18 on PostgreSQL; on Oracle the review is 44 for one line and for 200 lines (43 → 44, measured in CI) and the edit work measures 17 there. On PostgreSQL the 200-line review still fits its 42. The nightly layer check adds one aggregate of the lines per Pre-bill (it already streams them for the groups) and rebuilds the rows under the section locks only when they drift.
- Storage: `prebill_professional_total` (both migrations), `prebill_line.worked_minutes int null`, and `item_stage.worked_minutes` (the PostgreSQL temporary table's DDL; an Oracle migration adds the column to the global temporary table); generation writes Worked Time in the same `INSERT … SELECT`. The migration backfills Worked Time from `time_entry.duration_minutes` and then every Pre-bill's totals: two statements over every Pre-bill line once (no production Pre-bills yet; PostgreSQL rewrites the ≈ 1,000,000 time lines of the volume demo once).
- Export: the same rows, in memory (≤ a few thousand), written by the export runner. Who may export is who may read the Pre-bill (the endpoints' visibility: `prebills.view` or a review Permission, or a Section Reviewer of one of its sections); a batch's lines need a Permission that sees every Pre-bill.
- Browser: one page of ≤ 100 rows (≈ 25 KB).

**Sort and filter of the other grids (owner decision 2026-12-04; step 8a):**

The three grids use the platform's list grammar (`docs/ux/list-parity.md`): `sort=field,-field` (at most 3 keys) and repeated `f=field:operator:value`, checked against a whitelist (`ListFields`), never SQL from the client. Each grid keeps its own pair in the address: `nsort`/`nf` (navigator), `psort`/`pf` (Profissionais), `ysort`/`yf` (Payors).

- **Navigator (≤ ~300–3,000 sections per Pre-bill):**
  - Up to 400 sections the list is whole in the browser (the first answer), and the sort and the filter run there over it, as the segments and the search already do (§2.1): no request.
  - Above 400 the server answers, `GET …/sections/nav?segment=&q=&sort=&f=&cursor=`. The column conditions (state, reviewer, edited, lines, value) are predicates on `prebill_matter`, inside the Pre-bill's `(prebill_id, position)` range; the page is a keyset page (`ListCriteria.PageQuery`, keys then `position`, never OFFSET, ADR-0048) of ≤ 400 sections. **No index per sort column:** the database sorts at most one Pre-bill's sections (≤ a few thousand rows, read through the existing `(prebill_id, position)` index; a top-N sort of 3,000 rows is ≈ 1–3 ms), while an index on `state`, `reviewer`, `fees_net` or `edited_lines` would add up to four index writes to every review edit, which updates the section row (`POST …/review`, a hot path). Measured in `PrebillReadScaleTests` (1,200 sections).
  - *Measured at 20,000 sections (owner's question 2026-12-05, `The_navigator_sorts_and_filters_20000_sections_without_an_index_per_column`):* five states, eight reviewers and scattered line counts and amounts; each sort both ways (state, lines, net, edited lines), its first page and a page 10,000 sections deep by the cursor, 20 runs each, end to end in-process (HTTP, access, the page query, the Matter directory, JSON). PostgreSQL, development machine: median 24–31 ms, p95 26–35 ms for every sort and depth; the reviewer filter sorted by amount, median 20 ms, p95 22 ms. Every page stays within the navigator's budget of 8 commands. CI (#328, shared runners): PostgreSQL median 13–27 ms, p95 11–74 ms; Oracle 19c p95 10–21 ms. The test asserts p95 < 150 ms on both databases in CI. No composite index is needed: the deep page costs what the first does, since the database sorts the Pre-bill's range either way. Were a sort to pass the bound, the minimal fix is an index `(prebill_id, <column>, position)` for that sort alone, at one more index write on every `POST …/review` that changes that column of the section row (state on conclude/return, lines and net on recompute).
  - Cliente and Sócio responsável are not columns of `prebill_matter`: they are matched through the Matter directory (`MatterSummary` carries the Client and, new, the Responsible Partner, from the same query), 400 sections at a time, as the search already does: the request stops at 400 matches or 5,000 sections read and answers with the cursor to go on (outside the page budget, bounded like the search: at most 2 commands per 400 sections read, so at the cap of 13 chunks at most 8 + 26 = 34; `PrebillReadScaleTests` measures one chunk against three, checks the cost is linear and multiplies it out to the cap).
  - On a large Pre-bill the sort keys are the columns (Caso = Pre-bill order, state, lines, edited lines, value); Revisor and Cliente sort only a whole list (≤ 400), since a name order needs every name. The header says why when it is disabled.
  - *Owner decision 2026-12-05 (option B), built in step 8b2:* generation copies the Client's name, the Matter's code and name and the Responsible Attorney (id and name) onto `prebill_matter` as a snapshot, so the server sorts and filters by them above 400 sections too (Cliente, Caso by name, Sócio responsável, and Revisor by the reviewer's name kept the same way); the name sorts are then enabled on large Pre-bills. Same transaction rules as the Time Entry facts copied onto the line: written in the generation's transaction and, where a review act changes one (a reviewer change), in that act's own transaction. These copies, like the Time Entry facts, are a read-only mirror for sorting and filtering only: review edits keep writing to the Time Entry (prebill-review.md O1) and refresh the mirror in the same transaction; nothing reads a copy as the source of truth. The volumes (≈ 200 B a section, ≤ 20,000 sections a Pre-bill) and the refresh of a Client or Matter renamed while a Pre-bill is open are written in 8b2's Spec section before its code.
  - Budget: `GET /api/prebills/{id}/sections/nav` stays at 8 with a sort and a filter (the Responsible Partners are named in the same Professionals call as the reviewers). Each row adds its Client and Responsible Partner ids (≈ 90 B, left out when unknown), and the answer names each Client once (`clients`), so a page of 400 real sections grows from ≈ 100 KB to ≈ 135 KB uncompressed (the response is Brotli-compressed, ≈ 4× smaller); the synthetic 1,200-section test stays within its 100 KB.
- **Profissionais:** sort and filter in memory over the bounded rows already read from `prebill_professional_total` (≤ a few thousand), before the cursor pages them. The cursor names the last row by its Professional, Category and which of their rows it is in this order (a sort can part a Professional's rows, one per rate; no rate in the cursor, since Users without amounts must not learn it), plus the sort it was written for: a cursor from another sort is refused (400 `invalid-cursor`), and one that names no row of the filtered list too. A filter change starts at the first page in the browser (a new address). The totals row sums the rows the filter keeps; with no filter it is the whole Pre-bill's, as before. No extra query; the budget stays at 4. The CSV export takes the same `sort` and `f`.
- **Payors (Caso tab):** sort and filter in memory over the Pre-bill's `prebill_payor_total` rows (bounded: hundreds of Payors), which the request already reads to split the section. With a sort or a filter it names every Payor (the same one names query, over all of them instead of the page, chunked by 500 in the directory) and reads the section's discount and stored-split rows without an IN list of Payors (a page's ≤ 50 keep theirs), so no list passes Oracle's 1,000 values. Escritório de cobrança filters but does not sort, since its names live in the Reference Lists (one more query). The budget of `GET …/matters/{matterId}/payors` stays at 5.
- Browser: no new state beyond the URL; the navigator's whole list (≤ 400 rows) is the one already held. A sort or filter the server refuses (400: a link from another version, a field the User may not use, a cursor of another sort) shows the list's "this link has a filter or sort the list doesn't accept" with **Limpar filtros**, which drops that grid's pair; never an endless skeleton or a false "nothing matches".
- No OFFSET anywhere (ADR-0048); nothing here loads the lines.

**Sort and filter of the Pagadores, Instruções and Histórico tabs (owner eyeball 2026-12-05; step 8c):**

The owner found these three tabs without sort or filter; step 8 covers every grid. Same grammar, chips and URL state as the other grids: `gsort`/`gf` (Pagadores), `isort`/`if` (Instruções), `hsort`/`hf` (Histórico). Instructions and history are lists, not tables, so their sort is a row of sort buttons above the list ("Ordenar: …"), as on the Caso tab's Payors.

- **Pagadores (≤ 500 Payors per Pre-bill, prebill-review §8):** `GET …/payors` keeps its plain read (by position, or net with `dir`, keyset). Any other sort, or an `f`, reads every `prebill_payor_total` row of the Pre-bill and names them (the one Persons query, over ≤ 500 ids), then filters, sorts and pages in memory, 50 a page; the cursor holds the sort it was written for and the last Payor shown (a cursor of another sort: 400), and the page goes on after that Payor's place in the sorted order of every Payor, so a Payor that no longer meets the filter (a review edit changed its net) doesn't end the list. The answer's `rows` is how many Payors the filter keeps (the pager's total). Escritório de cobrança filters but doesn't sort (its names are the Reference Lists'); Bruto, Descontos and Líquido only with `billing.view-amounts` (without it, those fields are not on the list: 400). Budget unchanged: 3 (2 queries, 3 when there is no Payor). Memory: ≤ 500 rows ≈ 150 KB per request.
- **Instruções (≤ 5,000 per Pre-bill):** `GET …/instructions?sort=&f=`: predicates on `prebill_instruction` inside the Pre-bill's rows (its `prebill_id` index), keyset in any order (`ListCriteria.PageAsync`, the id as tiebreaker), 50 a page; only filtered, oldest first as the plain read. Texto filters (contains) but doesn't sort; Data sorts but doesn't filter (the list grammar has no conditions on instants). Budget unchanged: 4.
- **Histórico (one event per act: a few thousand per Pre-bill):** `GET …/history?sort=&f=`: predicates on `prebill_event` in its `(prebill_id, at, id)` range, keyset in any order, 50 a page; only filtered, newest first as the plain read. Budget unchanged: 2 (1 query; 2 when the first page is empty and the Pre-bill must be told from a missing one).
- The Histórico filter offers every event kind the server writes (`PREBILL_EVENT_KINDS`, in `PrebillEventKind` order), with the names the history rows use. *Encaminhada* is one kind for both destinations, so the row adds the destination from the event's `after` state ("Encaminhada para minuta" or "Encaminhada para faturar").
- Tests: `Every_read_of_a_large_Pre_bill_is_one_bounded_page` (300 Payors: a sort over two pages with no Payor twice, a filter and its `rows`, amounts refused without the permission; the history oldest first over two pages and by kind; all within the budgets), `Instructions_and_texts_at_every_level_with_their_rules_events_and_paging` (kind order over two pages, kind, level and writer filters, the text not sortable, a bad cursor refused), and `e2e/prebill-tabs-filters.spec.ts`.

**Advanced filter of entries (§6; step 8b, volumes written 2026-12-05 before any code):**

Rows per Tenant: `prebill_line` holds every line of every open Pre-bill, about 1–3 million now and 10–20 million in 5 years (Pre-bills are kept after issue). One Pre-bill: ≤ 1,000,000 lines, ≤ 500 sections usually (more in mass litigation), ≤ 100,000 lines in one section. Every request below is inside one Pre-bill, so the tables' total size only matters through the `(prebill_id, …)` indexes.

- **Where each field lives (the decision this step needs).** The §6 fields split in two:
  - **On `prebill_line` already** (Billing's own rows, filterable in SQL in the same index range): Data (`day`), Cobrar como (`billed_as_id`), Categoria (`category_id`), Caso (`matter_position`), Tempo revisado (`minutes`), Tempo trabalhado (`worked_minutes`), Valor (`value × factor`), Situação (`state`), Editada and Editada no campo (`edited`; `changedFields:in|notIn:day,narrative…`, one condition over the `changed_fields` bit mask whatever the E/OU, `in` = edited in any of the fields, `notIn` = in none: `(changed_fields & mask) <> 0` / `= 0`), Revisado acima do trabalhado (`minutes > worked_minutes`), Com instrução (`EXISTS` over Billing's `prebill_instruction` by `line_id`, indexed per Pre-bill). Transferida comes with the transfer act (prebill-review plan step 9).
  - **On the Time Entry only** (Time & Expense owns it; Billing reads it through `IPrebillItems.TextsAsync`, ≤ 500 ids a call): Profissional que trabalhou (`professional_id`), Tipo de atividade (`activity_type_id`), Tempo produtivo, Marcada como revisada (`billing_review_status`), Aprovação (`approval_status`), Escritório and Grupo jurídico (from the Professional Period), Descrição (`narrative_search`). Valores mudaram per line needs the line's current valuation (the Pre-bill keeps only the total difference, `PrebillValuesChanged`); it goes with these, as a `revalued` flag set by the same revaluation batch that already looks up the lines by source.
  - Modules own their tables and talk only through Contracts (ADR-0007, ADR-0031), so Billing must not join `time_entry` in SQL. **Recommended:** copy the small entry facts the filter needs onto the line, as the line already copies `billed_as_id`, `minutes` and `worked_minutes`: `worked_by_id`, `activity_type_id`, `productive_minutes`, `review_flag`, `approval` (≈ 40 B a line, ≈ 40 MB per million lines with their index entries). They are set at generation from the unit's read (no query more) and rewritten by every review edit in the transaction that already updates the line (`changed_fields`, `edited`), so no extra statement; a change made to the entry outside the Pre-bill is impossible while it is on one (`OnPreBill` locks it), except Time Approval, which publishes its change through a Contract callback Billing registers (one UPDATE by `source_id`, indexed). Escritório and Grupo jurídico come from the Professional Period of the line's month (`worked_by_id` + `day`) through `IProfessionalDirectory` as a set of Professional ids per value (≤ 2,000 billed-as Professionals; an `IN` over the line's own column, chunked by 500).
  - **Descrição is not copied** (narratives average ≈ 300 B; a copy would double the largest column). It runs only **inside one section** (≤ 100,000 lines): Billing reads the section's lines that pass the other conditions in keyset chunks of 1,000, asks Time & Expense which of those entries' `narrative_search` contains the text (one indexed `IN` of ≤ 1,000 ids by primary key per chunk), and keeps the matches. Over Todos os casos it is offered only with a section chosen, and says why.
  - Alternative, not recommended: a read-only SQL view of `time_entry` in Billing's queries. It is faster to build and needs no copy, but it breaks ADR-0007 and needs a superseding ADR; asked of the coordinator before code.
  - *Decided 2026-12-05 (coordinator):* the recommended copy, written at generation and in each review edit's transaction, Time Approval through a Contract callback; no ADR change. Anything else that could change those facts while a line is on a Pre-bill is covered by the callback too (checked in 8b2). Built in step 8b2; 8b1 filters only the fields `prebill_line` already holds.
- **Grammar:** the platform's (`sort=`, repeated `f=field:op:value`, `ListFields<PrebillLine>` whitelist; `join=or` adds the single E/OU level §6 allows). Both databases: every predicate is a column comparison or a bit test the portable layer already maps (`changed_fields & n <> 0` as `BITAND` on Oracle, like other flags).
- **Indexes:** none new for the filter. Every query is inside one Pre-bill's `(prebill_id, matter_position, line_ordinal)` range (one section: ≤ 100,000 rows; Todos os casos: ≤ 1,000,000), read in index order and filtered row by row; a new index per field would add a write to each of the ≤ 1,000,000 lines at generation and to every review edit for a gain only on very selective filters. The new fact columns are written with the line and get no index. Measured in `PrebillReadScaleTests` (100,000-line section, 50,000 lines over 50 sections).
- **Filtered paging (lines endpoints):** one section at a time, keyset over `(matter_position, line_ordinal)` with the predicates, 100 a page, never OFFSET (ADR-0048). A page reads at most its section (≤ 100,000 lines, the same range the unfiltered page uses), so no scan cap beyond that is needed; Todos os casos reads section by section, and a section the filtered summary counts no match in is not read at all. Under a filter or a view sort a page is read only after the one before it, by its cursor (the grid has no place to seek to). So that no jump walks hundreds of requests, "Ir para a linha" reaches at most 5 pages past the furthest one read in that section, and "Última página" is disabled with that reason until it is within reach; ›, scrolling and the first page always work. "Página x de y" stays, from the summary's count of matches. Budget: `GET /api/prebills/{id}/lines` stays at 4 with a filter (the predicates go into the same query). *As built (8b1):* no 300,000-line window and no `scanned` field; Descrição's chunks come with 8b2.
- **View sort (column sort of the entries):** inside one section only, by up to three columns (`ListFields.MaxSortKeys`; the grid sets one, Shift+click adds) with `line_ordinal` last, keyset on the sort keys (≤ 100,000 rows sorted by the database without an index, ≈ 50–150 ms a page measured). Todos os casos keeps the invoice order inside each section (the grouped view); the header says why.
- **Filtered summary (totals row, pager count):** `GET …/lines/summary?f=…` returns, as built in 8b1, the count of matching lines (rows), and of the billable ones their count, Σ Revis. and Σ Valor, plus each section's matching rows. Σ Trab. and Σ original value are not returned in 8b1 (the totals row shows neither), and Σ Prod. comes with 8b2's productive time. Under a filter the totals row is labelled "Total do filtro", and its tooltip says the sum is rounded once and can differ by cents from the case total.
  - One section: one aggregate over the range with the predicates, synchronous (≤ 100,000 rows, ≈ 50–100 ms).
  - Todos os casos: the same aggregate over ≤ 1,000,000 rows (≈ 0.5–1.5 s), grouped by section (the pager and the grouped layout need each section's count), synchronous with a **5 s timeout** (the statement is cancelled, both providers sending the database a cancel; the command timeout in whole seconds is a backstop); the totals row shows "calculando…" meanwhile and, after a timeout, says to refine the filter (`unavailable: true` in the answer, not an error). The result is kept in a `BoundedCache` (`billing.prebill-lines-summary`, 1 MB, ≈ 200 B + 24 B a section an entry, 10 min) keyed `{schema}:{prebill}:{hash of the sections' content and amounts versions, the join, amounts, the conditions}`. *As built (8b1), the version question settled:* every act that changes a line already bumps its section's `content_version` (line edits) or `amounts_version` (respread) in its own transaction, so the key hashes those of the sections asked for (read in the same request) and no `lines_version` column is added; an edit invalidates at once on every instance. Concurrent misses share one load, which runs on its own Tenant scope and connection, so a caller that gives up (the grid remounts on each filter change) only stops its own wait and never disposes the context others share; the caller's cancellation is never reported as a timeout. A filter's last answer, "unavailable" included, is kept 30 s under a second key, so a filter that timed out is not run again by every remount; an "unavailable" answer is never kept as totals.
  - Σ Valor under a filter is the matching lines' `value × factor` summed and rounded once to cents (`Money.Round`); the section's stored gross rounds by rounding group, so a filter that keeps every line can differ from it by cents. The guides say so.
  - Budget: `[QueryBudget("GET /api/prebills/{id}/lines/summary (filtered)")]` of 3 (visibility, the sections' versions, the aggregate); a cache hit is 2.
- **Saved filters:** one User Preference each, `prebills.line-filter.1` … `.20` (`/api/me/preferences`; a preference holds ≤ 2,000 characters and a User ≤ 200): ≤ 20 filters × ≤ 2 KB (≤ 40 KB), read with the other preferences; the built-ins are constants in the web code, not stored.
- **Profissionais row → entries:** a link to the Lançamentos view with `f=billedAs:in:<id>` (and the category), no new query.
- **Casos view follows the navigator filter:** its list is the navigator's filtered rows (already in the browser up to 400 sections; above, the server pages of §11 "Other grids"); its bulk acts take the checked or all listed sections (≤ 400, the acts' existing limit), no new endpoint.
- **Browser:** unchanged bounds: ≤ 5 line pages (≈ 400 KB), the conditions in the URL (≤ 2 KB), the saved filters (≤ 40 KB).
- **Server memory per request:** one page (≤ 100 lines) or one aggregate row; Descrição chunks of 1,000 ids (16 KB) at a time.
- **Tests (as built, 8b1):** `PrebillReadScaleTests.Filtered_lines_and_their_totals_stay_inside_the_sections_ranges` on both databases (6,000 lines over 300 sections): every field kind, E and OU, a sorted keyset walk, refusals (400 for an unknown field, a bad join or a cursor of another sort; 422 `filter-needs-section` for a filter without a section, which the web never sends, so its "this link has a filter… Limpar filtros" keys on 400 only), sorted walks with ties (value, state, edited) in pages of 3, a walk over a filter nothing meets, "Editado no campo" as one condition, the 5 s timeout path (`PrebillLineFilterOptions.Timeout` lowered on a test host of its own), the cap of 20 conditions counting "Editado no campo" and its 30 s "unavailable", the summary over every section and one, its cache hit and its invalidation after a line edit, budgets; and `PrebillReviewEditsApiTests.Filtered_totals_follow_review_edits_and_instructions`: a real review edit and a real instruction change the cached totals at once, and "Editado no campo" `in`/`notIn` under E and OU. The 100,000-line section measurement comes with 8b2. Planned: a 100,000-line section filtered by every field kind (counts asserted against an in-memory evaluation of the same conditions), the scan cap and cursor walk on a filter that matches nothing, the summary's cache hit and invalidation after an edit, the timeout path (a test hook lowers it), budgets; `ListCoverageTests`-style test that every §6 field is in `ListFields<PrebillLine>` and the web builder.

**The Time Entry's facts and the names on the Pre-bill (step 8b2; volumes written 2026-12-05 before any code):**

Decided 2026-12-05: the Time Entry facts copied onto the line (coordinator, decision 1) and the names copied onto the section (owner, option B). This design was approved by the coordinator on 2026-12-05, including no Time Approval callback (with the architecture rule and the mirror-parity test) and Legal's new `matter-changed` outbox event. Both copies are a **read-only mirror for sorting and filtering**. Nothing reads them as the source of truth: the lines page, the panel, the PDF and the issue keep reading the Time Entry and the directories. Review edits keep writing to the Time Entry (prebill-review.md O1) and refresh the mirror in the same transaction.

- **Line facts (`prebill_line`, new columns, both migrations):**
  - Columns: `worked_by_id uuid`, `activity_type_id uuid`, `productive_minutes int` (the Productive Time in effect: the stored one, or the Worked Time).
  - Approval and Billing Review need no column (as built, 8b2a): the line already keeps them in `review_state` (`Approved/Pending`), written at generation and by every review act. The filter reads it with `LIKE 'Approved/%'` and `LIKE '%/Reviewed'`.
  - Size: ≈ 36 B a line, ≈ 36 MB per million lines. No index: every filter stays inside the Pre-bill's `(prebill_id, matter_position, line_ordinal)` range, as in 8b1.
  - **Generation** writes them in the same insert, no query more:
    - The set-based emission (`StagedLines`) reads them from the Item Stage, which gets two columns, `activity_type_id` and `productive_minutes` (PostgreSQL's temporary table is created with them; Oracle's global temporary table gets them by a Time & Expense migration).
    - The item-by-item path reads them from the `PrebillTimeItem` page it already reads, which gets `ActivityTypeId` and `ProductiveMinutes` from the same query.
  - **Review edits** (`PrebillEntryEdits`, `POST …/review`): the act already saves the line's `minutes`, `changed_fields` and `edited` in its transaction. The facts it changes (activity type, productive time, billing review) go into the same UPDATE, so no extra statement and the budgets stay 42 / 43.
  - **Billing Review by section** (`IPrebillItems` marking a section's entries Reviewed, `PrebillItems.cs` "mark reviewed") runs under the section's lock. Billing then turns `…/Pending` into `…/Reviewed` in `review_state` on the same lines (time, not Rejected) with one UPDATE by `(prebill_id, matter_position)` in that transaction. Before 8b2a the lines kept "Pending" after a Conclude; only the filter reads it. The Conclude budget goes from 22 to 23 for this UPDATE.
  - **Who else can change these facts while an entry is on a Pre-bill (corrected after the #331 review):**
    - `TimeEntry.Locked` is true while `OnPreBill`. The domain's edits (`Update`, the Billing Review) refuse a locked entry unless the call comes through the Pre-bill (`viaPrebill: true`, `…OnPrebill`), and only `PrebillEntryEdits` says so.
    - Time Approval: the domain's `Approve`, `Reject` and `Undo` don't check `Locked` themselves. `TimeApprovalService`, the only caller, refuses a locked entry ("billed, written off, reviewed or on a pre-bill: its approval can't change", `entry-locked`). So approval is frozen while the line exists, and the Time Approval callback the decision allowed for is not needed.
    - **The Pre-load** (`TimeEntriesPreload`, ADR-0017: it runs again until the Cutover) rewrites an existing entry from the legacy row through `ApplyLegacy` / `ApplyLegacyApproval`: worker, Activity Type, Productive Time, approval, Billing Review and `OnPreBill` itself. Before #335, a re-run on a Tenant that already had platform Pre-bills could change an entry on one, so its line would drift and the entry would unlock. #335 makes a re-run leave an entry alone when it is on a platform Pre-bill or billed by a platform Invoice, and report it as a divergence with legacy ids only. Until it merges, the mirror can be wrong only after a Pre-load re-run on such a Tenant, and no Tenant is live.
    - Otherwise the only writers are Billing's own review acts above.
    - A Person merge moves Professionals to another Person but keeps the Professional ids the lines hold.
    - `ArchitectureTests` has a rule (`PrebillLineMirrorBoundaryTests`):
      - only `PrebillEntryEdits` may call the Time Entry's Pre-bill edits (`viaPrebill: true`, `SetDayOnPrebill`, `SetActivityTypeOnPrebill`);
      - only `PrebillItems` may update those facts set-based;
      - only `TimeApprovalService` may call the approval acts, and only `TimeEntriesPreload` may call `ApplyLegacyApproval`.
    - A test changes each fact through every path and compares the mirror with the entry.
  - **No backfill** (coordinator, 2026-12-05): no Tenant is live and Pre-bills are generated monthly.
    - `prebill.line_facts` (bool, false on existing rows by the migration's default) is set at generation. The Pre-bill's read returns it as `lineFacts`.
    - On a Pre-bill without it, the builder doesn't offer the new fields and says why: generated before they existed; "Cancelar e gerar de novo" brings them. The API refuses a filter or sort on them with 422 `line-facts-missing`, with no round trip of its own (#331 review):
      - the filtered summary reads the flag in the query that reads the sections' versions;
      - a lines page keeps only lines of a Pre-bill with `line_facts` (an `EXISTS` in the page's own query) and asks for the flag only when that page comes back empty.
    - On the screen, the built-in and saved filters that use these fields are disabled with the same reason, and a pasted link that uses them shows it instead of the grid.
    - No Pre-load or Cutover path creates Pre-bills: the Pre-bill Parity Run (`PrebillParityPreload`) only compares SISJURI's open pre-bills with the money function and stores its results. So generation is the only writer of lines, and the only one that must write the facts.
- **New filter fields** (8b2a):
  - Profissional que trabalhou (`workedBy`), Tipo de atividade (`activityType`), Tempo produtivo (`productiveMinutes`, sortable): each a column of the line.
    - Their choices are what the lines may hold, not only what an edit may pick: every Activity Type, inactive ones named "(inativo)", and every Professional, those who have left too, searched on the server (`/api/professionals?search=`, the chosen ones named by `?ids=`).
    - A line that isn't time (an instalment, a fixed fee, an adjustment) has no Productive Time and counts as 0 minutes, as it already does for Tempo revisado and Tempo trabalhado. So "Tempo produtivo menor que 1 h" also lists those lines; combine it with Aprovação or Marcado como revisado to keep only time.
  - Marcado como revisado (`billingReviewed:eq:true|false`): one condition over `review_state`, true when it ends `/Reviewed`. **Only time lines match either value** (#331 review): a line that isn't time has no review state, so "Não revisados" lists only what someone can still mark reviewed.
  - Aprovação: `approval:in|notIn:Pending,Approved,Rejected`, one condition over `review_state` like `changedFields` (only time lines match). It counts toward the 20 conditions. Its pt-BR label is "Aprovação" with Pendente / Aprovado / Recusado; on this screen the glossary's "Revisão" would read as the Pre-bill review (`docs/terminology.md`).
  - Escritório and Grupo jurídico: the Professional Period of the line's month, resolved to the set of Professional ids per value through `IProfessionalDirectory` (≤ 2,000 Professionals) and matched against `worked_by_id`, with an `IN` chunked by 500.
  - Built-in "Não revisados": `billingReviewed:eq:false`.
- **Descrição** (8b2b): only inside one section (≤ 100,000 lines), never copied.
  - Billing reads the section's lines that pass the other conditions in keyset chunks of 1,000. It asks Time & Expense which of those entries' `narrative_search` contains the text (`IPrebillItems.NarrativeMatchesAsync`: one primary-key `IN` of ≤ 1,000 ids, by 500 on Oracle) and keeps the matches until the page is full.
  - Cost: 2 queries per 1,000 lines read, at most 200 for a 100,000-line section, outside the page budget. The request answers by its 5 s budget with the rows found and the cursor to go on. Measured in `PrebillReadScaleTests` (100,000-line section).
  - Its summary is not cached: the count is "x+ encontrados" until the walk ends.
- **Escritório and Grupo jurídico** come with 8b2b, as does the real "Última página" under a filter: read backwards from the end, the page count from the filtered summary's rows.
- *As built (8b2b):*
  - **Descrição** is `narrative:contains|notContains|empty|notEmpty[:text]` (the list grammar's long-text operators; the text ≤ 200 characters, compared through its search key, so case and accents don't matter). Only time lines match any of them: a line that isn't time has no Narrative, as with Aprovação. `notContains` keeps an entry with no Narrative. It joins the other conditions only by E: with OU and another condition the API answers 400 `narrative-needs-and` (a line could match by its Narrative alone, so every line would be walked), and the bar says so before the request.
  - Lines: `IPrebillItems.NarrativeMatchesAsync(ids ≤ 1,000, test)` is one statement on both databases: the primary key against two bound lists of exactly 500 ids (`first.Contains(id) || second.Contains(id)`, padded with the empty id), so no list passes Oracle's 1,000 and every chunk of every walk runs the same SQL text (no EF compilation or Oracle hard parse per chunk; the first build inlined the ids as literals and Oracle read only about 16,000 lines a second, 80,000 in 5 s, in CI on 2026-12-06), then the test on the rows found. `PrebillReadScaleTests` logs the commands and requests of the 100,000-line walk on each database. Billing reads a chunk of 1,000 lines (ids and entries only, ≈ 32 KB) in the view's order (the invoice order by `line_ordinal`, or the view sort's keyset with `CursorAfter` for each row it stops at), asks, keeps the matches in order until the page is full, and goes on while the section does. At its budget (`PrebillLineFilterOptions.NarrativeBudget`, 5 s) it answers what it found with `partial: true` and `next`, the cursor after the last line it read; the grid asks again with `after=next` and `pageSize` = what the page still lacks, and appends. Then one query reads the page's lines by id (≤ 200). Cost: 2 queries a chunk plus the page, outside the lines budget, at most ≈ 200 for a 100,000-line section.
  - Totals: `lines/summary?positions=<one>&f=narrative:…` walks the section the same way in the invoice order, summing the matches; never cached (a Narrative edit bumps no version Billing holds). It answers by the same budget with what it counted and `walk: { after }`; `walk.after` goes on (`&after=`), null when it read the whole section; the counts are the part's (the screen adds whole numbers), and `value` is the whole walk's so far: the cursor carries the exact, unrounded sum of the parts before (opaque, beside the section and the last line read), and the server rounds the total once with `Money.Round`, as the cached path does, so the browser never adds money (`PrebillReadScaleTests` checks 100 parts of 400.005 give 40,000.50). Over several sections it answers 422 `narrative-needs-section`; Todos os casos doesn't offer the field and says why.
  - While the walk goes on, the totals row says "x+ encontrados", the pager "de x+", and the list's layout grows as parts arrive; "Nenhum lançamento atende" waits for the walk's end. "Última página" and jumps past the pages read stay forward-only under Descrição, even after the count ends: the server refuses `last=` with Descrição (a backward walk would need its own partial continuation), and the disabled reason says to move on with ›, scroll or "Ir para a linha" (5 pages past those read).
  - **Escritório and Grupo jurídico** are `office:in|notIn:<ids>` and `practiceGroup:in|notIn:<ids>` (≤ 100 ids each), facts fields (`line_facts` Pre-bills only). `IProfessionalDirectory.PeriodSpansAsync` reads every Professional's Periods in one query (≤ 2,000 Professionals × a few Periods, ≈ 60 B a row) and answers, per condition, the spans of months each Professional's Period meets it (the first Period also holds before it starts, as `PeriodFor` reads it). Billing groups the spans by their months: a worker who always meets it is in one `worked_by_id IN` (OR-ed by 500); the others are tested with `day >= from AND day < until`. One query more, only when the fields are used, for the lines page and the filtered summary alike: the budgets "(Escritório/Grupo)" below. The resolved spans' hash goes into the filtered totals' cache key, so a Period correction is a new key at once.
  - **Última página:** `GET …/lines?…&last=<n>` (1–200, with a filter or a view sort, not with Descrição) reads the list's last `n` lines in one query in the opposite order (the view sort's every key and its tiebreak reversed, `ListCriteria.Reversed()`, nulls first where they came last; or `line_ordinal` descending), and puts them back in the view's order; `previous` is the cursor of the page before it, read with `before=<previous>` (100 lines, the same query) and so on. A backward page also answers `next`, the forward cursor after it, so › from there reads forward again. The grid takes `n` from the filtered summary's count (`rows − 100 × last page`), so the pages keep their places. "Ir para a linha" reaches 5 pages past those read from either end. Budget: the lines page's (4).
- **Names on the section (`prebill_matter`, new columns; 8b2c):**
  - Columns: `client_id`, `client_code`, `client_name`, `matter_code`, `matter_title`, `responsible_partner_id`, `responsible_partner_name`, `reviewer_name`, each normalized for search as Localities do (`ListText.SearchKey`).
  - Size: ≈ 200 B a section, ≤ 4 MB for a 20,000-section Pre-bill.
  - Written at generation from the Matter summaries the emission already reads for the Matters' codes (kept for the unit by `UnitMatterSummaries`, so no query more: "Pre-bill emission, per unit" is unchanged) and the Professionals read the flows already make.
  - **Refresh while the Pre-bill is open:**
    - A Person rename publishes `person-renamed` with the Persons' ids through the outbox (beside the id-less `person-names-changed`). Billing handles it with one UPDATE per Client and per Professional of those Persons over the Pre-bills that can still be reviewed again, by `client_id` / `responsible_partner_id` / `reviewer_professional_id`, by index.
    - Legal adds `matter-changed` (code, title, Client, Responsible Attorney), published in the Matter save's transaction (ADR-0041 §3). Billing handles it with one UPDATE by `matter_id` (index exists) over open Pre-bills.
    - A reviewer change is Billing's own act and writes `reviewer_name` in it.
    - Identical pending messages coalesce. The mirror trails a rename by the outbox's delay (seconds), which only affects the sort order.
  - **Then enabled on large Pre-bills:**
    - Sorts by Caso (code), Cliente, Revisor and Sócio responsável by name.
    - Cliente and Sócio responsável filter as columns, replacing the 8a directory scan with its 5,000-section cap.
    - Search by name over `prebill_matter`.
  - No index on the names: the same measured argument as the other columns (20,000 sections, p95 ≤ 74 ms in CI with no index). The test is extended to the name sorts.
  - *As built (8b2c):*
    - **Columns:** `client_id`, `client_code`, `client_name`, `matter_code`, `matter_title`, `responsible_partner_id`, `responsible_partner_name` and `reviewer_name`, all search keys (`ListText.SearchKey`, cut to the column). The glossary's Responsible Partner names the columns; the English UI says "responsible attorney". `client_code` is extra: the Client sort follows the browser's, by code, and the search keeps finding a Client by its code.
    - **Indexes:** `client_id` and `responsible_partner_id`, for the refresh. The reviewer already has `(reviewer_professional_id, state, prebill_id)`. About 230 B a section. The refresh's first read goes through the single-column index and the rows' Pre-bill: a partner with about 2,000 Matters over 60 monthly Pre-bills is about 120,000 index entries plus their rows per display-name change. That is rare, runs in the worker and stays as it is; `(responsible_partner_id, prebill_id)` and `(client_id, prebill_id)` would make it index-only if it ever shows.
    - **Generation:** `PrebillReviewerFlows.AssignAsync` writes the names. The title, Client code and name come from the `MatterSummary` the emission already read for the Matters' codes, kept for the unit by the scoped `UnitMatterSummaries`, so no query is added (a section whose Matter the emission did not read, which does not happen today, is read then); the partner's and reviewer's names come from the Professionals read it already makes.
    - **`prebill.section_names`:** true from generation, false on older Pre-bills (no backfill, as for `line_facts`). On those, the navigator keeps the 8a directory scan for Cliente, Sócio responsável and the search. A name sort gets 422 `section-names-missing`, and the web disables it with the reason ("Cancelar e gerar de novo").
    - **Refresh, through three outbox kinds.** Each message carries at most 90 ids (`OutboxIds`, under the 4,000-character scope).
      - `person-names-changed` has no ids, and the dispatcher keeps one handler per kind (Time & Expense's), so Legal also publishes `person-renamed` with the Persons' ids.
      - Legal publishes `matter-changed` with Matters (code, title, Client, Responsible Partner changed) or Clients (code changed), from the context's save, so the code rewrite (ADR-0049) publishes too.
      - Time & Expense publishes `professional-renamed` when a Professional's display name or Person changes.
      - Billing's handlers (`PrebillSectionNamesRefresh`) first find which of the ids sit on a Pre-bill that can still be reviewed again (every state but *Cancelada* and *Faturada*: a *Minuta emitida* may be recalled to *Em ajuste* and back to review): one query by index, usually empty. They then read the current names and run one UPDATE per record over those Pre-bills (`WHERE client_id = ? AND prebill_id IN (…)`), repeating the state condition in the UPDATE, so a Pre-bill invoiced or canceled in between keeps its names. They are idempotent and write what the directories say now.
      - A Person merge refreshes too: Legal publishes `matter-changed` for the Clients it moves to the kept Person, and Time & Expense publishes `professional-renamed` for the Professionals it moves, in the move's transaction.
    - **Reviewer changes** (delegate, take over, next and previous, second review) write `reviewer_name` in the act. They reuse the one Professionals read the answer already made, so the delegate budget stays 17.
    - **Known gap:** generation reads the names before its unit commits. A rename that commits in that window is handled while the new sections are still invisible to the refresh, so that Pre-bill keeps the old name until the next change to that record. The window is the unit's own run (seconds to minutes, once a month), and only the sort order is affected.
    - **Navigator:** a search, Client or partner condition, or name sort runs as one keyset query on the columns. The page query carries an `EXISTS` on `section_names`; the flag is read apart only when that page comes back empty, so an older Pre-bill falls back to the scan for 2 queries more. The navigator budget stays 8.
    - **Tests:**
      - `PrebillReadScaleTests`: the 1,200-section test walks `sort=reviewer` by keyset and runs the Client filter and the search in the budget, after the scan on the same Pre-bill without names. The 20,000-section test times `reviewer`, `partner` and `client` both ways, first page and 10,000 deep, against the same 150 ms p95.
      - `PrebillSectionReviewApiTests.Section_names_are_written_at_generation_and_follow_renames_and_reviewer_changes`: generation, a delegation, a Matter title, a Client code, a Person rename and a display name through the outbox, then the navigator by those names.
- **Budgets:**
  - Lines page: 4 (unchanged; new predicates in the same query, plus the Escritório and Grupo resolution through `IProfessionalDirectory`, only when those fields are used: at most 1 query more, inside a raised key "(Escritório/Grupo)" that this section justifies).
  - Filtered summary: 3 (unchanged).
  - *As built (8b2b):* "GET /api/prebills/{id}/lines (Escritório/Grupo)" 6 and "GET /api/prebills/{id}/lines/summary (filtered, Escritório/Grupo)" 4: the one Periods query each, only when those fields are used. The lines key is measured over lines billed as real Professionals, so it also counts the page's names query for their Persons (the plain key's 4 is measured over lines whose billed-as ids name no Professional, which skips it, so 4 is the lower shape: a real page of the plain key costs 5, and the two keys differ by the Periods query only): 4 + the Persons' names + the Periods. Descrição's walk is outside both budgets by design (2 queries per 1,000 lines, bounded by the section and by its 5 s budget); `PrebillReadScaleTests` asserts its count against that bound.
  - Section Conclude: 23 (was 22), for the UPDATE of the lines' review state.
  - Navigator: 8, or fewer once the directory scan goes.
  - `POST …/review`: 42 / 43 (unchanged).
- **Folded from #328's review:**
  - Done in 8b2a (#331 review): `PrebillReadScaleTests.Filtered_lines_and_their_totals_stay_inside_the_sections_ranges` measures every new field on both databases under the unchanged lines (4) and filtered summary keys: `workedBy`, `activityType`, `productiveMinutes` (`gt`, `between`, and keyset walks sorted both ways in pages of 3), `billingReviewed` both values, `approval` `in`/`notIn`, and the filtered totals over all 300 sections on three of them. An instalment line in a section of Approved entries shows that "Não revisados" leaves it out. `PrebillSetBasedTests` and `PrebillSetBasedPropertyTests` compare `worked_minutes`, `worked_by_id`, `activity_type_id` and `productive_minutes` between the set-based and item-by-item paths.
  - Done in 8b2a: the §11 20,000-section numbers match the CI log exactly (PostgreSQL medians 13–27 ms, p95 11–74 ms; Oracle p95 10–21 ms).
  - `oracle-shard-timings.tsv` gets PrebillReadScaleTests ≈ 417 s.
  - The reviewer-filter case asserts that every item belongs to that reviewer.
- **Tests:**
  - Both databases.
  - The mirror equals the entry after each review act and after the section's Billing Review.
  - A Time Approval attempt on a pre-billed entry is refused, so the mirror can't diverge.
  - Every new field kind.
  - Descrição in a 100,000-line section within its read bound.
  - The names refreshed after `person-names-changed` and `matter-changed`.
  - Budgets.

**Invoice order (new):**

- `prebill_line.position numeric(20,10) not null`, set to `line_ordinal` at generation (no extra write: same insert).
- Index `(prebill_id, matter_position, position)`, unique with the line id as a tiebreak. It replaces the `line_ordinal` keyset for the default view; `line_ordinal` stays as the original order.
- A move sets the moved lines' positions between the target's neighbours (midpoint). When precision runs low (after about 30 nested halvings), it renumbers that section's moved range: ≤ 500 rows per request.
- Restore runs `UPDATE … SET position = line_ordinal WHERE prebill_id = ? AND matter_position = ? AND position <> line_ordinal`, which touches only moved lines.
- "Usar esta ordem" above 500 lines is a background job.
- `prebill_matter.custom_order` (bool) drives the toolbar label.
- Both migrations, PostgreSQL and Oracle (ADR-0026).
- The PDF and issue read lines in `position` order.

**Edits:**

- **Combobox choices (new, step 4):** `GET /api/prebills/{id}/edit-choices`, read once per Pre-bill by the workspace. One query for the Pre-bill's month and one for Time & Expense's choices generation (`choices_generation`, one row: a version stamp incremented in the same transaction as every save that adds, changes or removes an Activity Type, a Professional or a Professional Period, and after a Person merge moves Professionals), then from a `BoundedCache` (`billing.prebill-edit-choices`, 16 MB, keyed by Tenant schema, month and generation, so Pre-bills of the same month share one entry; 5 minutes, which only bounds memory): on a miss one query for the active Activity Types, one for the active Professionals with their periods, and their Persons' names 500 at a time. Such a change shows on the next read on every instance. A Professional without a display name shows its Person's name, which Legal owns: a Person rename publishes `person-names-changed` in its own transaction (the outbox, ADR-0041 §3), and the worker's handler increments the generation, so the new name shows within the outbox's dispatch delay (a few seconds); identical pending messages coalesce, so a bulk rename costs one increment. Every edit still checks the type and the Professional again under its lock. ≤ 200 types and ≤ 2,000 Professionals ≈ 150 KB. Budgets: `[QueryBudget("GET /api/prebills/{id}/edit-choices")]` (a miss, 8) and `… (cached)` (a hit, 4; one more than before the stamp, for the generation read), in `PrebillReadScaleTests`.
- One cell commit = one review request of 1 line. That is the existing 42-query budget, about 60 ms. Fast Tab-typing queues per line.
- Ctrl+D and bulk acts use the same request with ≤ 500 lines; more goes by filter in the background.
- `changedFields` costs nothing extra: the line and its originals are already read under the lock.
- `prebill_matter.edited_lines` is maintained in the same transaction with no extra statement, since the section row is already updated. As built: `POST …/review` keeps its budgets (42 for one line, 43 for 200 lines on Oracle): the counter rides on the section update the recompute already runs (a `CASE position` expression when several sections are touched), `changed_fields` and the originals are columns of the lines already saved, and the original billed-as name joins the one Professionals call of the answer. The lines page and the navigator read two more columns each, no more queries (budgets unchanged).

**Detail panel (new, step 6):**

- **Line history:** `GET /api/prebills/{id}/lines/{lineId}/history?after=&pageSize=` (default 20, at most 50): the Time Entry's approval history (`time_entry_approval_history`, a few to a few dozen rows per entry; ≈ 10 × the Time Entries in 5 years), keyset by `(changed_at, id)` descending over the existing index `(time_entry_id, changed_at)`, page + 1 rows; never OFFSET (ADR-0048). The rows carry no amounts. Names resolve on the server: Activity Types (one query, only when a row names one); the billed-as Professionals and the Users who made the changes together (one query for Professionals by id or sign-in name, one for their Persons' names when they have no display name; a User who is not a Professional shows by sign-in name); Matters on a transfer (one directory call, only then). Budget: `[QueryBudget("GET /api/prebills/{id}/lines/{lineId}/history")]` of 9, the worst case, measured: the request's access (1), visibility (none with `prebills.view` or another Permission that sees every Pre-bill; 2 for a Section Reviewer without one, `MaySeeAsync`: their Professional, then the Pre-bill's reviewers), the line, the history page, Activity Types, Professionals (billed-as and the Users who made the changes, together), their Persons' names, and the Matters of a transfer. Measured in `A_line_s_history_is_paged_newest_first_with_names`: 9 for a Section Reviewer without `prebills.view` reading a page that names all of them (a transfer included), 6 for a partner with `prebills.view` on a page with Activity Types and Users, 5 for an administrator. Each name read runs only when the page names one. The same on every page. Worst case ≈ 170 KB a page (two 4,000-character Narratives × 20 rows); typical < 10 KB. No cache: every edit adds a row.
- **Payors' billing office:** `PrebillSectionPayorRow.billingOfficeId` comes from the stored `prebill_payor_total` row already read; no extra query. Office names: one page of `/api/reference-lists/offices` (≤ 100, a few KB), read only when a Payor names an office.
- **Line instructions:** the existing paged instructions endpoint, filtered by line.
- **Browser:** the panel keeps one line's history pages, appended only on "Carregar mais", and drops them when the focus moves to another line.
- **Reads only when the focus settles (#320 review):** the panel reads a line's instructions and history 200 ms after the focus stops on it; a line passed over with ↓ held is never read, and moving on before the answer drops it (the read is aborted). The line's fields come from the grid's page, at once.

**Selection bar (step 7a):**

- **No new endpoint, no new query.** Each act is the existing `POST /api/prebills/{id}/review` on the checked lines (≤ 500, `MAX_SELECTION`, the API's limit per act), within budget 42 / 43. *Instrução…* is the existing `POST …/instructions` with `lineIds` (≤ 500, one row per line, one request).
- **The summary is computed in the browser** from the checked lines it already holds (≤ 500), with no request: the count, the Billable Time of the billable ones in whole minutes, and their value. The value is added as exact decimals (10⁻¹⁰ units, as `numeric(24,10)` keeps it; exact for the JSON numbers the API sends, up to 15 significant digits) and rounded once to cents half away from zero, the server's `Money.Round` rule (`selection.ts`). A screen reader hears it once the selection rests (a polite status, 600 ms).
- **Desfazer after Zerar** sends at most one *Voltar ao original* (Billable Time only) for lines whose time was original, plus one *Alterar tempo revisado* per distinct earlier time, each an existing `POST …/review`, with the entry versions of *Zerar*'s answer. A line whose version or Billable Time changed since *Zerar* is not sent and is counted as left as it is; a change the grid hasn't read is refused by the server on the version. Desfazer waits for any act in flight. The lines before and after (≤ 500 × ≈ 2 KB) are kept only while the notice shows.
- **More than 20 lines ask first** with the count (a confirmation, until the server preview of step 7b). This applies to R, N, O and Zerar, also from the keyboard (it was 50 before step 7a). The dialogs of Tipo de atividade, Cobrar como and *Instrução…* are the confirmation themselves: they name the count (Instrução's button says "Adicionar aos 37 lançamentos").
- **One row.** The bar's buttons carry short labels (the full act is their accessible name); Voltar ao original and Limpar seleção are icons with tooltips. Key chips show from a 960 px toolbar and the long summary from 1,100 px; under 880 px Tipo de atividade, Cobrar como and Mais show only their icons (label as tooltip and name), which keeps one row at 1280 px with the menu expanded; by container query on the toolbar (so the panel beside the grid counts); under 640 px Tipo de atividade and Cobrar como move into Mais. Checked by e2e at 1280, 1366 and 1600 with the panel.

**Browser memory:**

- ≤ 5 line pages (≈ 400 KB);
- the navigator (≤ 100 KB a page of 400 sections; a larger Pre-bill adds a page only as the User scrolls);
- the combobox options (Activity Types ≤ 200, billed-as Professionals ≤ 2,000, ≈ 150 KB, loaded once per Pre-bill and cached);
- the panel's line history, paged at 20.

No other section's lines are kept when switching sections.

**Measured in the mockup:** a 31,512-line section scrolls and jumps instantly with plain DOM virtualization, including filtering in memory. The real build filters on the server.

---

## 12. Build plan (PR-sized steps)

Each step ships with:

- its Feature Guide updates (pt-BR / en / es);
- tours (`tour.json` anchors);
- e2e tests at 1366×768 and 390 px;
- query budgets where an endpoint changes.

The eyeball notes say **which demo User** performs each step: `lucas.coordinator` (reviewer without `prebills.view`; `bruno.lawyer` until 2026-12-04, when reviewing started to need `prebills.review-own`, which Advogado doesn't have, `prebill-review.md` §7 O11), `carla.partner` (partner reviewer) or `diego.billing` (Faturista).

| # | PR | Scope | Depends on |
|---|---|---|---|
| 1 | **`DataPage` primitives + rules** | `components/list`: `DataPage` (viewport-filling, `min-height:0` chain), `StickyPager` (position, ⏮‹›⏭, Ir para), `TotalsRow`, density preference (`/api/me/preferences`). Add §9 to `docs/ux/reference-patterns.md`. Fix the Minhas revisões counts (re-request on key change, keep the last 5 keys). Apply to the Pré-faturas list | — |
| 2 | **Review workspace shell** | route `/prebills/:id(/matters/:matterId)` as one workspace: header line with KPIs and tabs, navigator (new compact sections projection, segments, progress, sort, search, Alt+↓/↑), pinned section bar with flow and actions (+ reason line), banners, "É a sua vez", auto-advance after Concluir / Passar / Devolver / Delegar, Minhas revisões deep link ("Revisar meus N casos ›"). Old stacked section page removed | 1 |
| 3 | **Grid v2 (read)** — built: `web/src/components/grid` (`DataGrid`, `GridPager`, `DensityMenu`, `ColumnsMenu`, `useGridView`, `grid-model.ts`), "Todos os casos" as a **Lançamentos / Casos** switch (Lançamentos by default; Casos keeps the summary and the section list with its bulk acts). The # column shows the place in the section until step 9's `position`; the optional columns Escritório, Grupo jurídico, Caso principal, Lançado em and Lançado por need line fields the API doesn't send yet and come with step 6 | 14 columns + optional columns menu, compact/normal/comfortable, marks column, sticky header, totals row from `lines/summary` (no-filter path), always-visible pager mapped to keyset pages, "Ir para a linha", cell focus model (←→, Home/End, PgUp/PgDn, Ctrl+Home/End), "Todos os casos" grouped view | 2 |
| 4 | **Inline editing** — built: `web/src/components/grid` `cell-edit.ts` (type-to-edit, Tab/Enter moves, ↑↓ step, short days, combobox matching), `cell-editors.tsx` (`TimeCell`, `DateCell`, `TextCell`, `ComboCell`, `CellNote`, `PendingCell`), `use-cell-commit.ts` + `row-queue.ts` (per-row queue, optimistic display, refusal in place). A 409 `stale` (another reviewer saved in the section) is sent once more by itself only for one cell on one line, since that entry's version still guards it; every other act (several lines, Ctrl+D) re-reads its lines and asks before re-applying (prebill-review.md §3.8.2). Desfazer puts back everything the save changed (an Activity Type that zeroes time also gets its Billable Time back) and is not offered when it would send an empty Narrative. `LineEditDialog` stays only for several checked lines (bulk moves to the selection bar in step 7); Ctrl+D over 20 lines asks with a count until step 7's preview | cell editors (time with type-to-edit and ↑↓ steps, day, Narrative), combobox cells (Activity Type, billed-as; options endpoint cached per month), Tab/Enter navigation, optimistic display with per-line queue, refusals in place, the justification inline, Ctrl+D fill. Remove `LineEditDialog` for single-line edits | 3 |
| 5 | **Edited = differs from original** — built: server `changed_fields`, comparison in every edit, `edited_lines`, per-field restore, cell marks, the ● list of changes, `O`, the navigator's count and "Mais editados" sort (Atenção with step 8, see §8 "As built") | server `changedFields` and recomputed `edited`, `prebill_matter.edited_lines`; per-cell markers, row bar, panel "era …" with per-field ↺, `O` shortcut, "Voltar ao original" clearing the mark. Amend Spec §3.1. Migration backfills `edited` by comparison | 3 (parallel to 4) |
| 6 | **Detail panel** — built: `detail-panel.tsx` (Lançamento tab rendered by the grid through a portal), `section-details.tsx` as the Caso tab, line history endpoint (§11), `prebills.detail-panel` preference; billing notes and Todos os casos not built (§2.4 "As built") | Lançamento tab (fields + originals, Narrative editor, instructions, paged line history endpoint), Caso tab (totals, notes, Payors on read, instructions, invoice text, flow); `I` toggle; auto-hide optional columns under 1500 px | 3 |
| 7a | **Selection bar** — built: `selection.ts` (summary in exact decimals, Zerar's undo plan), the toolbar becomes the bar while lines are checked, `Delete` / `Backspace` = Zerar with Desfazer (lines changed since are left alone), Tipo de atividade / Cobrar como / Voltar ao original on the bar, *Instrução…* for the checked lines, confirmation over 20 lines for every act (R, N, O included; was 50), one row from 640 px; the panel's reads wait 200 ms for the focus to settle | the acts the review endpoint already has (§2.3), on the checked lines (≤ 500) | 4, 5, 6 |
| 7b | **Bulk acts that need new billing work** — waits on [prebill-review.md](prebill-review.md) plan steps 9 (remove, defer, write-off, transfer, add; O7/O8) and 11 (bulk by filter in the background, preview, act undo); scheduled with billing-builder | W.O.… `W`, Acumular `A`, Transferir…, Retirar da pré-fatura, Copiar como novo lançamento, "Selecionar todas do filtro" / Ctrl+A over the filter, the shared server preview (> 20 lines), Ctrl+Z for section acts | 7a, prebill-review 9 and 11 |
| 8a | **Sort and filter of the other grids** (split 2026-12-05, coordinator) | column sort (click, reverse, clear; Shift+click adds) and the filter with chips on the navigator, Profissionais and the Caso tab's Payors, state in the URL; server-side over the whole Pre-bill (§11 "Sort and filter of the other grids") | 3 |
| 8b1 | **Advanced filter of entries: the line's own fields** (split approved 2026-12-05) | filter grammar on the lines endpoints over the fields `prebill_line` holds (§11 "Advanced filter of entries"), both databases; the builder dialog, Situação quick multi-select, chips, URL state; saved filters (User Preferences) with three built-ins; filtered `lines/summary` (`BoundedCache` keyed by the sections' versions, 5 s timeout); filtered keyset paging, one section at a time; the entries' view sort inside a section; a Profissionais row click filtering the entries | 8a |
| 8b2 | **Advanced filter of entries: the Time Entry's fields and the names** | §11 "The Time Entry's facts and the names on the Pre-bill": the fact columns copied onto `prebill_line` as a read-only mirror (both databases' migrations, no backfill: older Pre-bills don't offer the fields; generation, review edits, the section's Conclude; no Time Approval callback, since approval is locked on a Pre-bill), Profissional que trabalhou, Tipo de atividade, Tempo produtivo, Marcada como revisada (and the "Não revisados" built-in), Aprovação, Escritório, Grupo jurídico; Descrição inside a section through `IPrebillItems`; the names snapshot on `prebill_matter` (owner option B) with its refresh, and the name sorts and filters on large Pre-bills; #328's review nits | 8b1 |
| 8c | **Sort and filter of the Pagadores, Instruções and Histórico tabs** (owner eyeball 2026-12-05; after 8b2a, before 8b2b) | the same header or button sort, chips and URL state on the three tabs, server-side (§11 "Sort and filter of the Pagadores, Instruções and Histórico tabs"); budgets unchanged | 8a |
| 8b3 | **The Casos view follows the navigator filter** | the Todos os casos › Casos list and its bulk acts take the navigator's filter (closing 8a's deferral; the guides' note removed) | 8a |
| 9 | **Invoice order** | `position` column + index (both migrations), move API (≤ 500, midpoint + renormalize), restore, "usar esta ordem na fatura" (background > 500), drag handle + Alt+Shift+↑/↓ + "Mover para…", view-sort banner; PDF reads `position` | 3 |
| 10 | **Phone and tablet** | cards at < 760 px, navigator drawer, bottom-sheet editing, sticky pager; tours for both sizes | 2–7 |
| 11 | **Rules everywhere** | audit and fix the §9 list pages: Clients, Matters, Professionals, Timesheet, Revisão por caso, Batches, Arrangements, Data Issues, Migration Report (one PR per 2–3 pages) | 1 |

**Order for the owner's next eyeball test:** 1 → 2 → 3 → 4 → 5 already answer most of the feedback (single scroll, pager, density, inline edits, finding Concluir, the edited mark). Then 7, 8, 9 and 6 in parallel lanes, and 10 and 11 after.

---

## 13. Decisions (owner, 2026-12-03)

The owner approved every recommendation:

1. **Single-letter shortcuts are on by default.** A User Preference ("Atalhos de uma tecla") turns them off. They act only while the grid has focus (WCAG 2.1.4).
2. **Lines are reordered within a section only.** The order of sections on the invoice follows the arrangement's Matter order, as today.
3. **Concluir opens my next section by itself.** A User Preference ("Abrir o próximo caso ao concluir") turns it off; the same rule applies after Passar, Devolver and Delegar.
4. **A Billing-Reviewed (✓) line is read-only in the grid** (`docs/specs/prebill-review.md` §3.1, LegalDesk 12's rule), and the cell offers "Desfazer revisão e editar" in one step when the User may undo the review.
