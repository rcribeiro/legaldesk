# Matter and Client numbering are Tenant Settings; the Matter Code is stored and searchable

**Status:** Proposed on 2026-11-29, for the product owner. Extends ADR-0024 (Clients and Matters: "Sequential per Client") and ADR-0016 (legacy codes kept); uses ADR-0044's Tenant Settings. Research and behaviour: `docs/specs/matter-numbering.md`.

The product owner noticed that Matter numbers start at 1 for each Client and that SISJURI lets firms number differently. The platform numbers Clients from one Tenant-wide counter and Matters from one counter per Client (`MatterService.CreateAsync`, `db.NextAsync($"matter:{client.Id}")`), with no choice.

What the legacy actually offers (full evidence in the Spec):

- **SISJURI v11:** preference `NUMCASOCLI` (default S): Matter numbers unique per Client (S) or across the Tenant (any other value) (`BCSCadastro/Frames/CasoCadastroFA.pas:1089-1093`); the next number comes from `SSJR.CAD_FN_NUMERACAOCASO(cod_cliente)`, whose source is in no repository. Client codes from `SSJR.CAD_FN_NUMERACAOCLI` (global), optionally **in blocks per company group** (`UTILNUMESTRUTCLIENTE`, block size `INTRNUMESTRUTCLIENTE` = 100; `ClienteFA.pas:182-224`). Both codes may be **typed by the User** and are kept when free (`CasoCadastroFA.pas:384-390`, `ClienteFA.pas:320-323`).
- **LegalDesk 12:** preference `CODIGO_CASO_CLIENTE` (default S), the same per-Client or Tenant-wide choice, read only by `LDESK.FN_COD_CASO` (`BackOffice LegalDesk 01 - Estrutura Dados.sql:7423-7524`), which accepts a typed number when free and otherwise **fills the lowest gap**. A generic `SIS_CONFIG_GERACAO_CODIGO` table and a `TIPO_ESCOPO` (global / client / office) column exist but the scope is never read (`:6968-7121`), and the whole LegalDesk-numbering path is unreachable (`Framework/Dal/DBUtil.cs:14`: the constant compared with `LD_BACKOFFICE` is not a valid value). Protheus installs carry zero-padded codes (`Sync com Protheus (Carga Inicial).sql:1931, 2143`).
- **Neither** has numbering per year or per office, prefixes, masks or check digits for Client or Matter codes. Displays join them as `client/matter` (`Rule/Helpers/ResumoHelpers/AssuntoNovoCasoHelper.cs:583`).

## Decision

1. **Three Tenant Settings of Legal** (ADR-0044 mechanism, keys `legal.*`, each change a new configuration version, audited):
   - `legal.matterNumberScope` — **`client`** (default; one sequence per Client, LegalDesk 12 `CODIGO_CASO_CLIENTE=S`, SISJURI `NUMCASOCLI=S`), **`tenant`** (one sequence for every Matter of the Tenant), or **`tenantPerYear`** (one sequence per calendar year of the opening date, restarting at 1 each January; new, see 4).
   - `legal.matterCodeFormat` — how a Matter is written everywhere (screens, exports, invoices, search): a pattern of `{client}`, `{number}`, `{year}`, literal separators, and an optional zero-pad width `{number:4}`. Default `{client}/{number}`; the Tenant's choice must identify a Matter uniquely under its scope (`client` scope needs `{client}`, `tenantPerYear` needs `{year}`), which the settings check refuses otherwise.
   - `legal.manualNumbers` — whether Users may type a Client code or Matter number on creation (`none` default for new Tenants, or `allowed`). A typed value must be free in its scope; otherwise the next number of the sequence is used.
2. **Sequences only go up.** The next number is the counter + 1, never the lowest gap (LegalDesk 12's gap-filling makes a number reappear after a typed one and is not auditable). A typed number above the counter raises it. Numbers are never reused, and Matters and Clients are never deleted (ADR-0031). The counter key encodes the scope (`matter:{clientId}`, `matter`, `matter:{year}`), in the existing `counter` table with its row lock.
3. **The Matter Code is stored.** `matter.code` (the formatted text) and `matter.code_key` (its search key without separators) are written by the application on creation and when the format changes (a background job rewrites them; the client code and number never change). `code_key` has a unique index per Tenant, which is what makes `tenant` and `tenantPerYear` numbering safe, and serves exact lookups in the Matter picker (`docs/specs/matter-search.md`). The number stays text, as today, so migrated alphanumeric or zero-padded codes are kept exactly (ADR-0016).
4. **Per year is offered although the legacy never had it**, because the product owner reports firms that number by year and the cost is one more counter key; numbering per **office** waits for the Office entity (`docs/legacy/field-gap-analysis.md` §4) and becomes a fourth scope value then. Prefixes are literals in the format. Check digits are not offered (no legacy use).
5. **Client numbering in blocks per Client Group** (SISJURI `UTILNUMESTRUTCLIENTE`) waits for the Client Group field; until then, a Tenant that used it migrates its codes as they are and numbers new Clients sequentially, an Intentional Divergence reported by the Readiness Scan.
6. **Pre-load.** The scope comes from SISJURI's `NUMCASOCLI` when LegalDesk 12 runs with SISJURI as back-office (`LD_BACKOFFICE=S`, SISJURI generates the numbers through the sync), otherwise from LegalDesk 12's `CODIGO_CASO_CLIENTE`; missing means `client`. `manualNumbers` becomes `allowed` (both legacy systems let Users type codes). The format starts as `{client}/{number}` with no padding (stored legacy codes are unpadded; Protheus-padded codes are kept as text). Counters rise to the highest numeric legacy number in each scope (already done per Client: `SetCounterAtLeastAsync`). If the scope is `tenant` and two legacy Matters share a Matter Code, the Readiness Scan lists them and the scope stays `client` until the Tenant Admin decides: no code is changed by migration.

## Considered options

- **A free mask language** (`AAAA-NNNN-CC`). Rejected: no legacy use; tokens cover every format either system displays, plus year and padding.
- **Generate numbers in the database** (sequences, LegalDesk 12's `FN_COD_CASO`). Rejected: business logic in the database (ADR-0003), and sequences are not transactional (gaps on rollback).
- **Compute the Matter Code on read.** Rejected: it can't be indexed, so neither the exact lookup nor uniqueness across Clients would be enforceable.
- **Gap-filling like LegalDesk 12.** Rejected: see 2.
- **Office scope now.** Rejected until Offices exist; the setting's values leave room for it.

## Consequences

- `MatterService.CreateAsync` asks a `MatterNumbering` service for the next number from the scope and the setting; the Matters list, picker, exports and every display use `matter.code`.
- A format change rewrites `code` and `code_key` for every Matter in the background; until it finishes, the settings screen shows the progress and the old codes still resolve in search (the client code and number are searched too).
- Changing the scope affects only new Matters; the settings screen says so. Moving from `client` to `tenant` is refused while two Matters would share a code under the new format.
