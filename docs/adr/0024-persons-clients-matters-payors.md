# Persons, Clients, Matters and Payors

> **Amended by ADR-0045 (2026-11-29):** Payors belong to the Billing Arrangement that bills a Client's Matters, not to the Matter; the billing settings of "Next slices" live on the Billing Arrangement.
>
> **Amended by ADR-0035:** a Person's contacts are Contact Points that each role chooses from, a Person keeps Other Names, and a Payor's invoices go to Invoice Contacts.

The golden module (Clients and Matters) uses this model. It keeps the legacy facts that the work depends on, documented in `docs/legacy/client-matter-mapping.md`, and drops what existed only to keep SISJURI v11 and LegalDesk 12 in sync.

- **Person** is one real individual, company or foreign entity per Tenant. It holds the identity: name, trade name, kind, CPF/CNPJ (validated; unique per Tenant when present, enforced by the application on create and on change; migrated duplicates are allowed and merged by the customer, ADR-0028), state and municipal registration, contacts and addresses.
  - Roles point to a Person: Client and Payor now; later contact, professional and party to a Dossier.
  - Editing a Person's identity changes it for every role, as in LegalDesk 12. The UI says so.
- **Client** is a role of a Person. One Person may be several Clients (the LegalDesk 12 branch model), each with its own code.
  - **Stage:** Lead, Prospect or Active.
  - **Status:** Open or Closed. Closing needs a reason, and a closed Client accepts no new Matters.
  - **Accepts new Matters:** a flag.
  - **Confidential:** a flag.
- **Matter** belongs to one Client and is the unit of work and billing. The Dossier (the legal record) is a separate entity that belongs to a Matter, delivered with the legal-work module.
  - **Number:** sequential per Client.
  - **Title:** unique per Client, ignoring case.
  - **Parent Matter:** optional.
  - **Status:** Open or Closed. Closing and reopening need a reason.
  - **Blocks:** time entries and expenses can be blocked independently of status, each with a reason. These replace SISJURI's single `situacao` code (A/AD/AT/E).
  - **Inactive:** hidden from pickers only; it changes nothing else.
- **Payors:** a Matter has one or more Payors. Each is a Person with a billing address and a share; the shares add up to exactly 100.00%. A new Matter starts with its Client's Person at 100%.
  - This is SISJURI v11's multi-payor model, which LegalDesk 12 never supported correctly (rule PercentualSomaPagador is broken).
  - The IBS/CBS fields per Payor (regime, RAD, recipient, export) arrive with Billing, each with its Regulation Reference (`docs/rules/brazilian-tax-legislation.md`).
- **Status history:** every status change of a Client or Matter is recorded with who, when and why (close, reopen, block, unblock, deactivate). This replaces the legacy `*_REABERTURA` and `USUARIO_*` columns.
- **Custom Fields:** a Client's and a Matter's Custom Field values are stored as `jsonb`, validated against the published configuration. On save, the server refuses visible required fields that are empty (`ILayoutRules.MissingRequired`, ADR-0019).
- **Codes and legacy keys (ADR-0016):**
  - New Client codes are sequential numbers per Tenant; Matter numbers are sequential per Client.
  - Migrated records keep their legacy codes (`CODIGO`, and `(cod_cliente, pasta)` for Matters) exactly.
  - Records still on temporary negative codes appear in the Readiness Scan for a decision.

## Not carried over

| Legacy | Why it goes |
|---|---|
| Provisional/Definitive record status | It existed only for the hand-off from LegalDesk 12 to SISJURI v11. With one product, a record is valid or it isn't. |
| `LOJA` in the Client key | Branches are separate Clients of the same Person, each with its own code. |
| Payor-only Clients | Payors are Persons, so no fake Client is needed. |
| Three languages per Matter | The report language stays (with Billing). The entry language becomes a Custom Field if a Tenant needs it. |
| `ID_LICENCA`, sync flags, `ORIGEM_ALTERACAO` | Tenant isolation is the schema (ADR-0002), and there is no sync. |

## Next slices

- **Professionals:** responsible partner, requester, reviewer, originator and origination shares need the Professional entity, which comes with time entries.
- **Billing settings per Client and Matter:** currency, fee and service tables, discount, gross-up, due-date rules, success fee and bank account belong to Billing. They follow the Rule Catalogue.
