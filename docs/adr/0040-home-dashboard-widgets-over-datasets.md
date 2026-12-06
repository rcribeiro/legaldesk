# Home Dashboard: Widgets over module Datasets, permission-scoped, no SQL

> **Note (2026-12-05):** a mention of another product as a UX reference was removed from this ADR. The decision is unchanged; the interaction patterns are now described as LegalDesk's own in `docs/ux/reference-patterns.md`.

The product owner wants KPIs and charts on the home screen. Each User picks Widgets from a catalogue, and Tenant Admins can define new Widgets when they need them. LegalDesk 12 does this with LDDashBoard (`docs/legacy/lddashboard-research.md`):

- a widget is raw SQL or an HTTP call stored in 16 `DSH_*` tables, plus a React file;
- only developers can create one, and they did so per customer (`Cfg/widgets/*.sql`);
- widget data is fetched by id, with no check that the User may see that widget;
- client-sent parameters can replace the signed-in Professional (§6 of the research).

None of that can carry over:

- raw SQL in configuration breaks ADR-0003 and ADR-0019 ("Tenants never write SQL or code");
- per-customer widget files break ADR-0009;
- a widget that bypasses the module's visibility rules leaks data.

Profiles, the Active Profile, Permissions (the catalogue of ADR-0036 §8) and `AccessSnapshot` are those of ADR-0036.

## Decision

1. **A Widget reads a Dataset, never a table.**
   - A **Dataset** is a read model that a module publishes through `Dashboard.Contracts` (`IDataset`). It declares:
     - its **fields**: each can filter, group (dimensions, including dates by day, week or month) or be measured (count, sum, average);
     - the **Permission** needed to use it (ADR-0036);
     - its **row scope**, applied by the module from the User's `AccessSnapshot` with the **same code as the module's list endpoint**. For example, Time Entries are the User's own unless the Profile holds `time-entries.view-all`, and confidential Matters stay hidden.
   - The Dashboard module never queries another module's tables (ADR-0007). It calls `IDataset.QueryAsync(DatasetQuery, AccessSnapshot)`. The module runs the query in EF Core LINQ, portable to PostgreSQL and Oracle (ADR-0026). Money and minutes stay `decimal` and integers to the response.

2. **Two kinds of Widget, one Widget Catalogue.**
   - **Built-in Widgets** are written by modules in code (`IWidgetDefinition`). They have titles and help in `defineMessages` (three languages), and a React renderer when they need more than the standard visuals, such as the Hours Target progress.
   - **Custom Widgets** are defined by a Tenant Admin (a User whose Active Profile holds `configuration.manage`) in the Tenant's versioned configuration (ADR-0019: draft, publish, versions, rollback). A Custom Widget is:
     - a Dataset;
     - a filter written as a **Condition** in the translatable CEL subset (ADR-0023), translated to an EF query;
     - up to two group-by dimensions;
     - one measure;
     - a relative period;
     - a top N, with "Outros" for the rest;
     - a visual: KPI, bar, line, stacked bar or list;
     - a title in pt-BR, en and es.

     The configuration validator rejects:
     - unknown fields, or fields not allowed in that role;
     - a Condition outside the translatable subset;
     - a visual that doesn't fit the shape, such as a line chart without a date dimension;
     - a missing translation.

     There is no SQL, no code and no new React file per customer.

3. **Availability is the intersection of Permissions, checked on every request.**
   - A Widget is offered to a User only when their **Active Profile** holds every Permission its Dataset requires and every extra Permission the Widget declares.
   - A Tenant Admin may narrow a Widget to chosen Profiles, but never widen it.
   - The server checks availability on every data request, and takes identity and scope from the session only. It never takes a Professional, User or scope from the request.
   - As a result, a Widget never shows a row that the User couldn't find in the module's own list screen.

4. **Layouts per User and Active Profile, with a default per Profile.**
   - The User's arrangement belongs to the User and the Active Profile, as in LegalDesk 12. It lives in the Dashboard module's tenant table `home_dashboard_layout`: an ordered list of Widget keys, each with a size (S/M/L) and its settings, such as the chosen period.
   - The Tenant Admin sets each Profile's **default Home Dashboard** in configuration. Built-in Profiles ship with one.
   - A User without a layout sees their Profile's default, and can reset to it.
   - A Widget the User loses access to is hidden, not deleted, so it comes back when access returns. This fixes LegalDesk 12's Suspects D-28 and D-47.

5. **Freshness is declared, cached safely and always shown.**
   - Each Dataset declares a freshness: `Live`, or `Summarised` with a maximum delay.
   - Results are cached per Tenant, Widget, configuration version, parameters and **scope key**. The scope key is the Professional for own-scoped Datasets, or the Permission set for broader ones, so cached results never cross scopes.
   - Every response carries `asOf`, and the Widget shows "Atualizado às 14:05". "Atualizar" bypasses the cache, rate-limited per User.
   - Heavy aggregates are **pre-summarised by the worker** in application code (ADR-0003: no triggers or materialized views with logic). After commits, an outbox updates summary tables such as `time_entry_month_summary` incrementally, and a nightly rebuild runs per Tenant. A Dataset switches from `Live` to `Summarised` without changing its Widgets.
   - Live queries have a time budget (p95 ≤ 500 ms on the large synthetic Tenant) and a hard timeout. The browser loads Widgets lazily and in parallel, and drops stale responses, as LDDashBoard does.

6. **Charts: Recharts via shadcn/ui's Chart component, themed with validated DS chart tokens.**
   - Recharts is MIT, renders SVG, and is what shadcn/ui's `chart` component wraps. That component is MIT and copied into `web/src/components/ui/chart.tsx`, so it matches ADR-0006 and the existing token mapping.
   - **Tokens:**
     - **Categorical:** eight `--chart-1..8` tokens in light and dark, in a fixed order, checked by the palette validator (adjacent CVD ΔE ≥ 8, normal-vision ΔE ≥ 15). Slot 1 is the DS emphasis blue.
     - **Sequential:** one blue ramp.
     - **Status:** the DS success, warning and danger colours, always with an icon and a label.
   - **Chart rules:**
     - every chart has a heading, a text summary, a "Ver como tabela" view and a keyboard-reachable tooltip (Recharts `accessibilityLayer`);
     - no colour carries meaning alone;
     - no dual axes;
     - more than 7 categories fold into "Outros";
     - numbers, hours and money are formatted by `useI18n`;
     - animation is off under `prefers-reduced-motion`.
   - The Home Dashboard route is code-split, so the chart library loads only there.

## Considered options

- **Keep LegalDesk 12's model (SQL text in configuration, admin-editable).** Rejected:
  - it breaks ADR-0003, ADR-0019 and ADR-0026, since SQL is not portable between PostgreSQL and Oracle;
  - it bypasses row scope and confidentiality;
  - it is unsafe in multi-Tenant SaaS.
- **An embedded BI tool (Metabase, Apache Superset) over a replica.** Rejected for the home screen:
  - it needs its own identity and row-level security per Tenant schema, a separate deployment on-premises (ADR-0004) and its own look;
  - Metabase's open edition is AGPL.

  It stays an option for future managerial analytics, replacing LegalDesk 12's APEX "Gerencial › Dashboard".
- **Only built-in Widgets, no Custom Widgets.** Rejected: the product owner requires that Tenant Admins can create Widgets, and "simple but closed" is the complaint to avoid (`docs/ux/reference-patterns.md`).
- **Chart libraries:**
  - **Apache ECharts** (Apache-2.0): rejected. Its bundle is much larger unless each chart type is imported by hand, it renders to canvas by default (weaker for screen readers), and has its own theme system outside Tailwind and shadcn.
  - **Chart.js** (MIT): rejected. It is canvas only.
  - **Nivo** (MIT): rejected. It is heavier, split into many packages, and has no shadcn wrapper.
  - **visx** (MIT): rejected. It is too low-level, so we would build every chart ourselves.
  - **Highcharts** and **AG Charts Enterprise**: rejected, because their licences are not OSI-approved.
  - **Kendo UI**, which LegalDesk 12 uses: rejected, because it is commercial.
- **Materialized views or database jobs for pre-aggregation.** Rejected by ADR-0003, since the aggregation rules would live in the database. Plain summary tables written by the worker keep the rules in code and work on both databases.

## Consequences

- **New platform module** `src/Platform/Dashboard` with `Dashboard.Contracts` (`IDataset`, `IWidgetDefinition`, `DatasetQuery`, `DatasetResult`). Modules reference only the contracts. Dashboard is registered after the modules whose Datasets it lists.
- **Every Dataset has a scope-parity test:** for a set of synthetic Users, its count under a filter equals the total of the module's list endpoint under the same filter. A Dataset without this test fails the architecture tests.
- **Custom Widgets need the CEL-to-query translation that ADR-0023 promised** for row-level Conditions. Its first use is here, so it is built in the Custom Widgets slice and shared with profile restrictions later.
- **The configuration document gains `widgets` and `homeDashboards`.** The Configuration Translator does not translate legacy `DSH_*` rows: their SQL can't be translated, the Readiness Scan lists them, and Users start from their Profile's default.
- **Datasets become a stable, versioned surface.** Renaming or removing a field breaks published Custom Widgets, so removing one needs a configuration migration, like Custom Fields.
- **Partner Widgets wait for Billing.** Realization and WIP need valuation, which the Billing Specs define with the Domain Expert. Deadline Widgets wait for Deadlines.
- **The Home Dashboard is a Feature** with its Feature Guide and Guided Tour (ADR-0013). So is the Custom Widget editor in Tenant Admin.
