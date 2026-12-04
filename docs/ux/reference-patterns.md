# UX reference patterns (Conta Azul as reference, juriTIs DS Core as identity)

The plan's goal 4 is "a modern experience (Conta Azul as reference) with the LegalDesk/juriTIs identity". This file is how we apply it:

- **We take interaction patterns from Conta Azul,** not its look.
- **Everything visual comes from juriTIs DS Core:** tokens, typography, icons and components.
- **Every new screen follows this file.** When a pattern changes, update this file in the same PR.

**Sources (2026-11-28):**
- Conta Azul's public help centre, `HC/<id>` = `https://ajuda.contaazul.com/hc/pt-br/articles/<id>`. The product screenshots inside its articles were viewed with Playwright. **No login was used, and no screenshot is stored in this repository** (they are Conta Azul's material).
- contaazul.com.
- Public reviews.

## Confirmed patterns and our decisions

### Shell and navigation
| Conta Azul | Source | We do |
|---|---|---|
| Left sidebar grouped by business area, with starred favourites | HC/7659658873613 (screenshot), HC/21512814617357 | **Sidebar with group headings** (Início; Jurídico: Clientes, Casos; Tempo: Timesheet, Profissionais; Administração: Categorias, Tipos de atividade, Pendências; later Faturamento, Financeiro…). Favourites: P2 |
| Global **"+ Novo ▾"** in the top bar listing everything creatable, with shortcuts (Alt+L new client) | HC/45443744932109, HC/115007916448 | **"+ Novo" menu** in the top bar (Cliente, Caso, Profissional, Lançamento de horas). Shortcuts: P2 |
| "Ajuda" link in the top bar | HC/7659658873613 (screenshot) | **Done:** "Ajuda" (?) in the top bar opens the help panel: this page's Guided Tour, its field help and its Feature Guide (ADR-0013) |
| (LegalDesk 12 and juriTIs DS Core) Fixed header, menu searchable and collapsible to icons | `docs/ux/ds-fidelity.md` | **Done:** only the content scrolls; menu search (Ctrl+K or /, accent-insensitive); icon rail remembered per User; drawer on small screens |

### List pages
| Conta Azul | Source | We do |
|---|---|---|
| Toolbar: primary "Novo cliente" first, then Exportar ▾ / Imprimir / Mais ações ▾ | HC/7659658873613 (screenshot) | **Page header with the primary "Novo …" button** and **"Exportar"** (CSV of the filtered, sorted list; docs/ux/list-parity.md) |
| **One search box** with a clear (×) button and a search button; **"Mais filtros ▾"** listing filterable fields; **"Limpar filtros"** | HC/7659658873613, HC/45769438451469 (screenshots) | **Filter bar**: search with a clear button, "Mais filtros" for the common quick filters, and **"Filtro avançado"** for combined conditions with operators per field type (LegalDesk 12 parity, docs/ux/list-parity.md); all kept in the URL |
| **Applied filters as removable chips** ("Recorrência: Sim ×") | HC/45769438451469 (screenshot) | **Filter chips** for each active filter |
| **Status tabs with counts** (Ativo 35332 / Inativo 250 / Todos 35582); in finance, tabs with totals that act as filters | HC/7659658873613, HC/45769438451469 (screenshots) | **Status tabs with counts** for Clients and Matters; totals tabs for money lists (Billing, Receivables) |
| Status as a coloured pill ("Ativo") | HC/7659658873613 (screenshot) | **Status badge**, using DS success, neutral and warning colours |
| Per-row **"Ações ▾"** menu, including next steps ("Vender", "Orçar") | HC/7659658873613 (screenshot), HC/115007916448 | **Row actions menu** with next steps: Client → "Novo caso"; Matter → "Lançar horas" (disabled with the reason when time entries are blocked) |
| Checkbox column and a selection bar ("0 registro(s) selecionado(s)" Excluir / Inativar) | HC/7659658873613 (screenshot) | Bulk actions: **P2** (useful for post-migration clean-up) |
| Sortable column headers | HC/7659658873613 (screenshot) | **Sortable headers** (server-side; Shift+click for more keys; `aria-sort`), docs/ux/list-parity.md |
| Skeleton rows while loading | HC/7659658873613 (screenshot) | **Skeleton rows** |
| Empty Clients screen: illustration, message and actions (new, import) | HC/115007916448 (screenshot) | **Empty state** with the primary action (import: P2) |
| Pagination with records per page; totals footer on money lists | HC/45769438451469 | **Pagination with "por página"** and the position ("1–25 de 70"), kept in the URL, always on screen in the page's footer (see "One scroll level"). Lists that grow without bound (Clients, Matters) page by keyset, never OFFSET (ADR-0048): `KeysetPager` with "por página" and *Anterior*/*Próxima*, the cursor and position in the URL (`useKeysetUrl`: `after`, `at`), no jump to a page number |

### One scroll level (owner rule, 2026-12-03)
LegalDesk 12 users compare density and navigation: a list or grid never scrolls inside a page that scrolls too, and the way to the next page is never at the bottom of a long page.

- **A data page fills the space under the header** (the shell's content box is a column at least as tall as `<main>`) (`components/list/data-page.tsx`, `<DataPage>`). Its title, filters, chips and status tabs stay at the top; **one region scrolls**: the list itself (`<DataTable>`, `components/list/data-table.tsx`), or a `<DataRegion>` around a page's panels and its list or grid (`<Table scroll="page">`, the Pre-bill's summary and tabs, a Matter section's review panel and lines). The shell's `<main>` then never scrolls.
- **The pager is always on screen**, in the page's footer, with the position: "1–25 de 70" (`Pagination`), "51–100 de 200" or "51–100" when the total is unknown (`KeysetPager`, keyset pages), "Lançamentos 3.553–3.563 de 20.000" on a virtualized grid. A component renders its pager anywhere inside the page; `<DataFooter>` puts it in the footer. An empty list shows its empty state, not a pager.
- **Column headers stick** to the top of the scrolling region; a grid's bulk-action toolbar sticks above them, so its actions stay at hand while the lines scroll.
- The scrolling region is focusable and named by the page's heading (keyboard scrolling, screen readers), and Back returns it to where the User was.
- A virtualized grid on a data page virtualizes against the region (`useDataRegion`), never a box of its own.
- At phone width the same layout holds, with a floor height so the list keeps room; nothing scrolls the page sideways (wide tables scroll inside their region).
- Every list or grid page is a data page; a record page (below) has one scroll too, its form. Other pages scroll in `<main>` as before.
- Tested by `e2e/single-scroll.spec.ts` at 1366×768 and 390×844.

### Forms
| Conta Azul | Source | We do |
|---|---|---|
| "Novo cadastro" with **Tipo de pessoa first**, then the document (CPF/CNPJ) and the name; fields adapt to the type | HC/115007916448 (screenshot) | Already so (our default Layout). PJ-only fields can be hidden with Conditions |
| **"Buscar dados"** next to the CNPJ, filling data from the Receita; two failure messages (not found → fill by hand; service unavailable → try later) | HC/115007916448 | **Done** (ADR-0027): "Buscar dados" next to the CNPJ for companies |
| (?) help icon next to labels | HC/115007916448 (screenshot) | Field help **stays visible under the field** (better for accessibility, and it is the Feature Guide's field help, ADR-0013) |
| Duplicate CPF/CNPJ: a warning, and the user decides | HC/115007916448 | **Intentional difference:** a Person is unique by tax ID in our model (ADR-0024), so the duplicate is refused, **with a one-click "use the existing person" (branch) action** instead of a dead end |
| Few required fields, with an inline "Campo obrigatório" | HC/115007916448 | Required fields are marked and messages appear inline (done) |

### Actions, feedback and copy
| Conta Azul | Source | We do |
|---|---|---|
| Prefer inactivating to deleting; deleting a linked record is blocked, with the reason | HC/7659658873613 | Same: there is no delete for Clients and Matters, only close, inactivate and their inverses |
| State changes are undone by an explicit inverse action, not an undo toast | HC/45329264273805 | Same (Reabrir, Desbloquear, Reativar), with a reason and history |
| Disabled actions explain why | HC/45683599641741 | **Disabled actions carry their reason** (e.g. "Novo caso" on a closed Client) |
| Microcopy: implicit "você", says what happened and what to do next | HC/115007916448 | `api/problem-messages.ts` follows it; **never** "Ocorreu um erro inesperado" |
| Payment instalments edited as rows | HC/11069160384013 | **Payors editor shows the remaining percentage live** (our extrapolation) |

### Onboarding
| Conta Azul | Source | We do |
|---|---|---|
| "Primeiros Passos" checklist of missions with a progress bar, which can be resumed | HC/38448268587661 | The **Setup Checklist** (glossary): P2 |
| Spreadsheet import from a template, skipping existing documents | HC/40895995641485 | P2, together with the migration tooling |
| (Ours; LegalDesk 12 had none) | ADR-0013 | **Assisted first use:** each page's Guided Tour starts by itself on the User's first visit (stored per User on the server, so it follows them across browsers); "Ajuda" replays it; "Mostrar os tours de novo" offers every tour again |

### Dense data pages (owner rule, 2026-12-03)
Decided with the Pre-bill review redesign (`docs/specs/prebill-review-ux-v2.md` §9) and binding on every list or grid page. The first two rules, **one scroll level** and **the pager always on screen**, are under "List pages" ("One scroll level"); these are the rest:

1. **Totals over the filtered set** (money lists): a sticky totals row aligned with the columns, computed by the server for the whole filter, never for the rendered page.
2. **Dense by default.** Work lists use compact rows (24–28 px, 12–13 px font); Normal and Confortável are a User Preference per list kind. Numbers are right-aligned and tabular. A long text is one line, with the full text in the tooltip or the side panel. Before calling a page done, compare what it shows at 1366×768 with LegalDesk 12's equivalent screen: equal or better.
3. **Edit in place.** Frequent fields are edited in the cell (text, number, date, combobox); Tab saves and moves on, Esc cancels. Dialogs only for acts that need a preview, a reason or a target. Every save confirms visibly with its impact, and offers Desfazer where the act is reversible.
4. **Keyboard.** ↑↓ rows, Enter edits, Space selects, Shift extends, Ctrl+A selects all in the filter, `/` search, `F` filter, `?` help. Single-letter keys act only while the list has focus, and a User Preference turns them off (WCAG 2.1.4). Every shortcut is also a button.
5. **Selection.** The selection bar replaces the toolbar, with the count and totals; "Selecionar todas as N do filtro" acts by filter on the server.
6. **Detail beside, not instead.** A row's details open in a side panel (a bottom sheet on a phone) that keeps the list's place, focus and selection. A separate page only for a record that is itself a workspace.
7. **Tab counts never go blank.** Status-tab counts are requested again when the filter changes and come back at once when a filter is cleared.
8. **A view sort is not a stored order.** Where a list has a meaningful stored order (an invoice's lines, instalments), header sorting says it is for the screen only, and changing the stored order is an explicit act with "Restaurar ordem original".
9. **Phones:** rows become 2–3-line cards; still one scroll, with the pager sticky at the bottom.
10. **"Editado" compares with the original**, never "was ever touched": restoring the original clears it.
11. **Floating surfaces are opaque.** Menus, listboxes, calendars, popovers and cell notes use `bg-popover text-popover-foreground` (an opaque theme token in light and dark) with a border and the DS elevation, never a translucent background over the rows. A cell editor wider than its column (a whole date) floats over the cell instead of being cut. `make lint` fails on a background class that is not a theme token and on a see-through floating surface (`web/scripts/check-contrast.mjs`).
12. **Totals never cut.** A total in the totals row spans the empty columns beside it, so the largest sums (a million lines) fit at 1280 px in every density.

**Build with the grid kit** (`web/src/components/grid`): `DataGrid` (virtualized rows in its own scroll box, the header and totals row stuck to it, densities, optional columns, group header rows, the cell focus of rule 4 with ←→, Home/End, PgUp/PgDn and Ctrl+Home/End), `GridPager` (position, ⏮ ‹ Página x de y › ⏭ over keyset pages of 100, "Ir para a linha"), `DensityMenu` and `ColumnsMenu` with `useGridView(kind, …)` (the User Preferences `grid.<kind>.density` and `grid.<kind>.columns`). The Pre-bill review grid (`features/prebills/lines-grid.tsx`) is the reference use.

Pages to bring in line (one PR per 2–3 pages): Clientes, Casos, Profissionais, Lançamentos de horas, Revisão por caso, Pré-faturas, Lotes, Arranjos, Pendências, Relatório de migração.

### Record pages (owner rule, 2026-12-03)
Decided with `docs/specs/ux-v2-other-screens.md` §3 and binding on every page that creates or edits one record (Client, Matter, Professional, Billing Arrangement, Profile…). Built from `components/record` (`RecordPage`, `RecordHeader`, `RecordSection`, `useRecordPage`); the Profile editor is the first one.

1. **The header is fixed:** the way back, the record's identity, state badges and record acts (each disabled one says why). Acts that need a reason use an inline reason form under the header line.
2. **Only the form scrolls.** Header, section jump and save bar stay on screen: one scroll level, as for lists (a floor height keeps a usable form on a short screen).
3. **The save bar is always visible:** the count of unsaved changes, the fields to fix as links that jump to them ("Revise: Nome"), **Salvar** (`Ctrl+S`) and **Descartar** (`Esc`, confirmed with `useConfirm`). Clean: "✓ Tudo salvo às 10:42" (after a save on this page) or "Nenhuma alteração", with Salvar and Descartar disabled and described by that text. The status is one live region that stays mounted, so each new text is announced. A read-only record says why in the bar. Saving stays on the record; a new record moves to its own address.
4. **Leaving with changes asks first,** with the app's dialog, at ~0 kB (no data router: `useBlocker` would cost ~17 kB gzip on the entry bundle): every in-app move (links, the Novo menu, menu search, `navigate()`) waits on the router's navigator, which the page wraps while open; Back and Forward are cancelled through the browser's Navigation API and repeated after the answer (browsers without it move without asking); `beforeunload` covers closing or reloading the tab.
5. **Section jump** (left, 190 px; a tab strip at the top under 768 px): the record's sections, from `layout.sections` for a configurable entity (ADR-0019; `layoutSections` leaves out hidden and empty ones), with scroll-spy, a red error count or an amber changed dot per section, and `Alt+↓/↑` (ignored inside text fields, textareas, contenteditable and comboboxes, which use those keys). No `Alt+1…9`: Linux browsers switch tabs with them and a Mac's Option+digit types characters (º, ª). **Not a wizard:** every section is on one page, so Ctrl+F works and nothing hides behind "Próximo"; new records get the same page.
6. **Two compact columns:** labels above (11 px, semibold), inputs 28 px high, 8 px between rows and 18 px between columns, one column under 768 px. Long text, multiple choices and list editors span both columns (`span: "full"` on a `StandardField`; `className="col-span-full"` on a `Field`). Field help stays visible under the field, in 11 px. The compact look comes from `data-density="compact"` on the form, so the same `Field`, `Input`, `Select` and `LayoutForm` (`compact`) serve both.
7. **Changed fields** show an amber ● after the label (`Field changed`), with "alterado, não salvo" for screen readers. It compares with the saved value, so typing the old value back clears it (the same rule as "Editado").
8. **Child lists are inline tables** saved with the record; rows with many fields open in the side panel, not a nested form.
9. **Read-only fields** have a dashed border, with the reason in the help line.
10. **Validation** on leaving a field and on Salvar (everything). A failed Salvar focuses the first field to fix and scrolls it into view; server refusals (422 with field paths) show as the same field messages and links.
11. **Summary panel** (right, 260 px, from 1100 px wide): read-only facts that help decide, loaded after the form and hidden if they fail. Never inputs.

## What users say about Conta Azul (2026-11-28)

**Evidence quality:** readable review text came only from B2B Stack (18 reviews, mostly 2018–2023; ease of use 4.8/5). Reclame Aqui, Capterra and G2 refused automated access, so their themes come from search snippets and are treated as unverified. Ratings:
- B2B Stack 4.2/5;
- Reclame Aqui 8.4/10, about 4,950 complaints from February to July 2026;
- App Store 4.7, Google Play 4.1.

**What users praise:**
- By far the most: **simple, clean, intuitive and easy to learn**.
- A clear view of what is payable and receivable.
- Fast entry of the most frequent record (a sale).
- Automation of repetitive work: bank reconciliation, boletos, invoices.

**What users complain about:**
- **Too simple to customise**, especially reports and fields.
- **Manual re-entry** where integrations or import are missing.
- Actions without immediate confirmation ("Funcional mas confuso", December 2021: waiting for a reload to confirm a sale).
- Unverified: slowness and regressions after updates.

**What we take from it:**
| | Takeaway | Where it lands |
|---|---|---|
| Adopt | Few concepts per screen in daily flows; resist dense legacy screens | Every screen; reviewed against this file |
| Adopt | A home view of what needs attention (Deadlines, unbilled time, overdue Invoices) | **Home Dashboard** (ADR-0040, `docs/specs/home-dashboard.md`): Widgets per User and Profile, each linking to its filtered list, with "Atualizado às" and a table view for every chart; Widgets over Deadlines and Invoices arrive with those modules |
| Adopt | Quick add for the most frequent record (a time entry) with minimal required fields | **Done:** the Timesheet's "Lançar horas" form keeps the Professional and date for the next entry; also from "+ Novo" and the Matter |
| Adopt | Immediate, visible confirmation after every action | A success message after save and status changes (done); optimistic updates where safe |
| Adopt | Money made legible: gross, deductions and net side by side | Billing and Receivables |
| Avoid | Simple but closed: users hit a wall on reports and fields | Custom Fields and Layouts exist already (ADR-0019); saved filters and a report builder come early |
| Avoid | Manual re-entry | Import/export (CSV/XLSX) and the public API from day one (ADR-0022) |
| Avoid | Regressions and forced layout changes after updates | Feature flags and Release Rings; announce changes through Guided Tour updates; never remove a way of working without a path back |
| Avoid | Slow lists | Performance budgets for list and search screens, tested with large synthetic Tenants |

## Do not copy
- Forcing a new layout with no way back (HC/44433031117453; users complain on Reclame Aqui).
- Generic errors.
- A global search that finds menus but not records. Ours (a command palette, P3) will find Clients and Matters by number and name.

## CNPJ "Buscar dados" (decided 2026-11-28)
Built with **BrasilAPI**, and allowed on-premises as well: see ADR-0027. The server calls it, uses company fields only, times out after 5 seconds, and shows two distinct failure messages, as in Conta Azul.
