# Invoice documents: what a firm can customize (cover letter and invoice report)

Research for the product owner's question of 2026-12-05: *"Will the Tenant Admin and the Administrador de faturamento be able to customize their carta de cobrança and the relatório da fatura, as SISJURI does with Crystal Reports and LegalDesk 12 with Telerik?"* It feeds `docs/specs/invoices.md` §3.8 (PR #354: Invoice Print Model, Invoice Templates, embedded Telerik Web Report Designer). Read-only: legacy code, report definitions and DDL; no rows, no legacy login. Portuguese version: [invoice-documents-customization.pt-BR](2026-12-05-invoice-documents-customization.pt-BR.md).

Abbreviations for legacy evidence:

- `SJ` = SISJURI v11 (`/mnt/e/Projetos/sisjuriv11`); `UF` = `SJ/BCSFaturamento/Units/uFaturamento.pas`; `REL` = `SJ/Repositorio/Compartilhado/Units/uAuxiliarRelatorio.pas`; `FILA` = `SJ/BCSFaturamento/Frames/EmissaoFaturaFilaImpFA.dfm` (the print-queue options).
- `LD` = LegalDesk 12 (`/mnt/e/Projetos/_trunk/LegalDesk`); `CARTA`, `TS` = `definition.xml` inside `LD/Analise Gerencial/Oracle/Relatórios/Faturamento/Faturamento Carta de Cobrança.trdp` and `…/Faturamento TimeSheet.trdp` (a `.trdp` is a zip); `FAT` = `LD/WebAPI/Controllers/OData/BackOfficeFaturaViewsController.cs`; `RWD` = `LD/WebAPI/Controllers/ReportWebDesignerController.cs`; `REGRA`, `PAG` = `LD/Model/Models/BackOfficeRegraFaturamento.cs`, `BackOfficeRegraFaturamentoPagador.cs`.

## 1. Short answer

**Yes, and more safely than today.** Neither legacy system lets a Billing Admin customize the documents without a technician:

- **SISJURI**: the documents are Crystal Reports files next to the executable. A firm-specific layout is a copy of the `.rpt` with a numeric suffix, made by a technician in the desktop Crystal designer; the firm only picks the code per Matter (invoice report) and per Client (cover letter) and ticks a few boxes at print time.
- **LegalDesk 12**: an administrator (`ADMIN`) can edit the `.trdp` files in the embedded Telerik web designer, but the files run their own SQL, live in one shared folder, save straight over the file every Invoice uses, and speak only Portuguese or English. The Invoice flow uses one fixed letter for everybody.

The platform can give every firm **settings that need no designer** (logo, letterhead, sections, texts in three languages, language per Client or Payor, file naming), and keep the **designer** for full layout changes behind a permission, with draft and publish, legal fields that can't be removed and a template version pinned to each issued Invoice. Recommendation: **Option B** (§6): settings and the language model in M5; the designer as the next step, with Legal Desk services uploading custom layouts meanwhile.

## 2. What the legacy systems let a firm customize today

| Aspect | SISJURI v11 (Crystal Reports) | LegalDesk 12 (Telerik Reporting) |
| --- | --- | --- |
| Documents | Separate files: invoice report by kind (`FaturamentoTimeSheet`, `FaturamentoFixo`, `FaturamentoAdicional`, UF:1883-1901), cover letter (`FaturamentoCartaCobranca`), unified letter for split invoices (`FaturamentoCartaCobrancaRateio`, UF:2160-2163, `fnCartaCobUnificada` UF:4024), receipt, one boleto file per bank (`BCSFaturamento/Reports/Boleto*.rpt`) | Separate `.trdp`: cover letter (`Faturamento Carta de Cobrança`), time-sheet report (`Faturamento TimeSheet`), fixed-fee report (`Faturamento Fixo`), with sub-reports (expenses, summary by lawyer, COFINS declaration) |
| Who edits the layout | A technician, outside the product, in the Crystal desktop designer; files looked up next to the `.exe` or in `Relatorios\` (`fnVerificaPastas`, REL:233-240) | `ADMIN` users in the embedded web designer (RWD:29-31) over the folder in preference `DB_DIRETORIO_RELATORIOS` (RWD:37); saving overwrites the live file |
| Firm-specific layouts | A copy named `<report><code>.rpt`, used when the code is above 10 (report) or 1 (letter) (`fnSelecionaRelatorio`, REL:204-230) | Edit the shared file; nothing per firm or per Client in the Invoice flow |
| Choice per Client / Matter / Payor | Report code per Matter (`RCR.PASTA.COD_REL`, copied to `FATPASTA.TIPO_RELAT`); letter code per Client (`RCR.CLIENTE.COD_RELCARTACOB`) (`fnRetornaTipoRelat`, UF:2609-2680) | Fields exist (`ID_TIPOCARTACOB`, `ID_TIPORELATORIO` on the billing rule, REGRA:85-97; `ID_TIPORELATORIO` per Payor, PAG:117) but the Invoice flow always renders `Faturamento_Carta_Cobranca_Fatura` (FAT:35) |
| Language | Report language and letter language per Matter (`IDIOMA`, `IDIOMA_CARTA_COB`, `BCSCadastro/DMs/CasoDM.pas:33`) and per Client (`CLICIDIOMRELAT`); no file per language, the language reaches the report as data | Report and letter language per Client (`ID_IDIOMARELATORIO`, `ID_IDIOMACARTA`, `LD/Model/Models/Cliente.cs:157-170`), per billing rule (`ID_IDIOMA`, REGRA:77) and per Payor (PAG:125, :141). The templates know **only Portuguese and "anything else = English"**: `IIf(Fields.IDIOMA = "P", "Prezados Senhores,", "Gentlemen,")` (CARTA:187; 37 such expressions in the letter, 21 in TS). No Spanish. Lookups do have translations (`CAD_IDIOMA_CATEGORIA`, `_SERVICO`, `_DESPESA`, `_DESCRICAO_PARCELAS`) |
| Options without a designer | Print-time boxes (FILA:593-678): hide expenses, include the partner's name (signature), use the Matter's narrative (*Utilizar Redação*), show logo, add bank-deposit details to the letter, boleto "contra apresentação", receipt, boleto, proof copy (*conferência*); copies per Matter (`QTDVIACARTA`, `QTDVIARELAT`, defaults from preferences, UF:362-363) | Report parameters whose defaults an admin sets once per report (`SIS_RELAT_PARAMETROS.ValorPadrao`, `LD/Rule/Helpers/PCOHelper.cs:203-222`): letter: show logo (CARTA:952), signature (:964), PIS/COFINS/CSLL withholding grouping and minimum (:941), attach COFINS declaration (:240); report: use narrative, general summary, print expenses, time format hours/UT (TS:1018). Per billing rule: print expenses itemised (`IMPRIMIR_DESPESAS_DISCRIM`, REGRA:220), narrative (`REDACAO`, REGRA:274) |
| Sections the documents show | Not readable (compressed `.rpt`); parameters passed: office, invoice, user, issue date, print expenses, Client, narrative, draft flags, logo (UF:1915-1957); letter: partner, deposit details, contra apresentação (UF:2170-2230) | Letter: addressee (foreign address and "NIF" for non-Portuguese), opening sentence varying with fees/expenses and deposit/boleto, totals, ISS, IRRF, PIS, COFINS, CSLL with rates, IBS/CBS base, gross-up on taxable expenses, due date, bank details (`BANCO_*`, `CONTA_*`), payment instructions (CARTA:816), signature. Report: time detail per Matter, summary by lawyer (TS:644), expenses (TS:870), limit balance before/used/after (TS:704), non-billable activities marked |
| Data source | The `.rpt` reads the database with the user's login (UF:1904-1907) | The `.trdp` holds its own Oracle connection string and SQL (`SqlDataSource`, CARTA:5, TS:5); the generator swaps the connection at run time |
| Output and delivery | Printer, screen, PDF, Word, Excel, RTF, or *PDF Único* (letter + report + receipt + boleto in one file) (FILA output list; UF:1251-1260); file name `<report><invoice>-<office>.pdf` (UF:2040) | PDF stored in the document store (GED) when preference `ANEXO_AUTOMATICO_GED_FATURA` is on (FAT:85, `PCOHelper.cs:87`); *Enviar ao cliente*: the user picks GED documents, types subject and body, each document a separate attachment (FAT:116-153); per Payor "send by e-mail" and address (`ENVIA_FATURA_EMAIL`, `EMAIL_ENVIO`, PAG:69, :107) |

What firms actually rely on: a firm-specific letter and report (logo, letterhead, wording), language per Client, hiding or showing expenses and the narrative, the partner's signature, bank details, and a single PDF to send.

## 3. Language as a first-class dimension

### 3.1 Document language per Client or Payor

Both legacy systems have it, with **separate languages for the letter and the report** (SJ: `IDIOMA`, `IDIOMA_CARTA_COB` per Matter; LD: `ID_IDIOMARELATORIO`, `ID_IDIOMACARTA` per Client and Payor, see §2). The platform already carries both: `invoiceLanguage` and `coverLetterLanguage` on the Billing Arrangement, copied from the Client, with a per-Payor override and an effective value (`docs/specs/billing-arrangements.md` lines 18, 79, 94). Default: the Tenant's Primary Language. Languages: pt-BR, en, es. **Keep the two languages** (a Brazilian subsidiary may want the letter in Portuguese and the time detail in English for the parent's legal department).

### 3.2 Labels and text blocks in three languages, and the fallback

- **Labels** ("Honorários", "Vencimento", "Total a pagar") come from the platform's resources in all three languages, reviewed like the rest of the UI (`docs/terminology.md`). A Tenant may override any label per language ("Honorários" → "Honorários advocatícios").
- **Text blocks** (opening, closing, payment instructions, signature) are the Tenant's, one per language.
- **Lookup names** printed on the document (Activity Types, Categories, Fee Types, discount labels) are Localized Names (ADR-0056).
- **Fallback:** labels never fall back (the platform ships all three). A Localized Name falls back to the Primary Language, as ADR-0056 already says. A **text block** missing in the document's language does **not** silently print Portuguese in an English letter: publishing the document settings fails when a language used by an active Billing Arrangement or Payor has no text (`document-text-missing`, naming the block and language); if a Payor's language changes afterwards, issuing shows a warning and prints the Primary Language text, and the preview flags it.

### 3.3 Formatting

Dates and numbers follow the **document language**; amounts stay in the **Invoice currency** (the Print Model already gives rounded amounts and the currency, §3.8.2):

| | pt-BR | en | es |
| --- | --- | --- | --- |
| Date (default: long form, unambiguous) | 5 de dezembro de 2026 | December 5, 2026 | 5 de diciembre de 2026 |
| Date (short, a setting) | 05/12/2026 | 12/05/2026 (US) | 05/12/2026 |
| Amount in BRL | R$ 1.234,56 | BRL 1,234.56 | BRL 1.234,56 |
| Amount in USD | US$ 1.234,56 | USD 1,234.56 | USD 1.234,56 |
| Hours | 12,50 h | 12.50 h | 12,50 h |

Recommendations: the long date by default (12/05 reads as 12 May to a Brazilian and 5 December to an American); the ISO currency code whenever the symbol could be ambiguous ("$"); `en` follows US conventions (the brief's "North American legal software"), with a Tenant setting for day-month-year when a firm bills UK or EU clients. The template sets the report culture from `Meta.Language`; it never formats with the server's culture (LegalDesk 12 parses parameters with a fixed pt-BR culture, `LDTelerikReporting/trunk/CLAUDE.md`, "Tipos de parâmetro").

### 3.4 One template for all languages, or one per language?

| | One layout, labels from resources (recommended) | One file per language (spec PR #354 today, §3.8.3) |
| --- | --- | --- |
| Maintenance | One change for three languages | Every layout change made three times; files drift apart |
| Adding Spanish to a Tenant | Free (labels shipped) | Three more files per template |
| Layouts that must differ per language (longer words, A4 vs Letter, a US-style address block) | Handled by the layout growing with text; a per-language **override** file allowed at designer level for the rare case | Natural |
| Legacy precedent | LegalDesk 12 (one file, `IIf` per label, CARTA:187) and SISJURI (one file, language as data) | None |
| Bilingual (3.5) | Possible: the resolver returns "pt / en" | Needs a fourth file |

Recommendation: **one layout per part**, labels and text blocks bound from a `Labels` and `Texts` group of the Print Model already resolved in the document language (no `IIf` in templates); an optional per-language override file only at designer level. This changes §3.8.3's file-per-language rule and its `template-missing-file` publish check.

### 3.5 Bilingual documents (pt-BR + en side by side)

Common for foreign groups with a Brazilian entity, and useful when a Brazilian court may see the document: a document in a foreign language needs a sworn translation to be filed in court (CPC, Lei 13.105/2015, art. 192, sole paragraph). With labels from resources, a *bilingual* language option ("pt-BR / en": "Honorários / Fees") is cheap for labels; text blocks print both versions, which doubles their length. **Worth it, but later** (effort M): build the label resolver so that a language can be a pair, and ship the option when a pilot firm asks.

### 3.6 Brazilian legal fields stay in Portuguese

- **The NFS-e** is the fiscal document; it is issued by the municipal or national NFS-e system in its own Portuguese layout, never translated by the platform (M6).
- **Legacy:** LegalDesk 12 translates tax labels in English letters ("Withholding Income Tax", "COFINS Tax", "Service Tax") and prints "NIF:" instead of CNPJ/CPF for foreign addressees (CARTA, address and tax ID expressions); SISJURI is not readable in the `.rpt`.
- **Proposal:** in every language, Brazilian legal terms keep their Portuguese name with a gloss in the document language: "CNPJ", "NFS-e nº", "IRRF (withholding income tax)", "ISS (municipal service tax)", "CSLL". The issuer's identity block (legal name, CNPJ, municipal registration) prints as registered. The addressee's foreign tax ID keeps its own label ("Tax ID", "NIF", "RUT"). *To confirm with the Domain Expert:* which fields Brazilian law requires on the invoice or cover letter (as opposed to the NFS-e); candidates are the service description and amount when a *duplicata de serviço* is drawn (Lei 5.474/1968, art. 20) and the withholdings stated on the payment request (`docs/rules/brazilian-tax-legislation.md` §§1-2).

## 4. Menu of customizations

Effort: **S** up to 3 days, **M** up to 2 weeks, **L** more (agent-built, reviewed). "MVP" means M5 (first issued Invoices); "later" means after the first pilot's Cutover unless a pilot needs it.

### 4.1 Tier 1: settings, no designer (Billing Admin or Tenant Admin, `invoice-templates.manage`)

Stored as **Document settings** in the Tenant configuration (ADR-0019, ADR-0044: draft, publish, versions, rollback, three languages), per Invoice Template, read by the built-in layouts through the Print Model. A built-in layout plus these settings is what most firms need.

| # | Customization | Value to the firm | Effort | Rec. |
| --- | --- | --- | --- | --- |
| S1 | **Logo** (PNG/SVG, per Tenant, optional per billing office) | Their brand on every document; SJ and LD have a "show logo" switch (FILA:650, CARTA:952) | S | MVP |
| S2 | **Letterhead per billing office**: legal name, CNPJ, address, phone, site, from the Office (§7 O10), with a free footer line | Multi-office firms invoice from the right entity | M (Office fields) | MVP |
| S3 | **Accent colour** from a checked palette (contrast-checked), title font from 3 embedded fonts | Looks like the firm without breaking legibility | S (colour) / S (fonts) | Colour MVP, fonts later |
| S4 | **Time detail on or off** per template, and per arrangement override | Fixed-fee clients get no hours; others need them (SJ `FaturamentoFixo` vs `TimeSheet`) | S | MVP |
| S5 | **Grouping and order** of time lines: Matter then date (default), Professional, Activity Type | Clients ask "who worked how much" or "on what" | M | MVP: Matter/date and Professional; Activity later |
| S6 | **Columns**: hours, rate, value, Professional name or Category (billed-as), worked vs billed hours | Some firms never show rates; some clients require them (e-billing) | S | MVP |
| S7 | **Time format**: decimal hours, hh:mm, or units (UT) with the "1 UT = 6 min" note (TS FormatoTempo, TS:1018) | Parity with LD12; some clients read UT | S | MVP |
| S8 | **Summary by Professional** (hours, rate, value) and **by Category** | LD12's *Resumo por Advogado* (TS:644); clients' first question | M | MVP (Professional), Category later |
| S9 | **Expenses**: hidden, totals only, or itemised (SJ "não aparecer despesas", FILA:593; LD `IMPRIMIR_DESPESAS_DISCRIM`, REGRA:220) | Common client requirement | S once expenses are billed (M5b) | With M5b |
| S10 | **Show non-billable lines** marked "*" (TS: "atividades não cobráveis") | Transparency for clients who want to see written-off work | S | Later |
| S11 | **Cap/limit balance block** (balance before, used, next) (TS:704) | Clients with fee caps | M (needs the cap ledger in the model) | Later |
| S12 | **Previous balance / open invoices** statement on the letter | Collections | M (needs Receivables) | Later |
| S13 | **Withholdings block** (IRRF, CSLL…, rates, net to pay) | Mandatory where retention applies; LD12 letter has it | Comes with M6 | With M6 |
| S14 | **Payment instructions**: bank account from the arrangement or office, PIX key as text | The client knows how to pay; SJ "Adicionar depósito" (FILA:669) | S | MVP |
| S15 | **PIX QR code / boleto** | Faster payment | L (bank or PSP integration) | Later |
| S16 | **Text blocks with merge fields** in pt-BR/en/es: greeting, opening (variants for fees only / expenses only / both, as CARTA's opening sentence), closing, payment instructions, signature (partner chosen per arrangement or the responsible partner, SJ "Incluir nome sócio", FILA:596; LD `Assinatura`, CARTA:964) | The firm's own wording without a designer; replaces LD12's hard-coded sentences | M | MVP |
| S17 | **Narrative** (*Redação*) on or off (SJ FILA:615, LD REGRA:274) | Already in the model (`Texts`) | S | MVP |
| S18 | **Template and language per Client, arrangement or Payor** (already in §3.8.3 "Choice") | Different clients, different documents | S | MVP |
| S19 | **Letter and report: one PDF or separate files** (SJ *PDF Único*); order letter → invoice → time detail | Clients' AP systems accept one file; others want separate | S | MVP |
| S20 | **File name pattern** from tokens: `{prefix}{number}`, Client code, part, language, issue date | Clients' AP rules ("NF-1234_ACME.pdf") | S | MVP |
| S21 | **E-mail subject and body** per language with merge fields; which parts attach | Sending without typing (LD12 types them each time, FAT:116) | M | With the send step |
| S22 | **Paper size** A4 or US Letter per template | US clients print on Letter | S (built-in layouts must fit both) | Later |
| S23 | **Unified letter** for several Payors of one Pre-bill (SJ `FaturamentoCartaCobrancaRateio`) | Rare; split billing | M | No, unless the Domain Expert asks |
| S24 | Copies count (SJ `QTDVIA*`) | Paper-era | – | No |

### 4.2 Tier 2: designer (Tenant Admin, or Billing Admin with permission)

| # | Customization | Value | Effort | Rec. |
| --- | --- | --- | --- | --- |
| D1 | **Full layout edit** in the embedded Telerik Web Report Designer over the Print Model only, draft → publish → retired versions (spec §3.8.3, §3.8.6) | Firms with a distinctive layout (SJ and LD customers have them) | L | Next step after M5 (Option B) |
| D2 | **Upload a `.trdp`** made in the desktop designer by Legal Desk services, same checks | Covers D1's need for the first pilots without the web designer | S (on top of the checks) | MVP |
| D3 | **Per-language override file** for one part (§3.4) | Rare layouts that differ per language | S on top of D1 | With D1 |
| D4 | **Copy a built-in template** to start from | Nobody starts from a blank page | S | With D1 |

### 4.3 Guardrails

| # | Guardrail | Why | Effort | Rec. |
| --- | --- | --- | --- | --- |
| G1 | **Locked legal blocks**: issuer identity, Invoice number, issue and due dates, addressee and tax ID, totals, withholdings (when any), NFS-e reference; built-in layouts can't hide them, designer templates must bind them (publish check `template-required-field-missing`) | A customized document can never drop what the law or the client's AP needs | M | MVP (list confirmed by the Domain Expert) |
| G2 | **Preview** with the synthetic sample in every language, and with one of the Tenant's own recent Invoices (§7 O9 b) | See the result before publishing | S / M | Synthetic MVP; own Invoice MVP for settings, later for the designer |
| G3 | **Version pinned per issued Invoice**: the stored PDF is the reprint; *Gerar documento de novo* uses the **pinned** template and settings version by default, the current one only when chosen explicitly | Reprints match what the client received; today §3.8.4 regenerates with the current version | S | MVP (spec change) |
| G4 | **Who edits**: settings with `invoice-templates.manage` (Administrador de faturamento, Tenant Admin); designer and uploads with a separate `invoice-templates.design` (Tenant Admin by default) | A wording change shouldn't need layout rights; LD12 had only `ADMIN` (RWD:30) | S | MVP |
| G5 | **Data only from the Print Model**: no SQL, URLs or code in templates (spec §3.8.3) | LD12 packages carry their own database connection string and SQL (CARTA:5): credentials in a file and a way around tenancy | in spec | MVP |
| G6 | **Draft and publish, audit, rollback** for settings (configuration versions) and templates | LD12 saves over the live file (spec §7 O8) | in spec / free for settings | MVP |
| G7 | **Text-block completeness check** per language in use (§3.2) | No Portuguese paragraph in an English letter | S | MVP |

## 5. What changes in the spec (PR #354)

1. Add **Document settings** (Tier 1) to §3.8.3 as configuration per Invoice Template, and the Print Model groups they need: `Labels` and `Texts` resolved in the document language, `Settings` (sections, grouping, columns, time format), `Payment`.
2. Replace "one `.trdp` per part and language" by **one per part**, with an optional per-language override (§3.4).
3. Pin the template and settings version on regeneration (G3), split `invoice-templates.design` from `.manage` (G4), add the locked-field check (G1) and the text completeness check (G7).
4. Formatting by document language and the currency-code rule (§3.3), in the Print Model's documentation.

## 6. Packaged options

| | A. Settings only | **B. Settings now, designer next (recommended)** | C. Everything in M5 (PR #354 as written) |
| --- | --- | --- | --- |
| M5 | Built-in layouts; Tier 1 MVP items; language model §3; G1-G7 | Same as A, plus D2 uploads by Legal Desk services | A + B + the embedded web designer (D1, D3, D4) |
| Later | Custom layouts only by Legal Desk services, forever | Web designer (D1, D3, D4) as the step after M5, before the second pilot | Tier 1 "later" items |
| Firm autonomy | Wording, sections, language, brand; no layout | Same now; full layout later | Full from day one |
| Risk to M5 dates | Lowest | Low | High: the designer's session, storage, sandbox and CSP work is L and sits on the issuing path's critical milestone |
| Parity with LD12 | Below (LD12 admins can design) | Below for a few weeks, then above | Above |

**Recommendation: B.** Most of what firms change in SISJURI and LegalDesk 12 (logo, letterhead, wording, sections, language, signature, bank details, one PDF) becomes a setting any Billing Admin can change safely, in three languages, which neither legacy system offers. The few firms with a distinctive layout get it through D2 uploads at Cutover, and the web designer follows once issuing is stable, with the guardrails already in place.

## 7. Questions

- **Owner:** Option A, B or C; one layout with labels (recommended) or a file per language; bilingual documents later (recommended) or now; `en` dates US-style by default.
- **Domain Expert:** the locked legal fields (G1); whether firms still need the COFINS declaration annex (CARTA:240) after the 2027 retention change (`docs/rules/brazilian-tax-legislation.md` §2); whether a unified letter for several Payors (S23) is used.
