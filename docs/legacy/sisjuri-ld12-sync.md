# How SISJURI v11 and LegalDesk 12 sync their Cadastros

This is a static reading of the Legacy Solution's scripts, made on 2026-11-28 (no live database). It informs Cutover, Pre-load and Delta (ADR-0001, ADR-0016, ADR-0017). Paths are relative to the legacy working copies:
- LegalDesk 12 at `_trunk/LegalDesk`
- SISJURI v11 at `sisjuriv11`

No customer data is included.

## Architecture

- **One Oracle database** holds both products, in different schemas: SISJURI v11 in `RCR`, `SSJR` and `FINANCE`, and LegalDesk 12 in `LDESK`.
- **All sync objects are created by LegalDesk 12's scripts.** SISJURI v11's repository holds only the `ORIGEMUPD` columns, the grants and a few comments.
- **Main file:** `Banco de dados/Oracle/Instalação LegalDesk 05 - Sync com Sisjuri.sql`. It is 42,977 lines, with about 290 triggers, 5 packages, 12 procedures and 14 views. Its sections are:
  - changes to SISJURI v11 structures (line ~11);
  - grants (~3644);
  - initial load (~4414–7895);
  - packages `CADASTRO` (~7896), `FATURAMENTO` (~20960), `CONTROLE ORÇAMENTÁRIO` (~24050) and `FINANCEIRO` (~25552);
  - triggers (~26276 onward);
  - the queue worker (~39002);
  - initial-load procedures (~39238);
  - the archive module (~40295).
- **Supporting files:** `Instalação LegalDesk 01 - Estrutura Dados.sql` (table `LDESK.SIS_SYNC_FILA`) and `Instalação LegalDesk 03 - Direitos Sisjuri.sql`.
- **No SQL Server version.** The SQL Server scripts have no SISJURI sync. Their `05 - Sync com Protheus` files are a different integration.
- **Not this sync:** `SIS_SYNC_REPLICA`, `SIS_SYNC_DEPARA`, `SIS_SYNC_CONFLITO`, `SyncV12` and `NewSync` belong to the Protheus/ERP integration (`.ia/syncv12-proxy-protheus.md`).

## The three mechanisms

**A. SISJURI v11 → LegalDesk 12 (row triggers on SISJURI tables)**
- The triggers are `SSJR.LDESK_SYNC_TAEIUD_*` and `LDESK_SYNC_TBEIUD_*`.
- Each one inserts, updates or deletes the matching LDESK row directly.
- New rows get `id = ldesk.uuid()` and `id_licenca = 1`. The SISJURI code goes into `LDESK.*.CODIGO`.

**B. LegalDesk 12 → SISJURI v11 (row trigger, then statement trigger)**
- A `BEFORE … FOR EACH ROW` trigger (`LDESK.CAD_TBEIUD_*_SYNC*`) adds the key to a PL/SQL collection in a package, for example `LDESK.CAD_PK_INTEGRACAO_SSJR` through `PD_INSERE_LISTA_*`.
- An `AFTER … STATEMENT` trigger (`CAD_TASIUD_*`) then processes the list. This two-step design avoids ORA-04091 (mutating table).
- The same pattern is used by `FAT_PK_`, `ORC_PK_` and `FIN_PK_INTEGRACAO_SSJR`.

**C. Queue (`LDESK.SIS_SYNC_FILA`)**
- Columns: `acao` I/A/E, `tipo`, `origem` LD/SSJR, `id_cadastro`, `codigo1..4`, `situacao` P/C and `erro`.
- `LDESK.SIS_PD_SYNC_FILA` dispatches by `tipo`:
  - CLOBs of Case, Pre-invoice and Invoice;
  - finance (expense, entries, quotation, receivables, collection);
  - billing tables;
  - case history and contracts;
  - invoice split;
  - dashboard loads.
- A row is picked up only once it is more than a minute old (`sysdate-(.000694)`, line ~39016).
- Rows completed ('C') are purged after 30 days.
- **Nothing in either repository schedules `SIS_PD_SYNC_FILA`.** It runs from a DBA job or an external scheduler. Confirm per customer.

## Keys

- **There is no mapping table.** Records are matched on `CODIGO` (text). Each LDESK master row has a UUID primary key plus `CODIGO`, unique per `(ID_LICENCA, CODIGO)`.
- **Composite keys are concatenated:**
  - case: `(cod_cliente, pasta)` → `cad_caso(cod_cliente, codigo)`;
  - payer: `cod_cliente||'/'||cod_endereco`;
  - main client address: `cod_cliente||'/'||end_padrao||'E'`;
  - DBM contact: `contncodigo||'/D'`; DBM company: `empncodigo||'/DE'`;
  - case activity type: `cliente/pasta/tipo`.
- **Professional:** `cod_advg` becomes both `sigla` and `codigo`. Office: `orgncodig`. Legal group: `rcr.setor.id_grupo`.
- **`id_licenca` is hard-coded to 1** in the triggers. The sync assumes one licence per database.
- **Temporary negative codes.** Clients and Cases created in LegalDesk 12 first get a random negative code (`Framework/Dal/DBUtil.cs`, `GenerateTemporaryCode`) and status 'D' (Provisional). SISJURI v11 then assigns the real code through `SSJR.CAD_FN_NUMERACAOCLI` and `CAD_FN_NUMERACAOCASO`. Those functions are not in either repository.

## Who owns what

| Direction | Entities |
|---|---|
| SISJURI v11 → LegalDesk 12 only | Currency, language, office, legal group, category, Professional (plus current account and absences), practice area and subarea, billing type, originator type, e-billing tables, service table and items, expense type, holidays, countries, states and cities |
| Both directions | Client, Person and address, payer, Supplier and address, Case (plus parties, contract, instalments, junction, parent case), plan of accounts, document type, company taxes, segment, return status, archive module, category HR/cost, business plan, preferences (`ssjr.cad_preferencia` ↔ `ldesk.sis_preferencia`, mapped one by one) |
| SISJURI v11 → LegalDesk 12 (Users) | `ssjr.conf_usuario` → `ldesk.sis_usuario` plus default profiles (`LDESK.TBEIUD_REPLICAUSER_LDESK`) |
| Transactional, same machinery | Time entries, expenses, tabulated charges, Pre-invoices, Invoices, receivables, entries, quotations, requisitions |

- With an external back-office (preference `LD_BACKOFFICE` = S, P or L), Client and Case come from it.
- Synced fields are read-only in LegalDesk 12. Records that have become Definitive can no longer be edited there (`.ia/manual-cadastros/index.html` §9).

## Loops, conflicts and errors

- **Loop guard:**
  - Every sync trigger first checks `nvl(nvl(:new.origem*, :old.origem*),'X') <> 'SYNC'`, using `origem_alteracao` in LDESK and `origemupd` in SISJURI.
  - Writers set the flag to `'SYNC'`, write, then reset it.
  - Package booleans `vbPermiteAlterar*` add a second, per-session guard.
  - A comment near line ~16270 records that recursive trigger loops have happened.
- **One trigger's guard is switched off with `If 1=2 And …`** (line 1604), so that branch never runs.
- **Errors in triggers abort the User's save** in either product (`raise_application_error(-20100, SQLERRM)`). Nothing is logged.
- **Queue errors:** the text goes to `SIS_SYNC_FILA.ERRO`, and the row stays 'P'. It is retried on every run, with no counter or backoff.
- **Drift:** detected by checklist SQLs in `LDESK.CKL_CONFERENCIA` (~39102), for example "Cliente não sincronizado" and rows with `codigo < 0`.
- **Version check:** the sync checks the SISJURI v11 module version (`BCSFATURAMENTO >= 11.1.6.9`, error -20051).
- **Leftover debug raises:** "Entrou aqui N" and "Teste".

## Business logic inside the sync (for the Rule Catalogue; not judged here)

- **Case status:**
  - `situacao` E becomes legal status E, otherwise A.
  - `AD` → `bloqueia_timesheet`; `AT` → `bloqueia_despesa`.
  - `despesas=3` → `cobrar_despesas='N'`; `cobrartabelado=2` → 'N'.
  - The reverse mapping is in `PD_CasoLD`.
- **Contract and parent Case** come from `pastamaefilho` and `contrato`. `tipo_contrato` is P, C, A or M.
- **Client defaults:**
  - `forma_pgto` '1' and `enviaemail` 'N';
  - corporate flag S/M/N ↔ `abertura_automatica_caso`;
  - `tipo_cliente` 'S' → 'P';
  - CNPJ/CPF is stored without punctuation in LegalDesk 12 and formatted in SISJURI v11;
  - `cliente_escritorio` comes from the preference `CLIENTEREPESCRITORIO`;
  - a new Client is seeded with rows in `tiporelatcli`.
- **Shared Person:** if a Person is used by other records, the sync creates a new `cad_pessoa` instead of updating the shared one (lines ~27940 and ~33392).
- **Preference translations:** `UT` → `U`/`T`; cut-off 15 → `Q`/`M`; `PERIODO_CORTE_TOLERANCIA` is split on `/`.
- **User sync** chooses the authentication provider from `TIPOAUTENTICACAOUSUARIOLEGALDESK` (AD or DB) and the default profiles from `LDESK_PERFIL_PAD_W`, `_O` and `_D`.
- **State checks** in expense, time entry and Pre-invoice triggers, for example -20051 "Time Sheet já transferido".
- **Suspect comparison** in `PD_ATUALIZACLIENTE`: the update's WHERE compares with `=` where `<>` looks intended.

## What this means for migration

- **Pre-load and Delta read the Oracle tables directly.** They never write through these triggers. If anything is written back to Oracle (for example during a parallel run), triggers must be disabled per table, or the `'SYNC'` flags set, as the legacy loader does.
- **Keep `CODIGO` and the composite formats exactly as legacy keys** (ADR-0016). The Case key is `(cod_cliente, pasta)`.
- **Records with `codigo < 0` were never synced.** The Readiness Scan lists them, and someone decides whether to number them or drop them.
- **New numbers for Clients and Cases** come from `CAD_FN_NUMERACAOCLI` and `CAD_FN_NUMERACAOCASO`. Get their source from the customer database before Cutover.
- **Tables written by both products** need a single owner in the new model:
  - Client, Person, address, payer, Supplier, Case, instalments, contract;
  - preferences, plan of accounts, archive tables.

  SISJURI v11 Delphi code also writes `origemupd='CAD'`, for example `BCSCadastro/Units/uFuncoesRegrasFaturamento.pas`.
- **Single licence.** `id_licenca = 1` is hard-coded, so each Oracle database is one Tenant.
- **Not in any repository:**
  - the job that runs the queue;
  - the numbering functions;
  - an undocumented trigger that probably creates the automatic 100% payer line on a new Case (`sisjuriv11/BCSCadastro/RoadMap/roadmap_pendentes.md`).

  Collect these from each customer's database during the Readiness Scan.
- **Atomicity.** Today a save in one product fails if the sync fails. After Cutover there is one database and no sync, so this coupling disappears. Parallel runs need it handled explicitly.
