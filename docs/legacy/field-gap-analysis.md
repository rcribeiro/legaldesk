# Field gap analysis: Client, Matter and Professional

The product owner tested the app on 2026-11-29 and could not filter Clients by **Sócio Responsável**, and missed many other fields on the Client, Matter and Professional lists and filters. This file compares every field SISJURI v11 and LegalDesk 12 keep for these three entities with what the platform has today, proposes a name for each missing one, says whether lists need it, and sets a priority. It complements the field-by-field mappings in `docs/legacy/client-matter-mapping.md` and `docs/legacy/professionals-time-mapping.md`, which carry the business rules; this file is about **which fields exist, where, and what lists need**.

No customer data was read. Sources (abbreviations used below):

| Abbr. | Path | What it is |
|---|---|---|
| CDM / KDM / PDM | `/mnt/e/Projetos/sisjuriv11/BCSCadastro/DMs/{Cliente,Caso,Profissional}DM.dfm` | SISJURI field definitions of `RCR.CLIENTE` (`SELECT A.*`, :24-72), `RCR.PASTA` (explicit columns, :29-189), `RCR.ADVOGADO` (`SELECT A.*`, :7-37) |
| CF / KF / PF | `.../BCSCadastro/Forms/{Cliente,Caso,Profissional}F.dfm` | SISJURI list grids: every visible column sorts on a title click and filters from the "Filtrar" menu (`/mnt/e/Projetos/sisjuriv11/Repositorio/FrameWork/Frames/PesquisaBaseFA.pas:116-120, 287-316`) |
| CFA / KFA / PFA | `.../BCSCadastro/Frames/{ClienteFA,CasoCadastroFA,ProfissionalFA}.dfm` | SISJURI edit forms (labels, allowed values) |
| I01 | `/mnt/e/Projetos/_trunk/LegalDesk/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql` | LD12 DDL: `CAD_CLIENTE` :6185-6223, `CAD_CASO` :6656-6713 (comments :6864-6916), `CAD_PROFISSIONAL` :5916-5948 |
| BO01 | `.../Oracle/BackOffice LegalDesk 01 - Estrutura Dados.sql` | LD12 back-office columns (CAD_CASO :32-157, CAD_CLIENTE :554-984) |
| VM | `/mnt/e/Projetos/_trunk/LegalDesk/ViewModel/Cadastro/` | LD12 list grids: `DefaultClienteView.cs:15-29`, `DefaultCasoView.cs:14-54`, `BackOffice/Basico/DefaultBackOfficeCasoView.cs:87-160` (filter row on client, code, title, legal status, office, responsible, area), `DefaultBackOfficeProfissionalView.cs:68-118`; columns sort and filter by default (`WebUtil/View/Model/GridConfiguration.cs:42-44, 370-376`) |

The SISJURI base DDL of `RCR.CLIENTE`, `RCR.PASTA` and `RCR.ADVOGADO` is not in any repository; the column lists come from the Delphi field definitions, which for Client and Professional are `SELECT A.*` and so match the table as Delphi saw it.

**Platform today** (main, 2026-11-29): `src/Modules/Legal/Domain/Client.cs`, `Matter.cs`, `Person.cs`; `src/Modules/TimeExpense/Domain/Professional.cs`; list fields in `ClientService.Fields`, `MatterService.Fields`, `ProfessionalService.Fields` (`ListFields<T>`, `src/Platform/Tenancy.Contracts/Lists`, PR #52). Pre-load mapped columns: `src/Modules/Legal/Preload/*` and `src/Modules/TimeExpense/Preload/ProfessionalsPreload.cs:31-37`.

## Why the owner missed them

The golden module (ADR-0024) shipped the identity and lifecycle of Clients and Matters first and left classification, people and billing defaults for "next slices". So the platform has **no** Responsible Partner, Office, Practice Area, Origination, Client Group or Professional Office/Practice Group. Their legacy values are not lost: the Legacy Archive keeps every column of `CAD_CLIENTE`, `CAD_CASO`, `CAD_PROFISSIONAL` and their SISJURI twins (ADR-0029, ADR-0030), so these fields are **archived only** and can be mapped later from the archive without reading the legacy database again. Billing defaults (currency, languages, billing office, fee table, discounts, invoice flags, e-billing) are not missing by accident: ADR-0045 moves them to the **Billing Arrangement**.

## Status key

- **mapped**: a platform field, filled by the Pre-load.
- **archived only**: in the Legacy Archive, no platform field yet.
- **moved**: belongs to another entity by decision (named).
- **dropped**: technical, derived or obsolete (reason in the mapping docs).
- **List** columns: **F** filter, **S** sort, **E** export, **C** a default column. "–" means not in lists.
- **Priority**: **pilot** (needed before the first pilot's Cutover, ADR-0025) or **later**.

Proposed names marked † need a glossary entry (section "Glossary proposals").

## 1. Client

| Field | Legacy source | Meaning | Platform | Proposed name | List | Priority |
|---|---|---|---|---|---|---|
| Code | LD `CAD_CLIENTE.CODIGO` (+`LOJA`) I01:6189-6190; SJ `COD_CLIENTE` NUMBER(10) CDM:76, CF grid:30 | Client number | mapped `client.code` | code | F S E C | done |
| Name, trade name, kind, CNPJ/CPF, state/municipal registration, e-mail, phone | LD `CAD_PESSOA` I01:5692-5713; SJ `RAZAO_SOCIAL`, `NOME_FANTASIA`, `TIPO`, `CGC_CPF`, `INSC_ESTADUAL` CDM:337, :83, :87, :93, :96 | Identity of the Person behind the Client | mapped (Person) | name, tradeName, kind, taxId | F S E C (registrations: –) | done |
| Stage | LD `TIPO_CLIENTE` S/P/E I01:6191; SJ `CLICSITUACAOCLIENTE` CDM:125 | Suspect / prospect / effective | mapped `stage` | stage | F S E | done |
| Status, opened on, closed on | LD `SITUACAO`, `DATA_ABERTURA`, `DATA_ENCERRAMENTO` I01:6193-6195; SJ `CLICSITUACAO`, `CLIDDATAABERTURA`, `CLIDDATAENCERRAMENTO` CDM:190, :167, :187 | Open / closed and dates | mapped | status, openedOn, closedOn | F S E C | done |
| Accepts new Matters | LD `NOVOS_CASOS` I01:6208; SJ `CRIACASONOVO` CDM:245 | New Matters allowed | mapped | acceptsNewMatters | F E | done |
| Confidential | LD `CONFIDENCIAL` I01:6221 | Confidential record | mapped | confidential | F E | done |
| Registration note | LD `OBSERVACAO_CAD` I01:6207; SJ `OBSCAD` CDM:227 | Free note | mapped `notes` | notes | – | done |
| **Responsible Partner** | LD `ID_PROFISSIONAL_RESP` NOT NULL I01:6196; SJ `SOCIO_RESPONSAVEL` → ADVOGADO CDM:110, CF grid:106 (lookup offers Professionals without exit date, CFA:890-909) | The partner answerable for the Client; default for its new Matters | **archived only** | responsiblePartner† | **F S E C** | **pilot** |
| **Client Group** | LD `ID_GRUPOEMPRESA` → `CAD_GRUPOEMPRESA` I01:6216; SJ `GRENCODIGO` → `RCR.GRUPOEMP` CDM:182, CF grid:113, also on the SJ Matter grid KF:885 | Corporate / economic group the Client belongs to | **archived only** | clientGroup† | F S E C | **pilot** |
| **Industry** | LD `ID_SEGMENTO` I01:6222; SJ `ID_RAMOATIVIDADE` → `SSJR.CAD_RAMOATIVIDADE` CDM:222, CF grid:246 | Business sector of the Client | **archived only** | industry† (choice list) | F S E | later |
| Classification | SJ `CLICCLASSIFICACAO` → `SSJR.CLIENTE_CLASSIFICACAO` CDM:327, CF grid:120 | Firm-defined class (e.g. key account) | archived only | Custom Field (choice list) | F E | later |
| **International** | SJ `OBRIGAREGIAO` ("cliente internacional (estrangeiro ou subsidiária local)?", CFA:1518-1528) + `ID_ORIGEM_REGIAO` CDM:352-361 | Foreign client or local subsidiary of one, and its region | **archived only** (kind=Foreign covers only foreign Persons) | international†, region (choice list) | F E | later |
| Prospecting origin | SJ `ID_ORIGEM_PROSPECCAO` (+`OBRIGAPROSPECCAO`) CDM:342, :357, CF grid:382 | How the Client came to the firm | archived only | Custom Field (choice list) | F E | later |
| **Origination** (shares) | LD `CAD_CLIENTEPART` (type, Person, %, dates); SJ `RCR.PARTCLI` CDM:826-889 (+ monthly `SSJR.CAD_PARTCLI_HIST`) | Who brought the Client and their credit % | archived only | origination† (child list) | F (by Professional) | later (needed by origination reports, with Billing) |
| Originating office | SJ `ESCR_ORIGINADOR` CDM:217, CF grid:253 | Office that brought the Client | archived only | originatingOffice | F E | later |
| Partner per practice area | SJ `SSJR.CAD_SOCIO_AREA` (client, area, partner) CDM:1156-1202 | Responsible partner per Practice Area for this Client | archived only | (Matter default rule, later) | – | later |
| Collections responsible | LD `ID_RESP_COBRANCA` I01:6197 / `ID_PROFISSIONAL_COBRANCA` BO01:959; SJ `RESP_COBRANCA` CDM:249 | Who chases payment | archived only | moved → Billing Arrangement (collections owner) | F E | later |
| Billing office | LD `ID_ESCRITORIO` BO01:554; SJ `ORGNCODIG` CDM:135 | Office that bills | archived only | moved → Billing Arrangement (ADR-0045) | – | with Billing |
| Currency, report/letter languages | LD `ID_MOEDA` NOT NULL, `ID_IDIOMARELATORIO`, `ID_IDIOMACARTA` I01:6198-6200; SJ `CODIGO`, `CLICIDIOMRELAT` CDM:236, :130 | Billing currency and invoice languages | archived only | moved → Billing Arrangement | – | with Billing |
| Fee/service table, payment method, bank account, closing type, report type, gross-up, discount, group invoices, itemized expenses, e-mail invoices, draft mandatory, instalment approval, due-date rules, e-billing | LD BO01:588-984; SJ CDM:100-430 | Billing defaults | archived only | moved → Billing Arrangement / E-billing Profile (ADR-0037, ADR-0045) | – | with Billing |
| Payer-only | LD `SOMENTE_PAGADOR` I01:6360 | Client that only pays; hidden from Matter pickers | archived only | moved → Payor role (ADR-0024: a Payor need not be a Client) | – | done by design |
| The firm itself | LD `CLIENTE_ESCRITORIO` I01:6201; SJ pref `CLIENTEREPESCRITORIO` | Client that represents the Tenant | archived only | Tenant Setting (like the Complementary Time Client, ADR-0044) | – | later |
| Corporate (S/N/M), auto-open / auto-close Matters | SJ `CORPORATIVO` CDM:159, `ENC_AUTOMATICO_CASO` CDM:425; LD `ABERTURA_AUTOMATICA_CASO`… I01:6218-6220 | Matters opened/closed from Dossiers | archived only | Automation (ADR-0020) | – | later (Dossier slice) |
| Provisional / definitive | LD `SITUACAO_CADASTRO` I01:6192; SJ `CLICSITUACAOCADASTRO` CDM:120, `DATA_DEFINITIVO` CDM:393 | Back-office hand-off state | archived only | dropped (mapping Q2) | – | – |
| Root client, short code, second code, shop | LD `CLIENTE_RAIZ`, `CODIGO_SIMPLIFICADO`, `CODIGO2`, `LOJA` I01:6205-6206, :6381 | Integration codes | archived only (LOJA mapped into the code) | dropped; see ADR-0049 for codes | – | – |
| Annual fee exemption, NF for expenses, ISS on fees, unified collection letter, SAP id, "Profissional" flag | SJ `ISENTO_ANUIDADE`, `CLICNFDESPESA`, `ACRESCISSHONOR`, `CARTACOBRANCAUNIFICADA`, `CLIENTESAP`, `PROFISSIONAL` CDM:317-380 | SISJURI-only billing/integration flags | archived only | Billing slice decides (mapping Q7) | – | with Billing |

## 2. Matter

| Field | Legacy source | Meaning | Platform | Proposed name | List | Priority |
|---|---|---|---|---|---|---|
| Number | LD `CODIGO` I01:6657; SJ `PASTA` NUMBER(9) KDM:193, KF grid:41 | Matter number (see ADR-0049) | mapped `number` | number (+ matterCode, ADR-0049) | F S E C | done |
| Client | LD `ID_CLIENTE`; SJ `COD_CLIENTE` KDM:200 | Owner Client | mapped | client (code, name) | F S E C | done |
| Title | LD `ASSUNTO` I01:6662; SJ `TITULO` KDM:256 | Title, unique per Client | mapped | title | F S E C | done |
| Status, opened, closed, close/reopen reason and who | LD `SITUACAO_JURIDICA`, dates, `MOTIVO_*`, `ID_PROFISSIONAL_ENCERRAMENTO/REABERTURA` I01:6674-6676, :6700-6703; SJ `SITUACAO`, `DATA_*`, `ADVG_ENC_CASO`, `MOTIVO_*` KDM:622, :248, :293, :336, :423-431, :759 | Lifecycle | mapped (reasons in `matter_status_change`) | status, openedOn, closedOn | F S E C | done |
| Time / expense / flat-fee posting blocks | LD `BLOQUEIA_TIMESHEET/_DESPESA/_TABELADO` I01:6677-6679; SJ `SITUACAO` AD/AT, `BLOQUEIO`+`OBS_BLOQUEIO` KDM:340-345 | Postings refused | mapped (time, expense); flat-fee archived only | timeEntriesBlocked, expensesBlocked | F E | done (flat-fee with Billing) |
| Active | LD `CADASTRO_ATIVO`, `DATA_INATIVO` BO01:32-157 | Hidden from pickers | mapped | active | F E | done |
| Confidential, parent Matter, registration note | LD `CONFIDENCIAL`, `ID_CASO_MAE`, `OBSERVACAO_CADASTRO` I01:6708, :6707, :6667 | | mapped | confidential, parentMatter, description | F E (parent: –) | done |
| **Responsible Partner** | LD `ID_PROFISSIONAL_RESP` I01:6672 (LD grid column, filter row in `DefaultBackOfficeCasoView.cs:127-160`); SJ `SOCIO_RESPONSAVEL` required, label "Responsável Fat." KDM:278, KF grid:163 | Partner answerable for the Matter and its billing | **archived only** | responsiblePartner† | **F S E C** | **pilot** |
| **Office** | LD `ID_ESCRITORIO` I01:6663 (LD grid "EscritorioNome"); SJ `ESCRITORIO` → ESCRITORIO.SIGLA KDM:399, KF grid:275 | Office of the firm that runs the Matter | **archived only** | office† | **F S E C** | **pilot** |
| **Practice Area**, sub-area | LD `ID_AREAJURIDICA`, `ID_SUBAREAJURIDICA` I01:6664-6665 (LD grid); SJ `ID_AREA`+`TIPO`, `ID_SUBAREA` KDM:736-741, KF grid:691-712 | Area of law (labour, tax…) and its sub-area | **archived only** | practiceArea†, practiceSubarea | **F S E C** | **pilot** |
| **Requesting Professional** | LD `ID_PROFISSIONAL_SOLIC` I01:6673 (LD grid); SJ `NOME` (sic) → ADVOGADO, label "Solic. Abertura" KDM:243, KF grid:100 | Who asked for the Matter to be opened | **archived only** | requestingProfessional† | F S E | **pilot** |
| **Originating Professional** | LD `ID_PROFISSIONAL_ORIGINADOR` I01:6704 (LD grid); SJ `PASCORIGINADOR` KDM:363, KF grid:254 | Who brought the work | **archived only** | originatingProfessional† | F S E | **pilot** |
| **Matter Reviewer** | LD `ID_PROFISSIONAL_REVISOR` I01:6705 (Vue grid), `CAD_CASO_REVISORES` (archived); SJ `REVISOR` KDM:851, KF grid:871 | Reviews the Matter's time before billing | **archived only** | reviewer† | F S E | **pilot** (Time Approval, ADR-0042, needs to know who reviews) |
| Origination shares | LD `CAD_CASOPART`; SJ `RCR.PARTPAS` KDM:1143-1210 (+monthly `CAD_PARTPAS_HIST`) | Credit % per Professional and origination type | archived only | origination† (child list) | F (by Professional) | later |
| Referring partner, client-side requester | SJ `INDICACAO_SOCIO` KDM:895, `SOLICITANTE` VARCHAR2(50) KDM:297 | Who referred; contact name at the Client | archived only | Custom Fields / Client Contact (ADR-0035) | F E | later |
| Sector (legal group) | SJ `SETOR` → RCR.SETOR KDM:403 | Practice group of the Matter | archived only | practiceGroup† | F E | later |
| Matter type, theme | SJ `ID_TIPOASSUNTO` KDM:812, `ID_TEMA` KDM:904 (`EXIGE_TEMA`) | Firm classifications | archived only | Custom Fields (choice lists) | F E | later |
| International, prospecting origin, region | SJ `OBRIGAREGIAO`, `ID_ORIGEM_PROSPECCAO`, `ID_ORIGEM_REGIAO` KDM:801-836 | As on the Client | archived only | as Client | F E | later |
| Cross-selling and product flags | SJ `INDICACAO`, `CROSSELING`, `CFINANCE`, `SFINANCE`, `REGULAT`, `FUNDOS`, `OUTROS` KDM:855-891 | Marketing classification | archived only | Custom Fields | F E | later |
| Billable / fee type (hourly, fixed, not billable) | LD `ID_TIPOCOBRANCA` I01:6686, `COBRAVEL` BO01; SJ `TPCOBHORA/TPCOBFIXO/TPCOBNCOBRAR` KDM:487-497 | How the Matter is billed | archived only | moved → Fee Type of the Billing Arrangement (ADR-0045) | F (via arrangement) | with Billing |
| Billing office | SJ `ORGNCODIG` KDM:330 | Office that bills | archived only | moved → Billing Arrangement | – | with Billing |
| Currency, languages, fee/service tables, discount, expenses/flat-fee billable, success fee, caps, fixed-fee terms, payer address, payment method, bank, report type, billing note, invoice narrative | LD I01:6666-6713, BO01; SJ KDM:207-641 | Billing terms | archived only | moved → Billing Arrangement, Matter Rate Terms (ADR-0039, ADR-0045) | – | with Billing |
| Billing grouping (parent/contract/main Matter, grouping flags) | LD `CONTRATO`, `ID_CONTRATO`, `TIPO_CONTRATO`; SJ `PASTAMAEFILHO*`, `CONTRATO`, `CASO_PRINCIPAL`, `AGRUPAR` KDM:306-466 | Billing several Matters together | archived only | moved → Billing Arrangement coverage (ADR-0045) | – | with Billing |
| Segment-template Matter, code segment | LD `ID_SEGMENTO`, `CODIGO_SEGMENTO` I01:6710-6712 | Template whose fields a Matter copies | archived only | dropped (mapping Q9) | – | – |
| Forecast dates, NBS, Siscoserv | SJ `previsao_*`, `ID_NBS`, `ID_PRESTACAO` KDM sql:103-106 | Forecasts; service classification | archived only | NBS → fiscal slice; forecasts Custom Fields | – | later |
| Provisional / definitive, origin, virtual, misc flags | LD `SITUACAO_CADASTRO`, `ORIGEM` I01:6680, :6699; SJ `PASCSITUACAOCADASTRO`, `VIRTUAL`, `LITISCONSORCIO*`, `SEMINARIO`… KDM | Back-office state and legacy flags | archived only | dropped | – | – |

No value-of-claim or judicial/administrative flag exists on `RCR.PASTA` or `CAD_CASO`: those belong to the **Dossier** (`JUR_ASSUNTO`), not the Matter.

## 3. Professional

| Field | Legacy source | Meaning | Platform | Proposed name | List | Priority |
|---|---|---|---|---|---|---|
| Initials, display name, OAB, login, notes | LD `SIGLA`, `APELIDO`, `OAB` I01:5920, :5939, :5945; SJ `COD_ADVG`/`SIGLA`, `APELIDO`, `OAB` PDM:42, :175-178, :96 | Identification | mapped | initials, displayName, barNumber, login | F S E C | done |
| Name, CPF | LD `CAD_PESSOA`; SJ `NOME`, `ADVCCPF` PDM:48, :143 | Person | mapped (CPF searchable by Tenant Admins only) | name, taxId | F S E C (CPF never exported) | done |
| Category, partner, hours per day | LD `ID_CATEGORIA`, `SOCIO`, `HORAS_DIA` I01:5923-5928; SJ `CATEGORIA`, `SOCIO`, `HORAS_DIA` PDM:117, :53, :266 | Per month (Professional Period, ADR-0033) | mapped | category, partner, dailyHours | F S E C | done |
| Reviewer | LD `REVISOR` I01:5925; SJ `REVISOR` PDM:170 | May review time / be responsible | mapped | reviewer | F E | done |
| Started on, left on | LD `DATA_ENTRADA`, `DATA_SAIDA` I01:5926-5927; SJ PDM:162, :104 | Active means no exit date | mapped | startedOn, leftOn, status | F S E C | done |
| **Office** | LD `ID_ESCRITORIO` I01:5921 (LD grid); SJ `ESCRITORIO` PDM:112, PF grid:44 | Home office (business-day calendar, cut-off holidays, reports) | **archived only** | office† (per Professional Period, ADR-0033) | **F S E C** | **pilot** |
| **Practice Group** | LD `ID_GRUPOJURIDICO` I01:5922 (LD grid); SJ `SETOR` PDM:107, PF grid:57 | Home practice group; LD12 stamps it on each time entry (RN-197) | **archived only** | practiceGroup† (per Professional Period) | **F S E C** | **pilot** |
| Technical | LD `TECNICO` I01:5937; SJ `TECNICO` PDM:272 | Cost-allocation class for management reports | archived only | technical (Management slice) | F E | later |
| Payroll number, hierarchy order | SJ `CHAPA` PDM:122, `ORD_HIERARQUICA` PDM:59 | HR | archived only | Custom Fields | F E | later |
| Time requires approval | SJ `REQAPROV` PDM:206 (default S) | Per-Professional approval switch | archived only | Time Approval slice decides (ADR-0042) | F | later |
| Variable pay %, commission, profit distribution, expense allocation, invoice split, withholding code, supplier, bank details, address | LD `PERC_REMUNERACAO_VARIAVEL`, `RECEBE_RATEIO_DESP` I01:5934-5935; SJ PDM:99-220 | Finance and HR | archived only | Finance/HR slices; contact data on the Person (ADR-0035) | – | later |
| Vacation balance columns | LD I01:5940-5947 | Vacation tracking | archived only | vacation slice | – | later |
| Colour, associate code, virtual, NIF | LD `COR`, `CODIGO_ASSOCIADO`, `VIRTUAL` I01:5938-5948; BO01:1477-1507 | UI/integration | archived only (VIRTUAL read by the Pre-load) | dropped | – | – |

## 4. What the pilot needs, in one slice

The **pilot** rows above are eight fields and four reference lists. **Decided by the product owner on 2026-11-30: this set is enough for the pilot**; the *later* rows wait for the slices named.

1. **Office** (new reference list, Tenant-managed: code, name, active; its business-day calendar joins Firm Holidays, PR #69): on the Matter and on the Professional Period.
2. **Practice Area** with sub-areas (reference list): on the Matter. LD12 already links Activity Types to areas (`CAD_AREA_ATIVIDADE`, RN-189), so it unlocks that rule too.
3. **Practice Group** (reference list): on the Professional Period.
4. **Client Group** (reference list): on the Client.
5. **Responsible Partner** on the Client (default for its new Matters) and on the Matter; **Requesting Professional**, **Originating Professional** and **Matter Reviewer** on the Matter.

**Where they live.** Office, Practice Area, Practice Group and Client Group live in **Legal** (registered before Time & Expense, so a Professional Period can reference an Office with a foreign key, ADR-0031). The Professionals on a Client or Matter reference the **Professional** record itself (product owner, 2026-11-30); ADR-0051 resolves the module order this needs (Legal's columns, with their foreign keys added by Time & Expense's migration).

**Pre-load.** All of them come from the Legacy Archive columns above, matched by legacy key. A Professional the Pre-load can't find (exit-dated, merged) becomes a Data Issue on the record, never a skipped row (ADR-0028).

**List defaults after the slice.** Clients: code, name, CNPJ/CPF, Responsible Partner, Client Group, stage, status. Matters: client, number/Matter Code, title, Responsible Partner, Office, Practice Area, status. Professionals: initials, name, category, office, practice group, status. Every pilot field filters with `in`/`notIn` (references) and shows the referenced name. Office, Practice Area, Practice Group and Client Group sort by their name (same module); the Professional fields don't sort until a read model exists (ADR-0051), like the Professional column of the Time entries list.

## 5. Rule: a listable field is declared in its list

**Proposed for CLAUDE.md (Working agreements):**

> Every new field on a listable entity (Client, Matter, Professional, Time Entry, and any entity with a list screen) is declared in that list's `ListFields` (filter and sort), in its CSV export and in the web list's advanced filter, **in the same PR**, unless the spec says why not (e.g. long text, a CPF, a field only a later slice reads). `ListCoverageTests` enforces it.

**Is it cheap today?** Almost. Adding one field to the Matters list touches four places:
1. `MatterService.Fields` (one line);
2. the list item projection `ToListItem` and `MatterListItem` (one property);
3. the export columns in `ExportAsync` (one tuple), declared separately from the fields;
4. `web/src/features/matters/matters-page.tsx` (`advanced: FilterField[]`, a column) and its `messages.ts` in pt-BR, en and es.

Nothing ties them together, so a field can reach the export but not the filter, or the screen but not the API, without any test failing. To make the rule cheap and checked:

- **Export from the field declaration.** `ListFields<T>` gains an `export` flag (default on) and a column name, and `ListExport` writes the declared fields, so step 3 disappears. Fields that must not export (a CPF without permission) say so in the declaration.
- **`GET /api/<list>/fields`** returns each field's name, kind and operators (it is already in `ListFields`). The web advanced filter reads it, so the web only adds labels (step 4 becomes messages only). TypeScript already refuses a label missing in one language.
- **`ListCoverageTests`** (one test class): for each list, every public scalar or reference property of the entity is either declared in its `ListFields` or named in an `Unlisted` set with a reason, and every declared field has a label in `web/src/components/list` messages. A new property without either fails the build, like `IntentionalDivergenceCatalogueTests` does for divergences.
- **Reference fields need a name to sort by.** `Reference(...)` is filter-only today. Office, Practice Area, Practice Group and Client Group need "sort by the name": add `Reference(name, id, label)` that sorts by the label's search key (same module, so the join stays inside Legal, ADR-0007). Professional references (ADR-0051) show names resolved per page through `IProfessionalDirectory` and stay filter-only.
- **Custom Fields** in filter and sort remain list-parity next step 6.

## 6. Glossary proposals

Added to `GLOSSARY.md` in this PR as proposals: Responsible Partner, Office, Practice Area, Practice Group, Client Group, Origination (and Matter Code, ADR-0049). Requesting Professional, Originating Professional, Matter Reviewer and Industry are field names, not new concepts, and stay here.

| Term | pt-BR | es | English UI | Definition | Avoid |
|---|---|---|---|---|---|
| **Responsible Partner** | Sócio responsável | Socio responsable | Responsible attorney | The Professional answerable for a Client or Matter and its billing; a partner, or a Professional flagged reviewer. A Client's is the default for its new Matters. | Billing partner (a role in Billing reports), owner, gestor, SOCIO_RESPONSAVEL |
| **Office** | Unidade do escritório | Oficina | Office | A location of the Tenant (a branch), with its own business days, where Matters are run and Professionals are based. | Escritório alone (it also means the firm), branch, filial, ORGNCODIG |
| **Practice Area** | Área jurídica | Área de práctica | Practice area | The area of law of a Matter (labour, tax, corporate), with optional sub-areas, that a Tenant defines. | Área (unqualified), department, Dossier Type (a Dossier's kind) |
| **Practice Group** | Grupo jurídico | Grupo de práctica | Practice group | The team of the firm a Professional belongs to in a month, used to classify time and reports. | Work Group (rights over others' time), setor, department, team |
| **Client Group** | Grupo econômico | Grupo económico | Client group | Clients that belong to the same corporate group, for reports and conflict checks. | Grupo de empresas, Work Group, holding |
| **Requesting Professional** | Solicitante | Solicitante | Requesting attorney | The Professional who asked for a Matter to be opened. | Requester at the Client (a Client Contact) |
| **Originating Professional** | Originador | Originador | Originating attorney | The Professional credited with bringing a Matter; the full split is the Matter's **Origination**. | Captador, finder |
| **Origination** | Originação | Originación | Origination | The credit shares, by origination type and dated, of the Professionals who brought a Client or Matter. | Participação (unqualified), PARTPAS |
| **Matter Reviewer** | Revisor | Revisor | Reviewer | The Professional who reviews a Matter's Time Entries before billing (Time Approval, ADR-0042). | Approver (unqualified) |
| **Industry** | Ramo de atividade | Sector | Industry | The business sector of a Client. | Segmento (LD12 also uses it for template Matters) |

Wording follows `docs/terminology.md` once it exists; "Responsible attorney", "Originating attorney" and "Practice area" are the terms of North American practice-management software.
