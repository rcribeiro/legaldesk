# List parity with LegalDesk 12

The product owner asked for at least the basic list features LegalDesk 12 already gives users (sorting by column, combined filters), made easy and intuitive rather than copied. This file lists what LegalDesk 12's grids offer, what we have, and what comes later. Interaction patterns follow `docs/ux/reference-patterns.md` (Conta Azul's patterns, juriTIs DS Core's look).

## What LegalDesk 12 offers (researched 2026-11-29)

Paths are relative to `/mnt/e/Projetos/_trunk/LegalDesk` (code and `.ia` docs only; no data was opened).

LegalDesk 12 has two grid stacks, both on Telerik Kendo:
- **Legacy (Knockout + Kendo jQuery).** The grid options are generated in `WebUtil/View/ViewBuilder.cs:512-558`. Clientes, Casos, Profissionais and the Timesheet "Lista" use it (`ViewModel/Cadastro/Default{Cliente,Caso,Profissional,TimesheetGrid}View.cs`).
- **Vue 3 + Kendo for Vue.** The BackOffice lists use it (`WebUtil/View/VueViewBuilder.cs:124-157`, `Web/Areas/BackOffice/Scripts/Vue/*`). The preference `LD_BACKOFFICE` picks which Cliente/Caso screen the menu shows.

| # | LegalDesk 12 capability | Evidence | LegalDesk 2027 | When |
|---|---|---|---|---|
| 1 | **Sort by clicking a column header; several columns at once**, with the order number shown | `ViewBuilder.cs:540` (`sortable: {mode:'multiple', showIndexes:true}`); `gridContext.js:186-189` | **Done.** Click sorts ascending, then descending, then back to the default. Shift+click adds up to 3 keys, numbered. Sorting runs on the server, over every row and not just the page. Keyboard: Enter or Space, and Shift+Enter to add. `aria-sort` is set on the main column. | Now |
| 2a | **Per-column filter menu**: two conditions joined by AND/OR; operators by type (text: equals, contains, not contains, empty; number and date: =, ≠, ≥, ≤, empty; lists: =, ≠) | `ViewBuilder.cs:514-532`, `VueViewBuilder.cs:204-226` | **Done as one "Filtro avançado" panel** instead of a menu in each column. A user adds as many conditions as needed, on any field. Operators: text contains / does not contain / starts with / equals / is empty / is not empty; number and date =, ≠, >, ≥, <, ≤, between (and empty for optional fields); lists and references "is any of" / "is none of"; yes/no. **Intentional difference:** conditions combine with AND. OR is available within a field ("Etapa is Suspect or Prospect"). A free mix of AND/OR is not, because it is hard to read back as chips and rarely used in LD12 (two conditions per column at most). | Now |
| 2b | **Left-bar "Pesquisar" panel**: configured search fields, ranges (`betweendates`, `betweennumeric`) and macros such as `$HOJE` and `$PROFISSIONAL_LOGADO`, all joined with AND | `Web/Scripts/modules/filter.view.js:44-73`; `.ia/vue/vue-leftbar.md:82-155` | The same panel covers the fields and ranges ("between"). Macros (relative dates such as "today" or "this month", and "me") are not built yet. | Macros: next |
| 2c | **Active filters as removable chips**, and "Limpar tudo" | `.ia/vue/vue-grids.md:731-737` | **Done.** Every condition is a chip with ×; "Limpar filtros" clears search, quick filters and conditions. | Now |
| 2d | **Open a list already filtered** from another screen (`filterPreset`) | `vue-grids.md` | **Done, and better:** the sort and every condition live in the URL (`sort=`, `f=`). A filtered list can be bookmarked, shared or linked to, and survives a reload. | Now |
| 3 | **Saved screen setups** ("Configuração", `SIS_FILTRO_GRID`): columns, sort, grouping, filters and search, per User and profile, with one default applied on opening; profile-level saved searches (`SIS_PESQUISA`) | `Web/Scripts/modules/mixins/mixin.search.grid.js:617-700, 1066-1100`; `.ia/vue/vue-pages.md:579-670`; `vue-leftbar.md:98-110` | **Not yet.** Until then, a browser bookmark of the URL keeps a setup. Saved setups need a per-User store, which no module has yet, and a glossary term (proposed: **Saved Filter**, "Filtro salvo": a User's named set of a list's filters and sort, optionally their default for that list; _Avoid_: view, visão, configuração de grid, because a **Layout** is the Tenant's screen arrangement). | Next (P1) |
| 4 | **Column chooser** (show or hide), **resize** and **reorder** columns, kept for the browser session or in a saved setup | `mixin.grid.js:1394-1415, 1775-1790`; `GridColumnMenuComponent.vue:10-68` | **Not yet.** Grid columns per entity and profile are part of the **Layout** (ADR-0019, glossary), set by the Tenant Admin. A personal choice would go with Saved Filters. | Later (P2), with Layout grid columns |
| 5 | **Export to Excel** of every page (refused above 15,000 rows); PDF off by default; no print | `mixin.grid.js:1600-1617`; `gridExport.js`; `headerContext.js:13` | **Done as CSV** on Clients, Matters, Professionals, Time entries and Data Issues. "Exportar" downloads every row with the current filters and sort, up to 50,000 rows. The file uses semicolons and a BOM, so Excel in pt-BR opens it directly, and cells that look like formulas are neutralised. A native `.xlsx` with localised headers needs an OSS library (for example ClosedXML, MIT). | CSV now; XLSX next |
| 6 | **Paging** with numbered pages and "Exibindo x–y de z"; the page size comes from the window height, with no picker | `ViewBuilder.cs:541-545`; `gridContext.js:198` | **Done:** previous/next with "Página x de y", and a page size picker (10/25/50/100) kept in the URL. | Done before |
| 7 | **Totals** row (Vue, opt-in: sum/avg over the whole filter) and **grouping** by dragging columns (opt-in, rare) | `.ia/vue/vue-grids.md:1059-1079, 1236-1293` | Totals: the Timesheet shows totals that follow the filters (time and billable time). Money lists get total tabs (reference-patterns.md). Grouping: not planned for these lists. | Totals with Billing; grouping not planned |
| 8 | **Bulk selection** (checkbox column), only in BackOffice PreFatura/WO grids; no bulk edit on Clientes, Casos or Profissionais | `vue-grids.md:1038-1058` | Not yet. reference-patterns.md already lists it (P2, useful for post-migration clean-up). | Later (P2) |
| 9 | **Quick search** across the visible columns ("contains", case ignored) | `mixin.search.grid.js:274-303` | Each list's search box covers the columns users look for (e.g. Clients: name, trade name, code, CNPJ/CPF). | Done before |
| 10 | Frozen columns; inline edit (Vue); expandable detail rows; tree view | `DefaultClienteView.cs:16`; `vue-grids.md:245-289, 842+` | Not on these lists. Categories and Activity Types edit in place already. | As screens need them |

## How it works

**URL (the contract between the screen and the API):**
- `sort=name,-openedOn`: keys in order; `-` means descending. With no `sort`, the list's default applies.
- `f=field:operator:value`, repeated: every condition must hold. `in`, `notIn` and `between` separate values with commas. Dates are `yyyy-MM-dd` and numbers use a dot.
- Example: `/clients?sort=-openedOn&f=openedOn:between:2024-01-01,2024-12-31&f=stage:in:Prospect,Active&f=name:contains:silva`.

**Server (`src/Platform/Tenancy.Contracts/Lists`):**
- Each list declares its fields once with `ListFields<T>`: name, type (Text, Code, Number, Date, Enum, Boolean, Reference, Instant), and whether it sorts or filters.
- The fields are a **whitelist**: an unknown field, operator or value is a 400 that names the problem. The client never sends a property path or SQL.
- `ListCriteria<T>` applies the conditions and the sort:
  - **in the database**, portable across PostgreSQL and Oracle (ADR-0026): text matching is upper-case `LIKE` with an escape character, so `%` and `_` match literally; values are sent as parameters; `in` becomes ORs (no array parameters).
  - **in memory** for the lists already built there (Professionals, Categories), comparing text the Portuguese way, ignoring case and accents.
- Long text kept in a LOB on Oracle (a time entry's narrative, up to 4,000 characters) offers contains, does not contain, empty and not empty. It is matched with `INSTR`/`strpos` instead of `LIKE … ESCAPE`, and it is never a sort key, because Oracle can't order or compare LOBs.
- Every sort ends with a unique key (the id), so pages never overlap or skip rows.
- Codes and numbers kept as text (client code, matter number) sort by value: "2" comes before "10".
- Status tabs keep counting with every other filter and condition applied.

**Lists and their fields:**

| List | Sortable columns | Advanced filter fields | Export |
|---|---|---|---|
| Clients | code, name, CNPJ/CPF, stage, status, opened on | code, name, trade name, CNPJ/CPF, e-mail, type, stage, opened/closed on, confidential, accepts new matters, data issues | yes |
| Matters | client, number, title, status, opened on | number, title, client code, client name, opened/closed on, active, time entries blocked, expenses blocked, confidential, data issues | yes |
| Professionals | initials, name, category, OAB, login, status, start date | initials, name, display name, OAB, login, category, partner, reviewer, hours per day, start/end date, data issues | yes (never the CPF) |
| Time entries (Timesheet) | date, time, billable, status | date, time (minutes), narrative, activity type, billable, billing status, reviewed | yes (with the matter and professional) |
| Categories, Activity Types | every column | every column | short lists |
| Data Issues | code, legacy value, since, status | legacy value, legacy ID | yes (existing) |

The Professional and the Matter of a time entry live in other modules' tables (ADR-0007). Those columns filter by id (the Matter and Professional pickers) but don't sort. Sorting them would need a read model.

**Performance:** sort keys used on large tables have indexes, added in both migrations (`ListSortIndexes`, PostgreSQL and Oracle):
- `person(name)`: the default sort of Clients and Matters;
- `client(opened_on)` and `matter(opened_on)`;
- `time_entry(worked_on, created_at)`: everyone's time, newest first.

Codes sort by length and then value, which can't use the code index. The sort still runs in the database and stays fast at the expected sizes (tens of thousands of Clients); revisit if a Tenant has far more. Text sort follows the database collation: PostgreSQL's locale on PostgreSQL, `NLS_SORT` on Oracle.

## Next steps

1. **Saved Filters per User** (P1): name a list's filters and sort, choose one as the default, and pick them from the filter bar. Needs the glossary entry above, a per-User store (both migrations) and `/api/saved-filters`.
2. **Relative dates and "me"** in conditions (P1): today, this week, this month, last N days, and the signed-in Professional, like LD12's `$HOJE` / `$PROFISSIONAL_LOGADO` macros.
3. **XLSX export** with headers in the User's language (P2), through an OSS library (ClosedXML, MIT).
4. **Column chooser** (P2), with Layout grid columns (ADR-0019).
5. **Bulk selection and actions** (P2), for clean-up after migration.
6. **Custom Fields** in sort and filter (P2), once Custom Fields have a queryable representation on both databases.
