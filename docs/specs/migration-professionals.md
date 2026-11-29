# Legacy → New Mapping Spec: Categories, Professionals and Professional Periods

ADR-0016 requires a mapping spec for every migrated entity. This one feeds the Pre-load (ADR-0017) of the Time & Expense module (ADR-0033). The step is `time-expense.professionals` (`src/Modules/TimeExpense/Preload/ProfessionalsPreload.cs`), with order 200: it runs after Legal's `legal.clients-matters` (100), which migrates the Persons behind Professionals.

- **Source:** LegalDesk 12's `LDESK` tables. With SISJURI v11, `CAD_PROFISSIONAL` and `CAD_CATEGORIA` are synced from `RCR.ADVOGADO` and `RCR.CATADVG`, and `CAD_RESUMOHISTORICO` is rebuilt from `RCR.ADVOGADO_ANOMES` (`Sync com Sisjuri.sql:27008-27133, 39349-39510`).
- **Synthetic test source:** `infra/legacy-oracle/init/01-ldesk-synthetic.sql`, tested by `tests/Migration.Tests/ProfessionalsPreloadTests.cs`.
- **Rules shared with the other mappings** (`docs/specs/migration-clients-matters.md`):
  - legacy keys `legacy_source` + `legacy_id`; re-runnable;
  - dates in America/Sao_Paulo;
  - every row is migrated, and imperfect data raises a Data Issue (ADR-0028);
  - reports carry codes and legacy IDs only (ADR-0025).

## Persons (Legal's step)

Legal's step now migrates the Persons used by a Client, a Payor **or a Professional** (`CAD_PROFISSIONAL.ID_PESSOA`), with the same rules and Data Issues as before. The Time & Expense step finds them by legacy key through `IPersonDirectory.FindByLegacyIdsAsync`. A Person the Tenant merged resolves to the kept one.

## Category ← `LDESK.CAD_CATEGORIA` (`ldesk.cad_categoria`)

| New | Legacy | Rule |
|---|---|---|
| code | `SIGLA` | As is (NOT NULL, ≤ 10, unique per licence) |
| name | `NOME` | As is |
| active | `ATIVO` | `N` → inactive; anything else → active |
| dailyLimitMinutes | `LIMITE_HORAS` (hours) | Null → no limit; hours × 60 rounded down to a whole minute (same outcome for whole-minute entries), at most 1,440; zero or less → no limit with the warning `daily-hour-limit-not-positive` (ADR-0035) |
| *(archived only)* | `META_PADRAO`, `META_HORAS`, `TECNICO`, `PERIODO_CONCESSIVO`, `DIAS_PERMITIDOS`, `CODIGO`, BO `DATA_INATIVO` | Open questions 5 and 6 in `docs/specs/professionals.md`; vacation and managerial slices |

## Professional ← `LDESK.CAD_PROFISSIONAL` (`ldesk.cad_profissional`)

| New | Legacy | Rule |
|---|---|---|
| person | `ID_PESSOA` | The migrated Person. Not found after Legal's step → problem `person-not-migrated` (it can't happen while Legal migrates every Person; in a dry run it is a problem only when the `CAD_PESSOA` row is missing). A Person that isn't an individual (`TIPO <> 'F'` or `ESTRANGEIRO = 'S'`) → Data Issue `person-not-individual` |
| initials | `SIGLA` | Upper-cased (the LegalDesk 12 API stores it so). If it is already taken (by a Professional created in the new platform before the Cutover, or by legacy initials differing only in case), a suffix `~2` is added, with warning `initials-taken` |
| displayName | `APELIDO` | |
| barNumber | `OAB` | |
| reviewer | `REVISOR` | `S` → yes |
| startedOn | `DATA_ENTRADA` | Date (NOT NULL; a missing one would be a damaged copy → problem `missing-start-date`) |
| status / leftOn | `DATA_SAIDA` | Null → Active. Any date → Inactive with that end date, as in LegalDesk 12 (`LancamentoProfissionalInativo` ignores the date).<br>On first migration, a "Deactivated" history entry by `migration`, at noon on the end date (now, for a future date). A later run that finds the status changed in the legacy system adds a Deactivated or Reactivated entry by `migration`.<br>An end date before the start date → the start date, with Data Issue `end-date-before-start-date`.<br>A **future** end date → kept and Inactive, with Data Issue `end-date-in-future`, since the platform refuses future end dates on Deactivate. Both end-date issues resolve on the next status change |
| periods | `ID_CATEGORIA`, `SOCIO`, `HORAS_DIA` + `CAD_RESUMOHISTORICO` | See below |
| login | — | Not set. The Users slice maps `SIS_USUARIO` (`USUARIO_AD`, `USUARIO_IDP`, `ID_PROFISSIONAL`) |
| *(kept on rerun)* | | The user name, notes and Custom Field values set in the new platform |
| *(flag)* | `VIRTUAL` | `S` → Data Issue `virtual-professional` (open question 4) |
| *(archived only)* | `ID_ESCRITORIO`, `ID_GRUPOJURIDICO`, `TECNICO`, `RECEBE_RATEIO_DESP`, `PERC_REMUNERACAO_VARIAVEL`, `COR`, `CODIGO`, `CODIGO_ASSOCIADO`, vacation columns, BO `ATIVO`, `NIF`, `CRIAR_CONTA` | Office and practice group join the periods when those entities exist (ADR-0033). BO `ATIVO` is unused by the legacy code |

Two or more **active** Professionals for one Person (two legacy rows, or Persons the Tenant merged) → all migrated, each active one with Data Issue `shared-person` (the others' initials as the legacy value). An inactive duplicate raises nothing, since the issue resolves once at most one stays active.

On a rerun, a Professional's fields are refreshed and its periods are set from the legacy history, keeping the ids of periods whose start month is unchanged.

## Professional Periods ← `LDESK.CAD_RESUMOHISTORICO`

`CAD_RESUMOHISTORICO` has one row per run of months with the same values, `ANO_MES_INICIAL` to `ANO_MES_FINAL` (`YYYY-MM`, open row `9999-12`). A row breaks whenever any of its columns changes, including office, practice group or the standard rate.

| Step | Rule |
|---|---|
| Category | `ID_CATEGORIA`; null → the Professional's current Category, with Data Issue `history-category-missing` |
| Hours per day | `HORAS_DIA`, two decimals; outside 0–24 → limited, with Data Issue `invalid-daily-hours` (also for `CAD_PROFISSIONAL.HORAS_DIA`) |
| Partner | **The current `SOCIO`, for every period**: the install's history has no partner column (open question 3) |
| Start | The row's `ANO_MES_INICIAL`; unreadable → row left out, with Data Issue `history-invalid-month` |
| Which row a month takes | Among the rows covering the month, the one starting latest. A row nested inside another interrupts it, and the outer row resumes the month after the nested one ends |
| Gaps | Months no row covers: the earlier period continues over them, with Data Issue `history-gap` (`YYYY-MM..YYYY-MM`) |
| Overlaps | A row starting on or before the latest end seen so far: Data Issue `history-overlap` (the overlapping months) |
| Merge | Consecutive periods with equal values (Category, partner, hours) become one |
| First period | Starts no later than the start month: an earlier start month extends the first period back |
| No history | One period from the start month with the current values |
| Current values | If the current `CAD_PROFISSIONAL` values differ from the latest period, they start a new period: the month after the latest end, or the current month when a row is still open. Data Issue `history-current-mismatch` |
| *(archived only)* | `VALOR_HORA` (the Category's standard rate, derived from rate tables: Billing), `DATA_ENTRADA`, `DATA_SAIDA`, `ID_ESCRITORIO`, `ID_GRUPOJURIDICO`, `RECEBE_RATEIO_DESP`, `TECNICO`, `VIRTUAL` |

## Legacy Archive (ADR-0030)

The step declares the tables it maps (`CAD_CATEGORIA`, `CAD_PROFISSIONAL`, `CAD_RESUMOHISTORICO`) and these other tables:
- **The Professional's child tables (back office):** `CAD_PROFISSIONAL_HISTORICO`, `CAD_PROFISSIONAL_AUSENCIA`, `CAD_PROF_CONTACORRENTE`, `CAD_DADOS_PROFISSIONAL` (photo), `CAD_IDIOMA_CATEGORIA`.
- **The SISJURI v11 counterparts:** `RCR.ADVOGADO`, `SSJR.CAD_ADVOGADO_HIST` (behind the view `RCR.ADVOGADO_ANOMES`), `RCR.CATADVG`, `RCR.ADVGCONTACORRENTE`, `SSJR.CAD_IDIOMA_CATADVG`.

Work Groups, practice groups, origination shares (Legal's `CAD_CLIENTEPART` / `CAD_CASOPART`), rates and managerial tables belong to their own slices.

## Problems, Data Issues and warnings

| Kind | Codes |
|---|---|
| **Problem** (row not migrated; blocks the Cutover) | `person-not-migrated`, `category-not-migrated`, `missing-start-date`. Each needs a damaged copy, since the legacy columns are NOT NULL with foreign keys |
| **Issue** (Data Issue on the Professional) | `shared-person`, `person-not-individual`, `history-gap`, `history-overlap`, `history-current-mismatch`, `history-category-missing`, `history-invalid-month`, `invalid-daily-hours`, `end-date-before-start-date`, `end-date-in-future`, `virtual-professional` |
| **Warning** (Intentional Divergence) | `initials-taken` |

**How a Data Issue is resolved:**
- Saving the Professional validly resolves the history, hours and virtual issues: the Tenant Admin has seen the record.
- Deactivating or reactivating resolves the end-date issues.
- `person-not-individual` resolves when the Person is an individual.
- `shared-person` resolves when at most one *active* Professional keeps the Person, for example after deactivating the extra one.
- A Tenant Admin can accept any issue with a reason.
- A later Pre-load or the Delta resolves what it no longer finds.

## Reconciliation

The report shows, per entity:
- `category`: read, created, updated; and `active`;
- `professional`: read, created, updated, problems, issues; and `status:Active`, `status:Inactive`, `withLogin`;
- `professional-period`: legacy history rows read and periods created.

Expected source queries:
- `SELECT COUNT(*) FROM LDESK.CAD_CATEGORIA`;
- `SELECT COUNT(*), COUNT(DATA_SAIDA) FROM LDESK.CAD_PROFISSIONAL`.
