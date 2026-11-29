# Contact points chosen per role, names that are never lost, and invoice contacts

> **Amended by ADR-0045 (2026-11-29):** Payors and their Invoice Contacts belong to a Billing Arrangement, not to a Matter; §7 otherwise applies unchanged to the arrangement's Payors. The product owner confirmed that the invoice and the NFS-e usually go to the same address, the Payor's contact address (the Payor's billing address after the Pre-load), so an Invoice Contact's delivery address is filled only when the invoice is mailed elsewhere.

Amends ADR-0024 (what a Person holds, Payor contacts), ADR-0028 §5 (what a merge keeps) and ADR-0031 §1 (records that are never deleted). The legacy research is `docs/legacy/person-roles-research.md`; the detailed behaviour and the implementation plan are in `docs/specs/person-contacts-and-names.md`.

A Person plays many roles for a Tenant. The same individual can be a Client, the Payor of someone else's Matters, a Vendor, a party to a lawsuit and, years earlier, a Professional of the firm who now works at a client company. Today the platform gives a Person one e-mail and one phone, and addresses without any contact detail. Three things go wrong with that:

- **Contacts don't follow the role.** The firm writes to the general counsel's corporate e-mail about the Client's Matters, sends invoices to the accounts-payable mailbox, and once wrote to the former Professional's personal e-mail. LegalDesk 12 approximates this by letting each Client, Payor and Vendor pick one of the Person's addresses, which carries its own phone, mobile, fax and e-mail (`CAD_PESSOAENDERECO`). The platform dropped those columns: they are only in the Legacy Archive.
- **Names get lost.** A lawsuit filed in 2015 names a woman by her maiden name; a lawsuit filed in 2022 names her by her married name. LegalDesk 12 has no "name in this lawsuit": the only way to keep both is the "Criar novo" button, which forks a second Person with the same CPF. Those forks arrive in the platform as `possible-duplicate` Persons (ADR-0028), and today the merge tool keeps one name and drops the other.
- **The person who receives the invoice is not always the Payor.** A company pays, but the invoice goes to someone at its accounting firm. LegalDesk 12 lets a Payor's contact address belong to another Person; the platform's `MatterPayor.AddressId` only allows an address of the Payor itself.

## Decision

### 1. Contact points belong to the Person; each role chooses which to use

- A Person owns its **Contact Points**: postal addresses (today's addresses), e-mail addresses, phone numbers and **Social Profiles**. Each kind is a list with exactly one main entry when there are any, and each entry can carry a short label ("Financeiro", "Pessoal").
- A **role chooses** which of its Person's contact points it uses, by reference, never by copy: a Client has a main address, a preferred e-mail and a preferred phone; a Professional a work e-mail and phone; later a Vendor, a Party or a Client Contact their own. When a role has made no choice, it uses the Person's main one of that kind.
- Because the choice is a reference, correcting an e-mail on the Person corrects it in every role that uses it, and two roles can still use different e-mails of the same Person.
- The single `email` and `phone` of a Person become its main e-mail and main phone contact points.
- **One table per kind** (`person_address`, `person_email`, `person_phone`, `person_social_profile`), as ADR-0031 §5 asks, rather than one polymorphic table.

### 2. Social Profiles, ready for integrations

- A Social Profile is a network (LinkedIn, Instagram, Facebook, X, YouTube, TikTok, website, other) and the profile's address or handle, stored as typed.
- It also holds an empty **external ID** that a future integration fills when it confirms the profile. Nothing in this ADR calls a social network.
- A phone number can be flagged as reachable on **WhatsApp**, for the same reason.

### 3. Contact points are never deleted

- Removing a contact point **archives** it: it disappears from the Person's screens and pickers, but stays in the database. Roles in other modules may reference it with a foreign key (ADR-0031), so it joins the list of records that are never deleted.
- A role that points at an archived contact point falls back to the Person's main one and shows a notice until a User picks another.

### 4. A Person holds its current name; a Party holds its name as filed

- The Person keeps only its **current** name, trade name and tax ID, as today. Editing them still changes them for every role (ADR-0024).
- A **Party** (a Person's role in a Dossier, delivered with the legal-work module) has its own **Name as Filed**: the name under which the Person appears in that lawsuit. It is filled with the Person's current name when the Party is added, and can be changed on the Party alone.
- **The Name as Filed doesn't follow later renames by itself.** A lawsuit keeps the name it was filed under.
- When a User renames a Person, the screen asks why:
  - **Correction** (a typo): the new name replaces the old one, and every Party whose Name as Filed was the old name gets the new one.
  - **Change of name** (marriage, divorce, a corporate rename): the old name becomes a **Former Name** of the Person, and the lawsuits keep their Names as Filed. The screen lists them, and the User may tick the ones to update.
- This replaces LegalDesk 12's "Replicar / Criar novo" choice. The platform never forks a Person to keep a second name.

### 5. Other Names: former names and aliases, visible and searchable

- A Person keeps a list of **Other Names**, each with a kind (**former name** or **also known as**), a date when known and where it came from (a rename, a merge, the migration or typed by a User).
- They show on the Person, and searching for a Person finds them by any of their Other Names, so the 2015 maiden name still finds her.
- An Other Name is not the *nome social* of Brazilian law. That is a separate question, out of scope here.

### 6. Merging never loses a name

ADR-0028 §5 still applies; the merge also does this:

- Every name and trade name of a merged Person that differs from the kept values becomes an **Other Name** of the kept Person, with kind "also known as" and source "merge". A User can later change it to "former name".
- **Parties keep their Name as Filed.** They move to the kept Person with the name they were filed under, so the fork's name survives on its lawsuits.
- **Contact points move unchanged,** with their ids, so every role's choice stays valid. Identical ones are marked on the merge screen, and the User can archive them afterwards.
- A merged Person's tax ID, when it differs from the kept one, stays in the merge record and its history. It is not an Other Name.
- **Every role is responsible for its own merge.** A module that adds a role of a Person (Vendor, Party, Judge, Correspondent, Client Contact, Invoice Contact, origination shares…) implements `IPersonsMergedHandler` in the same PR. It moves the role and its contact-point choices to the kept Person, and keeps any name the role stores. `tests/Architecture.Tests` fails when an entity with a foreign key to `person` belongs to a module without a handler.

### 7. Invoice contacts are Persons

Confirmed by the product owner on 2026-11-29: each Payor of a Matter has one or more Invoice Contacts, each a Person, reached at the e-mail and address chosen for that role.

**In plain words:** the Payor is who owes the money; the Invoice Contact is who receives the invoice. They are often the same, and sometimes not: a company pays, but its invoices go to Maria at its accounting firm. Maria is a Person in her own right, with her own e-mail and phone. If she changes jobs, the firm replaces her on the Payor; it doesn't edit the company.

- A Matter's Payor has **one or more Invoice Contacts**. Each is a Person, which may be the Payor itself or anyone else, together with the contact points used to reach them: the e-mail the invoice goes to, and optionally a postal address and a phone of that same Person.
- **Exactly one Invoice Contact is primary.** It is the addressee ("A/C") on the invoice; the others receive copies.
- **The Payor's billing address stays the Payor's own address.** It is the address the tax documents use, and by default the invoice and the NFS-e are both delivered there (ADR-0045 §4); an Invoice Contact's delivery address is set only when the invoice is mailed elsewhere. A new Matter's Payor starts with the Payor itself as its primary Invoice Contact, at its main e-mail.
- A Person that is only an Invoice Contact or a Client Contact doesn't need a CPF. The CPF/CNPJ stays required for Clients and Payors.

### 8. Migration

LegalDesk 12 has no per-lawsuit name, so a Party's Name as Filed is the name of the Person its `JUR_ENVOLVIDO` row points at. For a "Criar novo" fork, that is the fork's name, and a later merge keeps it.

The phone, mobile, fax and e-mail columns of `CAD_PESSOAENDERECO`, and `CAD_PESSOA.EMAIL`, `TELEFONE` and `REDE_SOCIAL`, become contact points:

- values that are the same after normalising are migrated once;
- each role's choice is rebuilt from the address it used. A Client's preferred e-mail and phone are the ones of its `ID_PESSOAENDERECO_PRINCIPAL`; an Invoice Contact's are those of the Payor's `ID_PESSOAEND_CONTATO`.

`CAD_CONTATO` becomes Client Contacts, in their own slice.

Payor contacts that point at another Person become Invoice Contacts. The SISJURI v11 sync's stand-in contact Persons (`CODIGO` `<client>/<address>C`, named after `RCR.ENDERECO.contato`) become:

- a primary Invoice Contact Person when they carry a name of their own;
- the Payor itself when they only repeat the Payor's name.

The details are in `docs/specs/migration-clients-matters.md`.

## Considered options

- **Contact details copied into each role** (SISJURI v11's model: name and address per role record). Rejected: a corrected e-mail has to be corrected in every copy, and the copies drift apart, which is what SISJURI's `REPLICARRAZAOPORCNPJ` triggers try to patch.
- **An address row that bundles phone and e-mail** (LegalDesk 12's `CAD_PESSOAENDERECO`). Rejected: a phone or e-mail without an address can't exist, and two roles can't share an address while using different e-mails.
- **A dated name history on the Person, with lawsuits reading "the name on the filing date".** Rejected: a filing date is not always known, and the name a court used is a fact of the lawsuit, not something to derive.
- **A Name as Filed that follows the Person until someone overrides it.** Rejected: the maiden-name lawsuit would silently show the married name after the rename, unless someone remembered to pin every old lawsuit first.
- **Keeping LegalDesk 12's fork (a second Person with the same CPF).** Rejected: it creates the duplicates ADR-0028 asks the customer to merge, and the fork's other contact details drift apart.
- **The invoice contact as free text on the Payor** (SISJURI's `contato`). Rejected: there would be nowhere to keep that person's e-mail and phone, and the same accountant serving five Clients would be typed five times.

## Consequences

- Legal gains three contact-point tables, an Other Names table and an Invoice Contacts table, each with PostgreSQL and Oracle migrations (ADR-0026). `person.email` and `person.phone` are migrated to contact points and dropped in a later slice. Until then, `PersonSummary.Email` returns the main e-mail.
- Addresses are archived instead of deleted, which changes `Person.UpdateAddresses` and the merge.
- Every role screen gets contact-point pickers, and the Person screen gets lists of e-mails, phones, Social Profiles and Other Names. Each Feature Guide is updated.
- The Parties slice must store the Name as Filed and offer the rename choice of §4. The Client Contacts, Vendor and every later role slice must ship their merge handler.
- Billing reads invoice recipients from the Invoice Contacts, not from the Person's e-mail.
