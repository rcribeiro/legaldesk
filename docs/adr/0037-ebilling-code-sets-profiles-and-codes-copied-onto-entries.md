# E-billing: Code Sets, E-billing Profiles (Client, Billing Arrangement, Matter), and codes copied onto entries

Corporate Clients, mostly multinationals, require their outside counsel to bill through an E-billing Vendor:
- in a LEDES Format;
- with each fee line classified by UTBMS-style task and activity codes, each expense by an expense code, and each Professional by a Timekeeper Classification.

The legacy systems disagree on how this is modelled (`docs/legacy/ebilling-research.md`), and neither writes a LEDES file:
- **LegalDesk 12:**
  - switches e-billing on per Client;
  - holds a "Document" of phases, tasks and activities;
  - stores foreign keys to those rows on time entries;
  - checks that the task belongs to the phase only in the browser.
- **SISJURI v11** adds expense codes, the Category → classification mapping and a law-firm ID per office.

The verified standards are in `docs/legacy/ledes-formats.md`.

The product owner decided:
- e-billing is enabled per Client and can be overridden per Matter;
  - ADR-0045 (Billing Arrangements, Proposed) refines this. An Invoice bills the Matters of one Billing Arrangement, and every new Matter gets an arrangement of its own unless the User joins it to an existing one. Overriding "per Matter" therefore means overriding on the Matter's arrangement for anything that applies to a whole invoice;
- once it is on, Timekeepers pick predefined codes;
- every current LEDES Format must be produced (ADR-0038).

## Decision

1. **Code Sets.**
   - A Code Set is a named list of **E-billing Codes**. Examples are "UTBMS Litigation + LOC Activity", or a Client's own subset.
   - Each Code has:
     - a **type**: phase, task, activity or expense;
     - a code of up to 10 characters (the LEDES XML limit; 1998B/BI allow 20);
     - a name;
     - an active flag;
     - for a task, its **parent phase**.
   - Code Sets are Tenant Admin lists in **Time & Expense** (`ebilling_code_set`, `ebilling_code`), like Categories. Codes are deactivated, never deleted. A Client subset is made by copying a set and deactivating codes, or by adding the client's own codes (such as X900–X998).
   - **The official UTBMS code sets ship with the product as seed data** (product owner, 2026-11-29). Each seed set records:
     - its source (body and URL, e.g. https://utbms.com/aba-litigation-codes/);
     - its version or date (e.g. "ABA UTBMS Litigation Codes 1997", "2013 LOC Revised Activity Codes", "2013 LOC Revised Expense Codes Rev 1");
     - its **copyright notice, verbatim** (e.g. "This is the intellectual property of the American Bar Association. Reproduced by the LOC with the permission of the ABA."; "©2013 LEDES Oversight Committee. All rights reserved."). The notice is shown wherever the set is listed or exported.
   - Seed sets are dated files in `src/Modules/TimeExpense/Data/Utbms/`, like the Localities CSVs (ADR-0032).
   - A Tenant **activates** a seed set, which copies it into the Tenant's Code Sets with its source, version and notice. The copy can then be subset or extended.
   - A new seed release is a new file and version. It never changes a Tenant's activated copy: the Tenant may activate the new version beside it.
   - The 2014 LOC Timekeeper Classification list ships the same way.
   - **Client-specific sets** are still imported from CSV, and the Pre-load brings each Tenant's legacy Documents.
2. **E-billing Profiles: Client, then Billing Arrangement, then Matter.**
   - A **Client** holds the base E-billing Profile (`ebilling_profile`). Its fields:
     - enabled;
     - the Code Set;
     - the required code types;
     - the LEDES Format;
     - the E-billing Vendor and its settings;
     - the law-firm ID;
     - the client ID the vendor knows (by default, the Client's code);
     - the client and law-firm tax IDs;
     - the account type.
   - A **Billing Arrangement** (ADR-0045) may override any of these fields. They apply to a whole invoice: an Invoice goes to one E-billing Vendor in one LEDES Format, so every Matter on it must agree on them (ADR-0045 §5). Each field is nullable and means "inherit from the Client".
   - A **Matter** holds only its **client matter ID** (LEDES `CLIENT_MATTER_ID`), the one line-level value. A Matter can't switch e-billing on or off, or change the format, vendor or Code Set, by itself. A Matter that needs different terms sits in its own Billing Arrangement, which is the default for a new Matter.
   - The **effective Profile** of a Matter is computed field by field: its Billing Arrangement's override first, then the Client's Profile; the client matter ID comes from the Matter. An arrangement may switch e-billing on for a Client that has it off, but then it must carry the Code Set and the Format.
   - The **PO number** belongs to the arrangement's **Payor** (ADR-0045 §4), since each Payor receives its own invoice file.
   - The **currency** is the Invoice's Billing Currency, which comes from the arrangement (ADR-0045 §3). The Profile holds no currency of its own.
   - **Where Profiles live:** in **Billing**, beside the Billing Arrangement. This covers the Client row, the arrangement override and the Matter's client matter ID, with cross-module foreign keys to `client`, `matter` and Time & Expense's `ebilling_code_set` (ADR-0031). Billing registers after Legal and Time & Expense.
   - Time & Expense asks for the effective Profile on save through `Billing.Contracts` (`IEbillingProfiles.EffectiveForMatter`).
   - **Until Billing Arrangements are built**, the chain is Client → Matter (client matter ID only). The arrangement override arrives with the Billing Arrangements slice, and no data needs moving, since nothing was stored per Matter except the client matter ID.
3. **Mappings.** These are Tenant Admin settings per Code Set, kept with their change history:
   - **Activity Type → activity code**, with an optional default phase and task. This is LegalDesk 12's `CAD_TPATV_ATVEBILLING` and SISJURI's `EBILL_TPATV_RELAC`. At most one mapping per Code Set and Activity Type.
   - **Expense type → expense code**, built with the Expenses slice.
   - **Category → Timekeeper Classification**, a code from the LOC 2014 list (`PARTNR`, `ASSOC`, …), held once per Tenant rather than per Code Set. It is read for the **Professional Period of the line's month** (ADR-0033).
   - Where a vendor wants the former two-letter codes (`PT`, `AS`, …), the exporter translates them (ADR-0038).
4. **Codes are copied onto entries, not linked.**
   - A Time Entry (and later an expense) stores the **text** of its codes:
     - `ebilling_code_set` (the set's key);
     - `ebilling_phase`, `ebilling_task`, `ebilling_activity` (`ebilling_expense` on expenses).
   - Invoice lines copy them again when issued. Renaming, deactivating or re-parenting a code therefore never changes recorded or invoiced data, and an issued Invoice's file can be rebuilt byte for byte.
5. **The server validates; the screen only helps.** On every create and edit of an entry whose Matter's effective Profile is enabled:
   - each code sent exists and is **active** in the Profile's Code Set, with the right type;
   - the task's parent is the phase sent. The phase may be omitted and is then taken from the task;
   - no activity is sent without a task (LEDES: "Activity Codes should not be used without Task Codes");
   - every **required** type is present.
   - Codes missing from the request are first filled from the Activity Type's mapping. The screen shows that suggestion before saving.
   - When the effective Profile is disabled, codes are not stored (cleared), as in LegalDesk 12 (RN-161).
   - Refusals use the 422 problem shape: `ebilling-code-required`, `ebilling-code-unknown`, `ebilling-task-not-in-phase`, `ebilling-activity-without-task`.
6. **No business logic in the database** (ADR-0003). Uniqueness and the phase→task foreign key inside a Code Set are integrity constraints. Validity against a Profile is application logic.

## Considered options

- **Link entries to Code rows** (LegalDesk 12). Rejected: an edit to a code set would silently change history and issued files, and a deleted or replaced set would break them.
- **Mappings in the versioned configuration document** (ADR-0019, `ConfigurationDocument`). Rejected for now:
  - mappings point at records (Activity Types, Categories, Codes) whose ids differ between a sandbox and production, so exported configuration would not promote cleanly;
  - they are reference data, not screen shape.
  - They stay "Tenant configuration" in the product sense: set by Tenant Admins, no code, with history. If promotion of e-billing setup becomes a need, keys by code (not id) make the move possible.
- **A Matter override of every field** (this ADR's first draft). Rejected with ADR-0045: two Matters on one Invoice could resolve to different formats, vendors or Code Sets, and LEDES has one invoice-level value for each.
- **A Profile per Payor.** Rejected: only the PO number differs per Payor, and the Payor holds it (ADR-0045 §4).
- **Profiles in Time & Expense** (this ADR's first draft). Rejected: the arrangement override needs a foreign key to Billing's `billing_arrangement`, and Billing registers after Time & Expense (ADR-0031 §3).
- **A separate E-billing module.** Rejected: one more module with a single consumer today. Exporters live in Billing (ADR-0038).
- **Fill codes from Document-level defaults on the server** (LegalDesk 12 `ValidaEbilling`). Rejected: the same phase, task and activity on every entry that lacks them makes plausible-looking but wrong bills. Only the Activity Type's explicit mapping fills codes.

## Consequences

- Time & Expense grows by the Code Set, Code and mapping tables, and time entries grow by five nullable columns. Billing gets the Profile, the arrangement override and the Matter's client matter ID. Both are migrated for PostgreSQL and Oracle.
- Time & Expense depends on `Billing.Contracts` for the effective Profile, a code dependency only.
- An invoice-level field can't differ between Matters billed together. Moving a Matter to another Billing Arrangement can change its effective Code Set. Its unbilled entries keep their codes and are flagged on the Pre-bill when they don't belong to the new set.
- An entry recorded before e-billing was switched on has no codes. The pre-bill lists it as "missing e-billing codes" (Billing slice). Editing it requires the codes.
- Changing a Profile's Code Set leaves existing entries with codes from the old set. They export as recorded, and an edit must pick codes from the new set.
- The Pre-load maps:
  - LegalDesk 12's `CAD_EBILLINGDOCUMENTO/FASE/TAREFA/ATIVIDADE` into Code Sets;
  - `CAD_EBILLINGEMPRESA` and `CAD_CLIENTE.UTILIZA_EBILLING` into Client Profiles;
  - `CAD_TPATV_ATVEBILLING` into mappings;
  - the time entries' foreign keys into copied code text.
  - A code that does not belong to its entry's Document becomes a Data Issue, not a skipped row (ADR-0028).
