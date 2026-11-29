# LEDES exporters: one writer per format from a neutral invoice, vendors as settings

The platform must produce every current LEDES Format: 1998B, 1998BI (V2/V5) and LEDES XML E-billing 2.0x, 2.1x and 2.2x (`docs/legacy/ledes-formats.md`). It must also stay open to many E-billing Vendors.

The vendor research shows two things:
- every vendor found accepts at least one standard format as published;
- the differences between vendors are a short list of settings, plus optional API submission.

## Decision

1. **A neutral e-billing invoice.**
   - Billing builds an `EbillingInvoice` from an issued Invoice and the effective E-billing Profile of each of its Matters (ADR-0037).
   - The Profile's invoice-level fields come from the Invoice's Billing Arrangement (ADR-0037, ADR-0045 §5), so all its Matters agree on them. Each Matter brings its client matter ID.
   - The PO number comes from the Payor whose invoice it is.
   - It holds:
     - firm, client, invoice and matter headers;
     - lines (fee, expense, invoice-level adjustment) with their copied codes, the Timekeeper Classification of the line's month, units, the undiscounted rate, adjustment, tax and total;
     - taxes and discounts.
   - Amounts are `decimal` in the Invoice's currency, **already final**. The writers never compute, allocate or round money. They only format it and check the format's own arithmetic, such as 1998B's `TOTAL = UNIT_COST × UNITS + ADJUSTMENT`.
   - How invoice-level discounts and rounding become line amounts is a billing rule, decided in the Billing Spec (Domain Expert question in `docs/specs/ebilling.md`).
2. **One writer per format** behind `ILedesWriter` (`Format`, `Validate(invoice, options) → problems`, `Write(invoices, options, stream)`):
   - `Ledes1998BWriter`;
   - `Ledes1998BIWriter` (V2 and V5: one layout; V5 allows 50-character invoice numbers and 10-decimal tax rates);
   - `LedesXmlWriter` for 2.0.4, 2.1.5 and 2.2.2. These are one element tree in which each version writes the elements it defines; the 2023 alignment makes each version a superset of the one below.
   - A new LOC revision is a new format value plus its differences, never a change to how an existing format writes.
   - LEDES 2000, which the LOC no longer supports, is written only if a Client needs it.
3. **Writers are pure and tested first.** They live in Billing with no database access, so they are built and unit-tested before Invoices exist:
   - synthetic golden files in `docs/specs/ebilling.md`;
   - the format's arithmetic;
   - field lengths;
   - XML schema validation.
   - LOC sample files and XSDs are not committed until their redistribution is cleared (`ledes-formats.md` §6).
4. **E-billing Vendors are product reference data, not code.** A vendor catalogue (shipped JSON, versioned with the product) gives each vendor:
   - accepted formats;
   - Timekeeper Classification style (2014 codes or former codes);
   - XML root element and namespace;
   - taxes in the file or not;
   - law-firm ID when none (`None`);
   - one or many invoices per file;
   - file encoding;
   - code length limits.
   - A Profile names a vendor and may override these settings. "Other / direct to Client" is a vendor with LOC defaults. A Tenant never writes code for a vendor (ADR-0009). A new vendor or a vendor's change is a catalogue entry in a product release.
5. **Text rules shared by the pipe formats.**
   - Narratives lose `|`, `[]` and line breaks: replaced by `/`, `()` and a space, with an export warning.
   - Characters the chosen encoding can't hold are transliterated (`ç` → `c`), with a warning.
   - Defaults follow the LOC samples: Windows-1252 with CRLF for 1998B, UTF-8 with BOM and CRLF for 1998BI, and UTF-8 for XML.
6. **Submission.**
   - The first slice produces a **file**: download, stored with the Invoice through `IFileStore`, and logged.
   - Upload to a vendor's API is a **Submission Adapter** per vendor (Legal Tracker's Billing API, the LEDES API v1). It is product code shared by all Tenants, built when a Tenant needs it. Credentials sit in the Tenant's secrets.
   - Anything else (a custom portal, an SFTP drop) uses an Automation with a webhook (ADR-0020) carrying the file.
7. **Validate before export.** Exporting runs the writer's and the vendor's checks and lists every problem with its line and code, for example:
   - `missing-task-code`;
   - `field-too-long` (`LAW_FIRM_MATTER_ID` > 20);
   - `classification-not-mapped`;
   - `total-mismatch`.
   - Errors block the file. Warnings (transliteration, truncation the vendor allows) are shown and logged.

## Considered options

- **Templates (Telerik Reporting or text templates) per format.** Rejected: LEDES is data with arithmetic and cross-field rules, and templates can't validate them or be unit-tested well.
- **A per-vendor writer.** Rejected: vendors take standard files. Per-vendor code would multiply the formats we maintain, and the settings above cover the differences found.
- **Writers that compute line amounts.** Rejected: the same Invoice would total differently per format, and billing arithmetic belongs to Billing in one place.
- **One file per Invoice only.** Rejected: every format and Legal Tracker (SpeedPost) accept several invoices per file. The vendor setting decides.

## Consequences

- Format writers and the vendor catalogue can ship before Billing has Invoices. The export screen and the neutral-invoice builder wait for Invoices.
- Each LOC revision is a small, reviewable change with its own golden file.
- An issued Invoice's file is reproducible: codes are copied (ADR-0037), the Classification comes from the Professional Period, and amounts come from the Invoice.
