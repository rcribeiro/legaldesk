# Legacy → New Mapping Spec: Persons, Clients, Matters and Payors

ADR-0016 requires a mapping spec for every migrated entity. This one feeds the Pre-load of ADR-0017 for the golden module (ADR-0024).

- **Source:** LegalDesk 12's `LDESK` tables. In an installation with SISJURI v11, they already hold the synced Cadastros (`docs/legacy/sisjuri-ld12-sync.md`).
- **Synthetic test source:** `infra/legacy-oracle/init/01-ldesk-synthetic.sql`.
- **Real copies:** handled per ADR-0015, or ADR-0025 for Juritis.

## General rules

- **Legacy keys:** every new row keeps `legacy_source` (e.g. `ldesk.cad_cliente`) and `legacy_id` (the legacy primary key), so the Pre-load can run again and update rows instead of duplicating them (ADR-0016).
- **Ownership:** only Persons used by a migrated Client, Payor or Professional (`CAD_PROFISSIONAL.ID_PESSOA`) are migrated by this step. The Professional itself is mapped by Time & Expense (`docs/specs/migration-professionals.md`). Contacts and parties come with their own slices.
- **Dates:** legacy `TIMESTAMP WITH TIME ZONE` values become dates in America/Sao_Paulo.
- **Readiness Scan:** a record that breaks a rule of the new model is not migrated. It goes into the Readiness Scan with a problem code. It is either fixed in the source system before Cutover (a cleansing rule), or becomes an Intentional Divergence written below.
- **Reports and logs carry no personal data:** only counts, problem codes and legacy keys (ADR-0025).

## Person ← `LDESK.CAD_PESSOA` + `CAD_PESSOAENDERECO`

| New | Legacy | Rule |
|---|---|---|
| kind | `TIPO` F/J/E, `ESTRANGEIRO` | F → Individual, J → Company, E or `ESTRANGEIRO='S'` → Foreign |
| name / tradeName | `NOME` / `NOME_FANTASIA` | Trimmed |
| taxId | `CNPJCPF` | Normalized. **Every Person is migrated (ADR-0028).** An invalid CPF/CNPJ leaves the field empty, with Data Issue `invalid-tax-id` holding the legacy value; a missing one where required → Data Issue `missing-tax-id`. **Rows sharing a CPF/CNPJ are not merged:** each is migrated with Data Issue `possible-duplicate`, and the customer merges them with the Person merge tool, before or after the Cutover. Why there are so many: the LD12 sync creates a new Person when a payor's data changes and the old Person is used elsewhere |
| stateRegistration / municipalRegistration | `INSCRICAO_ESTADUAL` / `INSCRICAO_MUNICIPAL` | |
| email / phone | `EMAIL` / `TELEFONE` | Invalid e-mail → dropped, with warning `invalid-email` |
| addresses | `CAD_PESSOAENDERECO` | street ← `LOGRADOURO`, or `ENDERECO_INTERNACIONAL` for foreign addresses. country comes from `ID_PAIS` (ISO code, default BR). **A Brazilian address gets its IBGE Municipality (ADR-0032)**, matched from `ID_CIDADE` (see "Municipalities" below); unmatched, it keeps the `CAD_CIDADE.NOME` / state text, with Data Issue `unknown-municipality` holding it. A foreign address keeps city and state as text. **Main** is the Client's `ID_PESSOAENDERECO_PRINCIPAL`, else the first address |

### Municipalities ← `LDESK.CAD_CIDADE` (ADR-0032)

No LegalDesk 12 column reliably holds the IBGE code; what `CAD_CIDADE` carries depends on how the row was loaded (research of the legacy code, structure only):

- `CODIGO_IBGE` (`VARCHAR2(7)`) was added by a later update (`Atualização LegalDesk 01 - Estrutura Dados.sql`:2190, `BackOffice LegalDesk 01 - Estrutura Dados.sql`:2683), so older installs lack it. Only the back-office city form fills it, by hand; no script or sync writes it.
- The back-office reference data (`BackOffice LegalDesk 04 - Dados Oficiais.sql`:1076-1197) writes the IBGE code into both `CODIGO` and `CODIGO2` (type `M`).
- The SISJURI v11 sync (`Instalação LegalDesk 05 - Sync com Sisjuri.sql`:4623-4632, trigger at 29198-29270) writes SISJURI's `CIDNCODIGO` into `CODIGO` and a random negative number into `CODIGO2`; SISJURI's own `RCR.CIDADE.IBGE` is never carried over.
- The Protheus sync (`Instalação LegalDesk 12 - Sync com Protheus (Carga Inicial).sql`:192-228) writes `CC2_EST || '_' || CC2_CODMUN`, e.g. `SP_50308`.
- The installation reference data (`Instalação LegalDesk 04 - Dados Oficiais.sql`) holds comarcas (type `C`, codes `T<n>`), not municipalities.

So a city is matched, in order: by `CODIGO_IBGE` when the column exists and is filled; by `CODIGO` or `CODIGO2` holding a 7-digit IBGE code, or by a Protheus `UF_CODMUN` code (the state's 2-digit IBGE code followed by the 5 digits), both only when that Municipality is in the city's UF; otherwise by name and UF (`CAD_CIDADE.ID_ESTADO`, else the address's `ID_ESTADO`), ignoring case, accents and punctuation. The report counts addresses per kind of match (`municipality:by-ibge-code`, `municipality:by-legacy-code`, `municipality:by-name`, `municipality:unmatched`) and legacy cities matched or not (`cities:matched`, `cities:unmatched`), with ids and counts only.

**Open question (Domain Expert / Protheus customers):** the `UF_CODMUN` rule assumes `CC2_CODMUN` is the 5-digit IBGE code, which is standard Protheus behaviour but not shown in our code. A non-standard install would only miss the match (it never matches a Municipality of another UF), and the name match still applies.

## Client ← `LDESK.CAD_CLIENTE`

| New | Legacy | Rule |
|---|---|---|
| code | `CODIGO` (+ `LOJA`) | `CODIGO`. When the same `CODIGO` has more than one `LOJA`, it becomes `CODIGO-LOJA`, e.g. `100-01` (**Intentional Divergence**: codes are unique in the new model). `CODIGO < 0` → `temporary-code`, not migrated |
| person | `ID_PESSOA` | |
| stage | `TIPO_CLIENTE` S/P/E | S → Lead, P → Prospect, E → Active |
| status / closedOn | `SITUACAO` A/E, `DATA_ENCERRAMENTO` | A → Open; E → Closed. A Closed Client with no close date (151 on the first scan) gets the latest close date of its Matters, otherwise its open date, with Data Issue `close-date-inferred` (ADR-0028) |
| openedOn | `DATA_ABERTURA` | |
| acceptsNewMatters | `NOVOS_CASOS` | S → yes |
| confidential | `CONFIDENCIAL` | S → yes |
| notes | `OBSERVACAO_CAD` | |
| *(dropped)* | `SITUACAO_CADASTRO`, `ID_LICENCA`, `ORIGEM_ALTERACAO`, `COD_CLIENTE`, `CODIGO_SIMPLIFICADO` | ADR-0024 "Not carried over" |
| *(later slices)* | `ID_PROFISSIONAL_RESP`, `ID_MOEDA`, `ID_IDIOMA*`, `ID_TABELASERVICO`, billing fields | Professionals and Billing |

After the load, the Client counter is set past the highest numeric code, so new Clients continue where the legacy left off (ADR-0017).

## Matter ← `LDESK.CAD_CASO`

| New | Legacy | Rule |
|---|---|---|
| client | `ID_CLIENTE` | Skipped when its Client is not migrated (`client-not-migrated`) |
| number | `CODIGO` | `CODIGO < 0` → `temporary-code`. A Client's counter is set past its highest numeric number |
| title | `ASSUNTO` | A title equal to another of the same Client (ignoring case and spaces) gets ` (CODIGO)` appended, with warning `duplicate-title` (**Intentional Divergence**: legacy rule RN-136 was not always enforced) |
| description | `OBSERVACAO_CADASTRO` | |
| parentMatter | `ID_CASO_MAE` | A parent of another Client, or a missing parent → dropped, with warning `invalid-parent` |
| status / closedOn | `SITUACAO_JURIDICA` A/E, `DATA_ENCERRAMENTO` | A Closed Matter gets a history entry "Closed", with `MOTIVO_ENCERRAMENTO` (or "Closed in the legacy system"), by `migration`, at the close date |
| openedOn | `DATA_ABERTURA` | |
| timeEntriesBlocked / expensesBlocked | `BLOQUEIA_TIMESHEET` / `BLOQUEIA_DESPESA` | S → yes, with a history entry by `migration` |
| *(not yet)* | `BLOQUEIA_TABELADO` | No flat-fee block in this slice; `S` → warning `tariffed-block-dropped` |
| confidential | `CONFIDENCIAL` | |
| payors | `ID_CLIENTEPAGADOR` → `CAD_CLIENTEPAGADOR` | One Payor: `ID_PESSOA_PAGADOR` at `ID_PESSOAEND_CONTATO`, 100%. **The billing address moves to the payor:** the SISJURI v11 sync files each payor's address (`RCR.ENDERECO`) under a stand-in contact Person (`CAD_PESSOA.CODIGO` `<client>/<address>C`, address `…E`) and leaves the payor Person without one (`Sync com Sisjuri.sql`, the `RCR.ENDERECO` trigger). The first Readiness Scan confirmed it: no contact address belonged to its payor. The address is added to the payor Person, keeping its legacy ID, and becomes the Payor's address. Contact Persons are not migrated as Persons. **Not carried over yet:** the contact's name (`RCR.ENDERECO.contato`, "A/C" on invoices). It belongs to Billing (Payor billing contact). Should a contact address still not resolve, the payor's main address is used, with warning `payor-contact-address-of-other-person` or `payor-address-not-found`. A payor whose Person was not migrated → the Client, with warning `payor-fallback-to-client`. SISJURI v11 multi-payors (`SSJR.CAD_MULTIPAYER_PASTA`) come in the next mapping |

## Problems, Data Issues and warnings (ADR-0028)

The Readiness Scan and the Pre-load sort every finding into one of three kinds:

| Kind | Meaning | Codes |
|---|---|---|
| **Problem** | The row is not migrated and **blocks the Cutover**: fix it in the legacy system | `temporary-code` (Client or Matter never synced), `client-not-migrated` (its Client is on a temporary code), `unsupported-column-type` and `archive-count-mismatch` (Legacy Archive) |
| **Issue** | The row is migrated and gets a **Data Issue** (Pendência de cadastro) the firm resolves before or after the Cutover. The Data Issue holds the legacy value | Person: `invalid-tax-id`, `missing-tax-id`, `missing-name`, `truncated-<field>`, `invalid-email`, `unknown-country`, `unknown-municipality` (a Brazilian address that matched no IBGE Municipality keeps its city and state text), `address-without-street`, `main-address-not-found`, `possible-duplicate`. Client: `close-date-inferred`, `open-date-inferred`. Matter: `close-date-inferred` (closed without a date: the date of its last change, `DATA_ALTERACAO`, never before the open date), `open-date-inferred`, `duplicate-title`, `invalid-parent`, `payor-fallback-to-client`, `payor-contact-address-of-other-person`, `payor-address-not-found` |
| **Warning** | An approved difference from the legacy behaviour (Intentional Divergence), listed in the Migration Report | `branch-code`, `tariffed-block-dropped`, `table-not-in-this-database` (Legacy Archive, ADR-0030) |

**How a Data Issue is resolved:**
- **Saving the record validly in LegalDesk** resolves its field issues. For a Person, that means editing its Client; for a Matter, editing the Matter.
- **Closing or reopening a Client or a Matter** resolves its `close-date-inferred`; saving it resolves `open-date-inferred`.
- **`possible-duplicate`** is resolved when only one Person keeps the tax ID, by merging or by correcting it.
- **`unknown-municipality`** is resolved when every Brazilian address of the Person has a Municipality; saving other fields leaves it open.
- **A Tenant Admin** can also accept an issue as it is, with a reason.
- **A later Pre-load or the Delta** resolves the issues no longer found, because they were fixed in the legacy system. It reopens issues that were resolved but are found again; an accepted issue stays accepted.

## Reconciliation

After each run, the tool reports per entity:
- rows read, created, updated, merged (rows that resolve to a Person the Tenant merged into another), skipped by problem code, Data Issues and warnings by code;
- control totals read back from the new database: Clients and Matters by status, confidential counts, Matters blocked for time entries;
- per legacy table: rows read, archived, updated, unchanged and deleted in the source, and the mapped vs archived-only columns.

**Rows read = created + updated + merged + not migrated** for every entity whose records are written one per legacy row, and **rows read = archived + updated + unchanged** for every legacy table; the Migration Report marks any line that doesn't add up. Records rebuilt from the legacy rows rather than one per row (a Professional's periods, rebuilt from its monthly history: `EntityReport.RowForRow = false`) show their counts without the row-for-row check; their legacy rows are still accounted for in the Legacy Archive. The report lists legacy IDs only, never names or tax IDs.

## The Migration Report (ADR-0028)

Every run is stored in the Tenant (`migration_run` in the Migration module), and the Tenant Admins see it in **Administração › Relatório de migração** (`/migration-report`; API `GET /api/migration/report`, `GET /api/migration/runs/{id}`).

- **Which runs are stored:** the Pre-load and the Readiness Scan (dry run) alike. The dry run still writes nothing else, but a Readiness Scan result is what the firm needs to see weeks before the Cutover, so it is kept as kind `readiness-scan`. The Delta will be kind `delta`. A run that stops before the end stays in the history as unfinished. Runs recorded by the Legacy Archive before the report existed are kept as kind `archive` (archive counts only).
- **What is stored per run:** kind, start and finish, ready (no row left behind), and a JSON summary: per entity the counts above, problems by code with their legacy IDs (up to 1,000 per code), Data Issues and warnings by code, control totals; per legacy table the counts and column coverage; and each warning code with the decision behind it. Counts, codes and legacy IDs only, as in the shareable report (ADR-0025).
- **What the report shows:** the run's status, the reconciliation per entity and per legacy table, the rows left behind, Data Issues by code (at the run and open now, linking to the filtered Pendências list), the Intentional Divergences with their explanation, and the history of runs. "Imprimir" prints it for signing as a PDF.
- **Intentional Divergences:** each Pre-load step declares the warning codes it reports with a code for where they were decided (`IPreloadStep.Divergences`); the explanation and the decision's name in pt-BR, en and es are on the report screen (`web/src/features/migration-report/messages.ts`, `divergence:*` and `decision:*`). `IntentionalDivergenceCatalogueTests` fails when a step reports a warning code that is not declared, not explained in all three languages, or not a literal.

| Code | Entity | Decided in (code) | What the firm reads |
|---|---|---|---|
| `branch-code` | Client | `spec:clients-matters` (this spec, Client code) | A legacy code with several `LOJA`s became `CODIGO-LOJA`, because Client codes are unique |
| `tariffed-block-dropped` | Matter | `spec:clients-matters` (this spec, Matter `BLOQUEIA_TABELADO`) | There is no block on flat-fee (tabelado) entries yet; the legacy value stays in the Legacy Archive |
| `initials-taken` | Professional | `spec:professionals` (`docs/specs/migration-professionals.md`, initials) | Initials already taken got a `~2` suffix, because initials are unique |
| `table-not-in-this-database` | Legacy Archive | `adr-0030` (item 4) | Informational: a table the platform takes over doesn't exist in this installation, so there is nothing to bring over from it |

**`tariffed-block-dropped`, researched:** in LegalDesk 12, `CAD_CASO.BLOQUEIA_TABELADO = 'S'` makes the rule `CasoBloqueado` refuse inserting, changing or deleting a flat-fee entry (`Tabelado`) on the Matter, just as `BLOQUEIA_TIMESHEET` does for time entries and `BLOQUEIA_DESPESA` for Matter expenses (`_trunk/LegalDesk/Rule/Faturamento/CasoBloqueado.cs:11-14, 58-66`; `.ia/rules.md:2152-2157`; column `Model/Models/Caso.cs:203-209`, default `N`). No SISJURI v11 counterpart was found (`sisjuriv11` has no `BLOQUEIA_TABELADO`). LegalDesk 2027 has no flat-fee entries yet, so dropping the flag changes nothing a User can do today; the value is kept in the Legacy Archive (`CAD_CASO` is archived), and **the flat-fee entries slice must map it** (a Matter block like the time and expense ones). It is listed as an Intentional Divergence so the firm knows the block is not active until then.

- **Rows left behind:** the screen shows the first 20 legacy IDs per code; `GET /api/migration/runs/{id}/problems.csv` downloads every one the run kept (codes and legacy IDs only).
- **Sign-off:** a Tenant Admin accepts the report of the **latest Pre-load (or Delta), finished with no row left behind**, typing their name (and optionally a role and a note): `POST /api/migration/runs/{id}/acceptance`. It stores the signed-in User, the typed name, the time and the run, once per run; it can't be changed or removed. A Readiness Scan, an unfinished run, a run with rows left behind, or a run with a newer Pre-load or Delta (finished, still running, or stopped part-way, since it has already rewritten data: `run-in-progress`) can't be accepted, and the screen says why. Signing a Pre-load weeks before the Cutover is allowed, but the report the firm should sign for the Cutover is the Delta's, once the Delta is built.

## Running the Pre-load (`src/Host.Migration`)

Practise first on the synthetic data: `make legacy` starts it, and `tests/Migration.Tests` shows a full run.

### The short way: two steps (local machine)

For a real copy (ADR-0015, or ADR-0025 for Juritis), the person authorized to handle that copy runs it on a machine they control:

1. Run `make preload-check` once. It creates `.env.legacy` (git-ignored) from `.env.legacy.example`. Fill in the legacy Oracle host, port, service, user and password there. Nobody else, and no agent, ever sees this file.
2. Run `make preload-check` again for the Readiness Scan, then `make preload` for the Pre-load. Both can be repeated.

**Before any mapping, the Legacy Archive (ADR-0029, ADR-0030) copies every row and every column of the legacy tables the platform takes over** into the Tenant's `legacy_archive_row`; BLOBs go to object storage. For Clients and Matters these are the tables the step maps, their child tables (origination shares, contacts, history, instalments, contracts…, see `ClientsAndMattersPreload.ArchivedTables`) and the SISJURI v11 counterparts (`RCR.CLIENTE`, `RCR.ENDERECO`, `RCR.PASTA`, multi-payer…). Logs, backups and other products' tables stay out. A declared table a copy doesn't have (e.g. back-office tables in a front-office install) is a `table-not-in-this-database` warning. The dry run lists and counts the tables without copying. The summary shows the volume, the ten largest tables and how many columns are mapped; the report lists, per table, the mapped and the archived-only columns.

The script (`scripts/preload.sh`) does the rest:
- starts the stack and the dev container;
- runs the tool with the secrets passed only through the environment;
- explains common Oracle errors in plain words;
- saves the report in `migration-reports/` (git-ignored), plus a `*-details.csv` listing each problem row with its name and tax ID. That file is for the person who holds the copy, to fix rows in the source: it opens in Excel, is never printed, and Claude sessions are denied access to it;
- refuses to print a report containing anything that looks like a CPF, CNPJ or e-mail address.

Only the printed summary and the report are shared with engineering and agents.

### The manual way (any environment)

1. **A read-only legacy user:** `SELECT` on `LDESK.CAD_PESSOA`, `CAD_PESSOAENDERECO`, `CAD_CLIENTE`, `CAD_CLIENTEPAGADOR`, `CAD_CASO`, `CAD_CIDADE`, `CAD_ESTADO` and `CAD_PAIS`. To check whether `CAD_CIDADE.CODIGO_IBGE` exists, the tool reads `ALL_TAB_COLUMNS`, which every login can. The tool never writes to the legacy database.
2. **The environment.** The legacy connection string is read only from the environment, never from arguments or files:
   ```bash
   export LEGACY_CONNECTION='User Id=<reader>;Password=<…>;Data Source=<host>:1521/<service>'
   export ConnectionStrings__LegalDesk='<target PostgreSQL or Oracle connection string>'
   export Database__Provider=PostgreSql   # or Oracle
   ```
3. **A dry run, which is the Readiness Scan:**
   ```bash
   dotnet run --project src/Host.Migration -- preload --tenant juritis --name "Juritis" --dry-run --report readiness.json
   ```
   It writes nothing but the (empty) Tenant schema and the run's summary, which the Tenant Admins see in the Migration Report. Exit code 0 means ready; 2 means some rows were left behind.
4. **Fix or decide each problem** (codes in the tables above), in the source or as an Intentional Divergence. Then run the dry run again.
5. **The Pre-load:** the same command without `--dry-run`. It can be run again at any time; rows are matched by legacy key and updated.
6. **Share the report** (`--report preload.json`) with engineering and agents. It contains counts, codes and legacy IDs only. Don't share the console session if it shows anything else.
