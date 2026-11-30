# Spec: Client and Matter numbering (Tenant Settings)

ADR-0049 decides the model (accepted by the product owner on 2026-11-30: per-Client or Tenant-wide numbering and typed codes; no per-year or per-office numbering). This Spec gives the legacy evidence, the settings, the behaviour, the Pre-load mapping and Acceptance Examples.

Abbreviations: `SJ` = `/mnt/e/Projetos/sisjuriv11`, `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `BO01` = `LD/Banco de dados/Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql`, `I01` = `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`, `I04` = `.../Instalação LegalDesk 04 - Dados Oficiais.sql`, `SYNC` = `.../Instalação LegalDesk 05 - Sync com Sisjuri.sql`.

## Every legacy configuration found

| Setting | Where | Values | Default | Code that applies it | Effect |
|---|---|---|---|---|---|
| `NUMCASOCLI` | SISJURI `SSJR.CAD_PREFERENCIA` (read by `fnPreferencia`, `SJ/Repositorio/Funcoes/uFuncoesPref.pas:21-66`) | S: Matter number unique per Client; other: unique across the Tenant | S | Duplicate check `fnJaExisteCaso`, `SJ/BCSCadastro/Frames/CasoCadastroFA.pas:1089-1093` | Whether numbers restart per Client |
| Next Matter number | SISJURI function `SSJR.CAD_FN_NUMERACAOCASO(:COD_CLIENTE)` | – | – | `SJ/BCSCadastro/DMs/CasoDM.dfm:3852-3861`; `CasoCadastroFA.pas:675-687`, called at `:736, :1510, :384-390` | Source not in any repository: whether it reads `NUMCASOCLI` can't be confirmed |
| Typed Matter number | SISJURI form | Any free integer | – | `CasoCadastroFA.pas:384-390` (generated only when empty or taken) | Manual numbers |
| Next Client code | `SSJR.CAD_FN_NUMERACAOCLI` (no arguments: global) | – | – | `SJ/BCSCadastro/DMs/ClienteDM.dfm:1064-1068`; `ClienteFA.pas:694-703, :276, :323` | Global sequence |
| Typed Client code | SISJURI form | Any free integer | – | `ClienteFA.pas:320-323` | Manual codes |
| `UTILNUMESTRUTCLIENTE`, `INTRNUMESTRUTCLIENTE` | SISJURI preferences | S/N; block size | N; 100 | `ClienteFA.pas:182-224, :273-276` | Client codes in blocks per company group: a new group takes the next multiple of the block (100, 200…); its Clients take group+1, group+2… |
| `RANGECASOSECM` | SISJURI preference | S/N | N | `CasoCadastroFA.pas:1623-1635` | ECM folders grouping Matters; not numbering |
| `CODIGO_CASO_CLIENTE` | LegalDesk 12 `SIS_PREFERENCIA` | S: per Client; N: across the Tenant | S (also when missing) | Only in `LDESK.FN_COD_CASO`, BO01:7423-7524 (read :7444-7448); row inserted at I04:6269 | Same choice as `NUMCASOCLI` |
| `FN_COD_CASO`, `FN_COD_CLIENTE` | LegalDesk 12 functions | – | – | BO01:7468-7609 | Accept a typed free number; otherwise the **lowest unused** number (gap-filling), serialised with `DBMS_LOCK`; not filtered by licence |
| `SIS_CONFIG_GERACAO_CODIGO`, `SIS_CONTROLE_NUMERACAO.TIPO_ESCOPO` (G/C/E) | LegalDesk 12 tables | strategies S/T/M/B/F; scope global/client/office | M; G | BO01:6867-7247; seeds I04 (BackOffice 04):2272, 2325-2327 | The scope column is never read (BO01:7116-7121) |
| `LD_BACKOFFICE` | LegalDesk 12 preference | S SISJURI, P Protheus, L LegalDesk | installer | `LD/Framework/Dal/DBUtil.cs:13-37`, `FrameworkDal/EF/EFRepository.cs:845-853` | With S or P a new record gets a temporary negative code until the sync assigns the real one (SYNC:11345 Client, :14849 Matter). The L path compares with an invalid constant (`DBUtil.cs:14`), so it never runs |
| Protheus codes | `Sync com Protheus (Carga Inicial).sql` | `A1_COD‖A1_LOJA`, `NVE_NUMCAS` zero-padded | – | :1931, :2143-2148 | Padded codes; `CODIGO_SIMPLIFICADO` without zeros (:1956, :2146) shown when `PESQUISA_CLIENTE_SIMPLIFICADA` and `INTEGRACAO_PROTHEUS` are S (`.ia/manual-cadastros/index.html:1060, 1070`) |
| GED folder preferences (`QUANTIDADE_DIGITOS_*`, `NOMENCLATURA_*`, `SEPARADOR_*`, `AGRUPAMENTO_*`…) | LegalDesk 12 | padding, separators, groups of 100 | 10/20 digits | `LD/LDCreateFolder/Commands/PreferenciasGed.cs:57-90`, `ReformPath.cs:125-245` | Network-folder names only; stored codes unchanged |
| Court number (CNJ) | `Assunto.NUMERO_PROCESSO`, `VALIDAR_CNJ` | 20 digits, mod-97 check | – | `LD/Model/Models/Assunto.cs:430, 567-572` | On the Dossier, not the Matter code |

Uniqueness in the databases: `CAD_CASO (CODIGO, COD_CLIENTE, ID_LICENCA)` I01:6802 and `CAD_CLIENTE (CODIGO, LOJA, ID_LICENCA)` I01:6273, so LegalDesk 12 enforces per-Client uniqueness even when numbering globally. Display: `client/matter` (`LD/Rule/Helpers/ResumoHelpers/AssuntoNovoCasoHelper.cs:583, 591`), Client as `code - name` (`SJ/BCSCadastro/Frames/CasoCadastroFA.dfm:1457`; `LD/ViewModel/Cadastro/BackOffice/Basico/DefaultBackOfficeCasoView.cs:164`). Neither system pads stored codes. **Not found anywhere:** numbering per year or per office, prefixes, masks, check digits.

## Tenant Settings (Administração › Configurações › Numeração)

| Key | pt-BR | en (UI) | es | Type | Default | Rules |
|---|---|---|---|---|---|---|
| `legal.matterNumberScope` | Numeração dos casos | Matter numbering | Numeración de asuntos | `client` "Por cliente (cada cliente começa em 1)" / `tenant` "Única para todo o escritório" | `client` | Affects new Matters only |
| `legal.matterCodeFormat` | Formato do código do caso | Matter code format | Formato del código del asunto | text pattern: `{client}`, `{number}` or `{number:N}` (zero-pad to N, 1-9), literal `/ - . _` and letters (prefix) | `{client}/{number}` | Must contain `{number}`; with scope `client` must contain `{client}`; ≤ 40 characters once formatted. The screen shows a live example ("1023/7") |
| `legal.manualNumbers` | Permitir digitar o código | Allow typed codes | Permitir escribir el código | `none` / `allowed` | `none` (migrated Tenants: `allowed`) | When allowed, the Client and Matter forms show an optional code field; empty means next in sequence |

Each change publishes a configuration version with that change only and is audited (ADR-0044 §1). A format change starts a background rewrite of every Matter's code; the screen shows "Atualizando códigos: n de N".

## Behaviour

- **Next number:** counter + 1 in the scope (`matter:{clientId}` or `matter`), under the counter row lock, in the Matter's transaction. Never the lowest gap. A number already taken (typed earlier, or migrated above the counter, research §g) is skipped, at most 1,000 times, instead of failing.
- **Typed number** (`manualNumbers = allowed`): 1-20 letters, digits or `-`; refused when taken in the scope (`number-taken`, naming the Matter that has it) or when the formatted code is taken (`code-taken`). A numeric typed value above the counter raises it.
- **Client code:** one Tenant-wide counter, as today; typed codes follow `manualNumbers`; unique (index on `client.code`).
- **Matter Code:** `matter.code` = the format applied to the Client code, and the number (padded if asked; a number longer than the padding, or not all digits, is kept as it is); `matter.code_key` = upper case with each run of separators as one `/`, unique (ADR-0052, which replaces "without separators": `1023/7` and `102/37` must not share a key); `matter.code_format` = the pattern it was written with. A format with both `{client}` and `{number}` needs a separator between them (`format-needs-separator`). Lists, exports, the picker, invoices and Time Entry displays show `code`. Lists sort by code like any `Code` field (by value, ignoring leading zeros), which can't use an index (docs/ux/list-parity.md); at the design limit the Matters list's default sort stays the indexed client name.
- **Search** finds a Matter by its code, by `client/number` typed with any separator, and by its number alone (`docs/specs/matter-search.md`).

## Pre-load mapping (step order: before Matters)

| Legacy | Platform |
|---|---|
| `LD_BACKOFFICE = S`: SISJURI `NUMCASOCLI` (S → `client`; other → `tenant`); otherwise LegalDesk 12 `CODIGO_CASO_CLIENTE` (S or missing → `client`; N → `tenant`) | `legal.matterNumberScope` |
| (none) | `legal.matterCodeFormat = {client}/{number}` |
| (both systems allow typing) | `legal.manualNumbers = allowed` |
| Highest numeric `CODIGO`/`PASTA` per Client, or overall for `tenant` | Counters raised to it (`SetCounterAtLeastAsync`) |
| `UTILNUMESTRUTCLIENTE = S` | Intentional Divergence `client-number-blocks`: codes kept, new Clients numbered sequentially until Client Groups exist |
| Scope `tenant` with two Matters whose codes collide | Readiness Scan warning `matter-code-collision` listing legacy ids; scope set to `client` until the Tenant Admin changes it |

Legacy codes are never changed (ADR-0016): alphanumeric and zero-padded codes stay as they are; `code` is computed from them with the format.

## As built

- `MatterCodeFormat` (Legal) parses and applies the pattern and computes the key; the settings screen's live example uses the same rule in `web/src/features/tenant-settings/matter-code.ts`.
- `MatterNumbering` gives the next Matter number and Client code inside the record's transaction (`BeginTransaction` around the counter and the save), so concurrent saves wait on the counter row. A typed number locks the same counter row **before** it is checked, so a typed and an automatic number never take the same value; the unique indexes `(client_id, number)`, `code_key` and `client.code` are the last guard. Typed Client codes are stored in upper case.
- **Scope changes** (per Client ⇄ firm-wide) never reuse or walk through numbers: per Client after a firm-wide period, each new Matter first raises its Client's counter to the Client's highest number (a read of that Client's Matters; a firm that never numbered firm-wide skips it); firm-wide, the first new Matter after a switch raises the firm's counter to the highest number of any Client (one sorted read of the number index, a few seconds at the design limit, once per switch; a `matter-scope` marker row, locked in the transaction, records it). A number still taken moves the counter past the scope's highest instead of skipping one at a time.
- The rewrite after a format change is `IMatterCodeRewrite` (Legal.Contracts), run by the periodic job `legal.matter-code-rewrite` on the worker's job runner (ADR-0047): every 30 s per Tenant, up to 20 batches of 5,000 per run (`code_format` index, two range scans, no sort), about 15 minutes for 3 million Matters. A batch whose new codes collide with another Matter's is written one by one: a colliding Matter keeps its code, is set apart (format marker `<pattern>*`, outside the pending range, so progress reaches 100%) and gets the Data Issue `matter-code-collision`; set-apart Matters are retried whenever nothing else is pending, and the Data Issue is resolved when one is written at last. `GET /api/matters/numbering` gives the scope, format and typed-code switch (settings only, for the forms); `GET /api/matters/numbering/rewrite` the progress (pending Matters by the `code_format` index; the total is counted only while some are pending). The settings screen asks for confirmation, with the number of Matters, before saving a new format.
- Pre-load: `NumberingSettingsPreload` (order 90) sets the three settings (SISJURI's preferences are read from the schema in `Migration:SisjuriSchema`, `SSJR` by default); the Clients and Matters step writes every Matter Code with the format (a code another Matter already has gets `~<legacy id>` appended and the Data Issue `matter-code-collision`: flagged, never skipped; the keys taken are held as 64-bit hashes, about 50 MB at 3 million Matters, never their text) and raises each `matter:{clientId}` and the firm's `matter` counter from one grouped read (per Client and number length), never every number in memory. SISJURI's `LACNUMCASO`/`LACNUMCLIENTE` ceilings are reported as the Intentional Divergence `numbering-ceiling` (their ceiling functions aren't printed, so the counter continues after the highest number) and `NUMCUSTOMCASO` as `numbering-custom-filter`.
- The existing Matters get their code set-based in the migration (`MatterCodesBackfill`, default format), with its code search term. Keys two Matters share (client codes differing only in case, separators inside codes) never stop the migration: every Matter after the first gets its id appended to its key and a marker format, and the background rewrite then flags it as above (ADR-0052).
- Automatic numbering never runs out on another Client's codes: a code key already held by another Client ("ab" and "AB") moves the counter past the highest number under that code prefix (a range scan of the `code_key` index, `"C"` collation on PostgreSQL). Typed Client codes are refused when any Client has the same code in another case. A unique violation is mapped by its index (`code_key` → `code-taken`, `(client_id, number)` → `number-taken`, `client.code` → `client-code-taken`); any other is an error.

## Volumes and performance

- **Creating a Matter** adds one counter-row lock (held for the Matter's transaction) and two unique-index inserts (`(client_id, number)`, `code_key`). With scope `tenant` every new Matter of the Tenant waits on the same counter row: at the largest firms' rate (a few hundred Matters a day, peaks of a few per second during bulk opening) that is milliseconds of waiting; the Pre-load does not take the lock per row (it sets counters once, at the end, as today).
- **Rewriting codes after a format change** at the design limit of `matter-search.md` (3 million Matters): batches of 5,000 in the worker, each an update by primary key plus the search terms of `code` (~1 s per batch on both databases) → about 10 minutes, during which search still resolves `client/number`.
- **Exact lookup** by `code_key` or `(client_id, number)`: one unique-index probe, well under the 30 ms p95 of `matter-search.md`.

## Acceptance Examples

1. Scope `client`, format `{client}/{number}`: Client 1023 has Matters 1-6 → the next is `1023/7`; Client 2001's first is `2001/1`.
2. Scope `tenant`, format `{number:6}`: the last Matter of the Tenant is 104,233 → the next is `104234`, whatever its Client.
3. Format `{number}` with scope `client` → refused: "O formato precisa identificar o cliente quando a numeração é por cliente."
4. `manualNumbers = allowed`, Client 1023, typed `15` while the counter is 7 → saved as `1023/15`; the next generated is `1023/16`. Typed `3` (taken) → `number-taken`, "Já existe o caso 1023/3 – Contrato de locação sede".
5. Changing the format from `{client}/{number}` to `{client}-{number:3}` → every code is rewritten (`1023/7` → `1023-007`); typing `1023/7` in the picker still finds it.
6. A migrated Protheus Matter `000045` of Client `000123` keeps number `000045` and shows `000123/000045`.
7. Migrating a LegalDesk 12 Tenant with `CODIGO_CASO_CLIENTE = N` and no collisions → scope `tenant`, counter at the highest number.

## Open questions

Decided by the product owner on 2026-11-30: no numbering per year or per office (SISJURI doesn't offer it and the pilot firms don't use it); typed codes off for new Tenants and on for migrated ones.

- **For the reference environment (ADR-0015), not the Domain Expert:** the body of `SSJR.CAD_FN_NUMERACAOCASO` / `CAD_FN_NUMERACAOCLI` is in no repository (`CasoDM.dfm:3852-3861` only calls it). Reading its source in the anonymized SISJURI copy settles whether it applies `NUMCASOCLI` and whether it fills gaps; the mapping above holds either way, because migrated numbers are kept and only the next number differs.
