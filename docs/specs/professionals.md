# Spec: Professionals and Categories (Time & Expense, slice 1)

ADR-0033 decides the model, and `docs/terminology.md` the wording. The legacy reference is `docs/legacy/professionals-time-mapping.md`, and the migration is in `docs/specs/migration-professionals.md`. This slice covers **Category**, **Professional** and its **Professional Periods**. Time entries, Activity types, rates and Work Groups come in later slices.

Field names are the API and Condition names (`professional.partner`). Custom Fields a Tenant adds live under `custom` (`professional.custom.employeeNumber`).

**Who may do what:** any signed-in User reads Professionals and Categories, since pickers need them. Only a **Tenant Admin** creates or changes them, because a Professional's sign-in decides whose time a User records.

## Category

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| code | Sigla | Code | Sigla | text ≤ 10 | yes | Unique per Tenant, ignoring case |
| name | Nome | Name | Nombre | text ≤ 100 | yes | |
| active | Ativa | Active | Activa | yes/no | default yes | Inactive: can't be chosen for a new period; existing periods keep it |

The UI calls the list *Categorias* / *Classifications* / *Categorías*.

**Operations:**
- Create and edit.
- Deactivate and reactivate (edit `active`).
- There is no delete.

The list shows how many active Professionals have each Category this month.

## Professional

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| person | Pessoa | Person | Persona | Person (Legal) | yes | An individual (CPF), not merged. Created first through `POST /api/persons` when new. On create, refused if the Person is already a Professional. Its name, CPF and e-mail are edited through `PUT /api/persons/{id}/identity`, and they change for every role of the Person |
| initials | Sigla | Initials | Sigla | text ≤ 10 | yes | Stored upper case; unique per Tenant |
| displayName | Apelido | Display name | Nombre para mostrar | text ≤ 50 | no | Lists show it instead of the full name |
| barNumber | OAB | Bar number (OAB) | Matrícula (OAB) | text ≤ 20 | no | As written |
| reviewer | Revisor | Reviewer | Revisor | yes/no | default no | Not versioned by month |
| startedOn | Data de entrada | Start date | Fecha de ingreso | date | yes, default today | May be in the future; not after `leftOn` |
| leftOn | Data de saída | End date | Fecha de egreso | date | while Inactive | Set by Deactivate: not in the future, not before `startedOn`. Cleared by Reactivate |
| status | Situação | Status | Estado | Active / Inactive | default Active | Changed only through Deactivate and Reactivate |
| login | Usuário | User name | Usuario de acceso | text ≤ 100 | no | The User's Keycloak `preferred_username`, stored lower case. Letters, digits and `. _ @ -` only. Unique when present |
| notes | Observações | Notes | Observaciones | long text | no | |
| **Period:** category | Categoria | Classification | Categoría | Category | yes | Active, unless it is already the one in effect |
| **Period:** partner | Sócio | Partner | Socio | yes/no | default no | |
| **Period:** dailyHours | Horas por dia | Expected hours per day | Horas diarias esperadas | decimal | yes, default 8 | 0 to 24, up to two decimals |
| **Period:** effectiveFrom | Vigência a partir de | Effective from | Vigente desde | month | on edit, default the current month | Not before the start month; may be a future month |

### Professional Periods (ADR-0033)

A period starts on the first day of a month and lasts until the next period starts.

- **The month's values:** the values of month M come from the period with the latest start on or before M. Before the first period, the first period applies.
- **On create,** the first period starts in the month of `startedOn`.
- **On edit,** if the period values sent differ from those in effect in `effectiveFrom`'s month, they apply from that month onward:
  - later periods are removed;
  - a period starting that month is updated, or a new one is added;
  - consecutive periods with equal values merge.
- **Unchanged values** leave the periods untouched, even if later periods exist. So saving other fields never drops a scheduled change.
- **Moving `startedOn` earlier** than the first period moves the first period back to that month.

**Endpoints:**
- `GET /api/professionals/{id}` returns `current` (this month's period) and `periods` (the history, oldest first).
- `GET /api/professionals/me` returns the signed-in User's Professional, or 404 when the User has none. Such a User can't record time.

### Operations

- **Create** (Tenant Admin): Person + fields + first period.
- **Edit** (Tenant Admin). A stale `version` returns 409.
- **Deactivate:** needs a reason and an end date (default today). It is recorded in `professional_status_change`.
- **Reactivate:** needs a reason. It is recorded in the same history.
- **No delete.** Professionals are never deleted (ADR-0031).

### List

The list follows `docs/ux/reference-patterns.md`, like Clients:
- **Search:** name, initials, display name, bar number, user name, or the start of the CPF.
- **Status tabs with counts:** Active, Inactive, All.
- **Filters:** Category (this month's), partner, with or without a user name, and with Data Issues.
- **Order and paging:** by name, paged.
- **Columns:** Category and partner show this month's values.

### Configuration

`professional` is a configurable entity (ADR-0019). Its standard fields are those above, with `category` as the Category **code** and `name` as the Person's name; the period fields hold this month's values. The default Layout has three sections:
- **Identification:** name, initials, display name, bar number;
- **Classification:** category, partner, reviewer, hours per day;
- **Employment:** start date, end date, status, user name, notes.

On save, the server refuses invalid Custom Field values and Layout-required fields that are empty.

## Acceptance Examples

1. **New Professional for a new person.** The Tenant Admin creates the Person "Maria Fictícia Souza" (CPF 111.444.777-35), then the Professional MFS, Category ASS, 8 h, started 2024-03-10, user name `Maria.Ficticia`. Result: a Professional with user name `maria.ficticia` and one period from 2024-03-01. Signed in as `maria.ficticia`, `GET /me` returns MFS; another User gets 404.
2. **Refusals:** each of these is refused with the code shown.
   - A second Professional for the same Person: `already-professional`.
   - Initials `mfs` when MFS exists: `duplicate-initials`.
   - User name `MARIA.FICTICIA` when taken: `duplicate-login`.
   - User name with spaces: `invalid-login`.
   - A company Person: `person-not-individual`.
   - An inactive Category: `category-inactive`.
   - 25 hours per day: `invalid-daily-hours`.
3. **Scheduled promotion.** Category SEN at 7.5 h effective next month adds a second period; this month still shows ASS.
4. **Editing other fields** with this month's values (ASS, 8 h) keeps the scheduled period.
5. **Correction from the start month.** SEN and partner, effective 2024-03, replaces every later period and leaves one period. An effective month before the start month is refused (`before-start-date`).
6. **Deactivate:**
   - without a reason, it is refused (`reason-required`);
   - with an end date before the start date, it is refused (`before-start-date`);
   - with a reason and the date 2026-10-31, the status is Inactive and the end date is set;
   - deactivating again is refused (`already-inactive`);
   - reactivating clears the end date;
   - the history lists Reactivated, then Deactivated, with who.
7. **List.** With MFS inactive and JF active, the Active tab shows JF with counts 1 / 1 / 2. Searching "ficticia souza" finds MFS (ignoring case and accents); searching "390533" (the start of a CPF) finds JF.
8. **Person merge (ADR-0028).** Two Persons share a CPF, each a Professional (AF, AF2). Merging them into the first moves AF2 to the kept Person. Both get the Data Issue `shared-person`. Deactivating AF2 resolves both.
9. **Categories.**
   - A User without the Tenant Admin role can't create one (403).
   - Code `soc` when SOC exists is refused (`duplicate-code`).
   - Deactivating SOC hides it from `?active=true`.
   - A stale version returns 409.

## Decided from the legacy code (no Domain Expert question needed)

Researched in SISJURI v11, LegalDesk 12 code, the `.ia` reverse-engineering docs and the DDL, 2026-11-29. Abbreviations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `SJ` = `/mnt/e/Projetos/sisjuriv11`.

- **The partner flag is the Professional's, not the Category's.**
  - SISJURI has `RCR.ADVOGADO.SOCIO` (SJ `BCSCadastro/Frames/ProfissionalFA.dfm:264`); `RCR.CATADVG` has no partner column (SJ `DMs/CategoriaProfissionaisDM.dfm:29-39`).
  - It is versioned by month in SISJURI (`SSJR.CAD_ADVOGADO_HIST`, exposed as view `RCR.ADVOGADO_ANOMES`; LD `…/Sync com Sisjuri.sql:1432-1500`) and in the BackOffice history (`LD/Rule/BackOffice/GerarHistoricoProfissional.cs:52-140`). So it belongs to the period.
- **Reviewer is a Professional flag meaning "may review pre-bills"**, not versioned.
  - Pickers for the Matter's and Client's responsible professional and for pre-bill reviewers filter on "partner or reviewer" (`LD/ViewModel/Cadastro/DefaultCasoView.cs:474-481`; `LD/WebAPI/Controllers/OData/PreFaturaRevisorViewsController.cs:104`).
  - `CATADVG.REVISOR` is only a default copied when a Category is chosen (SJ `ProfissionalFA.pas:262-266`).
  - Enforcing "responsible must be partner or reviewer" comes with the Matter's responsible field. In the legacy it lives in the pickers only.
- **Expected hours per day are hours per working day**, compared with minutes / 60 (`LD/WebAPI/Controllers/MonitorController.cs:239-240`), and versioned monthly (`CAD_RESUMOHISTORICO.HORAS_DIA`, `ADVOGADO_ANOMES.HORAS_DIA`).
- **An end date makes the Professional inactive at once**, whatever the date. Rule `LancamentoProfissionalInativo` refuses entries when `DataSaida` has a value, without comparing dates (`LD/Rule/Faturamento/LancamentoProfissionalInativo.cs:28-43`). Hence Deactivate refuses a future end date: an end date always means "already left".
- **Initials are stored upper case.** The LegalDesk 12 API uppercases them on create and update (`LD/WebAPI/Controllers/OData/ProfissionalViewsController.cs:216,286`), and they are unique per licence (`CAD_PROF_SIGLA_UK`).
- **An inactive Category can't be chosen, but existing Professionals keep it.** This follows SISJURI's lookup (`WHERE STATUS='A'` for choosing, full list for display; SJ `ProfissionalFA.dfm:610-624`). LegalDesk 12 has no filter at all; that gap is not carried over.
- **`CAD_RESUMOHISTORICO.VALOR_HORA` is the Category's rate in the firm's standard rate table, not a cost** (`ssjr.gerenc_fn_valorhora`, `…/Sync com Sisjuri.sql:927-979`). It is derived from rate tables, so it is not migrated onto periods (Billing).
- **One sign-in per Professional.** LegalDesk 12 allows several Users per Professional (`SIS_USUARIO.ID_PROFISSIONAL`, non-unique index), but the SISJURI sync treats it as 1:1 (`…/Sync com Sisjuri.sql:30871-30975`). The new model keeps one optional user name per Professional, unique. The Users slice maps the legacy login (`USUARIO_AD`, or `USUARIO_IDP` for SSO).

## Open questions for the Domain Expert

Each was researched first. Only questions the code doesn't answer, or answers inconsistently, are listed. Questions for the time-entry slice are kept here so they aren't lost.

1. **Is one Professional per Person a rule?**
   - *Checked:* `CAD_PROFISSIONAL_PESSOA_IX` is not unique (DDL); `ProfissionalViewsController.CreateEntity` attaches an existing Person without a check (`:218-230`); `ProfissionaisCountAtivo` counts active Professionals per Person (`ViewModel/Mapping/MappingInitializer.cs:117`); the SISJURI sync works 1:1.
   - *Code suggests* 1:1 in practice, never enforced.
   - *Built:* new ones are refused; migrated or merged duplicates are kept, with Data Issue `shared-person`.
2. **May an end date precede the start date?**
   - *Checked:* no validation in LegalDesk 12 rules, controllers or DDL, nor in the SISJURI frame.
   - *Built:* refused in the app. The Pre-load uses the start date, with Data Issue `end-date-before-start-date`.
3. **SISJURI history of the partner flag.** The install's `CAD_RESUMOHISTORICO` has no `SOCIO`, so migrated periods all carry the current partner flag. SISJURI's `CAD_ADVOGADO_HIST.SOCIO` has the monthly truth.
   - *Question:* should the Pre-load read it for SISJURI customers (the table is archived; mapping it is a follow-up)?
4. **Placeholder Professionals (`VIRTUAL = 'S'`).** These are created by the Protheus integration for unallocated managerial amounts ("Não Alocados", SIGLA `ESC`; `…/Sync com Protheus (Dados).sql:2690-2790`). They are not people.
   - *Built:* migrated with Data Issue `virtual-professional` (ADR-0028: every row is migrated).
   - *Question:* may they be dropped instead, as an Intentional Divergence?
5. **Category daily cap and targets** (`LIMITE_HORAS`, `META_HORAS`, `META_PADRAO`).
   - **`LIMITE_HORAS`** is hours per day for any Category: rule `TimesheetEstagiario` compares it with minutes / 60 (`LD/Rule/Faturamento/TimesheetEstagiario.cs:51-80`), despite the name.
   - **`META_HORAS`** is monthly hours used only by managerial cost allocation (`fat_vw_tempo_prof`, Objetos.sql:1789-1830). The manual and the code disagree on which parameter value uses it.
   - **`META_PADRAO`** has no reader in LegalDesk 12 or SISJURI (validated 0–200 only, `LD/Model/Models/Categoria.cs:55-58`).
   - *Questions:* keep the daily cap for time entries, and should it read the Category of the entry's month (the legacy reads the current one)? Is `META_PADRAO` dropped? All three are archived; none is mapped yet.
6. **Category names per language.** SISJURI prints the Category in the Matter's language on pre-bills (`SSJR.CAD_IDIOMA_CATADVG`; SJ `BCSFaturamento/…/02 - Objetos BCSFaturamento Versao Atual.sql:112-117`). The BackOffice has `CAD_IDIOMA_CATEGORIA`, but nothing reads it.
   - *Question:* is this needed for the first Tenants' invoices (Billing slice)? Both tables are archived.
7. **Rate exceptions by Category and by Professional** (SISJURI `CAD_EXCHONCATEG_HIST`, `CAD_EXCHONPROF_HIST`; `fat_fn_calculavalorhora`). LegalDesk 12 has no trace of them (grep of all its DDL), and BKO 12 §5 calls them "out of the product".
   - *Question:* drop them, or keep them for SISJURI customers? How are those customers migrated? (Billing slice.)
8. **Time entry: worker and billed-as Professional.** The legacy label "Profissional Revisado" (`LD/ViewModel/Cadastro/DefaultTimesheetView.cs:530`), the sync (TRAB → `cod_advg_real`, REV → `cod_advg`) and valuation by REV show that REV is *the Professional the time is billed under*.
   - *Question:* should new entries keep both, and who may set a different billed-as Professional? (Time-entry slice.)
9. **Recording time for others.** The legacy requires the actor to be a Professional with Work Group authority over the target (`LD/Rule/Faturamento/TimesheetManagedProfessional.cs`); the target needs no User.
   - *Question:* keep Work Groups, or a simpler "assistant" permission? (Time-entry slice.)
10. **Matter without a rate-table row for the entry's month.** The code refuses; the owner's note says fall back to the previous month (BKO 11 vs 12); `FAT_FN_TABELA_PADRAO` falls back to the Matter's value (Objetos.sql:1838-1880). (Billing slice.)
11. **Cut-off policy** (date, monthly, weekly, N days with gap block): all four exist as preferences, and which ones firms use isn't in code. (Time-entry slice.)
12. **Rounding to the billing increment under fractional hours.** RN-200 skips rounding under `HF`, RN-201 doesn't (`.ia/rules.md`). (Time-entry slice.)
13. **E-billing (LEDES/UTBMS) obligations** for the first Tenants: not in code. (Billing slice.)
14. **24 h per day and the Category cap compare exact instants**, not calendar days (`.ia/rules.md:2948`; `TimesheetEstagiario.cs:64-67`). *Proposal:* compare calendar days. (Time-entry slice.)
