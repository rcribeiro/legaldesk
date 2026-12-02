# Spec: Home Dashboard (Widgets, Datasets, Custom Widgets)

ADR-0040 decides the model, and `docs/terminology.md` ("Home Dashboard") the wording. The legacy research is `docs/legacy/lddashboard-research.md`, cited below as `RES §n`. Profiles, the Active Profile and Permissions come from ADR-0036; Permission keys are those of `Identity.Contracts.Permissions`.

**Out of this Spec:**
- Managerial analytics (LegalDesk 12's APEX "Gerencial › Dashboard": margins and results);
- Widgets over modules that don't exist yet (Deadlines, Pre-bills, Invoices, valuation);
- notifications;
- e-mailing a dashboard.

Each is listed under "Later Widgets" with what it waits for.

## 1. Concepts

- **Home Dashboard:**
  - The first screen after sign-in (sidebar **Início** / **Home** / **Inicio**). It shows the User's Widgets for their Active Profile, in their order and sizes.
  - Changing the Active Profile switches the Home Dashboard (as in LegalDesk 12, `RES §4`).
- **Widget:** has a stable key (`time.my-hours-target`, or `custom.<key>` for a Custom Widget). It also has:
  - a title and a one-line description, in three languages;
  - a **visual**: `kpi`, `progress`, `bar`, `line`, `stacked-bar` or `list`;
  - the sizes it allows: **S** is a quarter of the width on desktop, **M** a half, **L** the full width;
  - its settings, such as a period;
  - a **link** to the list screen with the same filter.
- **Dataset:**
  - Published by a module. A query over it returns rows of dimensions and measures, `asOf` and `truncated`.
  - Rows are always limited to what the User could list in that module (ADR-0040 §1).
- **Widget Catalogue:** the Widgets available to the User now (ADR-0040 §3).

## 2. Screens

### Home Dashboard

- **Header:**
  - the greeting with the User's first name;
  - the Active Profile;
  - **"Personalizar"**, which enters edit mode;
  - **"Atualizar tudo"**.
- **Grid:**
  - a responsive 4-column grid on desktop, 2 on tablets and 1 on phones (LegalDesk 12 hid the panel on phones; we show it in one column);
  - Widgets keep the User's order, and fill row by row.
- **Each Widget is a `section` with an `h2` title.** Its header has a ⋮ menu: Ver todos, Ver como tabela/gráfico, Atualizar, Remover (edit mode only). Its footer shows "Atualizado às 14:05".
- **States:**
  - **Loading:** a skeleton of the visual's shape, drawn at once from the layout. Data arrives in batches (§7): one request for the Widgets above the fold, and one more each time Widgets below the fold come within 400 px of the viewport (`RES §7`).
  - **Empty:** a sentence that says what would appear and the next step, for example "Nenhum lançamento nesta semana. Lançar horas".
  - **Error:** "Não foi possível carregar este widget. Tentar de novo", without a stack trace. One failing Widget never blocks the others.
  - **No longer available** (the Profile lost the Permission): the Widget disappears from the grid. It stays in the stored layout and comes back with the Permission.
- **Empty Home Dashboard** (a Profile with no default): an explanation, plus **"Adicionar widgets"**.

### Edit mode ("Personalizar")

- **Add widgets:**
  - **"Adicionar widgets"** opens the catalogue: a searchable list (ignoring case and accents, as LegalDesk 12), grouped by area (Tempo, Jurídico, Administração).
  - Each item has its title, its description and a thumbnail of its visual. Widgets already on the dashboard show "Adicionado".
- **Reorder:** drag a Widget by its handle, **or** use "Mover para cima/baixo" in its menu, **or** focus the handle and press Space then the arrow keys (WCAG 2.5.7: a single-pointer and keyboard alternative to dragging). The new position is announced in a live region.
- **Size:** an S/M/L choice, limited to the sizes the Widget allows.
- **Settings:** the Widget's own settings, such as "Período: Esta semana / Este mês".
- **Finishing:** **"Concluir"** saves and confirms with a toast "Área de trabalho salva".
- **Reset:** **"Restaurar padrão do perfil"** asks for confirmation, then resets to the Profile's default.
- **Concurrency:** saving with a stale version (two tabs) gets 409. The screen reloads the stored layout and says so.

### Charts (every visual)

- **Colours:** categorical colours come from `--chart-1..8` in fixed order, by category key, never by rank. A filter never repaints the categories that remain.
- **Categories:** more than 7 fold into "Outros" (server side, `topN`).
- **Legend and labels:** a legend whenever there are 2 or more series; direct labels on at most 4. Text uses text tokens, never the series colour.
- **Tooltip:** shows the formatted value and the category. It is reachable by keyboard: Recharts' `accessibilityLayer`, arrow keys over the points.
- **Table view:** **"Ver como tabela"** swaps the chart for a `table` with the same rows. Its choice is kept in the Widget's settings.
- **Summary:** each chart has `role="img"` and an `aria-label` summary built from the data, for example "Horas por caso neste mês: Consultoria Fictícia 12 h 30 min, maior valor; 5 casos". The summary is also in the Widget's `aria-describedby`.
- **Status:**
  - The DS colours only: success, warning, danger.
  - Always with an icon and a label: ✓ "Na meta", ⚠ "Abaixo do esperado".
- **Formats:** hours as `h:mm` in all three languages, and "16 h 30 min" in summaries. Counts and money are formatted by `useI18n`.
- **Rules:** no dual axes; no pie charts for more than 3 categories (use bars); no animation under `prefers-reduced-motion`.

### Tenant Admin › Widgets (slice 2)

- **The list of Custom Widgets** shows: title, Dataset, visual, Profiles it is offered to, and its state in the configuration draft or published.
- **The editor is a form, never a query box.** Its fields:
  1. **Conjunto de dados:** the Datasets the admin's Profile may use.
  2. **Filtro:** a Condition. It can be built with field/operator/value rows, or typed as CEL with the same field paths as Layout Conditions. It is checked live by the browser engine and again on the server.
  3. **Agrupar por:** zero to two dimensions. A date dimension takes a grain (day, week or month).
  4. **Medida:** count, or sum/average of a measurable field.
  5. **Período:** relative to today, such as "Este mês", "Últimos 12 meses" or "Ano até hoje". It applies to the Dataset's date field.
  6. **Visual and top N:** only the visuals that fit the shape are offered.
  7. **Título e descrição** in pt-BR, en and es (all required).
  8. **Oferecer apenas aos perfis** (optional): it only ever narrows availability.
- **Preview:** shows the Widget live with the admin's own scope, labelled "Prévia com os seus dados".
- **Saving** goes to the configuration draft; **publishing** makes the Widget available. Versions and rollback are those of ADR-0019.

### Tenant Admin › Área de trabalho padrão (slice 2)

For each Profile, the default list of Widgets with sizes, edited like the Home Dashboard's edit mode and saved in the configuration (`homeDashboards`). Built-in Profiles start with the defaults in §5.

## 3. API

| Method and path | Who | Does |
|---|---|---|
| `GET /api/dashboard` | any User | The layout for the Active Profile: `{ profile, version, isDefault, widgets: [{ key, size, settings }] }`. Without a stored layout it returns the Profile default (`isDefault: true`, `version: 0`). Widgets not in the catalogue are left out of the response but kept in storage |
| `PUT /api/dashboard` | any User | Saves `{ version, widgets }` for the User and Active Profile. Refuses `widget-not-available`, `duplicate-widget`, `invalid-size`, `invalid-setting` and `too-many-widgets` (more than 24). A stale version gets 409 |
| `DELETE /api/dashboard` | any User | Resets to the Profile default |
| `GET /api/dashboard/catalogue` | any User | The Widget Catalogue: key, title, description, area, visual, sizes, default size, settings schema |
| `POST /api/dashboard/data` | any User | **The one data request per batch** (§7). Body: `{ widgets: [{ key, settings }], refresh }`, at most 24 keys. Runs every Widget for the session's User and **streams** one result per Widget as soon as it is ready (`application/x-ndjson`): `{ key, asOf, data, link }`, or `{ key, error }`. `data` is a `DatasetResult` or the Widget's own shape. Per-key errors: `unknown-widget`, `widget-not-available`, `timeout`, `failed`, `refresh-too-soon` (more than one `refresh` per Widget every 10 seconds). A per-key error never fails the other keys, and the HTTP status is 200 unless the request itself is invalid. **No field names a User, Professional, Profile or scope.** Retrying one Widget is the same request with one key |
| `GET /api/dashboard/datasets` | `configuration.manage` | Datasets the admin may use, with fields, roles, types and labels (slice 2) |
| `POST /api/dashboard/preview` | `configuration.manage` | Runs a draft Custom Widget with the admin's scope (slice 2) |

The layout table `home_dashboard_layout` holds:
- `user_login` and `profile_id` (unique together);
- `widgets` as a JSON column (`JsonColumn`);
- a version (`IVersioned`) and audit columns.

It needs migrations for PostgreSQL and Oracle (ADR-0026).

## 4. Built-in Widgets of slice 1 and their Datasets

All dates are the Tenant's calendar (Brasília until the Tenant Setting exists, as in ADR-0034). "Working day" means Monday to Friday until the holiday calendar exists (**decided**, §10.1). Holidays arrive with that calendar, which the timesheet cut-off rules also need (ADR-0042, PR #49). Minutes are integers; targets are decimals; display rounds half up to the whole minute.

### Dataset `time-entries` (TimeExpense, Live)

- **Permission:** `time-entries.record`, or `time-entries.view-all`.
- **Scope:** exactly the `GET /api/time-entries` rule. The User's own Professional's entries; every entry with `time-entries.view-all`.
- **Fields:**

  | Role | Fields |
  |---|---|
  | Dimensions | `workedOn` (date), `professional`, `matter`, `client`, `activityType`, `billable`, `billingStatus`, `onPreBill` |
  | Measures | `minutes` (sum, average), count |

### Dataset `professional-days` (TimeExpense, Live)

- **Same Permission and scope as `time-entries`.**
- **Each row is one working day** of one Professional in the period, from the start of their first Professional Period and not after the Professional's end date. Its columns:
  - `expectedMinutes` = that day's period `dailyHours × 60`;
  - `recordedMinutes`;
  - `missingMinutes` = `max(0, expected − recorded)`.
- **Code:** `HoursTarget` in `TimeExpense.Domain`, unit-tested. It reads `Professional.PeriodFor(day)`, never the current values (ADR-0033).

### Datasets `data-issues` (DataIssues) and `migration-runs` (Migration)

- **`data-issues`:**
  - **Permission:** `data-issues.manage`.
  - **Dimensions:** `entity`, `code`, `status`, `createdOn`. **Measure:** count.
- **`migration-runs`:**
  - **Permission:** `migration-report.manage`.
  - **One row per run:** kind, started, finished, finished-ok, problem and warning counts, accepted (and by whom and when).
  - **No personal data**, as in the report (ADR-0025).

### Widgets

| Key | Title (pt-BR / en / es) | Visual, sizes | Data | Extra Permission | Link |
|---|---|---|---|---|---|
| `time.my-hours-target` | Minhas horas x meta / My hours vs target / Mis horas vs. meta | progress; S, M | My recorded minutes and my Hours Target for the period (setting: **Esta semana** default, **Este mês**). The bar shows recorded against the full-period target, with a tick at the target to date (working days up to and including today). Status: "Na meta" when recorded ≥ target to date, else "Abaixo do esperado" and the minutes behind | — (needs the User's own Professional; without one the Widget isn't offered) | Timesheet, same week or month |
| `time.missing-time` | Timesheets atrasados / Missing time / Horas faltantes | list; S, M | My past working days with Missing Time in the **Missing Time window** (below). Newest first, with date, recorded and missing; at most 8, then "+ n dias" | — (own Professional) | Timesheet on that day |
| `time.my-hours-by-matter` | Minhas horas por caso / My hours by matter / Mis horas por asunto | bar (horizontal); M, L | My minutes this month by Matter, top 7 + Outros | — (own Professional) | Time entries list filtered by month (and Matter on a bar) |
| `time.unbilled` | Horas não faturadas / Unbilled time / Horas no facturadas | kpi + bar; M, L | Billable, Unbilled entries not on a Pre-bill: the total `h:mm`, the number of Matters, and minutes by Client (top 7 + Outros). **Hours only:** the value needs rates (Billing) | `time-entries.view-all` | Time entries list, `billable=true&status=Unbilled` |
| `admin.data-issues` | Pendências de cadastro / Data issues / Pendientes de registro | kpi + bar; M, L | Open Data Issues: total, and by code (top 7 + Outros), with the code's label from the Data Issues screen | — (Dataset's) | Data Issues list filtered by code |
| `admin.migration-status` | Situação da migração / Migration status / Estado de la migración | list; M | The latest Readiness Scan and the latest Pre-load: when, ok or not, problems (blocking) and warnings, accepted or not. A status badge with an icon: ✓ "Aceita", ⚠ "Pronta para aceite", ✕ "Com problemas" | — (Dataset's) | Migration Report |
| `billing.billing-issues` | Pendências de faturamento / Billing issues / Pendientes de facturación | kpi + bar; M, L | Open Billing Issues: total, and by code (top 7 + Outros), with the code's label from the Billing Issues screen (added with that screen, `billing-arrangements.md` §13a) | — (Dataset's; `billing-issues.view`) | Billing Issues list filtered by code |

### Billing-clerk and admin Widgets as built (PR 5, 2026-11-30)

- **`time.unbilled`:** every date (no period). The `time-entries` Dataset groups by `client` and measures `minutes` and `matters` (the distinct Matters of a row, available with a `matter` or `client` grouping). Its link is `/time-entries?range=all&professionalId=all&f=billable:eq:true&f=billingStatus:in:Unbilled&f=onPreBill:eq:false`: the time entries list gains the `onPreBill` filter (API `ListFields` and the advanced filter) and the Timesheet an "all dates" view (`range=all`: no day tiles, the total of the whole filtered list), so the list shows the Widget's total. Bars per Client have no link yet: the Timesheet doesn't filter by Client in the browser.
- **`admin.data-issues`:** bars per record type and wording (`entity:wording`): codes that share a wording on the Data Issues screen (every `truncated-*`; the two payor address codes) are folded on the server before the top 7, like that screen's type chips. A bar links to `/data-issues?entity=…&status=Open&code=…`; the truncated bar to `…&f=code:startsWith:truncated-` (the list's advanced filter gains `code`); the payor address pair, which no single filter selects, to the record type's open issues. The Dataset's `createdOn` groups by the stored `data_issue.raised_on` (the Tenant's day of `raised_at`, set with it and backfilled by the migration on both databases), so days, weeks and months bucket the same on PostgreSQL and Oracle. It is not a list field: the list already has `raisedAt`.
- **`admin.migration-status`:** the latest *finished* run of each kind (Readiness Scan, Pre-load, Delta), as the Migration Report's "latest". Per run: records migrated (created + updated + merged), rows left behind (problems), warnings (Intentional Divergences applied). Status: ✓ "Aceita" (with the name typed and the date); ⚠ "Pronta para aceite" only when the Migration Report's own rule (`MigrationReportService.BlockedBy`) lets it be signed now; ⓘ "Substituída por uma execução mais recente" (`newer-run`) or "Execução mais recente em andamento" (`run-in-progress`) for a clean run a newer Pre-load or Delta blocks; ✓ "Sem problemas" (a Readiness Scan with nothing left behind; scans are never signed); ✕ "Com problemas".
- **Queries:** `admin.data-issues` 1, `admin.migration-status` 2 (runs with sign-offs, then at most three summaries), `time.unbilled` 2 while the Matters with unbilled time fit one Legal lookup (500 ids); above that the Client labels take one more query per 500 Matters, and the Dataset logs a warning. PR 6's performance test on the large Tenant must cover this case; the remedy is §7.5's worker summary (slice 3).
- **Indexes** (both databases): `time.unbilled` reads the covering index `time_entry (billing_status, billable, on_pre_bill, matter_id, duration_minutes)` instead of §7.8's `(billing_status, billable, worked_on)`, since it has no period. `data_issue (status, code)` is not added: the existing `(status, entity, code)` serves the Widget's open issues by kind. `time_entry (professional_id, worked_on)` already existed.
- **Customised layouts:** the old "pendências de cadastro" card on Home is gone. A Tenant Admin whose stored layout predates `admin.data-issues` doesn't get it added: they add it from the catalogue (the guide says so).
- **Billing Coverage:** a "not covered" count from Billing's Billing Issues waits for PR #77 (Billing Arrangements); it is not in this PR.

### The Missing Time window (decided 2026-11-29)

The window covers the working days the Professional can still complete, and never today or a future day.
- **With a Cut-off** (ADR-0042, once built):
  - The window starts at the **first day of the Professional's earliest open period**, counting periods reopened for that Professional by a Cut-off Unlock while the unlock lasts. It ends **yesterday**.
  - A day is open when no enabled period kind has closed it, tolerance included, in the Professional's office calendar (ADR-0042 §1-§2). Days already closed are left out, because the Professional can no longer fix them.
  - The window never starts before the Professional's first Professional Period.
- **Until a Cut-off exists:** the month of yesterday, from the 1st (or the first Professional Period, if later) up to yesterday. On the 1st of a month, it is the whole previous month.
- **Exemptions don't widen it.** A User's exemptions (`time-entries.closed-period`) don't change the window: it describes the Professional's timesheet, not what the User may do.
- **Compared with LegalDesk 12.** The legacy always uses the month of yesterday up to yesterday, and ignores the cut-off (`RES §2`, re-checked 2026-11-29: `WorkingAreaController.cs:414-421`, `PeriodoCorteHelper.cs:330-375`).
  - Until the Cut-off exists, the result is the same.
  - After it, leaving out closed days, and covering earlier open days of a period that crosses a month, is an Intentional Divergence, listed in the Spec of the Cut-off slice.

## 5. Defaults per built-in Profile

Built-in Profiles as seeded by ADR-0036 (`BuiltInProfilesSeed`): the pt-BR name, then the `built_in_key` in brackets.

| Profile | Its relevant Permissions | Default Widgets (size) |
|---|---|---|
| Advogado (`lawyer`), Paralegal (`paralegal`), Estagiário (`trainee`) | `time-entries.record` | `time.my-hours-target` (S), `time.missing-time` (S), `time.my-hours-by-matter` (M) |
| Sócio revisor (`partner`) | `time-entries.record`, `time-entries.view-all` | `time.my-hours-target` (S), `time.my-hours-by-matter` (M), `time.unbilled` (L) |
| Faturista (`billing-clerk`) | `time-entries.view-all` | `time.unbilled` (L) |
| Administrador (`administrator`) | all | `admin.migration-status` (M), `admin.data-issues` (M) |
| Secretariado (`secretary`), Somente consulta (`read-only`) | | none yet: the empty state offers the catalogue |

**How defaults are stored and kept valid:**
- A migration seeds the defaults into the configuration's `homeDashboards`, keyed by Profile id, only for rows whose `built_in_key` still exists. This is the same rule ADR-0036 uses for granting new Permissions.
- A Tenant may rename or change those Profiles, so a default lists only the Widgets the Profile can still see.
- If a Tenant removes a Permission from a Profile, the Widget that needs it is skipped, not shown broken.

### Later Widgets (not in slice 1)

| Widget | Waits for | Profiles |
|---|---|---|
| Upcoming Deadlines (mine, next 7 days; overdue) | Deadlines module | lawyer, paralegal, partner |
| Pre-bills to review (where I am the reviewer, by due date) | Billing: Pre-bill | partner, billing-clerk |
| Unbilled time **value** (WIP) | Billing: valuation and rates | partner, billing-clerk |
| Realization | Billing Spec definition (open question 4) | partner |
| Team hours vs target (my Work Group) | Work Groups (`docs/specs/professionals.md` open question 8) | partner |
| New Matters by month | slice 2, as the example Custom Widget over a `matters` Dataset | partner, administrator |
| Receivables aging | Receivables | partner, billing-clerk |

## 6. Custom Widget definition (slice 2)

Stored in the configuration document under `widgets`, for example:

```json
{
  "key": "new-matters-by-month",
  "dataset": "matters",
  "filter": "matter.status == 'Open'",
  "groupBy": [{ "field": "openedOn", "grain": "month" }],
  "measure": { "kind": "count" },
  "period": "last-12-months",
  "visual": "bar",
  "topN": null,
  "title": { "pt-BR": "Novos casos por mês", "en": "New matters by month", "es": "Nuevos asuntos por mes" },
  "description": { "pt-BR": "…", "en": "…", "es": "…" },
  "profiles": null
}
```

The configuration validator returns `ConfigurationProblem`s, path-qualified like Layout problems:

| Code | When |
|---|---|
| `unknown-dataset` | The Dataset does not exist |
| `field-not-groupable` | A group-by field can't group |
| `field-not-measurable` | The measure's field can't be measured |
| `condition-not-translatable` | The filter uses something outside the translatable subset: function calls other than `startsWith`/`contains`, arithmetic, host functions |
| `visual-shape-mismatch` | The visual doesn't fit the data: `line` without a date dimension, `kpi` with a group-by, `stacked-bar` without two dimensions |
| `missing-translation` | A title or description is missing a language |
| `unknown-profile` | A Profile in `profiles` does not exist |
| `duplicate-key` | The key is already used |

A published Custom Widget whose Dataset field was removed shows the error state with "Este widget precisa ser revisto pela administração". The Tenant Admin's list flags it.

## 7. Performance and freshness (requirements decided 2026-11-29)

The home screen must stay fast even with many Widgets. These are requirements, tested in CI (§11, PR 6).

### Budget

Measured on the **large synthetic Tenant**: 200 Professionals, 3 years of entries, about 5 million Time Entries, 50,000 Matters and 20,000 Data Issues. The layout has the **maximum of 24 Widgets**, 6 of them above the fold on a 1440×900 screen. Times are at **p95**, with a warm server and a cold Widget cache.

| What | Budget |
|---|---|
| Layout response (`GET /api/dashboard`) | ≤ 150 ms |
| First paint of the screen with every Widget's skeleton in place, from navigation | ≤ 1.0 s |
| Every above-the-fold Widget showing data, from navigation | ≤ 2.0 s |
| One Widget computed on the server | ≤ 500 ms |
| The whole above-the-fold batch on the server (Widgets in parallel) | ≤ 800 ms |
| Database queries per Widget | ≤ 2, no N+1 (asserted by an EF Core interceptor) |
| Home Dashboard JavaScript, including Recharts, loaded only on this route | ≤ 150 kB gzip |

### Design

1. **One batched request per screen load.**
   - The browser gets the layout, draws every skeleton at once, then sends **one** `POST /api/dashboard/data` with the above-the-fold Widgets.
   - Widgets below the fold are batched as they come within 400 px of the viewport, one request per scroll batch, never one per Widget.
   - "Atualizar tudo" is one batch with `refresh: true`.
2. **One slow Widget never blocks the others.**
   - The server runs a batch's Widgets in parallel, each in its own DI scope and `DbContext`, at most 6 at a time per request and a bounded number per Tenant.
   - It **streams** each result as it finishes, so the browser renders each Widget on arrival.
   - Each Widget has a **3 s timeout**. Past it, that key returns `timeout`, its query is cancelled, and the Widget shows "Demorou demais. Tentar de novo" with a retry that sends a one-key batch. The rest of the screen is unaffected.
3. **Shared work in a batch.** Widgets that ask the same Dataset query, with the same filter, period and scope, run it once. `time.my-hours-target` and `time.missing-time` share the `professional-days` rows of the month.
4. **Server cache per scope.**
   - Results are cached in `IMemoryCache` for 60 s, where the Dataset allows it. The key is (Tenant, Widget, configuration version, settings, scope key). The scope key is the Professional for own-scoped Datasets, or the Permission set for broader ones (ADR-0040 §5).
   - Cache entries are never shared across scope keys.
   - `refresh` bypasses the cache, rate-limited per Widget.
5. **Pre-aggregation.**
   - When a Dataset misses its budget on the large Tenant, the module adds a summary table kept by the worker (ADR-0040 §5), keyed by the dimensions that scope it. For example, `time_entry_day_summary` holds (professional, matter, day, billable, billing status) → minutes.
   - The worker updates it from an outbox after commits and rebuilds it nightly.
   - The Dataset then declares `Summarised(≤ 5 min)`, and the Widget shows its real "Atualizado às …".
6. **Client.**
   - The layout response is cached in the browser for the session, and revalidated in the background.
   - Requests are cancelled on navigation (`AbortController`). Results that come back after a newer request are dropped (`RES §7`).
   - Charts render only when their data arrives.
   - The Recharts chunk loads with the route, in parallel with the layout request.
7. **Limits.** At most **24 Widgets** per layout (`too-many-widgets`) and **24 keys** per batch. A list Widget returns at most 8 rows plus a count, and a chart at most 7 categories plus "Outros", so the payload stays small.
8. **Indexes for slice 1** (both databases): `time_entry (professional_id, worked_on)`, `time_entry (billing_status, billable, worked_on)`, `data_issue (status, code)`.
9. **Logging.** A Widget over budget or timed out is logged and measured (OpenTelemetry) with its key, Tenant and duration, never with parameters that carry personal data.

## 8. Acceptance Examples

**Synthetic Tenant:**
- **Professionals:** BF (Bruno, `bruno.lawyer`, Active Profile Advogado, 8 h/day since 2026-01) and CF (Carla, no sign-in, 6 h/day since 2026-12).
- **Users:** `ana.admin` acts as Administrador; `fabio.billing` acts as Faturista, which holds `time-entries.view-all`.
- **Data:** Client "Empresa Fictícia Ltda" with Matters "Consultoria Fictícia" and "Contencioso Fictício".
- **Today:** Wednesday 2026-12-09.

1. **Default layout.** Bruno, with no stored layout, gets `isDefault: true` with `time.my-hours-target`, `time.missing-time` and `time.my-hours-by-matter`. Ana gets `admin.migration-status` and `admin.data-issues`.
2. **Hours vs target, week.** Bruno recorded 8:00 on Monday, 6:30 on Tuesday and 2:00 today.
   - Recorded: 16:30.
   - Week target: 40:00 (5 × 8 h).
   - Target to date: 24:00, from Monday to Wednesday.
   - Status: "Abaixo do esperado", 7:30 behind.
   - The summary reads "16 h 30 min de 40 h nesta semana".
3. **Period change.** For December with the same data, the target is 23 working days × 8 h = 184:00, and the target to date is 7 × 8 = 56:00.
4. **Target from the Professional Period.** Carla's first period starts in 2026-12 with 6 h/day, so her December target is 23 days × 6 h = 138:00 (asserted on `HoursTarget`; she has no sign-in, so no Home Dashboard shows it). Nothing is expected before the Professional's start day, though the first period starts on the 1st of that month (walkthrough I-08): a Professional who started on 26/11 has a November target from 26/11 only. A User without a Professional doesn't find `time.my-hours-target` in the catalogue.
5. **Missing time.** Bruno has 7:00 on 2026-12-01, nothing on 2026-12-02, and 8:00 on 2026-12-03 to 2026-12-04. Today is excluded.
   - The list shows 2026-12-08 (1:30 missing), 2026-12-02 (8:00 missing) and 2026-12-01 (1:00 missing).
   - Weekend days never appear.
   - (2026-12-07 has 8:00 recorded, so it is not listed.)
6. **First of the month.** On 2026-12-01, `time.missing-time` shows November's working days.
7. **Hours by Matter** (separate data). Bruno has 10:00 on "Consultoria Fictícia" and 6:30 on "Contencioso Fictício" this month. Two bars, the longest first. With 9 Matters, 7 bars and "Outros" carry the rest, and the total equals the month's minutes.
8. **Scope parity.** `fabio.billing` sees `time.unbilled` with every Professional's billable Unbilled entries. Its total equals `GET /api/time-entries?billable=true&status=Unbilled` summed for him. For Bruno (no `view-all`), `time.unbilled` is not in the catalogue, and a batch that asks for it returns `{ key: "time.unbilled", error: "widget-not-available" }`, while the other keys in that batch return their data.
9. **No identity from the request.** Bruno sends a batch for `time.my-hours-target` with `settings: { professionalId: <Carla> }` and the query string `?professionalId=<Carla>&prof_id=<Carla>`. He gets his own data. Unknown settings are refused (`invalid-setting`) and query parameters are ignored; a test asserts both.
10. **Lost Permission.** In Tenant Admin › Perfis, Ana removes `time-entries.view-all` from Faturista.
    - `time.unbilled` disappears from Fábio's Home Dashboard, and his stored layout still lists it.
    - When the Permission returns, it reappears in the same position.
11. **Layout save and conflict.**
    - Bruno moves `time.my-hours-by-matter` first, sets it to L and saves (version 1).
    - A save from a second tab with version 0 gets 409.
    - Adding `time.unbilled` gets 422 `widget-not-available`.
    - Adding the same Widget twice gets `duplicate-widget`.
12. **Reset.** `DELETE /api/dashboard` returns Bruno to Advogado's default, and `isDefault` is true.
13. **Data Issues.** With 3 open `invalid-cpf`, 1 open `possible-duplicate-person` and 2 accepted, `admin.data-issues` shows 4 open in two bars. The bar links to `/data-issues?code=invalid-cpf&status=open`.
14. **Migration status.**
    - A finished Pre-load with 0 problems and no acceptance shows ⚠ "Pronta para aceite".
    - After `POST …/acceptance` it shows ✓ "Aceita" with the name and date.
    - A Pre-load with problems shows ✕ "Com problemas" and the count.
15. **As of and refresh.** Each result has `asOf`, and the footer says "Atualizado às 14:05".
    - Two refreshes of a Widget within 10 s: the second returns `refresh-too-soon` for that key.
    - The Widget keeps its data and says "Aguarde alguns segundos".
16. **Accessibility.**
    - Each Widget is a region with a heading.
    - The bar chart's table view has one row per bar with the same values.
    - Keyboard reordering moves a Widget and announces "Movido para a posição 1 de 3".
    - The chart colours pass the palette validator in both themes (CI).
17. **Custom Widget (slice 2).**
    - Ana creates "Novos casos por mês" over `matters` (filter `matter.status == 'Open'`, monthly, last 12 months, bar) and publishes it.
    - Bruno finds it in the catalogue. Confidential Matters he can't list are not counted (parity with `GET /api/matters`).
    - The filter `matter.title.size() > 3` is refused with `condition-not-translatable`.
    - A `line` visual with no date dimension is refused with `visual-shape-mismatch`.

18. **No other User's dashboard.**
    - Bruno calling `GET /api/dashboard?login=ana.admin` gets his own layout.
    - No endpoint takes a User, Profile or Professional.
    - `PUT` writes only the session's (User, Active Profile).
    - After Bruno switches his Active Profile, `GET` returns that Profile's layout.
19. **Missing Time with a Cut-off** (once ADR-0042 is built). The Tenant has a weekly cut-off with periods from Monday to Sunday (ending the day before Monday) and tolerance 0. Today is Wednesday 2026-12-09, with Example 5's data.
    - The open period is 2026-12-07 to 2026-12-13, so the window is 2026-12-07 to 2026-12-08. The list shows only 2026-12-08 (1:30 missing); 2026-12-01 and 2026-12-02 are closed and left out.
    - With a Cut-off Unlock of the week from 2026-11-30 for Bruno, valid until 2026-12-11, the window starts on 2026-11-30, and 2026-12-01 and 2026-12-02 are listed again.
20. **A slow Widget doesn't block the rest.** A test Dataset that waits 4 s sits in a batch with `time.my-hours-target` and `admin.data-issues`.
    - The two real results are streamed first, within budget.
    - The slow key returns `timeout` after 3 s and its query is cancelled.
    - The screen shows retry on that Widget only.
21. **One request per screen load.** Opening the Home Dashboard with 24 Widgets, 6 above the fold, sends exactly one `GET /api/dashboard` and one `POST /api/dashboard/data` with 6 keys (Playwright counts the requests). Scrolling to the end sends at most 3 more batches, and never a request per Widget.
22. **Shared query and scoped cache.**
    - In one batch, `time.my-hours-target` (month) and `time.missing-time` run the `professional-days` query once (counted by the interceptor).
    - Fábio's cached `time.unbilled` result is never served to a User with another Permission set or Professional. Asserted by computing it for two scope keys in turn, with different data.

### Coverage of LegalDesk 12's permission gaps (mandatory, `RES §6`)

| Legacy gap | Fixed by | Examples |
|---|---|---|
| The panel's User comes from the URL (`ByUser/{uuid}`) | Layout and data use the session's User and Active Profile only | 18 |
| Widget data by id with no check that the widget was offered to the User | Availability is checked for every key of every batch | 8, 10, 11 |
| Client parameters override server context (`prof_id`) | No request field or parameter names a User, Professional, Profile or scope; unknown settings are refused | 9 |
| Widget SQL bypasses row scope and confidentiality | Datasets apply the module's list-screen scope, with parity tests | 8, 17 |
| Cached data could cross Users (a new risk once caching is added) | Cache keyed by scope | 22 |

## 9. Decided from the legacy code (no Domain Expert question needed)

- **Selection per User and profile, offered per profile, reset to a default:** `RES §4`, `§5`.
- **Hours against target:**
  - daily hours × working days, from the entry date;
  - all recorded time, billable or not;
  - week, month or year-to-date choices (`RES §2`, `WA:637-685`).

  The year-to-date option is deferred: a year's target needs holidays to be meaningful.
- **Missing time:** a day with less than the daily hours, and a day with nothing recorded counts in full (`WA:384-460`). The legacy paging defect, where worked days beyond the first page are reported as fully late, is not reproduced. It is a Suspect in `RES §2`.
- **Item and list links** (`dsh_acao` 'contextual'/'todos'): every Widget links to its list with the filter in the URL.

## 10. Questions for the Domain Expert (1 and 2 decided by the owner)

1. **Holidays in the Hours Target and Missing Time. Decided (owner, 2026-11-29).**
   - Monday to Friday until the holiday calendar exists, with "sem feriados" in the field help. This is a temporary Intentional Divergence (LegalDesk 12 excludes the office's holidays, `WA:661, 671-673`).
   - Holidays come with the calendar, which the timesheet cut-off rules also need (ADR-0042 consequences). The Widgets switch to it without any change of their own.
   - *Done (2026-11-30):* `IWorkingDays` is `CalendarWorkingDays` (the Tenant's business days, Firm Holidays excluded) and `IOpenPeriods` is `CutoffOpenPeriods` (the first day no Cut-off kind has closed, earlier when a Cut-off Unlock reopens the Professional's days; the month of yesterday while no Cut-off is on). Example 19 runs in `TimeWidgetsApiTests`.
2. **The Missing Time window. Decided (owner, 2026-11-29):** the Professional's open cut-off period up to yesterday, never future days. Until a Cut-off exists, the month of yesterday up to yesterday. See "The Missing Time window" in §4.
3. **Billable target.** LegalDesk 12 has an unseeded billable-hours gauge against a Category target (`RES §2`), and the professionals research found no reader of `META_HORAS`/`META_PADRAO` in the product.
   - Do firms need a separate billable-hours target per Category or Professional?
   - If yes, it is a new Professional Period field, not a Widget setting.
4. **Realization and WIP.** These are defined in the Billing Specs, not here:
   - which realization rates: worked to billed, billed to collected, or both;
   - whether WIP is valued at standard rates or at the Matter's agreed rates.

   Checked: the LegalDesk 12 home widgets have none (`RES §2`). The managerial APEX application derives results from PL/SQL processing (`RES §1`, `§7`).

## 11. Delivery plan (PR-sized)

Slice 1 is the framework and six Widgets over data that exists today. It builds on ADR-0036 (on main): catalogue resolution reads `IAccess` and `AccessSnapshot`, and the endpoints use `RequirePermission`.

| # | PR (label) | Contents | Tests |
|---|---|---|---|
| 1 | Dashboard module and contracts (`internal`) | `src/Platform/Dashboard` and `Dashboard.Contracts`:<br>• `IDataset`, `IWidgetDefinition`, `DatasetQuery`/`DatasetResult`<br>• catalogue resolution from `AccessSnapshot`<br>• `home_dashboard_layout` with PostgreSQL and Oracle migrations<br>• `GET/PUT/DELETE /api/dashboard`, `GET /api/dashboard/catalogue`, and the streamed batch `POST /api/dashboard/data` with per-Widget parallelism, 3 s timeouts and per-key errors<br>• `ModuleRegistration` order; architecture test: every `IDataset` has a scope-parity test | API tests 1, 9, 18, 20 (with fake Datasets), 10, 11, 12; module-order test |
| 2 | Charts foundation (`internal`) | Add `recharts` (MIT) and shadcn `chart.tsx`, with `lucide-react` imports replaced by `<Icon>`. `--chart-1..8` light and dark in `tokens.css`; the palette validator in `make lint` next to `check-contrast.mjs`. Visual components: `KpiTile`, `ProgressTarget`, `BarWidget`, `ListWidget`, each with a table view, summary, skeleton, empty and error states | Unit tests for the summaries and the "Outros" fold; palette check in CI |
| 3 | Home Dashboard screen (`feature`) | `web/src/features/home-dashboard`:<br>• the grid with skeletons from the layout, one batch above the fold and lazy batches below it, streamed rendering, retry per Widget, and dropping stale results;<br>• edit mode (add, remove, keyboard and drag reorder, size, settings), reset, 409 handling;<br>• the Feature Guide (pt-BR, en, es), Guided Tour and field help;<br>• Playwright e2e | Examples 1, 11, 12, 16, 21 (e2e) |
| 4 | Time Widgets (`feature`) | TimeExpense:<br>• `HoursTarget` domain service and the Missing Time window (the month of yesterday until the Cut-off exists, behind an `IOpenPeriods` seam that the Cut-off slice fills; Example 19 then runs)<br>• `time-entries` and `professional-days` Datasets<br>• `time.my-hours-target`, `time.missing-time`, `time.my-hours-by-matter`<br>• indexes and migrations (both databases) | Examples 2-7, 9; `HoursTarget` unit tests (period changes mid-month, end date, 7.5 h/day) |
| 5 | Billing-clerk and admin Widgets, Profile defaults (`feature`) | `time.unbilled`; `data-issues` and `migration-runs` Datasets with `admin.data-issues` and `admin.migration-status`; built-in Profile defaults (§5) | Examples 8, 10, 13, 14 |
| 6 | Freshness and performance (`internal`) | Scope-keyed cache, shared queries within a batch, `asOf`, `refresh` rate limit. The large synthetic Tenant generator. **Performance tests:**<br>• on every PR touching Dashboard or a Dataset: query-count assertions per Widget, and the server batch budget on a medium Tenant;<br>• nightly: the full §7 budget on the large Tenant, with a Playwright trace for first paint and above-the-fold time, failing the run above budget | Examples 15, 22; performance tests |

**Slice 2: Custom Widgets** (Widgets and KPIs created by Tenant Admins). These come **after slice 1 ships**, as decided on 2026-11-29. Slice 1 has only built-in Widgets.
- **PR 7:** CEL to EF translation of the translatable subset (ADR-0023), with conformance cases in `tests/conformance/` run on both databases.
- **PR 8:** the `widgets` and `homeDashboards` configuration sections, the validator (§6), and `GET /api/dashboard/datasets` and `POST /api/dashboard/preview`.
- **PR 9:** the Tenant Admin › Widgets editor, with its Feature Guide.
- **PR 10:** the `matters` Dataset and the example "Novos casos por mês".
- **PR 11:** the Tenant Admin › Área de trabalho padrão editor.

**Slice 3:** worker summaries for any Dataset over its budget, then the "Later Widgets" as their modules land.
