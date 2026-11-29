# LEDES formats, UTBMS code sets and e-billing vendors: verified reference

Verified on 2026-11-29 against the public specifications published by the LEDES Oversight Committee (LOC) at ledes.org and utbms.com, and against vendor help pages. Where a source could not be reached or says nothing, the text says **unverified**. This document corrects §4 of `ebilling-research.md`, which was written from memory.

The specification spreadsheets and sample files were read, not copied into this repository: they are © the LOC (and, for the original UTBMS code sets, © the American Bar Association), "All rights reserved". See §6 before shipping any of them.

## 1. The formats at a glance

| Format | Current revision | Kind | First line / root | Lines or segments | Tax | Currency | LOC status |
|---|---|---|---|---|---|---|---|
| LEDES 1998B | Rev 7-2014 (field list unchanged since 1998; 2014 only points classifications at the 2014 list) | ASCII, pipe-delimited, one row per line item | `LEDES1998B[]` | 24 fields | none | none (US dollars implied) | Current; "not intended" to change |
| LEDES 1998BI | **V5, Rev 1-2020** (earlier: Beta 2-2005, v1 3-2006, 9-2007, **V2 4-2008**, 7-2014) | ASCII, pipe-delimited | `LEDES98BI V2[]` in the LOC's own V5 sample (V5 kept the V2 marker) | 52 fields | per line rate, total and type; invoice tax total, reported tax total and tax currency | `INVOICE_CURRENCY` (ISO 4217) | Current; "not intended" to change; global needs go to XML |
| LEDES 2000 | — | XML (first XML format) | — | — | — | — | **"No longer supported by the LEDES Oversight Committee"**; no download. Collaborati and older CounselLink guides still list it |
| LEDES XML E-billing 2.0 | **2.0.4 Update 6-2023** (2.0 1-2006, 2.0.1 4-2008, 2.0.2 7-2014, 2.0.3 1-2020, 2.0.4 3-2023) | XML + XSD | `ledesxmlebilling2.0.4`, namespace `http://www.ledes.org/ledes204.xsd` | 172 data elements, 15 segments | itemised complex taxes | yes | Current |
| LEDES XML E-billing 2.1 | **2.1.5, 4-2026** (2.1 4-2008, 2.1.1 11-2009, 2.1.2 7-2014, 2.1.3 1-2020, 2.1.4 3-2023 and 6-2023) | XML + XSD | `ledesxmlebilling2.1` in vendor guides | 205 data elements, 16 segments | VAT-oriented, plus a Regulatory Statement segment | yes, plus timekeeper home-currency rates from 2.1.4 | Current |
| LEDES XML E-billing 2.2 | **2.2.2, 4-2026** (2.2 1-2020, 2.2.1 3-2023 and 6-2023) | XML + XSD (latest XSD published: 2.2.1) | `ledesxmlebilling2.2.1`, namespace `http://www.ledes.org/ledes221.xsd` (the 2.2.2 sample instead uses `<ledesxml xmlns="http://www.ledes.org/ledes22.xsd">`) | 216 data elements, 18 segments | 2.1 plus **tiered taxes** and **withholding tax** | yes, multi-currency | Current |

Related LOC standards that are **not invoice formats**:
- LEDES XML Budgeting;
- LEDES XML Timekeeper Attributes (timekeeper and rate submission);
- LEDES Error Codes;
- the England and Wales Electronic Bill of Costs;
- the **LEDES API v1 (2020)**, for firm-to-vendor submission and invoice status. The LOC lists a single vendor offering it ("BILR by LSG").

Sources:
- https://ledes.org/ledes-98b-format/
- https://ledes.org/ledes-98bi-format/
- https://ledes.org/ledes-2000-format/
- https://ledes.org/ledes-xml-ebilling-ver-2-0-format/
- https://ledes.org/ledes-xml-ebilling-ver-2-1-format/
- https://ledes.org/ledes-xml-ebilling-ver-2-2/
- https://ledes.org/proposed-standard-changes-to-ledes-xml-ebilling-formats/ (2.0.4 / 2.1.4 / 2.2.1 alignment)
- https://ledes.org/ledes-api-v1-2020/
- https://ledes.org/vendor-systems-that-support-the-ledes-api/

## 2. LEDES 1998B

Spec: `Ledes-1998B-Format-Rev-7-2014.xls`; sample: `Ledes98B-Sample-File-Rev-7-2014.txt` (both linked from https://ledes.org/ledes-98b-format/).

### 2.1 File layout

- Line 1 is `LEDES1998B[]`. Line 2 holds the 24 field names separated by `|`, ending in `[]`. Then comes one line per line item, each ending in `[]`.
- The LOC sample uses CRLF line endings and Windows-1252 text (an `’` byte 0x92 appears in a narrative). The spec says "ASCII".
- **No escaping is defined.** A `|` or `[]` inside a narrative would break the file.
- Several invoices may be in one file. Invoice-level fields repeat on every line, and "only the first … appearing for that INVOICE_NUMBER is valid".
- Dates are `YYYYMMDD`. Currency is "12.4" (invoice) or "10.4" (line), meaning up to 4 decimals. Units are "Numeric 10.4".

### 2.2 Fields (in file order)

| # | Field | Type | Required | Notes |
|---|---|---|---|---|
| 1 | INVOICE_DATE | Date 8 | yes | |
| 2 | INVOICE_NUMBER | Char 20 | yes | many invoices per file allowed |
| 3 | CLIENT_ID | Char 20 | yes | the **law firm's** client code |
| 4 | LAW_FIRM_MATTER_ID | Char 20 | yes | the law firm's matter code |
| 5 | INVOICE_TOTAL | Currency 12.4 | yes | sum of LINE_ITEM_TOTAL; receivers check within "a reasonable variance (e.g., 1%)" |
| 6 | BILLING_START_DATE | Date 8 | yes | |
| 7 | BILLING_END_DATE | Date 8 | yes | |
| 8 | INVOICE_DESCRIPTION | Char 15 KB | no | |
| 9 | LINE_ITEM_NUMBER | Char 20 | yes | unique per invoice, need not be consecutive; "usually, the time entry primary key" |
| 10 | EXP/FEE/INV_ADJ_TYPE | Char 2 | yes | `F` fee, `E` expense, `IF` invoice-level adjustment on fees, `IE` invoice-level adjustment on expenses |
| 11 | LINE_ITEM_NUMBER_OF_UNITS | Numeric 10.4 | yes, except IF/IE | hours for fees; 0 is an error |
| 12 | LINE_ITEM_ADJUSTMENT_AMOUNT | Currency 10.4 | no | positive = premium, negative = discount |
| 13 | LINE_ITEM_TOTAL | Currency 10.4 | yes | **must be (UNIT_COST × UNITS) + ADJUSTMENT** |
| 14 | LINE_ITEM_DATE | Date 8 | yes | |
| 15 | LINE_ITEM_TASK_CODE | Char 20 | for fee items | "Requirement for use is set by the receiving client" |
| 16 | LINE_ITEM_EXPENSE_CODE | Char 20 | for expense items | |
| 17 | LINE_ITEM_ACTIVITY_CODE | Char 20 | for fee items | "Activity Codes should not be used without Task Codes" |
| 18 | TIMEKEEPER_ID | Char 20 | for fee items | a unique key, such as initials or an employee number; "actual timekeeper names should be avoided" |
| 19 | LINE_ITEM_DESCRIPTION | Char 15 KB | for fee items | |
| 20 | LAW_FIRM_ID | Char 20 in 98B (Char 50 in 98BI) | yes | "the law firm's Federal Taxpayer ID must be used if the law firm has one" |
| 21 | LINE_ITEM_UNIT_COST | Currency 10.4 | yes, except IF/IE | the **undiscounted** rate |
| 22 | TIMEKEEPER_NAME | Char 30 | for fee items | "Last, First"; information only |
| 23 | TIMEKEEPER_CLASSIFICATION | Char 10 | for fee items | the 2014 LOC list (§5) |
| 24 | CLIENT_MATTER_ID | Char 20 | yes, unless the client assigns none | the **client's** matter key |

## 3. LEDES 1998BI (V2 and V5)

Spec: `LEDES98BI-V5-Format-Rev-1-2020.xlsx`. History of all versions: `All-LEDES-98BI-Versions-4-2023.xlsx`. Sample: `LEDES98BI-V5-Sample-File-1-2020.txt` (UTF-8 with BOM, CRLF).

- **Fields 1–24 are 1998B's**, with these differences:
  - LINE_ITEM_TOTAL = (UNIT_COST × UNITS) + ADJUSTMENT **+ LINE_ITEM_TAX_TOTAL**;
  - LAW_FIRM_ID is Char 50 and holds up to three IDs separated by `~`;
  - UNIT_COST is "before taxes".
- **Fields 25–52** were added in V2 (4-2008) and are unchanged in name and order in V5:

| # | Field | Type | Required |
|---|---|---|---|
| 25 | PO_NUMBER | Char 100 | no |
| 26 | CLIENT_TAX_ID | Char 20 | yes |
| 27 | MATTER_NAME | Char 255 | yes |
| 28 | INVOICE_TAX_TOTAL | Currency 12.4 | no (null = tax exempt) |
| 29 | INVOICE_NET_TOTAL | Currency 12.4 | yes (= INVOICE_TOTAL − INVOICE_TAX_TOTAL) |
| 30 | INVOICE_CURRENCY | Char 3 (ISO 4217) | yes |
| 31–32 | TIMEKEEPER_LAST_NAME, TIMEKEEPER_FIRST_NAME | Char 30 | if TIMEKEEPER_NAME is filled |
| 33 | ACCOUNT_TYPE | Char 1 | yes: `O` own account, `T` third party |
| 34–40 | LAW_FIRM_NAME, _ADDRESS_1, _ADDRESS_2, _CITY, _STATEorREGION, _POSTCODE, _COUNTRY | Char 60/60/60/40/40/20/3 | no |
| 41–47 | CLIENT_NAME, CLIENT_ADDRESS_1, …, CLIENT_COUNTRY | same | no (Legal Tracker requires them for EU VAT clients) |
| 48 | LINE_ITEM_TAX_RATE | Decimal (0 to 1, e.g. `0.061245`) | no |
| 49 | LINE_ITEM_TAX_TOTAL | Currency 10.4 | yes (= ((UNIT_COST × UNITS) + ADJUSTMENT) × RATE) |
| 50 | LINE_ITEM_TAX_TYPE | Char 20 (VAT, GST, PST, Other) | no; information only |
| 51 | INVOICE_REPORTED_TAX_TOTAL | Currency 12.4 | no; tax in the national currency as reported to the tax authority |
| 52 | INVOICE_TAX_CURRENCY | Char 3 | no |

- **V2 → V5 (1-2020) changed only two field definitions:**
  - INVOICE_NUMBER grew from Char 20 to **Char 50**;
  - LINE_ITEM_TAX_RATE precision grew from 0.4 to **0.10** decimals.
- So one writer serves both, with a profile option for the length check. The V5 sample still starts with `LEDES98BI V2[]`. Vendors say "98BI V2" for this whole family (Brightflag, Collaborati) or "1998BI (v5)" (Legal Tracker).
- **Older 98BI v1 (3-2006, 50 fields)** differs, for example in its classification codes (PT, AS, PL, SE, NP, SI…). No current vendor was found asking for it.

## 4. LEDES XML E-billing 2.0x / 2.1x / 2.2x

Spec 2.2.2: `LEDES_XML_E-Billing_2-2-2-Update-4-2026.xlsx`. XSDs: `LEDES204xsd.zip`, `LEDES221xsd.zip`. Sample: `XML-2.2.2-Sample-File.zip` (all linked from the pages in §1).

- **One shape, growing by version.** Each higher version adds elements to the one below. Since the 2023 alignment "developers can build to the largest version and strip out unused fields" (proposed-standard page).
- **Hierarchy (2.2.x):**
  - **@FIRM** (1..n), containing @CLIENT (1..n).
  - @CLIENT contains **@INVOICE** (1..n).
  - @INVOICE contains @TAX_TIER_SUMMARY → @TAX_TIER_DETAIL, @REGULATORY_STATEMENT, and **@MATTER** (1..n).
  - @MATTER contains @TAX_SUMMARY, @MATTER_DISC_CRED → @TAX_MATTER_DISC_CRED, @TKSUM, **@FEE** (→ @FEE_ITEM_DISC_CRED, @TAX_ITEM_FEE) and **@EXPENSE** (→ @EXP_ITEM_DISC_CRED, @TAX_ITEM_EXPENSE).
  - **@TAX** (0..n) sits at file level and is referenced by `tx_id`.
  - Every element carries a `file_item_nbr`, unique in the file.
  - Vendor-specific data goes in `extend_header/extend_data` (name/value).
- **Fee line** (`fee`): charge_date, tk_id, tk_level, work_location_*, charge_desc, task_code (string 10), task_activity (string 10), charge_type (`U` unit, `F` fixed), units ("decimal 2.2", e.g. `3.40`), rate, base_amount (= units × rate), item_disc_cred_amount, total_amount (= base_amount + item_disc_cred_amount), then discounts and taxes.
- **Expense line** adds expense_code and payee_name.
- **Matter level:**
  - discounts and credits (`matter_disc_cred`: type, category Fee/Exp, increase/decrease, **pre- or post-split**, percent or amount);
  - split percentages for shared billing (`matter_perc_shar_fees/exp`);
  - funds applied;
  - totals.
- **Invoice level:**
  - due date, currency and `inv_other_iso`;
  - **credit notes and rejected-invoice replacements** (2023);
  - exchange rate and date (2023);
  - tax point date;
  - bill-to, tax-invoice and payable-by parties;
  - `inv_total_net_due`.
- **Tax (`tax`):**
  - tx_id, tax_id_number, tax_type, tax_rate_percent, jurisdiction;
  - **tax_on_tax**;
  - **increase_decrease**;
  - **withholding_tax** (2.2; "Withholding Tax is always a negative number");
  - **tax_tiers** (2.2, e.g. Japan's withholding).
  - "Tiered Taxes cannot be included in split invoices or in invoices where there are multiple matters per invoice."
- **Math statement (2.2.2):**
  - Item discounts sit inside each line's total_amount.
  - Matter-level discounts are applied pre- or post-split, each taxable or not.
  - The invoice total is the sum of the non-taxable, taxable-increase and taxable-decrease groups, tiered taxes, withholding and funds applied.
  - 2.2.2 (4-2026) fixed a double deduction of client funds in 2.2.1.
- **Minutes.** The spec warns: "It is not unusual for non-US firms to record time in minutes. Translation of minutes into hourly units will cause rounding errors" (`fee.units`). This bites us: Time Entries are whole minutes (ADR-0034).
- **Root element.** The XSDs name the root after the exact revision (`ledesxmlebilling2.2.1`, `ledesxmlebilling2.0.4`), while Collaborati asks for `<ledesxmlebilling2.0>` / `<ledesxmlebilling2.1>` "that specifies the XSD file in the header". The root and namespace are therefore a per-vendor setting, not a constant.

## 5. Codes

### 5.1 UTBMS code sets (utbms.com)

| Body | Code sets listed on utbms.com |
|---|---|
| ABA (original, 1997 onward) | Activity; Bankruptcy; Counseling; Criminal Law; Expense; **Litigation**; Project; Real Estate; Workers' Compensation |
| LOC | eDiscovery; GRC; Patent (2009); IP Patent Prosecution (2023); **Revised Activity (2013)**; **Revised Expense (2013)**; Revised Project; Trademark (2009); Universal UTBMS Definitions |
| Joint ABA/LOC | Mergers & Acquisitions |
| Others | Canadian Litigation (CBA); DRI Revised Litigation; Jackson EW-UTBMS "J-Code-Set" (England and Wales); Yerra Global KM |

**ABA Litigation (1997)**: 5 phases and 29 tasks (`ABA-UTBMS-Litigation-Codes-1997.xlsx`). The task is the line's code; the phase is its parent.
- L100 Case Assessment, Development and Administration: L110 Fact Investigation/Development, L120 Analysis/Strategy, L130 Experts/Consultants, L140 Document/File Management, L150 Budgeting, L160 Settlement/Non-Binding ADR, L190 Other Case Assessment, Development and Administration.
- L200 Pre-Trial Pleadings and Motions: L210 Pleadings, L220 Preliminary Injunctions/Provisional Remedies, L230 Court Mandated Conferences, L240 Dispositive Motions, L250 Other Written Motions and Submissions, L260 Class Action Certification and Notice.
- L300 Discovery: L310 Written Discovery, L320 Document Production, L330 Depositions, L340 Expert Discovery, L350 Discovery Motions, L390 Other Discovery.
- L400 Trial Preparation and Trial: L410 Fact Witnesses, L420 Expert Witnesses, L430 Written Motions and Submissions, L440 Other Trial Preparation and Support, L450 Trial and Hearing Attendance, L460 Post-Trial Motions and Submissions, L470 Enforcement.
- L500 Appeal: L510 Appellate Motions and Submissions, L520 Appellate Briefs, L530 Oral Argument.

**LOC Revised Activity Codes (2013)** keep A101–A111 and add A112–A128 (`2013-LOC-Revised-UTBMS-Activity-Codes-w-mapping.pdf`):
- A101 Plan and prepare for; A102 Research; A103 Draft/Revise; A104 Review/Analyze;
- A105 Communicate (within legal team) (formerly "in firm"); A106 Communicate (with client); A107 Communicate (opponents/other outside counsel); A108 Communicate (other external);
- A109 Appear For/Attend; A110 Manage Data/Files/Documentation; A111 Other;
- A112 Billable Travel Time; A113 Communicate (witnesses); A114 Communicate (experts);
- A115 Medical Record and Medical Bill Management; A116 Training;
- A117–A128: special copying, then the eDiscovery activities (collection, culling, processing, review, QA, search, privilege log, production, exhibits, project management, closing).

**LOC Revised Expense Codes (2013, Rev 1)** use an **X** prefix:
- X101–X143 general;
- X200–X207 IP;
- X300–X309 eDiscovery;
- X400–X405 technical;
- **X900–X998 reserved for client or vendor customisation**;
- X999 Other.

The PDF maps each code to the original ABA **E101–E124** (for example X101 ← E101 Copying, X116 ← E111 Meals, X117 ← E112 Court Fees, X999 ← E124 Other). Both the E and X families are in use. Legal Tracker, for example, asks for "UTBMS expense codes".

**Consequences for the model:**
- codes are typed (phase, task, activity, expense);
- they are hierarchical only between task and phase;
- they may be up to 20 characters in 1998B/BI, but **10 in XML 2.x**;
- clients build subsets and custom codes (X900–X998);
- several code sets can be in force at once for different clients.

### 5.2 Timekeeper classification (correction)

The LOC "Revised Timekeeper Classifications" (ratified August 2014, current file `LEDES-Revised-Timekeeper-Classifications-Reference-Document-6-2023-Upd.xlsx`, https://ledes.org/loc-revised-timekeeper-classification-codes-august-2014/) **replaced the two-letter codes in every LEDES format**:
- 98B and 98BI Rev 7-2014 and XML `tk_level` all point to it;
- the LOC's own 1998B sample uses `PARTNR` and `ASSOC`.

The codes are six letters. Each row says whether it applies to clients, law firms (LF), eDiscovery vendors, temporary/contract providers or other legal providers. LF codes include:
- PARTNR Partner, ASSOC Associate, OFCOUN Of Counsel, STFATT Staff Attorney, SECNDE Secondee, TRANEE Associate Trainee;
- PARALG Paralegal, LGLAST Legal Assistant, LGLINT Legal Intern, CLKSEC Clerk or Secretary, LIBRRN Librarian, RSRCHR Research Specialist/Researcher;
- TEMPAT Contract Attorney, TEMPOS Contract Other Staff, LGPRMG Legal Project Manager, HLNLPF High-Level Non-Lawyer Professional, TRANSL Translator, NBOTHR Other;
- ADJSMT and FLTFEE, which mark adjustments and flat fees in 98B, 98BI and 2000 files only where the vendor asks.

The "Mapping to Former Codes" column gives the old values per format:

| 2014 code | 98B | 98BI | XML 2.0 / 2.1 |
|---|---|---|---|
| PARTNR | PT | PT | Partner |
| ASSOC | AS | AS | Associate |
| OFCOUN | OC | OC | Of Counsel |
| LGLAST | LA | not supported | Legal Assistant |
| PARALG | not supported | PL | Paralegal |
| LGLINT | not supported | SI | not supported |
| CLKSEC | OT | SE, NP | Secretary, Clerk |
| NBOTHR | OT | OT | Other (2.0) |

So "PT/AS/OC/LA/OT" (the old 1998B list) is **not** the current value set. The platform maps a Category to a 2014 code and lets an E-billing Vendor ask for the former code instead. `docs/terminology.md` still quotes the former codes, and this PR updates it.

## 6. Usage rights (open)

- ledes.org's Terms of Use say only "You may download materials displayed on this website". The LOC holds IP rights to "materials published herein", and the materials are "only designed to serve as a guide" (https://ledes.org/terms-of-use/). Every spreadsheet says "© … The LEDES Oversight Committee. All rights reserved worldwide."
- The ABA code sets say "This is the intellectual property of the American Bar Association. Reproduced by the LOC with the permission of the ABA."
- **Implementing** the file formats is the standards' whole purpose, and every billing product does it.
- **Redistributing** the code lists, XSDs or sample files inside our product or repository is not clearly granted. Until the product owner clears it (ask the LOC, loc@ledes.org), the platform:
  - imports code sets from a file the Tenant supplies, or from its own legacy data at the Pre-load;
  - commits no LOC or ABA content.
- Tests use synthetic codes and validate XML against XSDs downloaded at test time, or against our own hand-written structural checks.

## 7. E-billing vendors: what each needs beyond the standard

| Vendor (owner) | Formats it accepts (firm side) | Beyond the standard | Submission | Standard writers enough? |
|---|---|---|---|---|
| **Legal Tracker** (Thomson Reuters; ex-Serengeti) | 1998B, 1998BI, 1998BI (v5), XML 2.1, XML 2.2 | 1998B: several invoices per file only through **SpeedPost**; expense code required on E and IE lines; LAW_FIRM_ID = `None` when the firm has no federal ID; client and matter numbers must exist in Tracker first. 98BI: client name and address required for EU-VAT clients or "Billed To Entity" matters; a tax type requires a tax rate. Duplicate invoice numbers refused | Portal upload (single or SpeedPost bulk); **Billing API** (REST POST of a LEDES invoice as file key or text, with firmId, firmOfficeId, matterId and a Company-ID header) | Yes for the file. An API adapter is optional |
| **TyMetrix 360° and Passport** (Wolters Kluwer ELM Solutions) | **Unverified** (the public pages say only that converted PDF invoices are "submitted as a LEDES file") | Unverified | Portal; WK also converts PDF invoices to LEDES as a paid service | Probably (1998B / 98BI / XML 2.x). Confirm with the first Client that uses it |
| **CounselLink** (LexisNexis) | LexisNexis pages disagree: 1998B and 1998BI only (newer support article); older guides also list 2000 and XML 2.1 | Taxes are entered on the "Invoice Upload" screen, **not in the file**; Law Firm Matter ID must be set on the matter first; validation on upload | Portal upload | Yes: 1998B or 1998BI with taxes left out of the file (a vendor setting) |
| **Collaborati** (Mitratech; feeds TeamConnect, eCounsel, Lawtrac) | LEDES98B, LEDES98BIv2, LEDES 2000, XML 2.0, XML 2.1 (2.2 not mentioned) | XML file must start with the XML declaration (no leading comment) and use root `<ledesxmlebilling2.0>` / `<ledesxmlebilling2.1>` naming the XSD; attachments up to 20 MB; credit notes, accruals and shadow invoices by LEDES upload | Portal upload; Collaborati Spend Management | Yes, with the root-element setting |
| **Brightflag** | LEDES 1998B, LEDES 98BI V2 ("some clients accept only LEDES 98BI V2 due to tax or purchase order requirements"); PDF through AI extraction | PO number and tax for some clients | Portal upload | Yes |
| **Onit, SimpleLegal, Bottomline Legal Spend Management (Legal-X), Coupa, Apperio, LSG BILR** | Unverified | Unverified | Unverified; LSG's BILR is the one system the LOC lists as offering the LEDES API | Assume yes until a Client proves otherwise |
| **eBillingHub** (Thomson Reuters / Elite; firm-side hub) | Takes the firm's LEDES output and submits to many client portals (Legal Tracker, T360, CounselLink…) | — | Integration with time and billing systems | A partner, not a target format |

Sources:
- Legal Tracker:
  - https://www.thomsonreuters.com/en-us/help/legal-tracker/law-firm/file-specifications/ledes-file-formats/ledes-file-formats
  - https://www.thomsonreuters.com/en-us/help/legal-tracker/company/file-specifications/ledes-file-formats
  - https://www.thomsonreuters.com/en-us/help/legal-tracker/law-firm/invoices/posting-invoices
  - https://developerportal.thomsonreuters.com/billing-api/getting_started/schema---post
- CounselLink: https://support.lexisnexis.com/app/answers/answer_view/a_id/1084687
- Collaborati:
  - https://success.mitratech.com/Collaborati/User_Guides/Invoices/Upload_a_LEDES_File/04_Overview_of_Format_Requirements_for_Invoice_Uploads
  - https://success.mitratech.com/Collaborati/Frequently_Asked_Questions
  - https://success.mitratech.com/Collaborati/User_Guides/Invoices/Upload_a_LEDES_File/Supported_File_Types
- Brightflag: https://vendorhelp.brightflag.com/hc/en-us/articles/20538030386973
- Wolters Kluwer: https://wolterskluwer.com/en/solutions/enterprise-legal-management/intelligent-invoice-conversion
- eBillingHub: https://www.elite.com/products/ebillinghub

**Conclusion.**
- Every vendor found accepts at least one standard format unchanged. **The standard writers alone serve every vendor for file upload.**
- What differs between vendors is a small set of settings, not code:
  - which formats they accept;
  - the classification style (2014 or former codes);
  - the XML root element and namespace;
  - whether taxes go in the file;
  - the `None` law-firm ID;
  - one or many invoices per file;
  - the file encoding.
- Only **API submission** (Legal Tracker's Billing API, the LEDES API) needs per-vendor code, and it is optional.
