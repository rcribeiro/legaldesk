# E-billing in LD12 and SISJURI v11: research for LegalDesk 2027

Read-only research from code and DDL only (no database, no .env, no real data).
Abbreviations: LD12 = `/mnt/e/Projetos/_trunk/LegalDesk`, SJ = `/mnt/e/Projetos/sisjuriv11`.
Paths below are relative to those roots.

## TL;DR

- **Neither codebase generates a LEDES file.** No LEDES writer, format name (1998B, 1998BI, XML) or vendor integration was found in LD12, LDWorker, LDTelerikReporting or SISJURI v11. The only "UTBMS" strings are a default code-set name in the Protheus sync scripts.
- **E-billing is switched on per Client, never per Matter.** It is a flag plus an "E-billing Company" (a client's e-billing vendor/profile). The company points to one **Document** (`docpadrao` = a code set such as UTBMS). Phases, tasks and activities belong to that Document.
- **LD12 holds only the time side:** phase, task and activity codes on time entries and pre-bill time lines, all three required when the Client uses e-billing.
- **SISJURI v11 has the fuller model:** it adds expense codes, timekeeper-classification codes, a law-firm ID per office and vendor, and the mappings from internal types to those codes. It also computes each invoice line's amount in invoice currency so that the lines add up to the invoice total ("for the e-Billing export"). The export program itself is not in the repo.

---

## 1. How e-billing is enabled and what changes

### 1.1 Switch: per Client

| System | Field | Citation |
|---|---|---|
| LD12 | `Cliente.UtilizaEBilling` (`UTILIZA_EBILLING` S/N, default N) and `Cliente.EBillingEmpresaId` (`ID_EBILLINGEMPRESA`) | Model/Models/Cliente.cs:181-198; DDL `Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql:6202-6203` (FK at :6258) |
| SISJURI | `RCR.CLIENTE.UTILEBILLING` and `ID_EMPRESA` (FK to `SSJR.EBILL_EMPRESA`) | BCSCadastro/DMs/ClienteDM.dfm:38,68,252-258,307; the UI enables the company combo only when UTILEBILLING='S' (BCSCadastro/Frames/ClienteFA.pas:563-575) |
| Protheus (SISJURI v12) | `NUH_UTEBIL` (1/2) and `NUH_CEMP` on the client | LD12 `Banco de dados/Oracle/Instalação LegalDesk 08 - Sync com Protheus (XSLT).sql:2820`; values mapped at `...09 - Sync com Protheus (Dados).sql:5355-5356` |

There is no switch per Matter: the `Caso` (Matter) only shows the Client's values (`ViewModel/Cadastro/DefaultCasoView.cs:204,807`). The rules resolve Matter → Client (`Rule/Faturamento/ValidaEbilling.cs:172-183`).

### 1.2 How code sets are stored (LD12)

Every table is per licence. Each row has `CODIGO` (the integration code) and `CODIGO2` (an extra integration code; for Protheus it holds the composite key).

- `CAD_EBILLINGDOCUMENTO` (Document = code set such as "UTBMS"). It holds **default** phase, task and activity (`ID_EBILLINGFASE/TAREFA/ATIVIDADE`). Model/Models/EBillingDocumento.cs:16-61; DDL :4933-4947.
- `CAD_EBILLINGFASE` (phase) → Document. EBillingFase.cs:15-55; DDL :4963.
- `CAD_EBILLINGTAREFA` (task) → Phase and Document. EBillingTarefa.cs:15-58; DDL :5003-5030.
- `CAD_EBILLINGATIVIDADE` (activity code) → Document. EBillingAtividade.cs:16-59; DDL :5084-5105.
- `CAD_EBILLINGEMPRESA` (E-billing Company, the client's vendor/profile) → exactly one Document. EBillingEmpresa.cs:15-54; DDL :5050-5071.
- `CAD_TPATV_ATVEBILLING`: maps an internal Activity Type (`TipoAtividade`) within a Document to an e-billing activity (required) plus an optional phase and task. TipoAtividadeTipoAtividadeEbilling.cs:15-77; DDL :8914-8928. The rule `TipoAtividadeEbillingUnica` keeps one mapping per (Document, Activity Type): Rule/CadastroBasico/TipoAtividadeEbillingUnica.cs:27-43; .ia/rules.md:570-580.
- **Not found in LD12:** expense codes, timekeeper classification, law-firm ID, LEDES format or vendor fields, and any e-billing field on `Despesa` (expense).

### 1.3 What a time entry carries (LD12)

- `FAT_TIMESHEET` and `FAT_PREFATURA_TIMESHEET` carry `ID_EBILLINGFASE`, `ID_EBILLINGTAREFA`, `ID_EBILLINGATIVIDADE` and `ID_EBILLINGDOCUMENTO`. Model/Models/Timesheet.cs:152-176,314-319; PreFaturaTimesheet.cs:351-380; DDL :10477-10479, :10700, :12089-12091, :12255.
- Codes are stored as FKs to the master rows, not as snapshots of the code text.

### 1.4 Validations and behaviour (LD12)

- **`ValidaEbilling`** runs on Insert/Update of Timesheet and PreFaturaTimesheet (Rule/Faturamento/ValidaEbilling.cs:14-17).
  - If the Client uses e-billing and phase, task or activity is missing, it fills **all three** from the Document's defaults (the Client's E-billing Company's Document), sets the Document, and refuses the save if any of the three is still empty: "E-Billing Fase/Tarefa/Atividade" required (:126-150; for pre-bill lines :70-94).
  - If all three are present but the Document is missing, it takes the Document from the activity (:151-158).
  - If the Client does not use e-billing, it clears all four fields (:160-166).
  - On a pre-bill line, a Matter transfer makes the destination Matter's Client decide (:56-61).
- **`LimpaEbilling`** clears the codes when the Client has no e-billing, including during a pre-bill transfer (Rule/Faturamento/LimpaEbilling.cs:40-72). User-facing manual: .ia/manual-advogado/index.html:377-381 (RN-161) and :553-557 (RN-210).
- **There is no cross-validation that the task belongs to the chosen phase, or that the codes belong to the Client's Document.** That is enforced only by UI filters.
- **UI (Timesheet screen)**, Web/Areas/Timesheet/Scripts/edit.js:
  - The three fields are enabled and required only when `UtilizaEBilling='S'` (:310-316).
  - Default suggestion (:1371-1410, :1492-1544): when an Activity Type is chosen, it looks up `TipoAtividadeTipoAtividadeEbilling` for (Activity Type, Document). Otherwise it uses the Document's default values (`EBillingDocumentoValorPadraoViews`).
  - Cascades: choosing a task sets its phase (:1546-1554); choosing an activity sets the task (:1556-1564). The phase list is filtered by Document (:2377-2418), and the task list by Document and phase (:2646-2672).
  - Field labels: "Fase/Tarefa/Atividade (E-billing)" (ViewModel/Cadastro/DefaultTimesheetView.cs:395-455).
- **BackOffice transfer between Clients:** when the destination Client uses e-billing, the payload must carry `ebilling {idFase,idTarefa,idAtividade,idDocumento}`; otherwise the transfer is refused with `EBILLING_OBRIGATORIO_NA_TRANSFERENCIA_ENTRE_CLIENTES` or `EBILLING_INCOMPLETO_NO_CASO_DE_DESTINO`. WebAPI/MotorFaturamento/ContratoPreFaturaV1.cs:1259-1268; .ia/BackOffice/receitas/07-transferir.md:24-60.

### 1.5 SISJURI v11 model (richer)

Tables in schema `SSJR`, read from the SQL inside the data-module `.dfm` files (BCSCadastro/DMs/*.dfm, around lines 8-15):

| Table | Fields | Meaning |
|---|---|---|
| `EBILL_DOCPADRAO` | ID_DOCPADRAO, NOME | code set ("Document") |
| `EBILL_EMPRESA` | ID_EMPRESA, NOME, ID_DOCPADRAO | e-billing company/vendor profile → code set |
| `EBILL_FASE` | ID_DOCPADRAO, ID_FASE, DESCRICAO | phase |
| `EBILL_TAREFA` | ID_DOCPADRAO, ID_FASE, ID_TAREFA, DESCRICAO | task under phase |
| `EBILL_TPATV` | ID_DOCPADRAO, ID_TPATV, DESCRICAO | activity code |
| `EBILL_TPDESP` | ID_DOCPADRAO, ID_TPDESP, DESCRICAO | **expense code** |
| `EBILL_CATEG` | ID_DOCPADRAO, ID_CATEG, DESCRICAO | **timekeeper classification** |
| `EBILL_CODESCRITORIO` | ORGNCODIG, ID_EMPRESA, CODIGOESCRITEMP | **law-firm ID per office and vendor** |
| `EBILL_TPATV_RELAC` | ID_DOCPADRAO, TIPOATIV → ID_TPATV | internal activity type → activity code |
| `EBILL_TPDESP_RELAC` | ID_DOCPADRAO, TIPODESP → ID_TPDESP | internal expense type → expense code |
| `EBILL_TPCATEG_RELAC` | ID_DOCPADRAO, CATEG_ADVG → ID_TPCATEG | lawyer Category → timekeeper classification |

Screens for all of these are under BCSCadastro/Forms/Ebill*F.pas.

- **Time entry:** `RCR.TIME_SHEET` stores only `ID_FASE` and `ID_TAREFA` (BCSFaturamento/Forms/TimeSheetF.pas:101-125, joined to `SSJR.EBILL_VW_TAREFA`). The activity code is not stored; it is derived from the internal activity type through `EBILL_TPATV_RELAC`.
  - For an e-billing Client, the activity-type list shows only types mapped in the Client's company's Document (BCSFaturamento/Frames/TimeSheetFA.pas:596-600,613-617; Forms/OperacoesPreFatTSF.pas:164-182).
  - Phase and task are required when UTILEBILLING='S' and preference `CAMPOSOBRIGEBILLING`='S' (Frames/TimeSheetFA.pas:244-251).
- **Expenses:** coded the same way, through `EBILL_TPDESP_RELAC`; the expense row itself stores no code.

## 2. LEDES formats produced and vendor integrations

- **LD12: none found.** No LEDES, 1998B or XML writer exists in LegalDesk, LDWorker or LDTelerikReporting. The only other match was the "ledes" inside "FileDestinationDirectory". LD12 captures the codes and syncs them to SISJURI or Protheus, which bill.
- **SISJURI v11: no file writer found in this repo.** The repo does contain the preparation step:
  - `SSJR.EBILL_PD_VALORES_MINUTA` (draft invoice) and `SSJR.EBILL_PD_VALORES_FATURA` (issued invoice) at BCSFaturamento/Scripts/Atualizacao/00 - Atualizacao.sql:8794-9100.
  - They write `EBILLING_VALOR` per time line (`ssjr.time_sheet_fatura`) and per expense line (`ssjr.despesa_fatura`): each value is converted into the invoice currency, the Matter's limit discount is shared out pro rata, and the rounding residue goes to the largest line, so that the lines add up to the invoice total.
  - They are called when a draft is generated, with the comment "ajusta os lançamentos para a exportação do e-Billing" ("adjusts the entries for the e-Billing export") (:20100-20105) and on issue (:19216).
  - `RCR.VW_TIME_SHEET` exposes `ebilling_valor`, `id_fase`, `id_tarefa` and the activity type for that export (:5328-5340).
  - The export program itself (format, writer) is **not found**. It is probably an external tool or report outside these three repos.
- **Third-party vendor integrations: not found.** The "E-billing Company" (`EBILL_EMPRESA` / `CAD_EBILLINGEMPRESA` / Protheus JURA058) is the only modelling of a vendor or client profile.
- **Protheus (SISJURI v12) mapping**, seen through LD12's sync:
  - Routines: JURA057 = Document; tables NRW (Document with default activity, phase and task), NRY (phase), NRZ (task), NS0 (activity), NS1 (activity-type mapping). JURA058 = Company (NRX). `...08 - Sync com Protheus (XSLT).sql:3199-3245`.
  - Time entry `NUE` columns: `NUE_CDOC`, `NUE_CFASE`, `NUE_CTAREF`, `NUE_CTAREB`.
  - LD12 `CODIGO2` holds the composite keys `DOC_ACTIVITY`, `DOC_PHASE` and `DOC_PHASE_TASK`, with "UTBMS" as the default Document code (`...09 - Sync com Protheus (Dados).sql:6324-6326`; Checklist v12 :2027-2029).

## 3. SISJURI vs LD12: who does what

- **SISJURI v11 owns** the code-set catalogue (it is the source: LD12 imports `ssjr.ebill_*` into `CAD_EBILLING*` at `Instalação LegalDesk 05 - Sync com Sisjuri.sql:5313-5365`, and an `ebill_tpatv` trigger at :2355-2400).
  - It also owns the expense, classification and law-firm-ID mappings, the per-line e-billing amounts, and invoicing.
  - The file is evidently generated downstream of SISJURI billing, but the generator was not found.
- **LD12 (front office)** captures phase, task and activity (plus Document) on time entries and pre-bill lines, enforces them per Client, and syncs them back.
  - It has no expense coding, no timekeeper classification, no law-firm ID, and no file generation.
  - Note: SISJURI's activity mapping (`EBILL_TPATV`) lands in LD12 as `CAD_EBILLINGATIVIDADE` with `codigo = id_tpatv||'/'||id_docpadrao`.

## 4. Public knowledge (from my own knowledge, NOT from the code; verify against ledes.org before building)

> **Superseded by `docs/legacy/ledes-formats.md`**, verified against ledes.org on 2026-11-29. Corrections: the current timekeeper classifications are the LOC 2014 six-letter codes (PARTNR, ASSOC…), not PT/AS/OC/LA/OT; 1998BI is 52 fields and its current revision is V5 (1-2020); LEDES XML is 2.0.4, 2.1.5 and 2.2.2; the LOC expense codes are X101–X999 (E101–E124 are the original ABA codes).

### LEDES 1998B
- Plain ASCII, pipe-delimited, one row per invoice line.
  - Line 1 is `LEDES1998B[]`; line 2 lists the field names; every record ends with `[]`.
- 24 fields: INVOICE_DATE, INVOICE_NUMBER, CLIENT_ID, LAW_FIRM_MATTER_ID, INVOICE_TOTAL, BILLING_START_DATE, BILLING_END_DATE, INVOICE_DESCRIPTION, LINE_ITEM_NUMBER, EXP/FEE/INV_ADJ_TYPE, LINE_ITEM_NUMBER_OF_UNITS, LINE_ITEM_ADJUSTMENT_AMOUNT, LINE_ITEM_TOTAL, LINE_ITEM_DATE, LINE_ITEM_TASK_CODE, LINE_ITEM_EXPENSE_CODE, LINE_ITEM_ACTIVITY_CODE, TIMEKEEPER_ID, LINE_ITEM_DESCRIPTION, LAW_FIRM_ID, LINE_ITEM_UNIT_COST, TIMEKEEPER_NAME, TIMEKEEPER_CLASSIFICATION, CLIENT_MATTER_ID.
- Values:
  - Dates are YYYYMMDD.
  - Line type is F (fee), E (expense), IF or IE (invoice-level fee or expense adjustment).
  - Timekeeper classification is PT, AS, OC, LA or OT (partner, associate, of counsel, legal assistant, other).
- Invoice-level fields repeat on every line, and lines must add up to INVOICE_TOTAL.
- There is no tax and no currency, so 1998B is US-centric.

### LEDES 1998BI (international) and 1998BI V2
- Same pipe-delimited style, with many more fields (roughly 50 or more; exact list not recalled):
  - law-firm and client name, address and **tax ID**;
  - **invoice currency**;
  - line and invoice **tax type, rate and total** (VAT/GST);
  - matter name, PO number;
  - net and tax totals.
- V2 added further fields.
- This is the format non-US clients usually ask for, and the relevant one for Brazilian firms billing multinationals.

### LEDES XML (LEDES2000, then XML 2.0 / 2.1 / 2.2)
- Hierarchical: firm → client → invoice → matter → fee/expense/adjustment lines.
- Carries:
  - taxes and multiple currencies;
  - tax-on-tax;
  - discounts and adjustments at several levels;
  - timekeeper detail;
  - attachments or references;
  - extension points.
- Versions 2.1 and 2.2 were driven by VAT and international needs (exact years and element names not verified).

### Related LEDES standards
- Timekeeper/rate submission (LEDES TKD).
- Budget format.
- LEDES API (in progress: firm-to-vendor REST submission).

### UTBMS code sets (ABA, ACCA and others; maintained by LEDES)
- **Litigation phases and tasks.**
  - Phases: L100 Case Assessment, Development & Administration; L200 Pre-Trial Pleadings & Motions; L300 Discovery; L400 Trial Preparation & Trial; L500 Appeal.
  - Tasks are L1xx under their phase.
  - Discovery and EDD extensions exist (L600 range; unverified).
- **Activity codes:** A101 Plan and prepare; A102 Research; A103 Draft/revise; A104 Review/analyze; A105 Communicate (in firm); A106 Communicate (with client); A107 Communicate (other outside counsel); A108 Communicate (other external); A109 Appear for/attend; A110 Manage data/files; A111 Other.
- **Expense codes** E101-E124: copying, outside printing, word processing, fax, telephone, online research, delivery, postage, local and out-of-town travel, meals, court, subpoena and witness fees, transcripts, exhibits, litigation support, experts, investigators, arbitrators/mediators, local counsel, other professionals, other.
- **Other task sets:** Counseling (C), Project (P), Bankruptcy (B), Patent and Trademark (IP), Workers' Compensation, Insurance claims, and others.
  - Many corporate clients and vendors also impose **custom code sets** or subsets.

### Vendors
Usually LEDES 1998B, 1998BI or XML, plus vendor-specific rules:
- Thomson Reuters Legal Tracker (ex-Serengeti)
- Wolters Kluwer ELM (TyMetrix 360 / Passport)
- LexisNexis CounselLink
- Mitratech Collaborati / TeamConnect
- Brightflag
- Bottomline Legal-X
- Onit
- SimpleLegal

Rules vary by vendor, for example:
- which codes are required;
- block-billing bans;
- description length;
- rate caps and pre-approved timekeepers and rates;
- the client's own matter IDs;
- PDF attachments;
- upload by portal, SFTP or API.

## 5. Implications for the LegalDesk 2027 data model (suggestions, not decisions)

1. **Code Set** (standard name and version, e.g. "UTBMS Litigation 2007", or client-custom) with **Codes** typed as phase, task, activity or expense (extensible), `parent` (task → phase), active and validity dates. This generalises LD12's Document/Phase/Task/Activity and SISJURI's TPDESP/CATEG.
2. **E-billing Profile** per Client, overridable per Matter or Billing Arrangement (decided in ADR-0037 with ADR-0045: invoice-level fields on the Billing Arrangement, the client matter ID on the Matter, the PO number on the Payor):
   - vendor/portal, format (1998B, 1998BI V2, XML 2.x), code set(s);
   - client ID, client matter ID, PO;
   - law-firm ID (per office, as SISJURI's `EBILL_CODESCRITORIO` does);
   - tax ID and currency;
   - which code types are required.
   - LD12 and SISJURI only have the Client level; Matter-level client matter IDs are a known LEDES need (CLIENT_MATTER_ID).
3. **Mappings** as configuration, not code:
   - internal Activity Type → activity code, with optional default phase and task (LD12 `CAD_TPATV_ATVEBILLING`, SISJURI `EBILL_TPATV_RELAC`);
   - Expense Type → expense code (SISJURI `EBILL_TPDESP_RELAC`; missing in LD12);
   - Category → timekeeper classification (SISJURI `EBILL_TPCATEG_RELAC`; use the Professional Period's Category).
4. **Snapshot** the code values on Time Entries, Expenses and invoice lines (LD12 stores FKs only), so that a later edit to a code set does not change an invoiced file.
5. **Server-side validation** that the codes belong to the profile's code set and that the task belongs to the phase. LD12 trusts UI filters for this.
6. **Invoice-line e-billing amount**: currency conversion, discount pro-rating and rounding remainder (SISJURI `EBILL_PD_VALORES_*`). This is a billing rule, so **ask the Domain Expert**.
7. **Exporters** behind one interface per format, fed by a neutral invoice model. Format writers are configuration and plug-ins, never per-customer code (ADR-0009).

## Not found (searched)

- A LEDES file writer in LD12, LDWorker, LDTelerikReporting or SISJURI v11.
- Format names 1998B, 1998BI or LEDES XML in either codebase.
- Vendor APIs (Legal Tracker, CounselLink, etc.).
- Expense codes, timekeeper classification and law-firm ID in LD12.
- An e-billing switch per Matter in either system.
- The SISJURI DDL for `SSJR.EBILL_*` (only queries and procedures were found; columns were inferred from the dataset field lists).
