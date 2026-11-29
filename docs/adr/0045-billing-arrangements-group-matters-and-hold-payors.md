# Billing Arrangements: how a group of a Client's Matters is billed, and who pays

**Status:** Proposed (2026-11-29). Amends ADR-0024 (Payors on the Matter, "Next slices: billing settings per Client and Matter") and ADR-0035 §7 (Invoice Contacts per Matter Payor). Asks PR #48 (ADR-0037, e-billing) and PR #49 (ADR-0039, rate rules) for the changes listed under *Consequences*. The legacy research is `docs/legacy/billing-arrangements-research.md`; the behaviour and the implementation plan are in `docs/specs/billing-arrangements.md`.

The product owner pointed out a missing entity. LegalDesk 12 users know it as **Regra de Faturamento** (also "Contrato de Faturamento"): it takes out of the SISJURI v11 Caso what tells the system how billing works, who the Payors are and where the invoice goes, and applies it to many Matters at once.

What the research found:

- **Every legacy shape bills a group of Matters with one set of terms.** SISJURI v11 keeps the terms on the Caso and groups Casos by pointing at a "mother" Caso, whose conditions and payors are then used (`CONTRATO`, `PASTAMAEFILHO`; research §4.2-4.3). LegalDesk 12 copies that grouping into `CAD_CONTRATO` (§3), and its BackOffice edition turned it into a real entity, `CAD_REGRA_FATURAMENTO`, with Matters, payors, contacts, fixed fees and caps, from which its new Pre-bill engine emits one Pre-bill per rule (§2).
- **The Pre-bill and the Invoice follow the group, not the Matter.** One Invoice is split among the Payors of its group. So the Payors, their shares and the people who receive the invoice can't differ between two Matters billed on one Invoice.
- **Rates, success fees, the service table and the time/expense blocks stay on the Matter** in all three shapes (§7).

Today the platform has Payors on the Matter (ADR-0024, `MatterPayor`) and plans Invoice Contacts on the Matter's Payors (ADR-0035 §7). Billing has not started, so this is the moment to move them.

## Decision

### 1. The Billing Arrangement

- A **Billing Arrangement** (pt-BR *Regra de faturamento*, es *Acuerdo de facturación*, glossary) belongs to **one Client** and covers **one or more of that Client's Matters**. It says how they are billed and who pays.
- It lives in the **Billing** module (`billing_arrangement` and children), next to the Rate Tables of ADR-0039. It references Clients, Matters and Persons with cross-module foreign keys (ADR-0031); Billing registers after Legal and Time & Expense.
- It has a **code** (sequential per Tenant; migrated rows keep their legacy code, ADR-0016) and a **name** unique per Client.

### 2. A Matter is in exactly one Billing Arrangement

- Every Matter belongs to **exactly one** Billing Arrangement at any time. SISJURI v11 allows one (a scalar `CONTRATO`), and the LegalDesk 12 sync gives every Caso exactly one contract (S05:35089-35104).
- Hourly and fixed billing on the same Matters is one arrangement with a mixed **Fee Type** (SISJURI "Misto", LegalDesk 12 type 007), not two arrangements.
- **A new Matter gets its own arrangement** unless the User picks an existing one of the same Client. The new arrangement copies the Client's billing defaults and has the Client's Person as its only Payor at 100%, which is today's Matter default (ADR-0024). This mirrors SISJURI v11, where every Caso is billable on its own, and LegalDesk 12's provisional one-Matter contract (`AssuntoNovoCasoHelper.cs:578-598`).
- **Moving a Matter** to another arrangement of the same Client is an explicit action with a reason, recorded in both arrangements' history. Unbilled time and expenses go with the Matter. Whether a move is allowed while the Matter is on an open Pre-bill is Domain Expert question 2; until answered, it is refused.
- LegalDesk 12 BackOffice lets a Matter sit in several rules (research §2.3). The Readiness Scan counts such Matters; the Pre-load does not guess (§7).

### 3. What lives where

| Lives on | Settings |
|---|---|
| **Client** | Defaults that new arrangements copy: Billing Currency, invoice and cover-letter language, billing office, billing partner, payment method, bank account, default discount, non-billable Activity Types and expense types. The **E-billing Profile** (ADR-0037). |
| **Billing Arrangement** | Fee Type; Billing Currency; invoice and cover-letter language; billing office; billing partner; payment method and bank account; invoice template; what is billed (fees by type, expenses, flat-fee services) and **billing stopped** per kind with a reason; fees and expenses on separate invoices; default discount; overall cap and per-invoice cap (currency, amount, opening balance); fixed-fee terms and their instalments; non-billable Activity Types and expense types; the **main Matter**; latest day of the month for Pre-bills; whether instalments need approval; invoice narrative and internal notes; **Payors** with shares and **Invoice Contacts**; the e-billing settings that apply to a whole invoice (§5). |
| **Matter in the arrangement** | Optional discount for that Matter (LegalDesk 12 `CAD_REGRA_FATURAMENTO_CASO.PERC_DESC_PADRAO`), and its weight in a shared fixed fee (SISJURI `PESO_CONTRATO`), both subject to Domain Expert questions 6 and 7. |
| **Matter** | Matter Rate Terms and Rate Rules (ADR-0039), service table, success-fee conditions, time and expense blocks, its e-billing **client matter ID**, its own billing note. |

Values are copied from the Client when an arrangement is created, never inherited live: changing a Client default doesn't silently change how existing arrangements bill. A "propagate to open arrangements" action, with a preview, comes with the Client billing slice.

### 4. Payors and Invoice Contacts move to the arrangement

- **Payors** belong to the Billing Arrangement: each a Person, at a billing address of its own, with a share; the shares add up to exactly **100.00%**, and a Person appears once. This is ADR-0024's rule, moved; SISJURI's engine already uses the group mother's payors (OBJ:14702, 14754-14762).
- **Invoice Contacts** (ADR-0035 §7) hang off the arrangement's Payors, unchanged otherwise: a Person, the e-mail used and optionally a delivery address and phone, exactly one primary. LegalDesk 12 BackOffice puts the payor's contact and sending e-mail on the rule payor (`ID_CONTATO`, `EMAIL_ENVIO`, BO:5619, 5635); SISJURI's invoice copies (`RCR.COPIAFATURA`) become non-primary Invoice Contacts.
- Each Payor carries its **PO number** (LegalDesk 12 `PO_NUMBER` on the rule payor, BO:5638) and, with Billing, the IBS/CBS fields ADR-0024 announced (SISJURI keeps them per payor, `CAD_MULTIPAYER_PASTA`).
- The other per-payor overrides LegalDesk 12 BackOffice has (discount, gross-up, currency, languages, payment method, office, account, billing professional, ISS, draft required; BO:5586-5871) are **not** modelled until Domain Expert question 3 is answered. Their values are kept in the Legacy Archive.
- `MatterPayor` leaves the Matter. `Matter.MovePayors` (the Person merge) becomes the arrangement's merge handler (ADR-0035 §6).

### 5. E-billing settings that apply to a whole invoice come from the arrangement

An Invoice goes to one E-billing Vendor in one LEDES Format, so every Matter on it must agree on those. The effective E-billing Profile of a Matter is computed field by field from **the Matter, then its Billing Arrangement, then the Client**, but:

- **invoice-level fields** (enabled, LEDES Format, E-billing Vendor, Code Set, required code types, law-firm ID, client ID, tax IDs, account type) can be overridden on the **arrangement**, not on the Matter;
- the **Matter** override holds only line-level fields: the client matter ID (LEDES `CLIENT_MATTER_ID`);
- the **PO number** is the Payor's (§4), since each Payor receives its own invoice file.

### 6. Fee Types

- A **Fee Type** (pt-BR *Tipo de honorário*) is a Tenant Admin list entry with a name and a **billing method** from a closed set the platform defines and computes: at least *hourly*, *hourly with an overall cap*, *hourly with a per-invoice cap*, *fixed by instalments*, *fixed and hourly (mixed)*, *minimum value*, *no charge* (SISJURI `tipocob`, S05:35028-35087; LegalDesk 12 types 001-009, BO4:1777-1846).
- The method decides which arrangement fields are required, in code. Tenants rename and deactivate Fee Types; they don't define new methods (no per-customer billing code, ADR-0009; billing must be exact and auditable).
- The final list of methods and their rules is Domain Expert question 4, and each method gets a Spec before it bills (ADR-0014).

### 7. Lifecycle and history

- **Complete or incomplete, computed, never stored.** An arrangement is ready to bill when it has at least one Matter, Payors adding up to 100.00% and every field its Fee Type requires. The screen lists what is missing. This replaces LegalDesk 12's Provisional/Definitive, which it forgets to recompute (research §8.2).
- **Active or inactive** (with a reason); an inactive arrangement takes no new Matters and emits no Pre-bills.
- **Every change is recorded** with who, when and the values before and after, as the Client and Matter status history does. Each Pre-bill keeps a snapshot of the arrangement it was emitted from (LegalDesk 12 `FAT_PREFAT_REG_BKO`), so a later change never alters an issued Invoice.
- Billing-relevant changes while a Pre-bill is open follow Domain Expert question 2. Until answered they are **refused** with the list of open Pre-bills, which is SISJURI v11's safe behaviour (`uFuncoesRegrasFaturamento.pas:349-426`).
- Arrangements are never deleted once a Pre-bill references them; one without Pre-bills can be deleted.

### 8. Migration

- **SISJURI v11 Tenants:** one arrangement per group key `decode(pastamaefilho, -1, decode(contrato, -1, pasta, contrato), pastamaefilho)` (the LegalDesk 12 sync's rule, S05:35089-35104), with legacy key `ssjr.pasta:<cod_cliente>/<group key>`. Its settings come from the group's mother Caso; its Payors from the mother's `CAD_MULTIPAYER_PASTA` rows, or `COD_ENDERECO` at 100%; Invoice Contacts as ADR-0035 §8 says, plus `RCR.COPIAFATURA` rows as copies. A member whose own payors, currency or languages differ from the mother's gets a Data Issue (`arrangement-member-differs`) holding its values. A Caso of a group of one keeps its own settings.
- **LegalDesk 12 BackOffice Tenants:** one arrangement per `CAD_REGRA_FATURAMENTO`, its Matters, payors (with `ID_CONTATO` / `EMAIL_ENVIO` as Invoice Contacts), instalments and non-billable lists. A Matter in more than one rule is a **Problem** that blocks the Cutover until the Tenant chooses its arrangement (the Readiness Scan lists them). A Matter in no rule gets its own arrangement with Data Issue `arrangement-created`.
- Today's migrated Matter Payors (`docs/specs/migration-clients-matters.md`) become the Payors of the Matter's arrangement.
- `PASTABELADO`, `PASTADESPESA` and pre-bill auto-grouping (`AGRUPAR`) are Domain Expert question 5. Junção de Alocação is not a billing grouping and is not mapped here (research §5).
- Every column of `RCR.PASTA`'s billing fields, `CAD_REGRA_FATURAMENTO*` and `CAD_CONTRATO*` is archived (ADR-0029, ADR-0030).

## Considered options

- **Keep the terms on the Matter, group at Pre-bill time** (SISJURI `AGRUPAR`). Rejected: firms think of the group as one deal with the Client, the group's Payors must agree anyway, and every term would be maintained N times, as today in SISJURI.
- **A Matter in several arrangements, one per fee type** (LegalDesk 12 BackOffice schema). Rejected: the mixed Fee Type covers hourly plus fixed; two arrangements would split one Matter's time between two sets of Payors with no rule to choose. Domain Expert question 1 can reopen it with evidence.
- **Payors stay on the Matter, the arrangement only groups.** Rejected: one Invoice is split among one set of Payors; Matters with different Payors can't share it, so the platform would have to refuse most groupings or silently pick one.
- **Live inheritance of Client defaults** (LegalDesk 12 `[InheritConfig]`). Rejected: a change on the Client would change how every arrangement bills, with no record on the arrangement. Copy plus an explicit propagate action is auditable.
- **Fee Types with Tenant-configured required fields** (LegalDesk 12 `CAD_TIPOHONORARIOS_REGRA_FAT`). Rejected: the fields a method needs follow from how the platform computes it; making that configurable lets a Tenant save an arrangement the engine can't bill.
- **Name it "Contract".** Rejected: a contract is also a Dossier Type (corporate contracts) and, in North American usage, the engagement letter itself. "Billing Agreement" (the placeholder in PR #48) suggests a signed document. *Billing Arrangement* is the neutral term for "how this work is billed" (§ Glossary, `docs/terminology.md`).

## Consequences

- **Glossary:** new terms Billing Arrangement and Fee Type; Payor, Invoice Contact, Pre-bill updated to point at the arrangement.
- **Legal:** `MatterPayor` and the Matter form's Payors section move to Billing, with PostgreSQL and Oracle migrations that create one arrangement per existing Matter and move its Payors. Until that slice ships, Matter Payors stay as they are; ADR-0035 slice 6 (`matter_payor_contact`) is built on the arrangement's Payors instead.
- **Matter screen:** shows its Billing Arrangement (link, Fee Type, Payors summary) and a "move to another arrangement" action. **Client screen:** a "Billing Arrangements" tab.
- **ADR-0037 (PR #48):** the override chain becomes Matter → Billing Arrangement → Client, with invoice-level fields overridable only on the arrangement, and the PO number on the Payor (§5).
- **ADR-0039 (PR #49):** no change to scopes; Matter Rate Terms stay on the Matter. A Billing Arrangement scope for Rate Rules can be added later if a Tenant asks; the glossary keeps "billing arrangement" out of Matter Rate Terms. The per-invoice and overall **caps** of an arrangement are amount caps, distinct from the Matter's hourly **rate cap**.
- **Pre-bills** are emitted per Billing Arrangement (with its Matters), carry its snapshot and are split among its Payors.
- `docs/legacy/client-matter-mapping.md`: `CONTRATO`/`TIPO_CONTRATO`/`ID_CONTRATO` map to arrangement membership; `ValidaCasoEmJuncao` belongs to management reporting, not Billing.
