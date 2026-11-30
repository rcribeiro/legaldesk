# LEDES exporters: one writer per format from a neutral invoice, vendors as settings

> **Note on §9 (product owner, 2026-11-30, decision 35):** with discounts per line, each line's share is pro rata at full precision and rounded to cents; the leftover cent goes to the largest line **after conversion to the invoice currency**, ties to the earliest line. An Intentional Divergence from SISJURI, which picks the largest line before conversion. SISJURI's e-billing also moves the per-invoice cap's carried balance onto the largest line with the wrong sign (confirmed from its code, `docs/legacy/billing-open-points-research.md` §f); the writer never does that. `docs/specs/ebilling.md` records it.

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

8. **Units and amounts of fee lines** (product owner, 2026-11-29):
   - **units** (LEDES `LINE_ITEM_NUMBER_OF_UNITS`, XML `units`) = the entry's minutes as Decimal Hours, by the platform's one rule (ADR-0044 §3: two decimals, halves away from zero, from whole minutes);
   - **unit cost** = the rate, undiscounted, as the client approved it;
   - **the line total is the platform's value**: the Invoice's minutes-based amount (ADR-0044 §3, "money is computed from minutes", unchanged);
   - **the adjustment is the derived value**: `LINE_ITEM_ADJUSTMENT_AMOUNT` (XML `item_disc_cred_amount`) = line total − units × rate, plus the line's discount share when discounts are written per line (§9). So `UNIT_COST × UNITS + ADJUSTMENT = TOTAL` holds exactly, at up to 4 decimals (Currency 10.4). Legal Tracker checks it without a stated tolerance (error 006).
   - **The file never bills more than the platform's value.** The difference only makes the file's arithmetic agree with the Invoice.
   - **Example at 400.00/h with a 10-minute increment:**
     - 10 min: units 0.17, 0.17 × 400.00 = 68.00, total 66.67, adjustment −1.33;
     - 20 min: units 0.33, 132.00, total 133.33, adjustment +1.33;
     - 30 min: units 0.50, 200.00, total 200.00, adjustment 0.00.
   - **The platform recommends a 6-minute Billing Increment** (0.1 h) to firms with e-billed Clients. With it, every entry is a whole number of tenths, units × rate equals the minutes-based value, and no rounding adjustments appear. Many client billing guidelines require tenths (Collaborati's 1998B notes: "your client's billing guidelines may require you bill fees in tenths of an hour"). The E-billing setup screen and its Feature Guide show this advice whenever the Tenant's increment is not 6 minutes (or another divisor of 6, such as 1, 2 or 3).
9. **Discounts: per line or once** (product owner, 2026-11-29; worked example in `docs/specs/ebilling.md`, "Discounts on e-billing lines"):
   - **Per line:** the line's discount share in `LINE_ITEM_ADJUSTMENT_AMOUNT` (XML: `fee_item_disc_cred` / `expense_item_disc_cred`). Valid in every format and accepted by every vendor found.
   - **Once:** one invoice-level adjustment line per kind, `IF` for fees and `IE` for expenses (XML: `matter_disc_cred`), with units 1 and a negative amount. Legal Tracker's guidance recommends it.
   - The **E-billing Vendor** catalogue entry gives the default, and **per line** is the default for "Other / direct to Client". The E-billing Profile can override it, on the Client or on the Billing Arrangement (ADR-0037 §2).
   - The allocation of a discount to lines is a billing rule (Domain Expert question 1). The writer writes what Billing allocated.

## Considered options

- **Templates (Telerik Reporting or text templates) per format.** Rejected: LEDES is data with arithmetic and cross-field rules, and templates can't validate them or be unit-tested well.
- **A per-vendor writer.** Rejected: vendors take standard files. Per-vendor code would multiply the formats we maintain, and the settings above cover the differences found.
- **Writers that compute line amounts.** Rejected: the same Invoice would total differently per format, and billing arithmetic belongs to Billing in one place.
- **One file per Invoice only.** Rejected: every format and Legal Tracker (SpeedPost) accept several invoices per file. The vendor setting decides.

## Consequences

- Format writers and the vendor catalogue can ship before Billing has Invoices. The export screen and the neutral-invoice builder wait for Invoices.
- Each LOC revision is a small, reviewable change with its own golden file.
- An issued Invoice's file is reproducible: codes are copied (ADR-0037), the Classification comes from the Professional Period, and amounts come from the Invoice.
