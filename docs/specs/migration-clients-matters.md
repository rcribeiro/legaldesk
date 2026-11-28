# Legacy → New Mapping Spec: Persons, Clients, Matters and Payors

ADR-0016 requires a mapping spec for every migrated entity. This one feeds the Pre-load of ADR-0017 for the golden module (ADR-0024).

- **Source:** LegalDesk 12's `LDESK` tables. In an installation with SISJURI v11, they already hold the synced Cadastros (`docs/legacy/sisjuri-ld12-sync.md`).
- **Synthetic test source:** `infra/legacy-oracle/init/01-ldesk-synthetic.sql`.
- **Real copies:** handled per ADR-0015, or ADR-0025 for Juritis.

## General rules

- **Legacy keys:** every new row keeps `legacy_source` (e.g. `ldesk.cad_cliente`) and `legacy_id` (the legacy primary key), so the Pre-load can run again and update rows instead of duplicating them (ADR-0016).
- **Ownership:** only Persons used by a migrated Client or Payor are migrated in this slice. Contacts, professionals and parties come with their own slices.
- **Dates:** legacy `TIMESTAMP WITH TIME ZONE` values become dates in America/Sao_Paulo.
- **Readiness Scan:** a record that breaks a rule of the new model is not migrated. It goes into the Readiness Scan with a problem code. It is either fixed in the source system before Cutover (a cleansing rule), or becomes an Intentional Divergence written below.
- **Reports and logs carry no personal data:** only counts, problem codes and legacy keys (ADR-0025).

## Person ← `LDESK.CAD_PESSOA` + `CAD_PESSOAENDERECO`

| New | Legacy | Rule |
|---|---|---|
| kind | `TIPO` F/J/E, `ESTRANGEIRO` | F → Individual, J → Company, E or `ESTRANGEIRO='S'` → Foreign |
| name / tradeName | `NOME` / `NOME_FANTASIA` | Trimmed |
| taxId | `CNPJCPF` | Normalized. Invalid check digits → `invalid-tax-id`. The same tax ID on two Persons → `duplicate-tax-id`; merging them is a Domain Expert decision |
| stateRegistration / municipalRegistration | `INSCRICAO_ESTADUAL` / `INSCRICAO_MUNICIPAL` | |
| email / phone | `EMAIL` / `TELEFONE` | Invalid e-mail → dropped, with warning `invalid-email` |
| addresses | `CAD_PESSOAENDERECO` | street ← `LOGRADOURO`, or `ENDERECO_INTERNACIONAL` for foreign addresses. city and state come from the `ID_CIDADE` / `ID_ESTADO` lookups, and country from `ID_PAIS` (ISO code, default BR). **Main** is the Client's `ID_PESSOAENDERECO_PRINCIPAL`, else the first address |

## Client ← `LDESK.CAD_CLIENTE`

| New | Legacy | Rule |
|---|---|---|
| code | `CODIGO` (+ `LOJA`) | `CODIGO`. When the same `CODIGO` has more than one `LOJA`, it becomes `CODIGO-LOJA`, e.g. `100-01` (**Intentional Divergence**: codes are unique in the new model). `CODIGO < 0` → `temporary-code`, not migrated |
| person | `ID_PESSOA` | |
| stage | `TIPO_CLIENTE` S/P/E | S → Lead, P → Prospect, E → Active |
| status / closedOn | `SITUACAO` A/E, `DATA_ENCERRAMENTO` | A → Open; E → Closed (missing close date → `missing-close-date`) |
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
| payors | `ID_CLIENTEPAGADOR` → `CAD_CLIENTEPAGADOR` | One Payor: `ID_PESSOA_PAGADOR` at `ID_PESSOAEND_CONTATO`, 100%. SISJURI v11 multi-payors (`SSJR.CAD_MULTIPAYER_PASTA`) come in the next mapping |

## Reconciliation

After each run, the tool reports per entity:
- rows read, migrated, updated, skipped by problem code, and warnings by code;
- control totals: Clients and Matters by status, and confidential counts.

These must match a count query on the source. The report lists legacy IDs only, never names or tax IDs.
