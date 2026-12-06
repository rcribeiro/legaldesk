# Spec: Rate Tables, Rate Rules and Valuation (Billing, slice 1)

ADR-0039 decides the Rate Rule model and ADR-0041 how values are computed and kept correct. Wording follows `GLOSSARY.md` and `docs/terminology.md`. Legacy research: `docs/legacy/rate-exceptions-research.md` (SISJURI v11 exceptions; §5 settles rule `C` and "Cumulativa"), `docs/legacy/professionals-time-mapping.md` §2.6 and §4 (rate tables and valuation in both legacy systems).

## 1. Status and scope

**Status:** Proposed; refreshed 2026-11-30 for milestone 1 of the billing baseline ("Rates & valuation, Pre-load of SISJURI fee tables, valuation parity per Time Entry"). Follows ADR-0039, ADR-0041 (as amended by ADR-0053 §8: values come from **Billable Time**), ADR-0045, ADR-0036 and `docs/specs/access-by-permission.md` (§3 below gives the rates Permissions their grants), ADR-0028 (Data Issues, Migration Report), ADR-0044 (Tenant Settings), ADR-0048 (no OFFSET over whole tables).

**In this slice:** Rate Tables, Matter Rate Terms, Rate Rules, the valuation engine, valuations of Time Entries, revaluation in the worker, "explain this rate", impact preview, Rules to review, bulk tools, the Valuation check, the Pre-load of all of these, and the **valuation Parity Run** of migrated Time Entries (§ "Valuation Parity Run").
**Out:** Pre-bills and Invoices (they consume valuations), Billing Arrangements, their Billing Coverage, discounts and caps (ADR-0045; applied by the Pre-bill calculation; Rate Rules are not discounts), hour bands (`CAD_TABELAHORA`, LegalDesk 12 table bands), currency conversion, productive time, fixed-fee and flat-fee services, expenses.

**In plain words.** Each Matter bills hours from a Rate Table (a rate per Category, by month), optionally with a flat or maximum hourly rate. Rate exceptions (Rate Rules) raise or lower the rate for a Category or a Professional on a whole Client, a Matter and its children, or a table, by month, with a preview and a list of rules that went stale. Every Time Entry gets a value (rate × Billable Time) with a step-by-step explanation; when anything it depends on changes, the worker recomputes the unbilled ones, never the billed ones. At migration, the SISJURI tables, exceptions and Matter tariffs are loaded as they are, and a Parity Run compares our value of every migrated entry with SISJURI's, so the firm sees before Cutover that its invoices won't change, or why they will.

Abbreviations: `S11` = `/mnt/e/Projetos/sisjuriv11`, `ATU` = `S11/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql`, `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `BKO` = `LD/.ia/BackOffice`, `SYNC` = `LD/Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql`, `STR` = the structure print of `docs/legacy/rate-exceptions-research.md` §6.

## 2. Terms

No new glossary term. Uses **Rate Table**, **Matter Rate Terms**, **Rate Rule**, **Valuation**, **Valuation Trace**, **Billable Time**, **Parity Run**, **Intentional Divergence**, **Data Issue**. "Rules to review" and "Valuation check" are screen names, not domain terms.

## 3. Permissions and what they gate

Keys in `Permissions` (`Identity.Contracts`); `rates.view` and `billing.view-amounts` were reserved by `access-by-permission.md` §3.1, `rates.edit` is new here. An edit Permission implies its view (ADR-0036 §11).

| Key | pt-BR | en | es | Lets a User |
|---|---|---|---|---|
| `rates.view` | Ver valores de hora | View rates | Ver tarifas | read Rate Tables (list, versions, rates, history, export), Matter Rate Terms, Rate Rules (list, detail, history, export, Rules to review), "Explicar valor" |
| `rates.edit` | Alterar tabelas e exceções de honorários | Edit rates and rate exceptions | Editar tarifas y excepciones | create and change Rate Tables and their versions, Matter Rate Terms, a Client's default Rate Table, Rate Rules, bulk tools, CSV import |
| `billing.view-amounts` | Ver valores de faturamento | View billing amounts | Ver importes de facturación | see the rate and value of Time Entries (Timesheet, entry details, Matter, lists, exports, Datasets), the Valuation check and the valuation Parity Run amounts |

Built-in grants (one migration, both providers, as `access-by-permission.md` §3.5): `rates.view` and `billing.view-amounts` to Sócio revisor, Faturista and Administrador de faturamento; `billing.view-amounts` alone to Administrador financeiro; `rates.edit` to Faturista and Administrador de faturamento (SISJURI's billing clerks maintain exceptions, `rate-exceptions-research.md` §3). Administrador has everything. Advogado, Paralegal, Estagiário, Secretariado, Coordenador, Gerente jurídico and Somente consulta get none: a lawyer never sees what an hour is billed at.

Gating follows `access-by-permission.md` §3.3: without `rates.view` the rates endpoints answer 403 and the menu items, the Matter's "Honorários" tab and the Client's "Exceções de honorários" tab are not rendered nor fetched; without `billing.view-amounts` the `rate`, `value` and `currency` fields of a valuation are absent (null) everywhere, their list filters and sorts answer 422 `field-not-permitted`, their export columns are dropped. The trace of "Explicar valor" contains rates, so it needs both. Migration Report readers (`migration-report.manage`) see the Parity Run counts; its amounts and totals also need `billing.view-amounts`.

## Rate Table

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| code | Sigla | Code | Sigla | text ≤ 10 | yes | Unique per Tenant, ignoring case (LegalDesk 12 `CAD_TABHONOR.SIGLA`) |
| name | Nome | Name | Nombre | text ≤ 100 | yes | |
| currency | Moeda | Currency | Moneda | Billing Currency | yes | Fixed once a version exists |
| active | Ativa | Active | Activa | yes/no | default yes | Inactive: can't be chosen for new Matter Rate Terms |
| **Version:** effectiveFrom | Vigência a partir de | Effective from | Vigente desde | month | yes | A version lasts until the next one starts, like Professional Periods (ADR-0033) |
| **Version:** rates | Valores por categoria | Rates by classification | Tarifas por categoría | Category → decimal ≥ 0 | | A Category without a rate has no value in that table: its entries value at 0 and the Valuation check lists them (`no-rate-for-category`) |

Editing a version asks "effective from"; a change to a month with billed entries is allowed (they are frozen, ADR-0041 §5) after the impact preview.

## Matter Rate Terms

By month, like Professional Periods (LegalDesk 12 `CAD_CASO_HIST`, SISJURI `PASTA_ANOMES`). The Client has a default Rate Table, copied to new Matters (as both legacy systems do, `CasoCadastroFA.pas:747`).

| Field | pt-BR | en (UI) | es | Type | Rules |
|---|---|---|---|---|---|
| rateTable | Tabela de honorários | Rate table | Tarifario | Rate Table | Required for hourly Matters |
| hourlyTariff | Tarifa por hora | Hourly rate override | Tarifa horaria | none / flat / maximum | flat = LegalDesk 12/SISJURI `F` "Único" (Valor-hora único / Flat hourly rate / Tarifa horaria única); maximum = `L` "Limite" (Valor-hora máximo / Maximum hourly rate / Tarifa horaria máxima). Not the Billing Arrangement's overall or per-invoice caps, which limit billed amounts (ADR-0045) |
| tariffAmount | Valor da tarifa | Amount | Monto | decimal ≥ 0 | Required with flat or maximum (LegalDesk 12 refuses `F` without a value, BKO 11 §3) |
| inheritParentRules | Herdar exceções do caso principal | Inherit parent matter's rate exceptions | Heredar excepciones del asunto principal | yes/no | Only with a parent Matter. Default yes; migrated child Matters no |
| effectiveFrom | Vigência a partir de | Effective from | Vigente desde | month | |

A child Matter uses its parent's tariff when it has none (SISJURI, `CasoExcessaoProfFA.pas:186-216`). Inheritance follows the **legal Parent Matter** only, never a Billing Arrangement's invoice presentation (ADR-0045 §6). SISJURI's mother/child (`pastamaefilho`) is migrated both as the legal Parent Matter and as an arrangement presented as one Matter (`docs/specs/billing-arrangements.md`, Pre-load); migrated child Matters keep `inheritParentRules` = no, so their values match SISJURI. Rates, Rate Rules and these terms stay on the Matter, whatever arrangements cover it.

## Rate Rule

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| scope | Aplica-se a | Applies to | Se aplica a | Rate Table / Client / Matter | yes | A Rate Table scope targets a Professional only |
| target | Categoria ou profissional | Classification or timekeeper | Categoría o profesional | Category / Professional | yes | |
| adjustment | Ajuste | Adjustment | Ajuste | fixed / add amount / add percent / use Category rate | yes | "Use Category rate" only for a Professional |
| amount | Valor | Amount | Monto | decimal | for fixed and add | Fixed ≥ 0; add may be negative |
| percent | Percentual | Percentage | Porcentaje | decimal, 4 places | for percent | ≥ −100 |
| currency | Moeda | Currency | Moneda | Billing Currency | for fixed and add | Default: the scope's table currency |
| combine | Combinação | Combine | Combinación | stack / replace | for add and percent | Default stack. pt-BR UI: "Somar às exceções anteriores" / "Substituir"; legacy "Cumulativa?" S/N |
| invoiceCategory | Categoria na fatura | Classification on bill | Categoría en la factura | Category | no | Professional rules only. Changes only what Pre-bills and Invoices print (SISJURI "Categoria Nova") |
| startMonth | Início | Start | Inicio | month | yes | |
| endMonth | Fim | End | Fin | month | no | ≥ start |
| note | Observação | Note | Nota | text ≤ 500 | no | |

**Rules:** no overlap for the same scope and target (`rule-overlap`); the scope must exist and be active; a Professional target must have been a Professional in the start month. Edit with `version` (409 when stale). Delete only a rule that never applied to a billed entry; otherwise end it. Every change goes to `rate_rule_history`.

### Evaluation (ADR-0039 §6)

For a Time Entry's billed-as Professional P, Matter M and month m:

1. `cat` = P's Category in m (Professional Period). `T` = M's Rate Table in m; `base` = T's version for m, rate of `cat`. If a Rate Table rule for P is in force, apply it to `base` (it is the table's personal rate). When T has no rate for `cat`, `base` is 0 and the entry is `no-rate-for-category`, unless a **fixed** Rate Table rule for P is in force: that personal rate is the rate and nothing is missing (an add or percent rule over 0 still is). SISJURI does the same: the base is the Professional's row in the table (`DETHONOR_ANOMES.DTHNVALOR`), and the Category's value is read only for rule `C` (`fat_fn_calculavalorhora`, `ATU:10493-10504, 10528-10531`); its screen lets that row be saved with a typed value when the Category has no rate in the table (`TabHonorAdvgFA.pas:132-167`, fields required in `TabHonorDM.dfm:134-180`). LegalDesk 12 keeps no personal rate (`docs/legacy/professionals-time-mapping.md:165`).
2. If M (or its parent, when M has no tariff) has a flat tariff in m: `v2` = its amount; else `v2 = base`.
3. `v3 = v2`; for each **Category rule** for `cat` in force in m, Client scope first, then each ancestor Matter from the top when inheritance holds, then M: fixed → amount; add → (stack ? `v3` : `v2`) + amount; percent → (stack ? `v3` : `v2`) × (1 + p/100).
4. `v4 = v3`; for each **Professional rule** for P in the same scope order: fixed → amount; add/percent as in 3 with (stack ? `v4` : `v2`); use Category rate → `v4` = `v3` recomputed with step 1 not applying P's Rate Table rule.
5. If M has a maximum hourly rate `max` in m and `v4` > `max`: `v4` = `max`. If `v4` < 0: `v4` = 0.
6. value = `v4` × billable minutes / 60, billable minutes being the entry's **Billable Time** (`billable_minutes ?? duration_minutes`, ADR-0053 §8), never its Worked Time; rounded to 2 decimals per entry unless the Tenant's rounding mode is raw (LegalDesk 12 `MODO_ARREDONDAMENTO_VALOR_TIMESHEET`), with `Money.Round` (midpoint away from zero).

A rule whose currency differs from `T`'s is skipped and shown as skipped in the trace. Non-billable entries value at 0 with the rate still traced.

### Rules to review (`GET /api/rate-rules/review`)

| Code | When | Suggested action |
|---|---|---|
| `fixed-rate-older-than-table` | An open fixed rule started before the latest version of a table its Matters use | Convert to a percentage (the screen offers the equivalent %) or end it |
| `professional-left` | The target Professional is inactive and the rule is open | End it at the leaving month |
| `professional-category-changed` | The target Professional's Category changed after the rule started | Confirm or end it |
| `currency-mismatch` | The rule's currency differs from the table of a Matter in scope | Fix the currency or the amount |
| `scope-inactive` | Client closed, Matter closed or table inactive, rule open | End it |

Each row links to the rule and can be dismissed with a reason (kept in history).

### Bulk tools

- **Apply to Matters:** one rule definition, a Client and a selection of its Matters (default all open): creates one Matter rule each, all or nothing, reporting overlaps per Matter. (A Client-scope rule is usually better; the screen says so.)
- **Copy rules:** from one Matter to others, choosing which rules and a start month.
- **End in bulk:** a filtered list (scope, target, adjustment, open) → end month.
- **CSV:** export the filtered list; import with a dry run that reports problems per row, then all or nothing. Columns: scope kind and code, target kind and code, adjustment, amount, percent, currency, combine, invoice Category, start, end, note.

Bulk operations publish one revaluation message per affected scope.

### Explain and preview

- `GET /api/rates/explain?matter=&professional=&month=` returns each step (base, table personal rate, tariff, each rule with id, scope and before → after, maximum hourly rate, floor) and the result. The Matter screen, the Time Entry details and the Rate Rule editor show it.
- `POST /api/rate-rules/preview` with a draft rule (or a bulk operation, a table version, Matter Rate Terms) returns, for Unbilled entries in scope: count, minutes, value before and after, by Matter and Professional; and the open Pre-bills affected, with their difference. Billed entries are counted as "not affected".

## Valuation

| Field | Meaning |
|---|---|
| timeEntry | The valued Time Entry (one current valuation each) |
| rate, currency, minutes, value | The result |
| category | The Category used (from the Professional Period) |
| invoiceCategory | The Category to print, when a rule names one |
| trace | The steps above, with ids and versions (JSON) |
| fingerprint | Hash of every input value and version |
| engineVersion | The valuation code version |
| state | Current / Frozen (Billed, Written Off, on an approved Pre-bill) / Updating (a message for its scope is pending) |
| valuedAt, cause | When, and which change (message id and kind) |

History: every superseded valuation, with its cause, in `time_entry_valuation_history`.

### What triggers revaluation (outbox messages)

| Change | Scope of affected Unbilled entries |
|---|---|
| Time Entry created, edited (Billable Time, day, Matter, billed-as, billable), deleted; a billing review action that changes Billable Time (ADR-0053 §8) | That entry. Worked Time alone and review states are not inputs: a change of Worked Time that a set Billable Time doesn't follow publishes nothing |
| Professional Period of P changed from month m | Entries billed as P from m |
| Rate Table version or rate changed for month range | Entries of Matters whose terms use the table in those months (and of the Category, when one rate changed) |
| Rate Rule created, edited, ended, deleted | Its scope's Matters (with inheriting children), its target, its months (old and new) |
| Matter Rate Terms changed from month m | That Matter and inheriting children, from m |
| Parent Matter or inheritance changed | That Matter and its children |
| Billing Arrangement or Billing Coverage changed (ADR-0045) | None: discounts, overall and per-invoice caps, Billing Currency, non-billable Activity Types and Fee Type are Pre-bill calculation inputs, not valuation inputs; coverage only routes an entry to an arrangement. Open Pre-bills keep their snapshot |
| Engine version deployed | Every Unbilled entry |

### Valuation check (nightly and on demand)

Checks and codes: `missing-valuation`, `stale-valuation` (fingerprint differs from a fresh computation), `frozen-valuation-changed`, `no-rate-for-category`, `outbox-backlog` (a message older than one hour), `outbox-failed`. Unbilled findings are repaired by enqueuing revaluation and reported; frozen findings are reported only and alert Operations. Tenant Admins see the report (Administração › Verificação de valorização).

## API

`GET/POST /api/rate-tables`, `GET/PUT /api/rate-tables/{id}`, `PUT /api/rate-tables/{id}/versions/{month}`; `GET/PUT /api/matters/{id}/rate-terms`; `GET/POST /api/rate-rules` (filters: scope, target, active in month, review code), `GET/PUT/DELETE /api/rate-rules/{id}`, `POST /api/rate-rules/preview`, `POST /api/rate-rules/bulk/{apply|copy|end}`, `GET /api/rate-rules/export.csv`, `POST /api/rate-rules/import?dryRun=`, `GET /api/rate-rules/review`; `GET /api/rates/explain`; `GET /api/time-entries/{id}/valuation` (current, trace, history); `GET /api/valuation/check`. Reads need `rates.view`, changes `rates.edit`, and every rate or value of a Time Entry `billing.view-amounts` (§3).

## Screens

Following `docs/ux/reference-patterns.md`:
- **Tabelas de honorários** (Administração): list, versions by month, a rates grid by Category.
- **Matter › Honorários** tab: rate terms by month, the rules in force (own and inherited, with where each comes from), "Explicar valor" per Professional and month, and actions to add, copy and end.
- **Client › Exceções de honorários** tab: Client-scope rules and the "apply to Matters" tool.
- **Exceções de honorários** (Faturamento): all rules, filter chips (scope, target, adjustment, open/ended, to review), status tabs with counts (In force, Scheduled, Ended, To review), row "Ações" (edit, end, copy, explain), bulk end, CSV.
- The rule editor shows the impact preview before saving and confirms the result ("Regra salva; 1.240 lançamentos serão revalorizados").

**Lists, filters and export.** Rate Tables: code, name, currency, active, latest version month (filter and sort on each; export adds one column per Category of the latest version). Rate Rules: scope kind, scope (Client code, Matter code or table code), target kind, target (Category code or Professional initials), adjustment, amount, percent, currency, combine, invoice Category, start, end, status (in force, scheduled, ended), review code (filter, sort and export on each; note exported, not filtered: free text). Matter Rate Terms are shown on the Matter, not listed; the Matters list gains "Tabela de honorários" (filter, sort, export; gated by `rates.view`). The Time Entries list gains rate, value, currency and valuation state (gated by `billing.view-amounts`).

## Volumes and performance

**Expected volumes per Tenant** (assumptions until the Readiness Scan of the pilot counts them; the largest firm is the planning case of `exports.md` §3):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `time_entry` (Time & Expense; for scale) | 500 k | 5 M | 12 M |
| `time_entry_valuation` (1 per entry) | 500 k | 5 M | 12 M |
| `time_entry_valuation_history` | 1 M | 10 M | 40 M (one row per revaluation of an Unbilled entry; engine changes touch only Unbilled ones, ~10 % of entries) |
| `rate_table` / versions / `rate_table_rate` | 5 / 60 / 1.5 k | 60 / 900 / 30 k | 100 / 1.5 k / 60 k |
| `matter_rate_terms` | 20 k | 300 k (one per Matter and change; SISJURI `PASTA_ANOMES` collapsed to changes) | 1.2 M |
| `rate_rule` | 2 k | 60 k (SISJURI exceptions are Matter-only, 40 × N rows) | 100 k (Client rules replace Matter rows) |
| `rate_rule_history`, `rate_table_history`, `matter_rate_terms_history` | 5 k | 150 k | 400 k |
| `outbox_message` (Platform/Messaging) | 5 k/day | 60 k/day (every entry save, review action and rule change) | 150 k/day; processed rows deleted after 7 days |
| `valuation_parity` (Pre-load only) | 500 k | 5 M | — (one row per migrated entry, per Pre-load run kept: the last two) |

**Queries and indexes.**
- *Valuation of a batch* (worker, explain, preview): for at most 1,000 entries, one query each for the entries (through `TimeExpense.Contracts`, keyset on `id`), their Professionals' Periods (by Professional ids), the Matters' terms and ancestors (by Matter ids, `matter_rate_terms (matter_id, effective_from)`), the rules of those scopes (`rate_rule (scope_kind, scope_id, start_month)`), and the table versions and rates (`rate_table_rate (version_id)`). Rate data is small and loaded once per batch; nothing is queried per entry.
- *Scope of a message*: entries of Matters in a month range (`time_entry (matter_id, worked_on)`, exists), billed as a Professional (`time_entry (billed_as_professional_id, worked_on)`, **new**), Unbilled only. Client and table scopes expand to Matter ids first (Legal's `matter (client_id)`, Billing's terms by table), then read entries per 500 Matters.
- *Valuation of one entry* (`GET /api/time-entries/{id}/valuation`, the Timesheet's values): `time_entry_valuation` primary key `time_entry_id`; the Timesheet joins it for the visible page (≤ 200 entries).
- *Rule overlap on save*: `rate_rule (scope_kind, scope_id, target_kind, target_id, start_month)` under the scope's keyed lock (Billing's counter lock, as Billing Coverage takes the Matter's, `BillingArrangementService`), never a lock on another module's rows.
- *Lists*: `ListFields` over indexed columns (code, scope, target, start); server keyset pages of up to 100 in any allowed order (`ListCriteria.PageAsync`: the rows after the previous page's last row, ended by the id; `after`/`next`, ADR-0048), never OFFSET; the tab counts and total on the first page only (or `count=true`), kept by the browser; the Rate Rules default order (newest start first) reads `rate_rule (start_month, id)` from its leading key's range; exports in one ordered query read in pages of 2,000 (`ListPages`). `RateRuleApiTests` walks six orders across ties and nulls; query budget `GET /api/rate-rules (a later page)`.
- *Valuation check*: keyset over `time_entry_valuation` by `time_entry_id` in pages of 1,000, recomputing fingerprints; the whole set is walked once per night.
- *Parity Run*: one ordered pass over the migrated entries (keyset on `time_entry.legacy_id`), legacy values read in the same order from the Legacy Archive or the legacy source in pages of 1,000.

**Pagination.** Screens: 50 rows, keyset after the first pages (`components/list`). Worker and Pre-load: batches of 1,000 entries, keyset; a message's progress (`last_entry_id`) is stored after each batch, so a restarted worker resumes, not restarts.

**Memory per request.** Server: one batch (1,000 entries plus their rate data, < 5 MB) at a time; explain and preview hold one Matter's rate data; exports one page of 2,000 rows. Browser: one page of rows; the rates grid of a version (≤ 60 Categories); exports download from a signed link straight to disk (ADR-0048), never through fetch + Blob.

**Time and timeouts.** Saves of tables, terms and rules: < 300 ms (one row, one outbox message; no revaluation in the request). Explain: < 200 ms. Preview of a Client rule over 200 k Unbilled entries: computed by the worker as a job when the scope has more than 20 k entries (the editor shows "calculando…" and polls), in the request otherwise (< 2 s). Revaluation: ~5 k entries/s per worker slot (pure computation, writes only changed rows); an engine-version revaluation of 1 M Unbilled entries ≈ 4 min plus writes, ≤ 30 min at the largest Tenant, one slot per Tenant (`JobLimits(PerTenant: 1)`), each batch its own transaction (no long locks; Oracle UNDO_RETENTION is not reached). Pre-load valuation of 5 M entries ≈ 30 min; the Parity Run is in the same pass.

**Load on others.** One worker connection per Tenant while revaluing; batches lock only the valuation rows they write. The Timesheet adds one primary-key join per page (p95 < 300 ms kept). Pre-bill generation drains its Matters' pending messages first (ADR-0041 §6), bounded by those Matters' Unbilled entries.

**How it is tested.** Unit: the engine against the Acceptance Examples and `tests/conformance/valuation.json` (vectors derived from SISJURI's `fat_fn_calculavalorhora_CAD`, ATU:10994-11060; the web never computes a value, so there is no TypeScript runner — if it ever does, it runs the same file). Integration on PostgreSQL and Oracle: CRUD, overlap under concurrency, outbox ordering and idempotency, revaluation, gates. Pre-load and Parity Run: `tests/Migration.Tests` against the synthetic legacy Oracle (spread over the CI Oracle shards). Performance suite (weekly): 1 M synthetic entries, revaluation of a Client rule in < 5 min and the Timesheet page with values in < 300 ms.

## Acceptance Examples

Synthetic Tenant. Rate Table **PAD** (BRL): from 2026-01 SR 600, ADV 400, EST 150; from 2027-01 SR 650, ADV 450, EST 160. Professionals **BF** (Category ADV) and **CF** (SR); a Rate Table rule gives CF a fixed 650 from 2026-01 (his personal rate). Client "Empresa Fictícia Ltda" with Matters **M1** "Consultoria Fictícia" and **M2** "Contencioso Fictício", and **M3** "Recurso Fictício", child of M1. All use PAD. Month 2026-11 unless said; entries of 60 minutes.

1. **Base.** BF on M1 values at 400.00; CF at 650.00 (personal rate); the trace shows `base 400` and `table personal rate 600 → 650`.
2. **Client rule.** Client rule ADV −10% stack from 2026-11: BF on M1 and M2 values at 360.00; October entries stay 400.00.
3. **Replace vs stack.** Adding a Matter M1 rule ADV +50: with replace, BF on M1 is 450.00 (the Client rule is ignored); with stack, 410.00. M2 stays 360.00.
4. **Child Matter.** M3 (inherits) values BF like M1 (450.00 with replace). With `inheritParentRules` off, M3 values BF at 360.00 (Client rule only).
5. **Cumulativa over a Category fixed rate** (research §5.2). Matter M1 rule SR fixed 700 and a CF rule +10%: stack → 770.00; replace → 715.00 (650 × 1.1); a CF fixed 680 → 680.00; CF "use Category rate" → 700.00 (600 without the personal rate, then the SR rule).
6. **Legacy rule `C` with another invoice Category** (research §5.1). A migrated CF rule `C` with Categoria Nova EST and no Category rule: CF on M1 values at 600.00 (SR's rate, not EST's 150) and the valuation's invoice Category is EST.
7. **Tariffs.** M1 flat 500: BF 500.00; with the Client rule −10%, 450.00. M1 maximum hourly rate 380 and no rules: BF 380.00. Maximum 450: BF 400.00.
8. **Floor.** A Matter M2 rule ADV add −500: BF on M2 is 0.00.
9. **Rounding.** BF on M1 at 415 for 70 minutes: 484.17 in the 2-decimal mode; 484.1666666667 in raw mode (rounded only at the Pre-bill).
10. **Overlap.** With an M1 ADV rule from 2026-11 and no end, a second M1 ADV rule from 2027-03 is refused (`rule-overlap`); after ending the first in 2027-02, it is accepted. An M2 ADV rule from 2027-03 is accepted.
11. **Fixed rate older than the table.** An M1 rule ADV fixed 420 from 2026-06, open: in 2027-01 it appears in Rules to review as `fixed-rate-older-than-table`, suggesting −6.67% (420 against 450).
12. **Stale Professional rule.** A BF rule on M2: BF's Period changes to SR from 2027-02 → `professional-category-changed`; deactivating BF → `professional-left`.
13. **Currency mismatch.** An M1 rule ADV fixed USD 100: not applied (BF stays per the other rules), the trace shows it skipped, Rules to review lists `currency-mismatch`.
14. **Bulk.** "Apply to Matters" of ADV −5% to M1 and M2 where M1 already has an overlapping ADV rule: nothing is created and the problem names M1. "End in bulk" of every open ADV rule of the Client at 2026-12 ends them and revalues.
15. **CSV.** Exporting then importing the same file in dry run reports 0 changes; a row with an unknown Category code is reported with its line number and nothing is saved.
16. **Preview.** Before saving the Client rule of example 2, with three Unbilled BF entries of 60 minutes in 2026-11 on M1 and one billed: the preview shows 3 entries, 180 minutes, 1,200.00 → 1,080.00, and the billed one as not affected.

### Valuation (ADR-0041)

17. **Save is immediate, value follows.** Saving the Client rule returns at once; the three entries show "updating" until the worker processes the message, then 360.00 each; each has a history row with cause `rate-rule:{id}`.
18. **Billed is frozen.** The billed BF entry of example 16 stays 400.00, state Frozen, and gets no history row.
19. **Pre-bill in review.** An entry on a Pre-bill still in review is revalued and the Pre-bill shows "values changed since generated: −40.00".
20. **Period change over billed months** (amends ADR-0033 §4). Changing BF to SR from 2026-10 with a billed October entry is accepted after the preview; the billed entry keeps 400.00 and Category ADV; unbilled October and later entries are revalued as SR.
21. **Drain before a Pre-bill.** With a pending message for M1, generating a Pre-bill for M1 processes it first; the Pre-bill uses 360.00.
22. **Idempotent.** Processing the same message twice adds no history row; a change that doesn't alter any input (re-saving a rule unchanged) adds none either.
23. **Valuation check.** A test that alters an Unbilled valuation's value directly finds `stale-valuation` and repairs it; altering a Frozen one finds `frozen-valuation-changed`, which is reported, not repaired.
24. **Edit during revaluation.** An entry edited while its batch runs is revalued from its new version (the batch skips a stale version and the edit's own message revalues it).

## Pre-load (Billing, after Time & Expense)

**Source.** SISJURI v11 is the system that values time (`RCR.TIME_SHEET.VALOR` is written by its trigger, `SYNC:3183`, and LegalDesk 12 only copies the rate into `FAT_TIMESHEET.VALOR_HORA`, `SYNC:12010-12031, 13312`), and its monthly snapshots (`*_ANOMES`) are exactly what it valued each month with. So, when the legacy login can read `RCR.HONORARIO_ANOMES`, the step reads the SISJURI tables below; otherwise (a LegalDesk 12 Tenant without SISJURI) it reads LegalDesk 12's synced copies (`CAD_TABHONOR*`, `CAD_CASO_HIST`), which have no exceptions. The Readiness Scan reports which source it used (`rates-source-sisjuri` / `rates-source-ldesk`). Keys are SISJURI's codes, as the sync matches them (`docs/legacy/sisjuri-ld12-sync.md`, Keys): table `TABELA`; Category `CATEG_ADVG` = `CAD_CATEGORIA.CODIGO`; Professional `COD_ADVG` = `CAD_PROFISSIONAL.CODIGO`; Matter `(COD_CLIENTE, PASTA)` = `CAD_CASO (COD_CLIENTE, CODIGO)`; month `ANO_MES` `'YYYY-MM'`.

| New | SISJURI v11 | LegalDesk 12 (no SISJURI) | Rule |
|---|---|---|---|
| rate_table | `RCR.TABHONOR` (TABELA, MOEDA, STATUS) | `CAD_TABHONOR` (SIGLA, ID_MOEDA) | by legacy key; inactive when `STATUS` says so |
| rate_table_version, rates | `RCR.HONORARIO_ANOMES` (ANO_MES, TABELA, CATEG_ADVG, VALOR_HORA, MOEDA) | `CAD_TABHONOR_HIST` (ANO_MES_INICIAL/FINAL), `CAD_TABHONOR_CAT_HIST` | one version per month where the table's rates differ from the previous month; consecutive equal months merge; a month with no rows between two with rows is a Data Issue `rate-table-gap` (the version before it continues, as SISJURI finds no row and values 0: a Parity Run item) |
| Rate Table rules (Professional, fixed) | `RCR.DETHONOR_ANOMES` (ANO_MES, DTHCTABELA, DTHCCODADVG, DTHCCATEGORIA, DTHNVALOR) | — | month by month (research §6.4): a rule only where `DTHNVALOR` differs from the Category's `HONORARIO_ANOMES.VALOR_HORA` of that table and month; consecutive months with the same value merge into one dated rule; Data Issue `personal-rate-category-differs` when `DTHCCATEGORIA` differs from the Professional Period's Category (SISJURI values by the row's Category, our engine by the Period's: a Parity Run item) |
| matter_rate_terms | `RCR.PASTA_ANOMES` (ANO_MES, TABELA, TPVALORHORA, VALOR_HORA) | `CAD_CASO_HIST` (ID_TABELAHONORARIO, TIPO_TARIFA_HORA, VALOR_TARIFA_HORA) | by month, consecutive equal months merged; `F`/`L` without value → no tariff with a Data Issue `tariff-without-amount`; a Matter with time but no row for a month continues the previous terms (Data Issue `matter-terms-gap`); `inheritParentRules` = no for migrated child Matters |
| Matter rules (Category) | `SSJR.CAD_EXCHONCATEG_HIST` (COD_CLIENTE, PASTA, CATEGORIA, REGRA, VALOR, ANO_MES, ANOMES_FIM) | — | REGRA F/V/P → fixed/add/percent; Category rules apply to the value after the tariff, as legacy |
| Matter rules (Professional) | `SSJR.CAD_EXCHONPROF_HIST` (… COD_ADVG, CATEGORIA, CUMULATIVO, REGRA, VALOR …) | — | REGRA F/V/P/C → fixed/add/percent/use Category; CUMULATIVO S stack, N or null replace; CATEGORIA → invoiceCategory when it differs from the Professional Period's Category of the start month |
| valuation of billed and written-off entries | `RCR.TIME_SHEET.VALOR`, `MOEDA_TABH` (by `NUMERO` = `FAT_TIMESHEET.CODIGO`) | `FAT_TIMESHEET.VALOR_HORA` × `HORA_REVISADA`, `ID_MOEDATABH` | Frozen, cause `legacy`, trace `legacy` (the legacy rate and value); the engine's value is still computed for the Parity Run |
| valuation of unbilled entries | | | computed by the engine (current, cause `pre-load`); compared in the Parity Run |
| rounding mode (Tenant Setting `billing.valuationRounding`) | — (SISJURI stores `VALOR` unrounded) | `SIS_PREFERENCIA` `MODO_ARREDONDAMENTO_VALOR_TIMESHEET` | SISJURI Tenants get `raw`, as SISJURI stores values; LegalDesk 12 Tenants their preference; new Tenants `two-decimals` |

Rules are matched by legacy key (`table/categ/advg/start`), so the step runs again. Unknown Category, Professional, Matter or table codes in a legacy row: the row can't be mapped (what it points to doesn't exist in the Tenant), so it stays in the Legacy Archive and is reported as the warning `rate-row-unknown-reference` with its legacy ID, never dropped silently. Overlapping legacy exceptions: months covered by two rows take `MAX` of each column, as `fat_fn_calculavalorhora` does (`ATU:10477, 10510`), with the Data Issue `overlapping-legacy-rules`. Open-ended legacy rows (`ANOMES_FIM` null) stay open. Archived tables: `SSJR.FAT_EXCHONCATEG`, `SSJR.FAT_EXCHONPROF`, `SSJR.CAD_EXCHONCATEG_HIST`, `SSJR.CAD_EXCHONPROF_HIST`, `RCR.DETALHETABHONOR`, `RCR.DETHONOR_ANOMES`, `RCR.HONORARIO`, `RCR.HONORARIO_ANOMES`, `RCR.TABHONOR`, `RCR.PASTA_ANOMES`, `CAD_TABHONOR`, `CAD_TABHONOR_HIST`, `CAD_TABHONOR_CAT_HIST`, `CAD_CASO_HIST`.

## Valuation Parity Run

The Parity Run (glossary) of valuations proves, before Cutover, that the engine values every migrated Time Entry as SISJURI did, and explains every entry it values differently. It runs at the end of the Billing Pre-load (and of a Readiness Scan, in memory), in the same pass as the valuations.

**Per entry.** Our value: the engine's, from the migrated inputs, rounded by the Tenant's mode. The legacy value: `RCR.TIME_SHEET.VALOR` when SISJURI is readable (it is what SISJURI's pre-bills read), else `FAT_TIMESHEET.VALOR_HORA × HORA_REVISADA`; the legacy rate `FAT_TIMESHEET.VALOR_HORA` (4 decimals) and currency `ID_MOEDATABH` / `MOEDA_TABH`. Compared: currency exactly, rate at 4 decimals, value at 2 decimals. Each entry gets one outcome, the first that applies:

| Outcome | When | Kind |
|---|---|---|
| `equal` | currency, rate and value equal | — |
| `rounding` | only the value differs, by less than 0.01, and the rate is equal | explained (Intentional Divergence: one rounding rule, ADR-0041 §1) |
| `legacy-zero` | legacy value 0 or null with billable time, ours > 0 | explained (SISJURI values 0 silently on failure and never revalues a null value, research §6.3; ADR-0041 note) |
| `no-rate` | ours 0 because the Category has no rate that month, legacy > 0 | flagged (fix the table before Cutover; also `no-rate-for-category`) |
| `personal-rate-category` | the entry's Professional has the `personal-rate-category-differs` Data Issue for that month and table | explained (ADR-0039 §6.1, Spec question 2) |
| `legacy-code-shared` | the entry's LegalDesk 12 `CODIGO` (unique per licence, `FAT_TIMESHEET_CODIGO_UK`) is another entry's too, so SISJURI's `NUMERO` row could be either's; checked first | explained: never compared, and a billed entry keeps the engine's valuation, not the shared legacy one |
| `billed-kept` | the entry is Billed or Written off and differs | explained: its frozen valuation is the legacy one; the engine's value is shown for information |
| `currency` | currencies differ | flagged |
| `differs` | anything else | flagged (`valuation-differs`) |

**Report.** A section "Valorização" of the Migration Report (ADR-0028), for the run: counts per outcome; per currency, the total legacy and our value of Unbilled entries and the difference; each flagged entry with its legacy ID (`FAT_TIMESHEET.ID_TIMESHEET` and SISJURI `NUMERO`), Matter code, Professional initials, month, both rates and values and the trace, exportable as CSV (amounts need `billing.view-amounts`). The run's `PreloadReport` carries counts and the legacy IDs of flagged entries only (codes, never values: ADR-0025), with the warning codes declared as Intentional Divergences where they are explained. The Migration Report's acceptance shows the flagged count; a Tenant accepts a Pre-load knowing it.

**Kept.** One row per migrated entry in `valuation_parity` (run id, time entry, outcome, legacy rate/value/currency, our rate/value), for the last two runs.

**In CI.** `tests/Migration.Tests` loads the synthetic legacy schema (`infra/legacy-oracle/init`, extended with `RCR`/`SSJR` rate tables and `RCR.TIME_SHEET` whose `VALOR` was computed by hand from `fat_fn_calculavalorhora_CAD` for each Acceptance Example) and asserts the outcome counts: every example `equal`, plus one deliberate entry of each explained and flagged kind.

## Open questions for the Domain Expert

1. **Rule `C` with a different Category.** *Checked:* `ATU:10455-10537` and `:10994-11060` (the rate uses the Professional's own table Category, `b.dthccategoria`, `ATU:21685`), `CasoExcessaoProfFA.pas:110-113, 236-237`, the views `RCR.VW_TOTADVTFAT` (`02 - Objetos…:3-30`) and `SSJR.FAT_VW_FATURAMENTO_TS` (`ATU:57-72`) that print `CATEGORIA`; no Crystal report or Protheus code reads the exception table. *Built:* the legacy meaning (own Category rate, other Category printed). *Question:* for rows the Readiness Scan finds with `REGRA='C'` and a different `CATEGORIA`, did the firm expect the rate to follow the new Category? If yes, it is an Intentional Divergence to decide per Tenant; the screen preview (`CasoExcessaoProfFA.pas:134`) showed yet another value.
2. *(Answered from the printed SISJURI code, 2026-11-30; `docs/legacy/rate-exceptions-research.md` §6.)* Which Category values an entry when the rate table's Professional row says another one: SISJURI moves the row's Category with the Professional's monthly Category (`CAD_PK_HISTORICO.PD_ADVOGADOAM_*`), so the Professional Period's Category (as built) is SISJURI's rule; they differ only where a monthly Category change was edited while a personal rate existed, which the Parity Run lists. Personal rates migrate month by month (research §6.4). Nothing left for the Domain Expert.
3. **Rounding mode default.** *Checked:* LegalDesk 12 `MODO_ARREDONDAMENTO_VALOR_TIMESHEET` (`professionals-time-mapping.md` §4 item 4), SISJURI `ARREDONDARESUMO` (`ATU:30-45`). *Built:* the Tenant's migrated setting; 2 decimals for new Tenants. *Question:* is 2 decimals per entry the right default for new Tenants?

## As built (milestone 1)

- **History** of tables, versions, Matter terms, Client defaults and Rate Rules is one append-only table, `rate_change` (subject kind and id, kind, month, `field: before → after` lines), not one table per entity; the queries are the same.
- **Deleting a Rate Rule** is allowed only before its start month; a started rule is ended instead. Until valuations are stored per entry, "never applied to a billed entry" can't be proven, so a started rule is treated as one that may have.
- **Matters list column** "Tabela de honorários" is not added: terms are by month, so it comes with the valuation list fields (a later step).
- **Pre-load** reads SISJURI only; a LegalDesk 12 Tenant without SISJURI gets the warning `rates-source-missing` and no rates yet (its `CAD_TABHONOR*` mapping is a later step). SISJURI currency codes (`TABHONOR.MOEDA`) are kept as they are; mapping them to ISO 4217 when they differ is an open point for the pilot's Readiness Scan. Re-runs rebuild the versions of migrated tables and the migrated terms and rules (a rule or terms row a User created is never touched).
- **A new Matter's terms** start on the first day of its opening month (the Client's default table). Time recorded before that month has no terms, values at 0 with the problem `no-rate-terms`, and is listed by the Valuation check until terms are added from an earlier month.
- **Precision:** table rates, tariff amounts, rule amounts and percentages are numeric(28,10) (rates keep 10 decimal places). Screens accept up to 4 decimal places; the Pre-load keeps legacy values exactly up to 10 and raises `legacy-value-rounded` (more decimals, rounded with the raw value kept) or `legacy-value-out-of-range` (not representable, row left in the archive) as Data Issues.
- **Data Issues of rates** (`rate-table`, `rate-rule`, `matter-rate-terms`) need `rates.view`, those of valuations (`time-entry-valuation`, whose legacy value is a legacy rate) `billing.view-amounts`, on the record, the list and the export.
- **Parity Run:** a missing legacy value (no `TIME_SHEET` row, or a null `VALOR`) is flagged (`valuation-legacy-missing`), never computed from LegalDesk 12's rate; money stays out of the Migration Report's totals and is shown in its "Valorização" section (`GET /api/migration/valuation-parity`, export `valuation-parity`), which needs `billing.view-amounts`.
- **Parity Run outcomes** are stored as `valuation-*` codes; explained ones are warnings (Intentional Divergences), flagged ones Data Issues on the entity `time-entry-valuation` (the Time Entry), with the legacy and new rate as the legacy value. Unbilled totals per currency are report totals in cents (`legacy:<currency>:cents`, `ours:<currency>:cents`).

## Delivery plan (PR-sized, in order)

Milestone 1 (by 4–5 Dec 2026) is steps 1–7; the rest follows.

1. **This Spec refresh** (Permissions, Volumes and performance, Pre-load source, Parity Run). *(internal)*
2. **Rate Tables and Matter Rate Terms** (Billing): entities, versions by month, rates by Category, Client default table copied to new Matters, history, API, Permissions `rates.view`/`rates.edit`/`billing.view-amounts` and their built-in grants, screens (Tabelas de honorários; Matter › Honorários terms), list fields and export, Feature Guides. *(feature)*
3. **Rate Rules**: CRUD, overlap under the scope lock, history, Client / Matter / table scopes and inheritance, screens (Exceções de honorários list, Matter and Client tabs), list fields and export, Feature Guides. *(feature)*
4. **Valuation engine and explain** (pure, `Billing.Domain`): the Acceptance Examples and `tests/conformance/valuation.json` (SISJURI `_CAD` cases), `Money.Round` as the one rounding rule, Tenant Setting `billing.valuationRounding`, `GET /api/rates/explain` and the "Explicar valor" dialog. *(feature)*
5. **Outbox and valuations of Time Entries**: `Platform/Messaging` (`outbox_message`, `IOutbox` in the caller's transaction, per-Tenant dispatcher in the worker, ordering, coalescing, retries, idempotency), `time_entry_valuation` and history, publishers (Time Entry and Billable Time changes, Professional Periods, tables, terms, rules), the new `time_entry (billed_as_professional_id, worked_on)` index, "updating" state, value on the Timesheet and the Time Entries list behind `billing.view-amounts`; amend the Professional Period refusal (ADR-0041 §9). *(feature)*
6. **Pre-load**: tables, versions, personal rates, terms, legacy rules, rounding mode, frozen valuations of billed entries, engine valuations of the rest, Data Issues; synthetic `RCR`/`SSJR` tables. *(feature)*
7. **Valuation Parity Run**: `valuation_parity`, outcomes, the Migration Report section and CSV, CI on the synthetic legacy. *(feature)*
8. **Impact preview and Rules to review.** *(feature)*
9. **Bulk tools and CSV import.** *(feature)*
10. **Valuation check**: nightly job, report screen, Operations alert. *(feature)*
11. **Pre-bill integration** (Billing slice 2): drain before generate/approve, frozen valuation per line, "values changed" flag.
