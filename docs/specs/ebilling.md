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

**Operations:**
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
  - units = hours (DE question 2);
  - unit cost = the undiscounted rate;
  - adjustment = the line's discount or premium;
  - total from the Invoice;
  - codes copied from the entry;
  - TIMEKEEPER_ID = the billed-as Professional's initials;
  - TIMEKEEPER_NAME = "Last, First" from the Person's name, split at the last space unless the Professional has e-billing name overrides;
  - classification = the mapping of the Category of the **Professional Period of the entry's month** (ADR-0033).
- **One line per expense** (type `E`), with the expense code.
- Invoice-level discounts become **either** line adjustments **or** `IF`/`IE` lines (DE question 1).
- LINE_ITEM_NUMBER is the line's position in the Invoice (1, 2, 3…): our ids are 36 characters, and LEDES allows 20.
- Number format: invariant, `.` decimal separator, no thousands separator. Money has 2 decimals. Units have up to 4 decimals with no trailing zeros. Dates are `YYYYMMDD` (XML: as its schema says).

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
20270205|2027-0001|C0042|0042-001|1135.50|20270101|20270131|Honorários de janeiro de 2027|1|F|1.5|0.00|600.00|20270112|T110||A102|BF|Pesquisa de jurisprudência|11222333000181|400.00|Fictício, Bruno|ASSOC|LIT-778[]
20270205|2027-0001|C0042|0042-001|1135.50|20270101|20270131|Honorários de janeiro de 2027|2|F|0.5|0.00|450.00|20270113|T120||A106|CF|Reunião com o cliente / estratégia|11222333000181|900.00|Fictícia, Carla|PARTNR|LIT-778[]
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

# Implementation plan (PR-sized)

Each PR carries:
- its tests;
- both migrations (PostgreSQL and Oracle) where the schema changes;
- the Feature Guide in pt-BR, en and es, with its Guided Tour and field help, where it adds a screen;
- e2e specs for UI.

| # | PR | Module | Depends on | Notes |
|---|---|---|---|---|
| 1 | This PR: research, ADR-0037/0038, glossary, this Spec | docs | — | `internal` |
| 2 | Code Sets and Codes: tables, `/api/ebilling/code-sets` (CRUD, copy, CSV import with preview, export), Tenant Admin screen "E-billing › Conjuntos de códigos" | TimeExpense | 1 | No UTBMS content shipped |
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

1. **How are invoice-level discounts and rounding spread over e-billing lines?**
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
   - *Question:*
     - (a) Keep SISJURI's pro-rata discount and residue to the largest line, or send discounts and balances as `IF`/`IE` lines with each line at its own value?
     - (b) If kept, choose the largest line after conversion?
     - (c) How should carried balances (`saldofatproxfat`, `fatsaldoant`) appear on an e-bill?
2. **Units from minutes.**
   - *Checked:* ADR-0034 stores whole minutes rounded up to the Billing Increment (10 by default). LEDES units are hours: "Numeric 10.4" in 98B/BI, and "decimal 2.2" in XML 2.2 (`fee.units`). The XML spec warns that minutes cause rounding errors and that clients may require tenths. 1998B demands `TOTAL = UNIT_COST × UNITS + ADJUSTMENT`.
   - *Why insufficient:* 70 minutes is 1.1667 hours. At 400.00 per hour that gives 466.68 from the rounded units, against 466.67 from minutes ÷ 60 × rate. Which is billed is a billing rule.
   - *Question:*
     - (a) Do e-billed Clients get billed in tenths of an hour (a 6-minute increment per Profile)?
     - (b) Otherwise, which wins: the Invoice's amount, with the units rounded to 4 (or 2) decimals, or units × rate?
3. **Brazilian taxes in LEDES files.**
   - *Checked:*
     - SISJURI adds the withholdings to the fee total it reconciles against (`valor_fat_h + irrf + pis + cofins + csll`, :8849, :9020; that value is not used later in the procedure);
     - 98BI has line tax rate, type and total, and invoice tax and reported-tax totals;
     - XML 2.2 has `withholding_tax` ("always a negative number") and `increase_decrease`;
     - CounselLink wants taxes entered on its upload screen, not in the file.
   - *Why insufficient:* which Brazilian taxes are a client-facing tax line (ISS? IBS/CBS from 2026), which are withholdings (IRRF, PIS/COFINS/CSLL), and whether INVOICE_TOTAL is gross or net are tax rules. They need the Regulation Reference.
   - *Question:* For an Invoice to a foreign Client (export of services) and to a Brazilian Client, which taxes go into the file, as which LEDES tax type, and is the total gross or net of withholdings?
4. **Fixed fees and other non-hourly fees.**
   - *Checked:* SISJURI's procedures cover only time and expense lines (`cTimeSheet`, `cDespesa`). Fixed fees get no e-billing line. LEDES offers `IF` lines, XML `charge_type = "F"` and the classification `FLTFEE`.
   - *Question:* How must a fixed or success fee appear on an e-bill: one `IF` line, or `F` lines with `charge_type F`?
5. **Expense conversion date.**
   - *Checked:* preference `DTCONVDESP` ('D' = expense date, otherwise issue date), `SJ-SQL:8920-8934`.
   - *Question:* Confirm this is per Tenant (a Tenant Setting) and applies to e-billing exactly as to the Invoice itself.

# Questions for the product owner (not business rules)

1. **Redistribution of UTBMS and LOC content.** May the product ship the UTBMS code sets, the 2014 classification list, the LEDES XSDs and sample files? Each is © the LOC or ABA, "All rights reserved", and the ledes.org terms grant only downloading (`ledes-formats.md` §6). Until answered:
   - Tenants import code sets themselves;
   - the classification list is limited to codes and short names;
   - tests use synthetic data.
2. **Timekeeper Classification values.** The PT/AS/OC/LA/OT set in the brief is the pre-2014 1998B list. The 2014 six-letter codes (`PARTNR`, `ASSOC`, …) are now required by every format. Built as: Category → 2014 code, with a per-vendor switch to the former codes.
3. **Mappings as Tenant Admin lists** rather than inside the versioned configuration document (ADR-0037, considered options).
4. **LEDES 2000** is no longer supported by the LOC but is still listed by Collaborati and CounselLink. Build it only when a Tenant needs it?
