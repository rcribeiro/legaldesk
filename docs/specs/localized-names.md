# Localized Names for Tenant lookups

## 1. Status and scope

**Status:** Proposed 2026-12-02, with ADR-0056. Open questions (§7) decided provisionally as recommended: 1B, 2A, 3B, 4A, 5A, unless the product owner says otherwise. Follows ADR-0008, ADR-0026, ADR-0036, ADR-0044, ADR-0045, ADR-0048, ADR-0055.

**Covers:** every record a Tenant keeps whose name a User reads in a picker, list, report, Pre-bill, Invoice or e-mail (§3.1). For each one: its name columns today, the change, its screens, its API and its migration on PostgreSQL and Oracle. Also the shared type, the request language, list search and sort, CSV, the Pre-load, the coverage test, and the order of delivery.

**Does not cover:** UI text (already in `defineMessages`), platform enums (translated by the web), localities (platform reference data, ADR-0032), names of people and organisations, and texts typed on one record (§3.2). Changing a Tenant's Primary Language after it has records is left for when a non-Brazilian Tenant is sold (ADR-0008).

**In plain words:** today an Activity Type, a Category or a Rejection Reason has one name, in Portuguese. After this, each one has a Portuguese name (required) and, when the firm wants, an English and a Spanish one. A User sees the name in their language when there is one, else the Portuguese one. A Pre-bill or Invoice shows the names in the Client's invoice language. Lists search and sort by the name the User sees. Fee Types and Reference Lists already work like this; this Spec puts every other lookup on the same code.

## 2. Terms

| Term | pt-BR | en | es |
|---|---|---|---|
| **Localized Name** | Nome por idioma | Localized name | Nombre por idioma |
| **Primary Language** | Idioma principal | Primary language | Idioma principal |

Screen labels: "Nome (português)" / "Name (Portuguese)" / "Nombre (portugués)" for the required one, "Nome em inglês" / "Name in English" / "Nombre en inglés" and "Nome em espanhol" / "Name in Spanish" / "Nombre en español" for the optional ones (the Fee Types screen's wording, `web/src/features/billing-arrangements/messages.ts:316`), with the field help "Se ficar em branco, mostramos o nome em português." / "If left blank, the Portuguese name is shown." / "Si lo dejas en blanco, se muestra el nombre en portugués."

## 3. Behaviour

### 3.1 The entities

**Already localized (the model):** Fee Type, and the Reference Lists Office, Practice Area, Practice Sub-area, Practice Group and Client Group. They move to the shared type with no data change (step 2 of §8).

**To change**, ordered by how often the owner sees them:

| # | Entity (table, module) | Name today | Where Users see it | Legacy translations |
|---|---|---|---|---|
| 1 | Activity Type (`activity_type`, TimeExpense) | `name` ≤ 100, `name_search` | Time Entry form picker, timesheet and review lists, time CSV, Pre-bill lines, dashboard widgets | LD12 `CAD_IDIOMA_ATIVIDADE` (DDL:4205) |
| 2 | Category (`category`, TimeExpense; English UI: Classification) | `name` ≤ 100, no search key (the list sorts by `name` in the database, `CategoryService.cs:28`) | Professional form and list, Rate Table rows, Pre-bill summary by Category | SISJURI `SSJR.CAD_IDIOMA_CATADVG` (printed on pre-bills); LD12 BackOffice `CAD_IDIOMA_CATEGORIA` (read by nothing, `docs/specs/professionals.md:143-144`) |
| 3 | Rejection Reason (`rejection_reason`, TimeExpense) | `name` ≤ 200, `name_search` | Reject dialog picker, the rejected entry shown to its Professional, review lists | none (`CAD_MOTIVO_REPROVACAO.DESCRICAO` only) |
| 4 | Work Group (`work_group`, TimeExpense) | `name` ≤ 100, `name_search` (partial unique index) | Work Groups list and page, Professional tab, team filters | none (`CAD_GRUPOTS`) |
| 5 | Firm Holiday (`firm_holiday`, Calendar) | `name` ≤ 200, no search key | Feriados do escritório, timesheet calendar, Missing Time e-mails | none (`CAD_FERIADO`); curated national holidays are platform seeds |
| 6 | Rate Table (`rate_table`, Billing) | `name` ≤ 100, `name_search` | Rate Tables list, Matter Rate Terms and Client default pickers | none (`CAD_TABHONOR`, `RCR.TABHONOR`) |
| 7 | Profile (`profile`, Identity) | `name` ≤ 100, `name_key` (unique) | Profile switcher, Users and Profiles screens, Home Dashboard header | none; eight built-in Profiles seeded in pt-BR (ADR-0036 §5) |
| 8 | Code Set (`ebilling_code_set`, TimeExpense) | `name` ≤ 100, no search key | Code Sets screen, E-billing Profile picker | none; official sets are platform seeds |
| 9 | Currency (`currency`, Indicators; PR #228, not merged) | `name` ≤ 100 | Currency pickers (arrangement, Rate Table), Indicators screens, Pre-bill header | none (`CAD_MOEDA`, SISJURI `MOEDA`) |
| 10 | Correction Index (`correction_index`, Indicators; PR #228) | `name` ≤ 100 | Index pickers on fixed-fee terms, Indicators screens, Pre-bill correction lines | none (`TABIND`) |
| 11 | Custom Field labels, Choice options, Layout sections (configuration JSON, `LocalizedText`) | all three languages required | Every configurable record's form and list | n/a |
| 12 | Arrangement Discount label (`billing_arrangement_discount`, Billing) | `label`, `label_en`, `label_es` | Pre-bill and Invoice discount lines | n/a |

Rows 11 and 12 are already multilingual in their own shape: row 11 relaxes to "Primary Language required, others optional" and uses the shared fallback; row 12 moves onto `LocalizedName` (columns `label*`, built with `HasLocalizedName(..., prefix: "label")`).

### 3.2 Considered and left out (`LocalizedNames.Exempt`, with these reasons)

| Entity | Reason |
|---|---|
| Person, Client, Matter title, Professional | Names of people, organisations and cases are not translated |
| Billing Arrangement name | The record's own name, typed once by the firm |
| Narrative Shortcut | Expands into narrative text, which is data in the language it is typed |
| E-billing Code (`ebilling_code`) | The published text of the official set, kept verbatim with its notice (ADR-0037); LEDES files carry the code, not the name (question 5) |
| Fixed-fee instalment description, discount and stop reasons, notes | Typed on one record, in the language its reader needs |
| Country, State, Municipality | Platform reference data (ADR-0032); not Tenant-editable |
| Tenant, Tenant User, Export, Job, Notification, history rows | Not lookups |

### 3.3 The shared type

`LocalizedName` (`Tenancy.Contracts/Localization`), immutable:

- `Name` (Primary Language, required, ≤ the entity's max), `Translations` (one optional text per other supported language), `SearchKeys` (one per supported language).
- `LocalizedName.Create(name, translations, primaryLanguage)`: trims and collapses spaces, turns blanks into null, drops a translation equal to `Name`, drops a translation for the Primary Language, computes `SearchKey(translation ?? name)` per language.
- `In(language)`, `Translation(language)`, `SearchKeyIn(language)`.
- EF: `builder.HasLocalizedName(e => e.Names, maxLength, prefix = "name")` maps a complex property to `name`, `name_search`, `name_<lang>`, `name_search_<lang>` for every `SupportedLanguages` code (`pt-BR` → `pt_br`). Portable on both providers (plain `varchar`/`NVARCHAR2` columns).
- Web: `web/src/i18n/localized-name.ts` exports `localizedName(names, locale)` and the `LocalizedNameFields` form component (the required field plus the optional ones, with field help), used by every admin screen.
- `tests/conformance/localized-names.json`: fallback, blanks, a translation equal to the name, accents in search keys. Run by `LocalizedNameTests` (C#) and `localized-name.test.ts`.

### 3.4 Request language

`web/src/api/http.ts` sends `Accept-Language: <ui locale>` on every call. `RequestLanguage` (scoped service, `Tenancy.Contracts`) returns the first supported language of the header, else the Primary Language (`tenancy.primaryLanguage`, read through `ITenantSettings`, already cached per Tenant). No database query per request. `PrimaryLanguageSettings` (the setting's `ITenantSettingsProvider`) refuses any value but `pt-BR` with `primary-language-fixed` (question 1B); later it refuses a change once the Tenant has a Localized Name row.

### 3.5 Lists, pickers, CSV

- `ListFields.LocalizedText("name", e => e.Names)` sorts by `name_search_<lang>` and filters with `name_search_<lang> LIKE k OR name_search LIKE k` (k = `ListText.Contains(SearchKey(term))`). Each list in §3.1 replaces its `Text("name", ...)` with it. The Category list sorts by `name` in the database today (`CategoryService.cs:28`) and Firm Holidays by date; both get `name_search*` columns and sort by `name_search_<lang>` like the others.
- Pickers ask the lookup's endpoint with `?active=true` and get `displayName` in the request's language, in that order.
- Responses that embed a lookup (`activityType: { id, name }` on a Time Entry, a Professional's Category, a Pre-bill line's Category) resolve `name` in the request's language on the server, from the rows read for the page (one `WhereIn` per lookup per page, as now).
- CSV: the lookup's own export writes `name` (the Primary Language name), `name_en`, `name_es` (Fee Types already do); `name_pt_br` is added only once the Primary Language can differ from pt-BR. Other exports (time entries `activity_type`, professionals `category`, ...) write the name in the Export's language: PR #238 adds the Export's `language` column, set when the Export is queued from the requester's `locale` preference (else the Primary Language), and the worker reads it.

### 3.6 Documents

- Pre-bill: names of Activity Types, Categories, Currencies, Correction Indexes and discount labels are resolved in the effective invoice language of the Payor (`EffectiveTerms.InvoiceLanguage`, already in the snapshot, `PrebillSnapshot.cs:24-41`). The Pre-bill screen shows them so (it previews what prints); its labels and buttons follow the User. `EmissionGenerator.Label` uses `LocalizedName.In`.
- Invoice (when built): copies each printed name in the invoice language at issue (ADR-0055); its e-mail to the Client is in the same language. Cover letter: the effective cover-letter language.
- Notifications to Users (`EmailJob`): the recipient's `locale` preference, else the Primary Language (today: pt-BR, the same for every current Tenant).
- **Gap found:** ADR-0045 lists invoice and cover-letter language among the Client's defaults, but the Client has no such field: every new arrangement takes `BillingArrangement.DefaultLanguage` (pt-BR), and the Pre-load leaves the legacy languages archived (`BillingArrangementsPreload.cs:578`, `BillingArrangementsPreload.Sisjuri.cs:48-49`). So every migrated Client is billed in Portuguese until someone changes it. See question 2.

### 3.7 Screens

Every admin screen of §3.1 shows the `LocalizedNameFields` block in its create and edit form, and its list shows the name in the User's language, with the Primary Language name in a second line when they differ. Screens: `/time-entries/activity-types`, `/professionals/categories`, `/time-entries/rejection-reasons`, `/work-groups` and `/work-groups/:id`, `/firm-holidays`, `/rates/tables` and `/rates/tables/:id`, `/profiles` and `/profiles/:id`, `/ebilling/code-sets`, the Indicators screens (after PR #228), and the Custom Field editor in `/settings`. Each feature's guide gets one field-help entry for the translation fields and links the shared Help Reference Rule Note "Nomes em outros idiomas" (no legal citation: a product rule).

### 3.8 API

For each lookup's own endpoints (`/api/activity-types`, `/api/professional-categories`, `/api/rejection-reasons`, `/api/work-groups`, `/api/firm-holidays`, `/api/rate-tables`, `/api/access/profiles` (and `/api/me` profile refs), `/api/ebilling/code-sets`, the Indicators endpoints, `/api/fee-types`, `/api/reference-lists/{list}`):

- Read: `{ ..., "name": "Reunião", "names": { "en": "Meeting", "es": null }, "displayName": "Meeting" }`. `names` has a key for each supported language other than the Primary Language.
- Write: `{ "name": "Reunião", "names": { "en": "Meeting" } }`; `PUT` replaces the whole record, so a missing or null key clears that translation, as for every other field. Problems (User saves only; the Pre-load never refuses, §6): `name` `required` / `too-long`; `names.en` `too-long`; `names.<lang>` `unsupported-language`; `duplicate-name` on the field whose language collides (ADR-0056 §5).
- Fee Types and Reference Lists change from `nameEn`/`nameEs` to `names` in the same PR as their web screens (internal API only today).
- Permissions are unchanged: each lookup keeps its own.

### 3.9 Audit

Each lookup's existing change log (Work Group history, Profile access changes, `updated_by/at` elsewhere) records `names.en: A → B` like any field.

## 4. Volumes and performance

**Expected volumes per Tenant** (assumptions from LegalDesk 12 and SISJURI catalogue sizes; confirmed by the Readiness Scan's row counts of each legacy table named in §3.1):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| activity_type | 80 | 1,000 | 2,000 |
| category | 15 | 100 | 200 |
| rejection_reason | 10 | 200 | 500 |
| work_group | 20 | 500 | 2,000 |
| firm_holiday | 150 | 2,000 | 6,000 (dated ones accumulate) |
| rate_table | 20 | 2,000 | 5,000 |
| profile | 10 | 50 | 100 |
| ebilling_code_set | 3 | 50 | 100 |
| currency / correction_index | 5 / 6 | 30 / 30 | 50 / 50 |
| Reference Lists (each) | 50 | 10,000 (Client Groups) | 20,000 |
| CAD_IDIOMA_ATIVIDADE (Pre-load read) | 0 | 3,000 | n/a |

Extra storage: 3 nullable names + 3 keys per row, typically ~60 bytes (keys equal to `name_search`, translations null), at most ~1.2 kB per row with three 200-character names. Largest table (Client Groups, 20,000 rows) grows by ≤ 24 MB at worst, ~1.2 MB typically.

**Queries and indexes:**
- *Lookup lists* (admin screens): one ordered query on `name_search_<lang>`, filter on two search-key columns. The tables in §3.1 are ≤ 6,000 rows, so the database sorts them without an index; only the Reference Lists (up to 20,000) get an index per language: `(name_search_en)`, `(name_search_es)`, `(name_search_pt_br)` beside the existing `(name_search)`, in both migrations. Category and Firm Holidays sort the same way once they have their `name_search*` columns.
- *Pickers*: the same query with `active = true`, top 50 matches for typed search (Reference Lists, Rate Tables) or the whole active list for small ones (Activity Types, Categories, Rejection Reasons ≤ 2,000, as today).
- *Big lists that show a lookup* (time entries, professionals, Pre-bill lines): unchanged query plans. They filter by the lookup's id (`Reference(...)`), never by its name, and resolve names for the page's rows only (one `WhereIn` per lookup per page). No new join on `time_entry`.
- *Uniqueness check on save*: one query `WHERE id <> @id AND active AND (name_search_pt_br = @k1 OR name_search_en = @k2 OR name_search_es = @k3)` on a table ≤ 20,000 rows; for Reference Lists served by the per-language indexes.
- *Request language*: no query (header + the cached Tenant Settings). An Export reads its stored `language`.

**Pagination:** admin lists keep their current paging (keyset by `(sort key, id)` where they page; whole list ≤ 2,000 rows otherwise); pickers top 50 for search. Nothing new walks a large table.

**Memory per request:** server: one page of lookups (≤ 100 rows × ≤ 1.2 kB); responses that embed lookups hold one dictionary of the page's lookups (≤ a few hundred `LocalizedName`s). Browser: admin pages hold one page with all names; pickers hold only `displayName`s, so picker payloads do not grow. Caches keep `LocalizedName` (one entry for every language), sized as today plus ≤ 1.2 kB per row.

**Time and timeouts:** every lookup request < 100 ms at the largest volume; saves < 50 ms. Migrations: one `ALTER TABLE ... ADD` per column and one `UPDATE` per table (≤ 20,000 rows, < 1 s per Tenant schema on both providers). The Pre-load reads `CAD_IDIOMA_ATIVIDADE` and the Category language tables whole (≤ 3,000 rows) with the existing Activity Type and Category steps.

**Load on others:** no new locks; time-entry and Pre-bill paths do the same number of queries. `tests/budgets.json` budgets stay; none is raised.

**How it is tested:** the conformance file on both stacks; per lookup, API tests on PostgreSQL (CI runs Oracle) for create with translations, display by `Accept-Language`, fallback, sort and search in English, duplicate-name per language and CSV columns; the Pre-load against the synthetic legacy Oracle (an Activity Type with an English row, a Spanish row and a French row; run twice); the Pre-bill test that a Category prints in the invoice language; `LocalizedNameCoverageTests`; the existing `[QueryBudget]` tests of the time-entries list and Pre-bill page assert the query count did not grow.

## 5. Acceptance Examples

Synthetic data. Primary Language pt-BR.

1. Activity Type "Reunião", English "Meeting", no Spanish. Bruno (UI pt-BR) sees "Reunião"; a User in en sees "Meeting"; a User in es sees "Reunião".
2. Activity Types "Audiência" (en "Hearing") and "Pesquisa" (en "Research") in the English UI sort "Hearing", "Research"; in pt-BR "Audiência", "Pesquisa". Typing "audiencia" in the English list finds "Hearing" (matches the Portuguese name).
3. Saving a second Activity Type with English name "Meeting" while "Reunião"/"Meeting" is active → 422 `duplicate-name` on `names.en`.
4. An English name typed equal to the Portuguese name is stored as no translation (`names.en` null).
5. A Payor with invoice language en: the Pre-bill lists Category "Sócio" (en "Partner") as "Partner", and Activity Type "Petição" (no English) as "Petição". Diego (UI pt-BR) reviewing it sees "Partner" in the document and Portuguese labels around it.
6. Renaming "Partner" to "Senior Partner" after the Invoice is issued: the Invoice still shows "Partner".
7. Diego (locale preference en) exports time entries: the `activity_type` column says "Meeting". Ana exports Activity Types: columns `name`, `name_en`, `name_es`.
8. Pre-load: `CAD_TIPOATIVIDADE` "Reunião" with `CAD_IDIOMA_ATIVIDADE` rows for ISO `en` "Meeting", `es` "Reunión", `fr` "Réunion" → name "Reunião", en "Meeting", es "Reunión"; French stays in the Legacy Archive. Running again changes nothing.
9. A Tenant Admin who has edited "Meeting" to "Client meeting" after the Pre-load: a new Pre-load run keeps "Client meeting" (the row's `updated_by` is no longer the Pre-load's actor, §6).
10. Built-in Profile "Advogado" (not renamed) shows "Attorney" in English after the seed; a renamed built-in Profile "Advogados SP" gets no translation.
11. A new lookup entity added with a plain `Name` and no exemption fails `LocalizedNameCoverageTests`.
12. Pre-load: two `CAD_TIPOATIVIDADE` rows "Reunião" and "Reunião interna" whose English rows are both "Meeting": both Activity Types are created with their English names, and the second gets `duplicate-localized-name` (en). Saving it from the screen with "Meeting" is refused until one is renamed; renaming resolves the Issue.
13. A Tenant Admin sets `tenancy.primaryLanguage` to `en` → refused with `primary-language-fixed`.

## 6. Pre-load

| Lookup | Step | Legacy → platform |
|---|---|---|
| Activity Type | `TimeEntriesPreload` (Activity Types part) | `CAD_TIPOATIVIDADE.DESCRICAO` → `name`; `CAD_IDIOMA_ATIVIDADE.DESCRICAO` joined to `CAD_IDIOMA` by `ID_IDIOMA`, `ISO` starting `en` → `name_en`, `es` → `name_es`; `pt` rows ignored (the base is pt); others archived. `DESCRICAO_PADRAO` per language stays archived (Default Narrative per language, a later slice, `docs/specs/timesheet-productivity.md:105`) |
| Category | `ProfessionalsPreload` | `CAD_CATEGORIA.DESCRICAO` → `name`; English/Spanish from `SSJR.CAD_IDIOMA_CATADVG` (the names SISJURI printed), else from `CAD_IDIOMA_CATEGORIA`; when both exist and differ, the SISJURI one wins and the informational Data Issue `category-translation-differs` names the language and both values (question 3) |
| Rejection Reason, Work Group, Firm Holiday, Rate Table, Fee Type, Reference Lists, Currency, Correction Index | their existing steps | legacy name → `name`; translations empty |
| Profile, curated holidays, official Code Sets, BCB currencies and indexes | platform seeds | all three languages from the seed; a seed migration fills translations only where `name` still equals the seeded pt-BR name |

**Never refused, never skipped:** per-language uniqueness is checked only on User saves. Two legacy rows that show the same name in a language are both kept; the second gets the informational Data Issue `duplicate-localized-name` (list, language, the other row's legacy id; no names in the Migration Report, ADR-0025), resolved when a User saves either row with distinct names. The step declares it in `IPreloadStep.Divergences` with its message in `features/migration-report/messages.ts`.

**Re-runs:** a re-run writes `name` and the translations only on rows the Pre-load still owns, i.e. whose `updated_by` is the step's actor (the rule `ReferenceListsPreload.cs:180` and `RatesPreload.cs:115` already use). Once a User has saved the row, the Pre-load leaves its names alone; no snapshot of the previous run is stored. The SISJURI language code is mapped through the same table the invoice-language mapping uses (question 2); until it exists, `SSJR.CAD_IDIOMA_CATADVG` rows whose language can't be mapped stay archived and are counted in the Migration Report (`category-translations-unmapped`, count only).

## 7. Open questions

Each researched in the repository and legacy sources cited above. **Provisional decisions (2026-12-02), pending the product owner:** 1B, 2A, 3B, 4A, 5A (the recommendations). The rest of this Spec is written to them.

1. **Primary Language: selectable now or fixed pt-BR?** ADR-0008 sells only to Brazilian Tenants during the programme. (A) A Tenant Setting selectable at provisioning; (B) the setting exists, fixed to pt-BR until a non-Brazilian Tenant is sold, while the model stays language-neutral. **Recommendation: B**: no screen to build or test now, and no data change later because `name` already means "Primary Language".
2. **Client's document language, and the legacy one.** ADR-0045 lists invoice and cover-letter language among Client defaults, but no Client field exists and migrated arrangements are all pt-BR (`BillingArrangementsPreload.cs:578`; SISJURI `IDIOMA`, `IDIOMA_CARTA_COB` archived only, `BillingArrangementsPreload.Sisjuri.cs:48-49`; LD12 `CAD_CLIENTE.ID_IDIOMARELATORIO`, `ID_IDIOMACARTA`, `docs/legacy/billing-open-points-research.md:68`). (A) Add both as Billing-owned Client defaults (like `ClientRateDefault`), copied into new arrangements, and map the legacy languages (LD12 by `CAD_IDIOMA.ISO`, SISJURI by its language table) into Client defaults and arrangements, with a Data Issue for codes that map to no supported language; (B) map legacy languages into arrangements only; (C) leave pt-BR and let firms fix it after the Cutover. **Recommendation: A**: otherwise every English-billed Client of a pilot gets Portuguese invoices on day one; it belongs to the billing baseline, before Invoices.
3. **Translations from the legacy, against "others start empty".** The legacy keeps English and Spanish names for Activity Types and Categories, and SISJURI prints the Category's in the pre-bill language. (A) Start every translation empty, as first asked; (B) map English and Spanish rows where the legacy has them, archive other languages, SISJURI first for Categories. **Recommendation: B** ("migrate everything"; and A would change what SISJURI-billed Clients see on their pre-bills).
4. **Pre-bill review screen language.** (A) The lookups inside the Pre-bill in the invoice language, as printed; (B) in the reviewer's language. **Recommendation: A**: the reviewer approves what the Client will read; the labels around it stay in the reviewer's language.
5. **E-billing Code names.** (A) Keep the official text only (exempt); (B) allow optional translations of a Code Set's codes. **Recommendation: A** for now: LEDES files carry codes, the official sets are English by definition, and a Tenant's own Code Set can already be named as it likes; revisit if a Brazilian firm asks for Portuguese labels in the picker.

## 8. Delivery plan

Each step is one PR, label `feature` unless noted, with its Feature Guide changes, both migrations and the list's filter, sort and CSV in the same PR.

1. **Shared type** (`internal`): `LocalizedName`, `SupportedLanguages`, `HasLocalizedName`, `RequestLanguage`, `ListFields.LocalizedText`, the conformance file and both test suites, `localized-name.ts` and `LocalizedNameFields`, `Accept-Language` in `http.ts`, the Tenant Setting `tenancy.primaryLanguage` with `PrimaryLanguageSettings` (fixed pt-BR), the Rule Note, and `LocalizedNameCoverageTests` with every not-yet-migrated lookup listed as "pending" (the list must only shrink).
2. **Activity Types**: columns, API `names`/`displayName`, screen, time-entry pickers and lists, CSV, Pre-load of `CAD_IDIOMA_ATIVIDADE`.
3. **Categories**: columns (and the new `name_search`), Professionals screens, Rate Table rows, Pre-bill summary, Pre-load of the Category language tables.
4. **Rejection Reasons**: columns, reject dialog, review lists.
5. **Fee Types and Reference Lists onto the shared type** (`internal`): `name_pt_br` and per-language keys added, `names` in the API, `feeTypeName`/`entryName`/`NameIn` removed; Reference Lists get the per-language indexes.
6. **Pre-bill in the invoice language**: Activity Types, Categories and discount labels (Arrangement Discount onto `LocalizedName`) resolved by the Payor's invoice language. (The Export `language` column comes with PR #238.)
7. **Work Groups and Firm Holidays** (curated holidays seeded in three languages).
8. **Rate Tables and Profiles** (seed migration `BuiltInProfileNames`, translations of unrenamed built-in Profiles including the Administrator's; ADR-0056 §8 amends ADR-0036 §5).
9. **Currencies and Correction Indexes** (after PR #228 merges) and **Code Sets**.
10. **Custom Fields**: `LocalizedText` validator to "Primary Language required", shared fallback in the web.
11. **Client document language** (question 2A): Billing-owned Client defaults, legacy mapping, Data Issues. Can run in parallel from step 1; it belongs with the billing baseline.

After step 10 the coverage test's "pending" list is empty and is removed.
