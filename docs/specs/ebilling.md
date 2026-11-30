# Spec: E-billing (Code Sets, E-billing Profiles, codes on Time Entries, LEDES export)

ADR-0037 decides the model and ADR-0038 the exporters. ADR-0045 (Billing Arrangements, Proposed) decides where invoice-level settings and Payors live. The verified standards and vendor findings are in `docs/legacy/ledes-formats.md`, and the legacy behaviour in `docs/legacy/ebilling-research.md`. Wording follows `GLOSSARY.md` (E-billing section) and `docs/terminology.md`.

This Spec has two parts:
- **Part A** can be built now:
  - in Time & Expense: Code Sets, mappings, and codes on Time Entries;
  - in Billing: E-billing Profiles. The Billing Arrangement override joins them when arrangements exist.
- **Part B** is LEDES export. Its format writers can be built and unit-tested now. The export itself waits for Billing Invoices.

Abbreviations for citations:
- `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`;
- `SJ` = `/mnt/e/Projetos/sisjuriv11`;
- `SJ-SQL` = `SJ/BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql`.

**Who may do what:**
- Any User reads Code Sets, the effective Profile of a Matter, and the mappings. Pickers and suggestions need them.
- Only a **Tenant Admin** changes Code Sets, Profiles and mappings, as with Categories and Activity Types.

# Part A: codes on Time Entries

## Code Set

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| key | Sigla | Key | Sigla | text ≤ 30 | yes | Unique per Tenant ignoring case; copied onto entries, so it can't change once a code of the set is used |
| name | Nome | Name | Nombre | text ≤ 100 | yes | |
| description | Descrição | Description | Descripción | text ≤ 1,000 | no | e.g. "UTBMS Litigation (ABA 1997) + LOC Activity 2013, client subset" |
| active | Ativo | Active | Activo | yes/no | default yes | An inactive set can't be chosen for a Profile; Profiles using it keep working |
| source, version, notice | Origem, versão, aviso de direitos | Source, version, copyright notice | Origen, versión, aviso de derechos | text | for activated seed sets | Copied from the seed set, read-only, shown on the list, the set screen and every CSV export |

**Operations:**
- **activate an official set**: choose one of the shipped UTBMS seed sets (ADR-0037 §1), which is copied into the Tenant's Code Sets with its source, version and copyright notice. Activating it again, or a newer version, makes another set, so an activated copy never changes under the Tenant;
- create;
- edit;
- deactivate and reactivate;
- **copy** (a new key; all codes copied, used to build a Client subset);
- **import codes** from CSV;
- **export** codes to CSV.

There is no delete.

## E-billing Code

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| type | Tipo | Type | Tipo | Phase / Task / Activity / Expense | yes | `ebilling_code.type` CHECK |
| code | Código | Code | Código | text ≤ 10, no spaces, stored upper case | yes | Unique per Code Set and type. 10 is LEDES XML's limit (`task_code`, `task_activity`: string 10) |
| name | Nome | Name | Nombre | text ≤ 200 | yes | |
| phase | Fase | Phase | Fase | Code of the same set, type Phase | for a Task when the set has phases | Foreign key inside the set; a Task of a set without phases has none |
| active | Ativo | Active | Activo | yes/no | default yes | Inactive: refused on new and edited entries (like an inactive Activity Type); recorded entries keep it |

**CSV import:**
- Columns: `type,code,name,phase`. UTF-8, comma or semicolon separator.
- Rows are matched by (type, code) and update the name and phase.
- A code missing from the file is **not** deactivated. A summary is shown first, with counts of new, changed, unchanged and invalid rows, and the file is applied only after confirmation.
- Invalid rows are listed with line numbers: unknown type, a task naming a missing phase, a code longer than 10.

## E-billing Profile (Client → Billing Arrangement; client matter ID on the Matter)

ADR-0037 §2, with ADR-0045 §5 (Billing Arrangements, Proposed). The **effective Profile** of a Matter is each invoice-level field of its **Billing Arrangement**'s override when that field is set, otherwise the Client's. The client matter ID comes from the Matter, and the PO number from the Payor whose invoice it is.

| Field | pt-BR | en (UI) | es | Type | Client | Billing Arrangement override | Rules |
|---|---|---|---|---|---|---|---|
| enabled | Utiliza e-billing | Uses e-billing | ¿Usa facturación electrónica LEDES? | yes/no | yes (default no) | inherit / yes / no | |
| codeSet | Conjunto de códigos | Code set | Conjunto de códigos | Code Set | required when enabled | inherit or another | Active |
| requiredCodes | Códigos obrigatórios | Required codes | Códigos obligatorios | set of Task, Activity, Expense | default Task + Activity + Expense | inherit or another | Phase is never required by itself: it follows from the task |
| format | Formato LEDES | LEDES format | Formato LEDES | 1998B / 1998BI V2 / 1998BI V5 / XML 2.0 / XML 2.1 / XML 2.2 | required when enabled | inherit or another | Must be accepted by the vendor (catalogue) |
| vendor | Plataforma de e-billing | E-billing vendor | Plataforma de e-billing | E-billing Vendor (catalogue) | default "Other / direct to Client" | inherit or another | |
| clientId | Código do cliente no e-billing | Client ID (e-billing) | ID del cliente (e-billing) | text ≤ 20 | default the Client's code | inherit or another | LEDES CLIENT_ID / XML `cl_id` |
| lawFirmId | Identificação do escritório | Law firm ID | ID del estudio | text ≤ 50 | default the Tenant's CNPJ digits | inherit or another | LEDES LAW_FIRM_ID / XML `lf_vendor_id`; ≤ 20 for 1998B |
| clientTaxId | Identificação fiscal do cliente | Client tax ID | ID fiscal del cliente | text ≤ 20 | no (98BI: required) | inherit or another | |
| accountType | Tipo de conta | Account type | Tipo de cuenta | Own account / Third party | default Own | inherit or another | 98BI ACCOUNT_TYPE `O`/`T` |
| vendorSettings | Ajustes da plataforma | Vendor settings | Ajustes de la plataforma | overrides of the catalogue entry | no | inherit or another | ADR-0038 §4 |
| discountShape | Desconto no arquivo | Discounts in the file | Descuentos en el archivo | Per line / Once (`IF`/`IE` line) | default: the vendor's (per line when none) | inherit or another | ADR-0038 §9 |

Held elsewhere:

| Field | pt-BR | en (UI) | es | Where | Rules |
|---|---|---|---|---|---|
| clientMatterId | Código do caso no cliente | Client matter ID | ID del asunto en el cliente | **Matter** (text ≤ 20) | LEDES CLIENT_MATTER_ID; checked by the export when the format or vendor requires it. The only e-billing field on the Matter |
| poNumber | Pedido de compra (PO) | PO number | Orden de compra (PO) | the Billing Arrangement's **Payor** (text ≤ 100, ADR-0045 §4) | Written on that Payor's invoice file |
| currency | Moeda | Currency | Moneda | the Invoice's Billing Currency, from the Billing Arrangement (ADR-0045 §3) | Not an e-billing field |

- An arrangement may enable e-billing for a Client that has it off. The override must then set `codeSet` and `format` (`ebilling-profile-incomplete`).
- A request that tries to set an invoice-level field on a Matter is refused (`ebilling-field-not-on-matter`). A Matter that needs different terms is moved to, or created in, its own Billing Arrangement (ADR-0045 §2).
- **Until Billing Arrangements exist**, the chain is Client → Matter (client matter ID only). The arrangement override and the Payor's PO number arrive with the Billing Arrangements slice.
- Changing a Profile never rewrites entries (ADR-0037, consequences).
- Profiles live in **Billing**. Time & Expense reads the effective Profile through `Billing.Contracts` (`IEbillingProfiles.EffectiveForMatter`).
- Screens:
  - the Client screen has an "E-billing" section;
  - the Billing Arrangement screen shows the **effective** values, each marked "from the Client" or "this arrangement", with "Override" and "Use the Client's" actions;
  - the Matter screen shows the effective values read-only, with a link to its arrangement, and edits only the client matter ID;
  - the Matters list gets a chip filter, "Uses e-billing".

## Mappings (Administração › E-billing)

| Mapping | Key | Value | Rules |
|---|---|---|---|
| Activity Type → codes | (Code Set, Activity Type) | activity code; optional task (and its phase) | At most one per Code Set and Activity Type (LD `TipoAtividadeEbillingUnica.cs:27-43`); codes active and in the set |
| Category → Timekeeper Classification | Category | 2014 LOC code (`PARTNR`, `ASSOC`, `OFCOUN`, `STFATT`, `PARALG`, `LGLAST`, `LGLINT`, `CLKSEC`, `TEMPAT`, `TEMPOS`, `NBOTHR`, …) | One per Category; the list of valid codes is product reference data (12 law-firm codes plus the rest of the 2014 list) |
| Expense type → expense code | (Code Set, expense type) | expense code | With the Expenses slice |

Every change is kept with who and when (one history table per entity, ADR-0031 §5).

## Time Entry: new fields

| Field | pt-BR | en (UI) | es | Type | Rules |
|---|---|---|---|---|---|
| ebilling.codeSet | — (shown in the help text) | — | — | text ≤ 30 | Set by the server: the effective Profile's Code Set key at save time |
| ebilling.phase | Fase (e-billing) | Phase | Fase (LEDES) | text ≤ 10 | Taken from the task when not sent |
| ebilling.task | Tarefa (e-billing) | Task code | Tarea (LEDES) | text ≤ 10 | |
| ebilling.activity | Atividade (e-billing) | Activity code | Actividad (LEDES) | text ≤ 10 | |

The rules run on create, edit and duplicate when the Matter's effective Profile is enabled. They are checked in this order, and every problem is reported:

1. **Fill from the mapping.** For each code not sent, take the Activity Type's mapping for the Profile's Code Set, if any.
2. **Fill the phase.** If a task is present and the phase is not, take the task's phase.
3. **Each code must exist.** Each code present must exist, active, with its type, in the Code Set: `ebilling-code-unknown` (path `ebilling.task`, …).
4. **Phase and task must match.** If both are present, the task's phase must be the phase sent: `ebilling-task-not-in-phase`.
5. **No activity without a task:** `ebilling-activity-without-task`.
6. **Required types.** Task and Activity, when required, must be present: `ebilling-code-required`. (Expense applies to expenses.)

When the effective Profile is **not** enabled, the four fields are stored empty (codes sent are ignored), as in LegalDesk 12 (`LimpaEbilling.cs:40-72`; RN-161).

**Edit** applies the same rules, with two consequences:
- an unchanged entry whose code was deactivated must be given an active code;
- an entry moved to another Matter is checked against that Matter's Profile.

Locked entries can't be edited, as today.

**Duplicate** copies the codes, then validates them against the Matter's current Profile.

**API:**
- `ebilling: { phase?, task?, activity? }` on the time-entry request and response;
- `GET /api/time-entries/ebilling-context?matterId=&activityTypeId=` returns:
  - whether the effective Profile is enabled;
  - the Code Set key;
  - which codes are required;
  - the suggestion from the mapping;
  - the active phases, tasks (with their phase) and activities, for the pickers.

**Screen (Lançar horas, Timesheet):**
- The section "E-billing" appears only when the chosen Matter's effective Profile is enabled. It holds three comboboxes, Phase › Task › Activity, each searchable by code and name.
- Choosing a task sets its phase. Choosing a phase filters the tasks.
- Choosing an Activity Type fills empty codes from the mapping and marks them "suggested".
- Required fields carry the usual mark. The section's help explains what the Client's e-billing requires.
- The Timesheet list shows the codes as a compact column, filterable by "missing e-billing codes" (entries on enabled Matters without the required codes, such as migrated ones).

## Volumes and performance (Part A)

**Expected volumes per Tenant** (assumptions, to be confirmed by each Pilot's Readiness Scan, which counts `CAD_EBILLING*` rows and Clients with `UTILIZA_EBILLING = 'S'`):

| Table | Typical firm now | Largest firm now | Largest in 5 years |
|---|---|---|---|
| `ebilling_code_set` | 3 (official sets activated) | 50 (Client subsets) | 300 |
| `ebilling_code` | 150 (Litigation 34 + Counseling 4 + Activity 11, a few times) | 5,000 | 30,000 |
| `ebilling_profile` (Billing, one per Client that has one) | 20 | 2,000 | 5,000 |
| `time_entry` (four new nullable columns) | 350,000 a year | 1.8 million a year | 9 million (20 million kept) |

A Code Set holds at most **2,000 codes** (`code-set-full`): the official UTBMS sets have under 100, and the largest Client sets seen in vendor guides a few hundred. The cap keeps the pickers' payload bounded.

**Queries and indexes:**
- Save of a Time Entry (create, edit, duplicate): one read of the Matter's effective Profile (the Matter's Client through `IMatterDirectory`, then `ebilling_profile` by its primary key `client_id`) through `IEbillingProfiles.EffectiveForMatterAsync`, and, when it is enabled, one read of at most three codes by `(code_set_id, code_type, code_text)` (unique index `ix_ebilling_code_code_set_id_code_type_code_text`). The Profile is read by Billing's own context, outside the save's transaction (a Profile changed at the same instant applies from the next save); the code read runs inside it. No lock is added. Nothing else is read when the Profile is disabled.
- `GET /api/time-entries/ebilling-context`: the effective Profile, then the active codes of one Code Set (`ebilling_code` by `code_set_id`, same index; at most 2,000 rows, about 120 KB of JSON), **cached per Tenant and Code Set for 60 s** in memory and cleared when the set or one of its codes changes on this node (another node sees a change within 60 s, which only delays a picker: the save always validates against the database).
- Code Sets list: all sets of the Tenant (≤ 300), ordered by key; a set's codes: one set's codes (≤ 2,000), ordered by type and code. No paging needed at these sizes; both return only the columns shown.
- Activating an official set inserts its codes (≤ 100) in one transaction, under 100 ms.
- Time Entries list: the new filters (`ebillingTask`, `ebillingActivity`, `ebillingPhase`, text equal/contains/empty) are applied **after** the existing ones; the screens always narrow by Professional or date range, which the existing `(professional_id, worked_on)` and `(worked_on, created_at)` indexes serve. **No index is added on the code columns**: a Tenant-wide filter by code alone scans `time_entry` (about 2 s per million rows on PostgreSQL), acceptable for an occasional billing check and noted for the performance suite; an index would cost every save of 20 million rows for a rare query. The sort keys are not new (codes are not sortable keys, see below).
- The CSV export adds four columns to the existing Time Entries export (ADR-0048), read from the same rows: no extra query.

**Pagination:** unchanged for Time Entries (pages of 50, at most 200; the export reads forward-only, ADR-0048). Code Sets and codes are bounded lists (above) returned whole.

**Memory per request:** server: one Code Set's codes at most (≤ 2,000 rows, under 1 MB) for the context and the cache entry (≤ 300 sets × 1 MB worst case per Tenant, typically under 50 KB); a save holds three codes. Browser: one Code Set's active codes for the pickers (≤ 2,000 options, filtered in memory as the User types, rendering at most 50 at a time).

**Time and timeouts:** every request here runs in the request, under 50 ms at the largest volumes except the Tenant-wide code filter above (≤ 40 s on 20 million rows, under the 60 s proxy idle timeout; the screen always sends a date range). No background job.

**Load on others:** no new locks. The save's Professional row lock (time-entries spec, 24-hour rule) already serialises one Professional's saves; the code read adds under 1 ms to it. The screens' p95 < 300 ms is unaffected.

**How it is tested:** `tests/Host.Api.Tests/EbillingApiTests.cs` runs Acceptance Examples 1–4, 7, 8 and 9 (permissions) on PostgreSQL and, in CI, Oracle (`make test-oracle`); seed-set files are parsed by a unit test (counts per type, every task's phase exists, codes ≤ 10 characters, notices present); the performance suite (`ExportPerformanceTests`, exports spec §3) seeds a third of its 1 million entries with codes and asserts that a Tenant-wide filter by task code, without a date range, answers within 5 s.

## What the first implementation slice delivers

Delivery plan rows 2, 3 and 5, cut to what recording codes needs (PR `time/ebilling-codes`):
- **Code Sets** in Time & Expense with the official sets shipped as dated files (`src/Modules/TimeExpense/Data/Utbms/`): ABA UTBMS Litigation Codes 1997 and ABA UTBMS Counseling Codes 1997, each with the ABA UTBMS Activity Codes 1997, with their source, version and the ABA notice verbatim. Activate, rename, deactivate a set or a code, add a code. The Counseling set has phase codes only, written to LEDES `LINE_ITEM_TASK_CODE`, so its C100–C400 are stored as **tasks without a phase** (§E-billing Code: "a Task of a set without phases has none").
- **Client E-billing Profile** in Billing: enabled, Code Set, required codes, LEDES Format. The other fields (vendor, IDs, tax IDs, account type, vendor settings, discount shape), the Matter's client matter ID and the Matters chip filter come with the rest of row 3; the arrangement override with row 3b.
- **Codes on Time Entries**: columns, the rules above except step 1 (mappings are row 4, so nothing is filled from an Activity Type yet), the context endpoint, the pickers, the list column, filters and export columns. The "missing e-billing codes" filter needs the Profiles of every Matter in the list and comes with row 4.
- Permission **`ebilling.manage`** (ADR-0036 §10, family `ebilling.*`) changes Code Sets and Profiles; the built-in Administrador de faturamento gets it, and the Administrator has it as always.
- A phase and its tasks stay consistent: a phase with active tasks can't be deactivated (`phase-has-active-tasks`), a task of an inactive phase can't be reactivated (`phase-inactive`) or added, and a phase sent without a task is refused (`ebilling-phase-without-task`).
- **Licence of the shipped code lists:** the ABA UTBMS code sets carry the ABA's notice ("This is the intellectual property of the American Bar Association. Reproduced by … with the permission of the ABA."), listed in `THIRD-PARTY-NOTICES.md`. The product owner approved shipping them (2026-11-29); the redistribution terms were **confirmed by the owner 2026-11-30**.
- Not in this slice: CSV import and export of codes, copying a set, the LOC 2013 revised Activity and Expense codes (published only as PDF; added as their own dated files with the next row), the Pre-load (row 6).

## Acceptance Examples (Part A)

Synthetic Tenant, extending the time-entries examples:
- Professionals BF (Category ADV) and CF (Category SOC).
- Client "Empresa Fictícia Ltda" (code C0042) with the Matters "Consultoria Fictícia" (0042-001) and "Contencioso Fictício" (0042-002).
- Activity Types "Pesquisa" and "Reunião".
- Code Set `TESTE-LIT`:
  - phases P100 and P200;
  - tasks T110 and T120 under P100, and T210 under P200;
  - activities A102 and A106;
  - expense E112;
  - an inactive activity A199.
- Mappings: Pesquisa → A102 (task T110); Reunião → A106 (no task).
- Categories: ADV → ASSOC, SOC → PARTNR.

1. **Codes filled from the mapping.** Client Profile enabled with `TESTE-LIT`, requiring Task and Activity. Bruno records 90 minutes of "Pesquisa" on Consultoria Fictícia without codes. The entry is saved with `TESTE-LIT / P100 / T110 / A102`.
2. **Required code missing.** "Reunião" without a task is refused with `ebilling-code-required` at `ebilling.task`. Sending T120 saves `P100 / T120 / A106`.
3. **Task in another phase.** Phase P100 with task T210 gives `ebilling-task-not-in-phase`. Task T210 alone saves with phase P200.
4. **Unknown or inactive code.** Activity A199 (inactive) or A999 (not in the set) gives `ebilling-code-unknown`. Activity A102 without a task, with Task not required, gives `ebilling-activity-without-task`.
5. **Arrangement override off.** Contencioso Fictício is in its own Billing Arrangement, whose override sets enabled = no. An entry there with codes is saved with no codes, and the context endpoint says disabled. Consultoria Fictícia, in the Client's other arrangement, still requires codes.
6. **Arrangement override on.** The Client Profile is disabled. Contencioso Fictício's Billing Arrangement enables `TESTE-LIT` with 1998BI V2, and the Matter's client matter ID is `LIT-778`.
   - Codes are required on Contencioso Fictício only.
   - An arrangement override that enables e-billing without a Code Set is refused (`ebilling-profile-incomplete`).
   - Setting `format` on the Matter is refused (`ebilling-field-not-on-matter`).
   - Before Billing Arrangements exist, this example runs with the Client Profile enabled. Only the client matter ID part applies.
7. **Codes are copies.** After T110 is renamed and then deactivated, the entry of example 1 still reads `T110`. Editing only its narrative is refused (`ebilling-code-unknown`) until a new task is chosen.
8. **Moving an entry.** Moving the entry of example 1 to a Matter whose Profile uses another Code Set is refused (`ebilling-code-unknown`) unless codes of that set are sent.
9. **Permissions and import.**
   - Bruno can't create a Code Set or change a mapping (403).
   - Importing a CSV with a task naming a missing phase lists that line as invalid and applies nothing until confirmed.
   - A second mapping for (TESTE-LIT, Pesquisa) is refused (`duplicate-mapping`).

## Pre-load (`EbillingPreload`, after Clients and Matters, before Time Entries)

| New | LegalDesk 12 | Rule |
|---|---|---|
| Code Set (key, name) | `CAD_EBILLINGDOCUMENTO` (`CODIGO`, `DESCRICAO`) | Key from `CODIGO`; a clash or blank becomes `DOC-<legacy id>` (Data Issue) |
| Codes | `CAD_EBILLINGFASE`, `CAD_EBILLINGTAREFA` (→ phase), `CAD_EBILLINGATIVIDADE` | Code from `CODIGO`, cutting the `/<document>` suffix SISJURI's sync appends (`Instalação LegalDesk 05 - Sync com Sisjuri.sql:5313-5365`); > 10 chars or duplicate code → Data Issue, kept with a suffix |
| Client Profile | `CAD_CLIENTE.UTILIZA_EBILLING`, `ID_EBILLINGEMPRESA` → `CAD_EBILLINGEMPRESA.ID_EBILLINGDOCUMENTO` | enabled = `S`; Code Set from the company's Document. **Format and vendor are unknown in the legacy system:** left empty with a Data Issue `ebilling-format-unknown` that the Tenant resolves before its first e-billed Invoice |
| Activity Type mapping | `CAD_TPATV_ATVEBILLING` | As is |
| Time Entry codes | `FAT_TIMESHEET.ID_EBILLINGFASE/TAREFA/ATIVIDADE/DOCUMENTO` | Resolved to code text. A code whose Document differs from the entry's, or a task not under the phase, is kept with a Data Issue (`ebilling-code-mismatch`); never skipped |

Archived: the six `CAD_EBILLING*` tables and SISJURI v11's `SSJR.EBILL_*` (expense codes, classifications, law-firm ID per office, the three `*_RELAC` mappings).

SISJURI's `EBILL_CATEG`/`EBILL_TPCATEG_RELAC` and `EBILL_CODESCRITORIO` are mapped once the 2014 classification and Profile fields exist, if the first Tenants used them. That is a Readiness Scan item.

# Part B: LEDES export

## Building the lines (from an issued Invoice)

- **One line per billed Time Entry** (type `F`):
  - units = the entry's minutes as Decimal Hours (ADR-0044 §3: 2 decimals, halves away from zero);
  - unit cost = the undiscounted rate;
  - total = the Invoice's minutes-based value for the line (ADR-0044 §3);
  - adjustment = total − units × rate, **derived** (ADR-0038 §8), which includes the line's discount share when discounts are per line;
  - codes copied from the entry;
  - TIMEKEEPER_ID = the billed-as Professional's initials;
  - TIMEKEEPER_NAME = "Last, First" from the Person's name, split at the last space unless the Professional has e-billing name overrides;
  - classification = the mapping of the Category of the **Professional Period of the entry's month** (ADR-0033).
- **One line per expense** (type `E`), with the expense code.
- Discounts are written per line (default) or once as an `IF`/`IE` line: the vendor gives the default, and the Client's or Billing Arrangement's Profile can override it (ADR-0038 §9; worked example below).
- LINE_ITEM_NUMBER is the line's position in the Invoice (1, 2, 3…): our ids are 36 characters, and LEDES allows 20.
- Number format: invariant, `.` decimal separator, no thousands separator. Money has 2 decimals (an adjustment may have up to 4). Fee units have 2 decimals; expense units are a count. Dates are `YYYYMMDD` (XML: as its schema says).

## Pre-export checks (each with the line and a code)

| Code | When |
|---|---|
| `missing-task-code`, `missing-activity-code`, `missing-expense-code` | Required by the Profile and empty |
| `classification-not-mapped` | Fee line whose Category has no Timekeeper Classification |
| `field-too-long` | e.g. LAW_FIRM_MATTER_ID > 20, INVOICE_NUMBER > 20 (1998B, 98BI V2) or > 50 (V5), a code > 10 in XML |
| `total-mismatch` | Σ line totals ≠ invoice total, or a 1998B line ≠ UNIT_COST × UNITS + ADJUSTMENT at 4 decimals |
| `client-matter-id-missing` | Profile or vendor requires it |
| `format-not-accepted` | Vendor catalogue doesn't list the Profile's format |
| warning `text-changed` | `|`, `[]`, line breaks replaced, or characters transliterated |

## Golden example: LEDES 1998B

Invoice 2027-0001 of 2027-02-05, Client C0042, Matter 0042-001, client matter ID `LIT-778`, law-firm ID `11222333000181`, January 2027:
- line 1: BF, 90 min of research on 2027-01-12 at 400.00, T110/A102;
- line 2: CF, 30 min of a meeting on 2027-01-13 at 900.00, T120/A106, with the narrative "Reunião com o cliente | estratégia";
- line 3: court fees of 85.50 on 2027-01-14, E112.

Windows-1252, CRLF:

```
LEDES1998B[]
INVOICE_DATE|INVOICE_NUMBER|CLIENT_ID|LAW_FIRM_MATTER_ID|INVOICE_TOTAL|BILLING_START_DATE|BILLING_END_DATE|INVOICE_DESCRIPTION|LINE_ITEM_NUMBER|EXP/FEE/INV_ADJ_TYPE|LINE_ITEM_NUMBER_OF_UNITS|LINE_ITEM_ADJUSTMENT_AMOUNT|LINE_ITEM_TOTAL|LINE_ITEM_DATE|LINE_ITEM_TASK_CODE|LINE_ITEM_EXPENSE_CODE|LINE_ITEM_ACTIVITY_CODE|TIMEKEEPER_ID|LINE_ITEM_DESCRIPTION|LAW_FIRM_ID|LINE_ITEM_UNIT_COST|TIMEKEEPER_NAME|TIMEKEEPER_CLASSIFICATION|CLIENT_MATTER_ID[]
20270205|2027-0001|C0042|0042-001|1135.50|20270101|20270131|Honorários de janeiro de 2027|1|F|1.50|0.00|600.00|20270112|T110||A102|BF|Pesquisa de jurisprudência|11222333000181|400.00|Fictício, Bruno|ASSOC|LIT-778[]
20270205|2027-0001|C0042|0042-001|1135.50|20270101|20270131|Honorários de janeiro de 2027|2|F|0.50|0.00|450.00|20270113|T120||A106|CF|Reunião com o cliente / estratégia|11222333000181|900.00|Fictícia, Carla|PARTNR|LIT-778[]
20270205|2027-0001|C0042|0042-001|1135.50|20270101|20270131|Honorários de janeiro de 2027|3|E|1|0.00|85.50|20270114||E112|||Custas judiciais|11222333000181|85.50|||LIT-778[]
```

The export also returns one `text-changed` warning, for line 2's `|`.

Same invoice as **1998BI V2**:
- line 1 is `LEDES98BI V2[]`;
- the header line adds fields 25–52;
- line 1's fields 25 onward are below. PO-55 is the PO number of the Payor this invoice is for (ADR-0045 §4).

```
|PO-55|12-3456789|Consultoria Fictícia|0.00|1135.50|USD|Fictício|Bruno|O|Escritório Fictício Advogados|Rua Fictícia, 100||São Paulo|SP|01000-000|BRA|Empresa Fictícia Inc.|1 Example Street||Wilmington|DE|19801|USA||0.00|||[]
```

(UTF-8 with BOM, CRLF; no tax until DE question 3 is answered.)

With vendor setting "former classification codes", ASSOC is written as `AS` and PARTNR as `PT`.

**XML 2.2.2:**
- the same invoice validates against the LEDES 2.2.1 XSD (2.2.2 publishes no new XSD);
- it has one `firm`, `client`, `invoice` and `matter`, a `tksum` per Professional and rate, two `fee` and one `expense`;
- `inv_total_net_due` = 1135.50;
- the root and namespace come from the vendor setting.

The full golden XML file is written with the writer's PR.

## Units when the Billing Increment doesn't divide an hour evenly (decided, ADR-0038 §8)

Rate 400.00 per hour, Billing Increment 10 minutes. Units are Decimal Hours. The line total is the platform's minutes-based value, and the adjustment carries the difference:

| Minutes | Units (h) | units × rate | Line total (platform value) | Adjustment |
|---|---|---|---|---|
| 10 | 0.17 | 68.00 | 66.67 | −1.33 |
| 20 | 0.33 | 132.00 | 133.33 | +1.33 |
| 30 | 0.50 | 200.00 | 200.00 | 0.00 |
| 70 | 1.17 | 468.00 | 466.67 | −1.33 |

- The file always satisfies `UNIT_COST × UNITS + ADJUSTMENT = TOTAL` exactly, and never totals more than the Invoice.
- When discounts are per line, the adjustment is this difference plus the line's discount share.
- **Advice shown to the Tenant.** The E-billing setup screens (Code Sets, Client and Billing Arrangement Profiles) and the Feature Guide recommend a **6-minute Billing Increment** (0.1 h) whenever the Tenant's increment is not a divisor of 6 minutes. With 6 minutes, units × rate equals the minutes-based value and no rounding adjustments appear.
  - pt-BR: "Clientes com e-billing costumam exigir horas em décimos (0,1 h). Use unidade de tempo de 6 minutos para que as horas do arquivo LEDES fechem exatamente com o valor da fatura."
  - en: "E-billing clients usually expect time in tenths of an hour (0.1 h). Use a 6-minute billing increment so the hours in the LEDES file match the invoice amounts exactly."
  - es: "Los clientes con facturación electrónica LEDES suelen exigir horas en décimos (0,1 h). Usa una unidad de tiempo de 6 minutos para que las horas del archivo LEDES coincidan exactamente con el monto de la factura."

## Discounts on e-billing lines (worked example)

A "discount spread" answers one question: when a Matter or Billing Arrangement gives a discount, where does it appear in the LEDES file? There are two ways, both in the LEDES standard. The rates and units below are synthetic.

**Case 1: three fee lines (R$1,000.00, R$600.00, R$400.00) and a 10% discount (R$200.00).**

*Per line (default):* each line carries its share in `LINE_ITEM_ADJUSTMENT_AMOUNT`.

| Line | Type | Units | Unit cost | Adjustment | Total |
|---|---|---|---|---|---|
| 1 | F | 2.50 | 400.00 | −100.00 | 900.00 |
| 2 | F | 1.50 | 400.00 | −60.00 | 540.00 |
| 3 | F | 1.00 | 400.00 | −40.00 | 360.00 |
| | | | | **Invoice total** | **1,800.00** |

*Invoice-level line:* fee lines stay at full value, and one `IF` line carries the discount.

| Line | Type | Units | Unit cost | Adjustment | Total |
|---|---|---|---|---|---|
| 1 | F | 2.50 | 400.00 | 0.00 | 1,000.00 |
| 2 | F | 1.50 | 400.00 | 0.00 | 600.00 |
| 3 | F | 1.00 | 400.00 | 0.00 | 400.00 |
| 4 | IF | 1 | | −200.00 | −200.00 |
| | | | | **Invoice total** | **1,800.00** |

**Case 2: a R$100.00 discount over three lines of R$333.33, R$333.33 and R$333.34 (R$1,000.00).**

*Per line:* each share is 10% (33.333…), rounded to cents: 33.33 + 33.33 + 33.33 = 99.99. The remaining R$0.01 must go somewhere. SISJURI v11 gives it to the **largest line** (here line 3); a tie goes to the first line. So the shares are −33.33, −33.33 and −33.34, and every line totals 300.00 (invoice 900.00). SISJURI rounds each net line value and puts the residue on the largest line (`SJ-SQL:8863-8905`), which gives the same result here.

*Invoice-level line:* lines of 333.33, 333.33 and 333.34, plus one `IF` line of −100.00. There is no rounding at all.

**Vendor findings:**
- **Per-line adjustments** are in every format's specification. Legal Tracker sends discounts there ("Discounts belong in LINE_ITEM_ADJUSTMENT_AMOUNT", posting error 022) and checks each line's arithmetic (error 006). No vendor found rejects them.
- **`IF`/`IE` lines** are also standard:
  - Legal Tracker's guidance recommends them for discounts, caps and credits, keeping fee lines "for the gross amount" (https://www.thomsonreuters.com/en-us/help/legal-tracker/law-firm/invoices/include-deductions-credits-in-invoices).
  - Collaborati accepts several, negative, with units 1 (https://success.mitratech.com/Collaborati/User_Guides/Invoices/Upload_a_LEDES_File/20_Adjustment_or_Credit_in_a_LEDES_1998B_File%2F%2F_Invoice_Level_Discount).
  - Mitratech eCounsel **rejects more than one** invoice-level fee discount line and requires units 1 and a negative total.
  - Mitratech TeamConnect **rejects a positive** `IF`/`IE` line ("Net Invoice Total is greater than Original Invoice Total").
  - Both Legal Tracker and Mitratech reject a credit entered as a positive number.

**Decided (product owner, 2026-11-29):**
- Both shapes are supported: **per line** or **once**.
- Each E-billing Vendor sets the default, and **per line** is the default when nothing else applies.
- The Client's E-billing Profile or the Billing Arrangement's override can change it.
- **Decided (product owner, 2026-11-30, decision 35):** per line, each share is pro rata at full precision, rounded to cents, and the leftover cent goes to the largest line **after conversion to the invoice currency**, ties to the earliest line (lowest date, then id). An Intentional Divergence from SISJURI, which picks the largest line in its own currency, before conversion.
- Still for the Domain Expert (question 1 (c)): how carried balances appear.

## Brazilian taxes in LEDES (decided from primary legislation, 2026-11-29)

**Sources.** Every rule below cites the official text. The full research, with status labels, is in `docs/rules/brazilian-tax-legislation.md` (§§1–4, 10, 11).
- Planalto: LC 116/2003, Lei 10.833/2003, Lei 10.637/2002, Lei 7.450/1985, Lei 9.064/1995, EC 132/2023.
- LC 214/2025: the Câmara consolidated text, with LC 227/2026.
- Receita Federal: MAFON 2025.
- CGNFS-e: NT SE/CGNFS-e nº 007 v1.0 of 07/02/2026.

### What the law says

| Tax | Who bears or withholds it | Is it inside the service price, added to it, or withheld from the payment? | Source |
|---|---|---|---|
| **ISS** (item 17.14 "Advocacia") | the firm; a third party (the client) only where **municipal law** makes it responsible | **Inside the price**: "A base de cálculo do imposto é o preço do serviço" | LC 116 art. 7, art. 6 caput and §1, list 17.14 |
| ISS on **exports** | none | not levied on "exportações de serviços para o exterior do País", except services "desenvolvidos no Brasil, cujo resultado aqui se verifique" | LC 116 art. 2 I and sole paragraph |
| **PIS/COFINS** (until 31/12/2026) | the firm | **inside the price**: levied on the firm's revenue | Lei 10.637 art. 1; Lei 10.833 art. 1; for *lucro presumido* firms, Lei 9.718 arts. 2–3 |
| PIS/COFINS on **exports** | none | not levied on services to a person "residente ou domiciliada no exterior, cujo pagamento represente ingresso de divisas" | Lei 10.637 art. 5 II; Lei 10.833 art. 6 II |
| **IRRF** on professional services | **withheld by a paying PJ** | withheld from the payment, 1.5%: "pela prestação de serviços caracterizadamente de natureza profissional" | Lei 7.450 art. 52; Lei 9.064 art. 6 ("É reduzida para 1,5%…"); RIR/2018 art. 714; MAFON 2025 code 1708 |
| **CSRF** (CSLL 1% + COFINS 3% + PIS 0.65% = 4.65%), until 31/12/2026 | **withheld by a paying private PJ** | withheld "sobre o montante a ser pago"; none when the retention is ≤ R$10.00 | Lei 10.833 arts. 30, 31 caput and §3, 32, 35, 36 |
| CSRF **from 01/01/2027** | withheld by a paying private PJ | **CSLL 1% only** | LC 214 art. 509 (new arts. 30–34 of Lei 10.833), in force from 01/01/2027 by art. 544 III |
| **PIS/COFINS extinct** from 2027 | — | — | EC 132, ADCT art. 126; LC 214 art. 542 X, XVIII a, XXI a (revokes Lei 9.718 arts. 2–8-B, Lei 10.637 arts. 1–5-A and Lei 10.833 arts. 1–16 from 01/01/2027) |
| **CBS / IBS**, test year 2026 | the firm | CBS 0.9% and IBS 0.1% are shown on the document. They are offset against PIS/COFINS, and **payment is waived** for those meeting the reporting duties | LC 214 arts. 343, 346, 348 I and §§1–2 |
| **CBS / IBS** from 2027 | the firm | **Added to the price**: neither tax is in its own base ("Não integram a base de cálculo do IBS e da CBS: I – o montante do IBS e da CBS incidentes sobre a operação"). ISS stays out of their base until 2032 | LC 214 art. 12 §2 I and V |
| | | Rates: CBS = the reference rate minus 0.1 percentage point; IBS = 0.05% state + 0.05% municipal in 2027–2028 | LC 214 arts. 344, 347 |
| | | **30% lower rates for lawyers** when the firm meets art. 127 §1 II a–e | LC 214 art. 127 caput II and §1 |
| | | Collected through split payment by payment providers, not withheld by the client | LC 214 arts. 31–33 |
| CBS / IBS on **exports** | none | **immune**: supply "para residente ou domiciliado no exterior e consumo no exterior" | LC 214 arts. 79, 80 |
| ISS phase-out | — | rates cut to 9/10 … 6/10 in 2029–2032; ISS extinct from 2033 | EC 132, ADCT arts. 128–129 |

**What the NFS-e shows.** The national-standard NFS-e is mandatory from 01/01/2026 (LC 214 art. 62 §1 I).
- It records the federal withholdings in `tribFed`: IRRF in `vRetIRRF`, and PIS, COFINS and CSLL withheld "SOMADOS e informados no campo vRetCSLL" according to `tpRetPisCofins`. `vPis` and `vCofins` are the firm's own debits, never the retained amounts (NT SE/CGNFS-e nº 007, item 2.c).
- It records ISS retention by the service taker.
- It records the IBS/CBS group (`IBSCBS`).
- So the tax document already carries every withholding.

### Decided rules for the LEDES file

1. **The amounts are gross.**
   - INVOICE_TOTAL and the line totals are the service price, the NFS-e's service value, plus IBS/CBS where these are charged (rule 3).
   - ISS, PIS and COFINS are **inside** that price (LC 116 art. 7; Lei 10.637 / 10.833 art. 1), so they are **never** LEDES tax lines. A LEDES tax line means a tax added on top of the price (98BI: LINE_ITEM_TOTAL includes LINE_ITEM_TAX_TOTAL).
2. **Withholdings are the payer's**: IRRF 1.5%, CSRF 4.65% (CSLL 1% from 2027), and ISS where municipal law says so.
   - The NFS-e shows them, and the client pays the net amount.
   - **By default the file does not carry them.** INVOICE_NET_TOTAL (98BI) is INVOICE_TOTAL − INVOICE_TAX_TOTAL, a different concept from net of withholding.
   - **Options**, chosen per E-billing Profile when a client asks:
     - XML 2.2: each withholding as a `tax` with `withholding_tax`, `increase_decrease = Decrease`, so `inv_total_net_due` = gross − withholdings;
     - 1998BI: Mitratech's workaround, one expense line (code E124) per withholding.
3. **IBS and CBS from 2027 are LEDES tax lines** when the operation is taxed. They are added to the price (LC 214 art. 12 §2 I).
   - 98BI: LINE_ITEM_TAX_TYPE `CBS` / `IBS`, LINE_ITEM_TAX_RATE (a decimal between 0 and 1), LINE_ITEM_TAX_TOTAL; INVOICE_TAX_TOTAL is their sum. 98BI allows one tax type per line, so a line taxed by both is split into a CBS line and an IBS line, or a vendor setting writes their sum as type `CBS+IBS`.
   - XML 2.x: one `tax` per tax, with `increase_decrease = Increase`.
   - 1998B has no tax fields and can't carry them. A Profile whose invoices bear IBS/CBS is refused 1998B (`format-cannot-carry-tax`).
   - **2026:** no tax lines. The test-year amounts are shown on the document but not charged to the client, because payment is waived and offset against PIS/COFINS (LC 214 art. 348).
4. **Export of services: no Brazilian tax in the file.** No ISS (LC 116 art. 2 I), no PIS/COFINS while they exist (Lei 10.637 art. 5 II; Lei 10.833 art. 6 II), IBS/CBS immune (LC 214 arts. 79–80), and no Brazilian withholding. INVOICE_TOTAL = INVOICE_NET_TOTAL.
5. **Currency.** INVOICE_REPORTED_TAX_TOTAL / INVOICE_TAX_CURRENCY (98BI) carry the BRL tax only when IBS/CBS lines exist on a foreign-currency invoice. The rate is the one the Invoice used, from Billing.

### Left open, and why the law doesn't settle it

- **Is this engagement an export?** The law gives the tests: "resultado aqui se verifique" (LC 116 art. 2, sole paragraph); "ingresso de divisas" (Lei 10.833 art. 6 II); "consumo no exterior" (LC 214 art. 80). Applying them is a finding of fact per engagement. The firm decides it with its tax adviser, and the platform records it per Billing Arrangement with the reason. It is not a platform rule.
- **Does the client withhold ISS?** That depends on the municipality's law (LC 116 art. 6) and is a Tenant and municipality setting of the Billing slice.
- **The 2027 rate values.** The CBS reference rate is fixed by the Senate under LC 214 art. 14 (art. 347), and whether a firm meets the 30% reduction is a fact (art. 127 §1 II). Both are configuration, read when Billing values an Invoice.
- **Public-body payers** withhold under Lei 9.430 art. 64 / IN RFB 1.234/2012, at 9.45% for "demais serviços" (MAFON 2025). This doesn't change the file: those payers' withholdings are rule 2's.

## Fixed fees and success fees in LEDES (decided by the product owner on 2026-11-29)

- **The standard** has no fee-arrangement field in 1998B/BI. Its own 1998B sample bills a "Monthly Retainer Fee" as a **positive `IF` line** (amount 1250, no timekeeper, no codes). XML has `charge_type = "F"` (fixed charge) on `fee`, `matter_billing_type`, and the classification `FLTFEE` ("only to be used if specified by the 3rd party ebilling vendor"). UTBMS has **no success-fee code**.
- **Vendors:**
  - **Brightflag:** a fixed-fee invoice is one `IF` line, units 1, unit cost = the fixed amount, described as a fixed fee (https://vendorhelp.brightflag.com/hc/en-us/articles/20540451339677-How-to-Submit-a-Fixed-Fee-LEDES-Invoice).
  - **Legal Tracker:** fee lines at standard hourly value, then an `IF` adjustment down to the fixed or capped amount; "the LEDES specification does not provide detailed instructions".
  - **Collaborati/Corridor:** three methods, chosen by the client:
    - a flat-fee timekeeper ID (e.g. `FF`);
    - itemised time plus an adjustment line down to the fee;
    - one line of an existing timekeeper with an adjustment (e.g. 11 × 350.00 − 50.00 = 3,800.00).
    - "Some clients will reject the invoice if no Timekeeper ID is included" (https://success.mitratech.com/Corridor/Corridor_Solutions/Corridor_-_Invoices_and_Invoice_Rejection/Corridor_-_How_to_Prepare_Fixed_Fee_Invoices%2F%2FFlat_Fees).
  - **Mitratech TeamConnect** rejects positive `IF` lines, so the Brightflag shape fails there.
  - **CounselLink:** flat-fee and staged matters are billed against the fee "stage" configured in CounselLink.
  - No vendor documents success fees.
- **Recommended default:**
  - A **fixed fee** (or instalment) is one `F` line, as in Collaborati's methods:
    - units 1.00, unit cost = the amount;
    - timekeeper = the Arrangement's billing partner, with their Timekeeper Classification;
    - task code = the Profile's "fixed-fee task code" if set, else empty, and activity empty;
    - description "Honorários fixos – <period>" in the invoice language.
  - XML writes `charge_type = "F"`. Hourly detail, when the Arrangement bills it alongside, is listed at its value with an `IF` adjustment to the fixed amount (Legal Tracker's method).
  - A **success fee** is the same `F` shape, with the description naming the event and the Matter, and the Profile's "success-fee task code" if the client assigned one (clients often create a custom code).
- **Options** (Profile or vendor setting): positive `IF` line (Brightflag, the LOC sample), a flat-fee timekeeper ID (`FF`, classification `FLTFEE`), or itemised time plus a negative `IF` adjustment.
- The default and options are implemented as E-billing Vendor and Profile settings with the export slice.

# Implementation plan (PR-sized)

Each PR carries:
- its tests;
- both migrations (PostgreSQL and Oracle) where the schema changes;
- the Feature Guide in pt-BR, en and es, with its Guided Tour and field help, where it adds a screen;
- e2e specs for UI.

| # | PR | Module | Depends on | Notes |
|---|---|---|---|---|
| 1 | This PR: research, ADR-0037/0038, glossary, this Spec | docs | — | `internal` |
| 2 | Code Sets and Codes: tables, `/api/ebilling/code-sets` (CRUD, copy, CSV import with preview, export), **official UTBMS seed sets** (dated files with source, version and copyright notice; activate), Tenant Admin screen "E-billing › Conjuntos de códigos" | TimeExpense | 1 | Seed: ABA Litigation 1997, LOC Revised Activity 2013, LOC Revised Expense 2013 Rev 1, ABA Expense, ABA Counseling, ABA Project, ABA Bankruptcy, LOC Patent 2009, LOC Trademark 2009, LOC eDiscovery; more on demand |
| 3 | E-billing Profiles: Client Profile + the Matter's client matter ID (cross-module FKs to `client`, `matter`, `ebilling_code_set`), effective-Profile resolver in `Billing.Contracts` (`IEbillingProfiles`), Client and Matter screen sections, Matters chip filter | Billing, web | 2 | Vendor and format fields as enums now; the catalogue arrives in PR 8 |
| 3b | Billing Arrangement override of the invoice-level fields, and the Payor's PO number | Billing, web | 3; Billing Arrangements slice (ADR-0045) | Chain becomes arrangement → Client |
| 4 | Mappings: Activity Type → codes; Category → Timekeeper Classification (2014 list as reference data); history | TimeExpense | 2 | |
| 5 | Codes on Time Entries: columns, validation, `ebilling-context` endpoint, quick-add cascade, Timesheet column and filter | TimeExpense, web | 3, 4 | Acceptance Examples 1–9 |
| 6 | Pre-load of LegalDesk 12 e-billing data + archive tables + Data Issues | TimeExpense, Migration | 5 | After the time-entries step's columns exist |
| 7 | Format writers: `ILedesWriter`, 1998B, 1998BI (V2/V5), XML 2.0.4/2.1.5/2.2.2, text rules, golden files, schema checks | Billing (no DB) | 1 | Can start now, in parallel with 2–6 |
| 8 | Vendor catalogue (JSON) + pre-export checks | Billing | 7 | |
| 9 | Export from Invoices: neutral-invoice builder, export screen on the Invoice and in bulk, file stored and logged | Billing, web | Invoices; DE answers 1–5 | |
| 10 | Expense codes and Expense type → expense code mapping | TimeExpense | Expenses slice | |
| 11 | Submission adapters (Legal Tracker Billing API first) | Billing | 9; a Tenant that needs it | Optional |

# Open questions for the Domain Expert

Each one was researched first.

1. **How are invoice-level discounts and rounding spread over e-billing lines?** The shape is decided: per line or once, by vendor default or Profile (see "Discounts on e-billing lines"). Still open for the per-line shape:
   - *Checked:* `SJ-SQL:8794-8968` (`SSJR.EBILL_PD_VALORES_MINUTA`, run when a draft is generated, `SJ-SQL:20100-20101`) and `SJ-SQL:8970-9135` (`EBILL_PD_VALORES_FATURA`, run on issue, `SJ-SQL:19215-19216`, "ajusta os lançamentos para a exportação do e-Billing"). Per Matter of the invoice, for **time**:
     - Target `saldo = valor_h − desconto + saldofatproxfat − fatsaldoant`, where `desconto` is "o limite do caso". The second discount `desconto2` is commented out (:8863, :9033).
     - Each billable time line is converted into the invoice currency with the invoice's stored index. It loses `desconto × (converted line / valor_h)` and is rounded to 2 decimals (:8872-8885). Only entries whose activity is billable are included (`atividade.cobravel='S'`, :8815).
     - The residue `saldo − Σ lines` is added to the line with the **largest value in its original currency** (`reg.valor`, not converted). Ties go to the first by number (:8876-8905).
   - For **expenses** (:8920-8957):
     - Target `valor_d` (incl. `valor_d_trib`).
     - Lines converted at the expense date or the issue date, by preference `DTCONVDESP`, and rounded to 2 decimals. No discount.
     - Residue to the largest expense.
   - Multi-payor invoices use the line value already split by the payor's share (`RCR.VW_TIME_SHEET`, `percentual_original`, :5325-5340). The procedures run for every invoice, e-billing or not (`--if vlcUtilebilling = 'S'` commented out, :8857).
   - *Why it is insufficient:*
     - it is a billing rule;
     - the residue is not only rounding: it also absorbs carried balances (`saldofatproxfat`, `fatsaldoant`) and anything else that makes the lines differ from the Matter's fee total, all onto one line;
     - the "largest" line is chosen before conversion;
     - LEDES offers a transparent alternative: an `IF`/`IE` invoice-level adjustment line, or XML's `matter_disc_cred`.
   - *Settled since:* (a) and (b) were decided by the product owner on 2026-11-30 (decision 35, "Discounts on e-billing lines"). The printed SISJURI code (2026-11-30, `docs/legacy/billing-open-points-research.md` §f) **confirms the sign error**: the target adds the deferred per-invoice-cap excess and subtracts the balance used, the opposite of the invoice, so SISJURI's e-billing total differs from the invoice by twice the net balance. The platform won't reproduce it.
   - *Question (left):*
     - (c) How should carried balances of the per-invoice cap appear on an e-bill? *Recommended:* bill only what the invoice charges, trimming the lines over the cap with negative line adjustments, and send the deferred time entries when the balance is billed later (research §f, option 1).
2. *(Decided by the product owner, 2026-11-29: units are Decimal Hours, the line total stays the minutes-based value, and the adjustment carries the difference; a 6-minute increment is recommended; ADR-0038 §8.)*
3. *(Decided from primary legislation, 2026-11-29: see "Brazilian taxes in LEDES". The amounts are gross and contain no ISS/PIS/COFINS lines; withholdings are the payer's, shown on the NFS-e and optional in the file; IBS/CBS are tax lines from 2027; exports carry no Brazilian tax. What remains open (export classification per engagement, municipal ISS withholding, 2027 rate values) is a fact or configuration, not a rule.)*
4. *(Decided by the product owner, 2026-11-29: the default and options in "Fixed fees and success fees in LEDES". Nothing in this question is left to the Domain Expert.)*
   - *Checked:* SISJURI's procedures cover only time and expense lines (`cTimeSheet`, `cDespesa`). Fixed fees get no e-billing line. LEDES offers `IF` lines, XML `charge_type = "F"` and the classification `FLTFEE`.
   - *Question:* How must a fixed or success fee appear on an e-bill: one `IF` line, or `F` lines with `charge_type F`?
5. **Expense conversion date.**
   - *Checked:* preference `DTCONVDESP` ('D' = expense date, otherwise issue date), `SJ-SQL:8920-8934`; the printed `SSJR.FAT_FN_INDICE_FATURAMENTO` (2026-11-30) shows the same preference decides the Invoice's own conversion, but when it is not 'D' the Invoice uses the rate frozen on the print queue while the e-billing lines use the issue-date rate, so the two can differ. The platform converts both with the rate frozen on the Pre-bill (`docs/legacy/billing-open-points-research.md` §b, conversion item 5 and "Our single Exchange Rate rule").
   - *Question:* Confirm this is per Tenant (a Tenant Setting) and applies to e-billing exactly as to the Invoice itself.

# Questions for the product owner (not business rules)

1. *(Decided, 2026-11-29: the UTBMS code lists ship as seed data with source, version and copyright notice; ADR-0037 §1. XSDs and sample files are not covered and stay out of the repository.)*
2. **Timekeeper Classification values.** The PT/AS/OC/LA/OT set in the brief is the pre-2014 1998B list. The 2014 six-letter codes (`PARTNR`, `ASSOC`, …) are now required by every format. Built as: Category → 2014 code, with a per-vendor switch to the former codes.
3. **Mappings as Tenant Admin lists** rather than inside the versioned configuration document (ADR-0037, considered options).
4. **LEDES 2000** is no longer supported by the LOC but is still listed by Collaborati and CounselLink. Build it only when a Tenant needs it?
