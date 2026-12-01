# Spec: the pilot field set on Clients, Matters and Professionals

The product owner decided on 2026-11-30 the fields the first pilot needs (`docs/legacy/field-gap-analysis.md` §4) and how Clients and Matters reference Professionals (ADR-0051, option C). This Spec covers the four **Reference Lists** (glossary), the Professional fields on Clients and Matters, and the Office and Practice Group of a Professional. Wording follows `docs/terminology.md` and the glossary.

**Who may do what:** any signed-in User reads the Reference Lists (pickers and lists need them). Only Users with `configuration.manage` (Tenant Admins) create or change their entries. The new fields of a Client or Matter are changed by whoever may change the record (`clients.edit`, `matters.edit`); the Office and Practice Group of a Professional by `professionals.manage`.

## 1. Reference Lists

Offices, Practice Areas, Practice Sub-areas, Practice Groups and Client Groups live in **Legal** (registered before Time & Expense, so a Professional Period references an Office with an ordinary cross-module foreign key, ADR-0031). One table each: `office`, `practice_area`, `practice_subarea`, `practice_group`, `client_group`.

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| code | Sigla | Code | Sigla | text ≤ 50 | no | Unique in its list ignoring case, when set. Legacy codes are kept as they are (LD12 `SIGLA`, or `CODIGO` when there is none) |
| name | Nome (pt-BR) | Name (Portuguese) | Nombre (portugués) | text ≤ 100 | yes | Unique in its list ignoring case and accents (a sub-area: within its Practice Area). Lists sort by it |
| nameEn, nameEs | Nome em inglês / espanhol | English / Spanish name | Nombre en inglés / español | text ≤ 100 | no | Shown to Users reading in that language; the pt-BR name otherwise |
| active | Ativo | Active | Activo | yes/no | default yes | An inactive entry can't be chosen for a new or changed value; records that have it keep it |
| practiceArea (sub-areas only) | Área jurídica | Practice area | Área de práctica | Practice Area | yes | Fixed once created (records point at the pair) |

- **No delete** (records reference the entries with foreign keys, ADR-0031): deactivate instead. LD12 deactivates too (`CAD_AREAJURIDICA.ATIVO`, I01:4292: "quando for desativado não permite mais a utilização no sistema").
- Uniqueness is checked by the application when a value is new or changed; migrated duplicates stay until a Tenant Admin renames them (ADR-0028). The database enforces it for entries created here only: unique indexes on the search key and the upper-cased code limited to native rows (PostgreSQL `WHERE legacy_source IS NULL`, Oracle function-based `CASE WHEN legacy_source IS NULL ...` indexes); a concurrent duplicate is answered `duplicate-name`.
- Search matches the name's search key or the code; a typed `%` or `_` is matched literally.
- **What is left for later** (archived, `docs/legacy/field-gap-analysis.md`): an Office's company (`ID_EMPRESA`), address and business-day calendar (joins Firm Holidays, ADR-0042); a Practice Group's Office, parent group and leader (`CAD_GRUPOJURIDICO` I01:4689-4708); Activity Types per Practice Area (RN-189).

API: `/api/reference-lists/{list}` with `list` = `offices`, `practice-areas`, `practice-subareas`, `practice-groups`, `client-groups`. `GET` (search, `active`, `practiceAreaId` for sub-areas, `ids` (repeated, ≤ 100: the labels of chosen filter values), `sort`, `f`, `page`, `pageSize` ≤ 100; a sub-area carries its `practiceArea` names), `GET /export` (CSV, same filters), `GET /{id}`, `POST`, `PUT /{id}` (with `version`). Web: Administração → Tabelas de apoio (`/reference-lists/{list}`), one tab per list, editing in a dialog.

## 2. Professionals on Clients and Matters (ADR-0051)

| Field | On | pt-BR | en (UI) | es | Rule |
|---|---|---|---|---|---|
| responsiblePartnerId | Client, Matter | Sócio responsável | Responsible attorney | Socio responsable | An active Professional who is a partner in today's Professional Period, or flagged Reviewer |
| requestingProfessionalId | Matter | Solicitante | Requesting attorney | Solicitante | Any active Professional |
| originatingProfessionalId | Matter | Originador | Originating attorney | Originador | Any active Professional |
| reviewerProfessionalId | Matter | Revisor do caso | Matter reviewer | Revisor del asunto | As the Responsible Partner (ADR-0051 §4) |
| clientGroupId | Client | Grupo econômico | Client group | Grupo económico | An active Client Group |
| officeId | Matter | Unidade do escritório | Office | Oficina | An active Office |
| practiceAreaId, practiceSubareaId | Matter | Área jurídica, Subárea | Practice area, Sub-area | Área de práctica, Subárea | Active; the sub-area belongs to the area; a sub-area needs an area |

- **Evidence for the roles.** LD12 offers as a Client's and a Matter's *Responsável* only Professionals without exit date who are partner or reviewer (`ViewModel/Cadastro/DefaultClienteView.cs:336`, `DefaultCasoView.cs:481`: `DataSaida = null AND (Socio = S OR Revisor = S)`), and any Professional without exit date as *Solicitante* (`DefaultCasoView.cs:507`) and *Revisor do Caso* (`:788`). ADR-0051 §4 (accepted) asks partner or reviewer for the Matter Reviewer, as LD12 asks of pre-bill reviewers (`WebAPI/Controllers/OData/PreFaturaRevisorViewsController.cs:104`); that is what is built.
- **Checked when new or changed.** A value saved earlier (or migrated) stays valid when the Professional later leaves or stops being a partner; choosing it again is refused. The partner flag is read from the Professional Period of the day of the save (ADR-0033 §4).
- **Optional.** LD12 requires a Client's *Responsável* (`CAD_CLIENTE.ID_PROFISSIONAL_RESP` NOT NULL, I01:6196) and SISJURI a Matter's `SOCIO_RESPONSAVEL`. Here they are optional, so Clients can be registered before Professionals; a Tenant makes them required with a Layout (ADR-0019).
- **Default for new Matters.** The Matter editor fills the Responsible Partner from the Client's when a new Matter is started; the User may change it.
- **API (PUT):** for these optional fields, a property left out of the request keeps the saved value, and an explicit `null` clears it (so an older client can't clear them by omission). POST treats an absent property as empty.
- **Lists' filters:** the advanced filter searches Professionals and entries on the server (`/api/professionals?search=`, `/api/reference-lists/{list}?search=`) and shows the chosen values' names by id (`?ids=`, at most 100). Sub-areas read "Área › Subárea". On Oracle, each filterable column also has a `(column, 0)` index, so the `empty` filter uses an index.
- Legal stores the ids only; the foreign keys `fk_client_responsible_professional` etc. are added by a Time & Expense migration (ADR-0051 §2). Names and initials are read through `IProfessionalDirectory` (`TimeExpense.Contracts`).

**Lists.** Every field filters with `in`, `notIn`, `empty`, `notEmpty`. The Reference List fields sort by the entry's pt-BR name (same module, a join); the Professional fields don't sort (ADR-0051 §5). The CSV export carries each one's code and name (Professionals: initials and name). Default columns after the slice: Clients — code, name, CNPJ/CPF, Responsible Partner, Client Group, stage, status; Matters — client, number, title, Responsible Partner, Office, Practice Area, status.

## 3. Office and Practice Group of a Professional

Both are values of the **Professional Period** (ADR-0033: they classify a month's work), **required** (*decided, owner, 2026-12-01*: every Professional has an Office and a Practice Group, as SISJURI v11's escritório and grupo jurídico; the Office also gives the Professional's holiday calendar, ADR-0054 §4): creating or editing a Professional without both is refused (`required` on `period.officeId` / `period.practiceGroupId`), active entries only when new or changed. A migrated Professional whose current value or any month of its history is empty keeps it empty with one Data Issue per Professional, `office-missing` / `practice-group-missing`, whose value lists them (`current` and the start months of the history rows without one, e.g. "current; 2021-05", worded by the screen in each language; counted in the Readiness Scan). Saving the Professional asks for the current one; **Corrigir período** on the periods history corrects only the Office and Practice Group of one past period (`POST /api/professionals/{id}/periods/{periodId}/correct` with the version, both ids and a reason; any existing entry, active or not; recorded in the Professional's history as `PeriodCorrected`; Category, partner flag, hours and later periods untouched). The issue resolves only when no period lacks the value any more, never on a save of other fields; meanwhile those days count the whole-firm and national holidays. *Legacy evidence:* neither system guarantees them. LegalDesk 12 `CAD_PROFISSIONAL.ID_ESCRITORIO`/`ID_GRUPOJURIDICO` have their NOT NULL commented out (`Instalação LegalDesk 01 - Estrutura Dados.sql:5921-5922`), the model doesn't require them (`Model/Models/Profissional.cs:81-94`), and the cut-off refuses entries when the Office is missing (`EscritorioProfCadastro`, `Rule/Faturamento/TimesheetPeriodoCorteNDias.cs:309`). `CAD_RESUMOHISTORICO.ID_ESCRITORIO`/`ID_GRUPOJURIDICO` are nullable (`…:26311-26312`) and filled by look-ups that yield null when the SISJURI office or sector has no LegalDesk 12 match (`Instalação LegalDesk 05 - Sync com Sisjuri.sql:39393-39394`). SISJURI's Professional form requires `ESCRITORIO` and `SETOR` (`BCSCadastro/DMs/ProfissionalDM.dfm:106-113`, `Required = True`), but the database doesn't: in `RCR.ADVOGADO` and in the monthly history `SSJR.CAD_ADVOGADO_HIST` (view `RCR.ADVOGADO_ANOMES`, Sync :1432-1500) both columns are nullable, with only a foreign key to `RCR.SETOR`, and no trigger enforces them (SISJURI structure print, checked by the coordinator, 2026-12-01). The Professionals list filters by them and sorts by their names (the list is read in memory, ADR-0033); the export carries code and name.

## 4. Volumes and performance

**Expected volumes per Tenant:**

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| office | 1-5 | 30 | 50 |
| practice_area / practice_subarea | 10 / 30 | 60 / 300 | 100 / 1,000 |
| practice_group | 10 | 200 | 500 |
| client_group | 100 | 5,000 | 20,000 |
| client (new columns) | 5,000 | 100,000 | 500,000 |
| matter (new columns) | 30,000 | 1,000,000 | 5,000,000 |
| professional_period (new columns) | 1,000 | 20,000 | 50,000 |

**Queries and indexes:**
- Reference List screens and pickers: one list filtered by search/active, ordered by `name_search`, paged (`pageSize` ≤ 100). Index `name_search` on each table; sub-areas `(practice_area_id, name_search)`. Client groups are the only list that grows; the picker searches with a prefix-free `LIKE` on the upper-cased name, acceptable at 20,000 rows (one table scan of short rows, < 20 ms).
- Clients and Matters lists: a filter on any new column is an indexed equality (`in`) — one index per column (`client.responsible_professional_id`, `client.client_group_id`, `matter.responsible_professional_id`, `requesting_…`, `originating_…`, `reviewer_…`, `office_id`, `practice_area_id`, `practice_subarea_id`), on both providers. A sort by an Office, Practice Area or Client Group name joins the small list and sorts the filtered set like any other sort key (same cost as today's sort by the Client's name).
- Professional names on a page: one `IProfessionalDirectory.GetAsync` call per page (≤ 100 ids, one query on `professional` plus one on `person`). Export: one `SELECT DISTINCT` over the union of the Professional columns of the filtered set (bounded by the number of Professionals, ≤ 5,000), then one directory call; the rows stream as today.
- Saves: one directory call for the changed Professional ids, one primary-key read per changed Reference List value.

**Pagination:** Reference Lists page by offset (they stay under 20,000 rows and pickers read the first page). Clients and Matters keep their current paging; the new filters don't change it.

**Memory per request:** one page of entries; on export, the distinct Professional summaries (≤ 5,000 small records) plus the streamed rows. The browser holds one page.

**Time and timeouts:** every request under 300 ms at the largest volume (index lookups and one small join). Pre-load: the Reference Lists step reads five small tables; the Professional references step (order 205) reads two columns per Client and five per Matter, streamed in batches of 1,000 Matters with one directory call per batch (1,000,000 Matters in under ten minutes, within the Pre-load's budget).

**Load on others:** no locks beyond the row being saved; the Time & Expense foreign keys check `professional` by primary key on each save.

**How it is tested:** API tests on PostgreSQL (`make test`) and Oracle (`make test-oracle`, CI): Reference List rules, role rules, list filters and sorts, export columns; `ModuleOrderTests` (every `_professional_id` column of Legal has its foreign key); the Pre-load tests on the synthetic legacy database (`LEGALDESK_TEST_LEGACY=1`). The performance suite's Matters case gains a filter on the Responsible Partner and a sort by Office (budget p95 < 300 ms at 1,000,000 Matters).

## 5. Pre-load

| Step | Order | Reads | Writes |
|---|---|---|---|
| `legal.reference-lists` | 90 | `CAD_ESCRITORIO` (SIGLA, CODIGO, NOME, ATIVO), `CAD_AREAJURIDICA` (SIGLA, CODIGO, NOME, ATIVO), `CAD_SUBAREAJURIDICA` (ID_AREAJURIDICA, SIGLA, CODIGO, NOME, ATIVO), `CAD_GRUPOJURIDICO` (SIGLA, CODIGO, NOME, ATIVO), `CAD_GRUPOEMPRESA` (CODIGO, NOME) | the five lists, by legacy key; a Client Group is active (LD12 has no flag). An entry a Tenant Admin changed after it was migrated (last changed by someone other than `migration`) keeps its code, names and active flag on later runs (`kept:changed-by-tenant`). Duplicate codes and names are migrated as they are and counted per list in the Migration Report (`duplicate:code`, `duplicate:name`) |
| `legal.clients-matters` | 100 | adds `CAD_CLIENTE.ID_GRUPOEMPRESA`, `CAD_CASO.ID_ESCRITORIO`, `ID_AREAJURIDICA`, `ID_SUBAREAJURIDICA` | the Reference List columns |
| `legal.professional-references` | 205 | `CAD_CLIENTE.ID_PROFISSIONAL_RESP`; `CAD_CASO.ID_PROFISSIONAL_RESP`, `_SOLIC`, `_ORIGINADOR`, `_REVISOR` | the Professional columns, after Professionals (200) |
| `time-expense.professionals` | 200 | adds `CAD_PROFISSIONAL.ID_ESCRITORIO`, `ID_GRUPOJURIDICO`, `CAD_RESUMOHISTORICO.ID_ESCRITORIO`, `ID_GRUPOJURIDICO` | the Office and Practice Group of each period |

A legacy value that points at no migrated row leaves the field empty and raises a Data Issue on the record with the legacy value (`reference-missing`, ADR-0028); a migrated value is kept whatever its Professional's role or the entry's active flag (ADR-0017: as they are). The SISJURI counterparts (`RCR.ESCRITORIO`, `RCR.SETOR`, `RCR.GRUPOEMP`, `SSJR.CAD_AREA`, `SSJR.CAD_SUBAREA`) are archived with every column (ADR-0030).

## 6. Open questions

None blocking. For the product owner to confirm: the Responsible Partner stays optional (a Layout makes it required); the Matter Reviewer follows ADR-0051 (partner or reviewer), stricter than LD12's lookup.

## 7. Delivery plan

1. `feature` — ADR-0051 accepted, `IProfessionalDirectory`, the Reference Lists (API, screens, Pre-load step 90).
2. `feature` — the Client and Matter fields, their lists, exports, editors, Pre-load (100 and 205).
3. `feature` — the Professional's Office and Practice Group.
