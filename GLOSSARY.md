# SISJURI Platform

The single platform that replaces SISJURI v11 (back-office) and LegalDesk (front-office) for law firms, sold as SaaS or installed on a customer's own infrastructure.

## Product and programme

**SISJURI**:
The commercial brand of the product sold to law firms, kept for the new platform.
_Avoid_: Using "SISJURI" alone to mean the legacy back-office

**SISJURI One**:
The new platform: back-office and front-office in one product, sold as SaaS or installed by the customer.
_Avoid_: New SISJURI, SISJURI 12, LegalDesk Next, "the rewrite"

**SISJURI v11**:
The legacy back-office (billing, finance, accounting, controllership) that the new platform replaces.
_Avoid_: Sisjuri (unqualified), BCS

**LegalDesk**:
The legacy front-office (legal matters, timesheet, pre-invoicing, budgeting and more) that the new platform replaces.
_Avoid_: LD, front

**Legacy Solution**:
**SISJURI v11** and **LegalDesk** together, as installed for a **Tenant** today.
_Avoid_: Old system, current version

**Pilot Customer**:
One of the first existing customers moved from the **Legacy Solution** to the new platform, used to prove the **Cutover**.
_Avoid_: Beta customer, early adopter

**Cutover**:
The one-time move of a single **Tenant** from the **Legacy Solution** to the new platform, after which the legacy installation is no longer used.
_Avoid_: Migration wave (a wave is a group of cutovers), go-live

**Wave**:
A planned group of **Cutovers** of **Tenants** with a similar hosting situation, such as TOTVS Cloud or on-premises.
_Avoid_: Release ring, phase, lote

**Readiness Scan**:
The automated analysis of a **Tenant**'s legacy database before its **Cutover**: modules and preferences used, customizations, data volume, data-quality problems, affecting **Intentional Divergences** and blockers.
_Avoid_: Assessment, diagnóstico, discovery

**Pre-load**:
The migration, weeks before a **Cutover**, of a **Tenant**'s closed history, which can no longer change.
_Avoid_: Initial load, carga histórica, seeding

**Delta**:
The open items and changed rows of a **Tenant** moved during the **Cutover** weekend itself.
_Avoid_: Incremental load, final sync

**Hypercare**:
The two weeks after a **Cutover** during which the **Tenant** gets dedicated support and close monitoring.
_Avoid_: Warranty, assisted operation, pós-implantação

**Domain Expert**:
The person who owns the meaning of the platform's business rules (billing, tax, legal practice) and approves every **Spec** before it is built.
_Avoid_: PO (unqualified), analyst, key user

**Spec**:
The written description of one feature's required behaviour, inferred from the **Legacy Solution** and approved by the **Domain Expert**, with its **Acceptance Examples**.
_Avoid_: Requirement doc, story (a story is a ticket, not a Spec)

**Acceptance Example**:
A concrete input and its expected result that the new platform must reproduce, often captured by running the **Legacy Solution** on real **Tenant** data.
_Avoid_: Test case (a test case is code; an example is the agreed fact it checks)

**Capability**:
A coherent piece of business behaviour that gets one **Spec**, for example currency conversion, multi-payer split or tax withholding.
_Avoid_: Feature (a **Feature** is what a **User** opens), module, epic

**Rule Catalogue**:
The inventory of every business rule found in the **Legacy Solution**, each traced to the code, reports and preferences where it lives.
_Avoid_: Rules list, regras de negócio (unqualified)

**Suspect**:
A legacy behaviour that may be a bug, raised with evidence and awaiting the **Domain Expert**'s decision to keep, fix or drop it.
_Avoid_: Bug (not yet confirmed), issue, finding

**Intentional Divergence**:
A **Domain Expert**-approved difference between the new platform's behaviour and the **Legacy Solution**'s, communicated to every affected **Tenant** before its **Cutover**.
_Avoid_: Fix, change, deviation

**Regulation Reference**:
The **Domain Expert**-maintained statement of the tax and legal rules the platform must follow, which overrides legacy behaviour when they disagree.
_Avoid_: Legislação (unqualified), tax table

**Parity Run**:
An automated comparison of the new platform's results against the **Legacy Solution**'s on the same inputs, which passes only when every difference is an **Intentional Divergence**.
_Avoid_: Regression test, parallel run (that is the live check during a **Cutover**)

## Assistance

**Feature**:
A screen or flow a **User** can open, and the unit that user documentation, tours and help are written for.
_Avoid_: Module (a module groups many Features), page, functionality

**Feature Guide**:
The user documentation, **Guided Tour**, field help and screenshots of one **Feature**, kept in pt-BR, en and es.
_Avoid_: Manual, help file, wiki page

**Guided Tour**:
A short, skippable walkthrough shown to a **User** the first time they open a **Feature**, and replayable on demand.
_Avoid_: Onboarding (that is the **Setup Checklist**), tutorial, walkthrough

**Help Assistant**:
The in-app AI assistant that answers a **User**'s questions with links to **Features** and their **Guided Tours**, and hands off to human support when it cannot.
_Avoid_: Chatbot, copilot, bot

**Setup Checklist**:
The list of steps a new **Tenant** completes to start operating, such as company data, NFS-e certificate, bank accounts, data import and inviting **Users**.
_Avoid_: Wizard, implantação, onboarding (unqualified)

## Operations

**Tenant Admin**:
The area of the app where a **Tenant**'s administrators manage its **Users**, **Tenant Settings**, **Custom Fields**, consents and subscription.
_Avoid_: Settings page, backoffice, admin panel (unqualified)

**Operations Console**:
The TOTVS-staff-only application that manages **Tenants**, plans, feature flags, **Release Rings**, health, **Cutovers** and support access across the whole platform.
_Avoid_: Admin, control panel, backoffice

**Release Ring**:
A group of **Tenants** that receives a change at the same stage of a rollout: internal, pilots, early adopters, then everyone.
_Avoid_: Wave (a wave groups **Cutovers**), canary group, beta

## Parties

**Tenant**:
A law firm that subscribes to the platform; the unit of data isolation and billing for TOTVS.
_Avoid_: Customer (except in commercial/contract language), license, escritório, client

**Client**:
A person or company that a **Tenant** represents and bills (Cliente).
_Avoid_: Customer

**User**:
A person who signs in to the platform on behalf of a **Tenant**, typically a lawyer or staff member.
_Avoid_: Account, login, profissional (a professional need not be a User)

**Tenant Setting**:
A typed option that changes how the platform behaves for one **Tenant**.
_Avoid_: Preferência, parameter, flag (a feature flag is a release tool, not a setting)

**Custom Field**:
An extra field a **Tenant** adds to a standard entity such as a **Client** or **Matter**.
_Avoid_: Campo customizado, user field, extension column

## Legal work

**Matter** (pt-BR: Caso):
A unit of work a **Tenant** performs for a **Client**, against which time, expenses and invoices are recorded.
_Avoid_: Pasta, case (in English UI text), job, project

**Lawsuit** (pt-BR: Processo):
A court proceeding that belongs to a **Matter**; a **Matter** may have none, one or several.
_Avoid_: Case, processo judicial (as a separate term), action

**Publication** (pt-BR: Publicação):
A court gazette notice about a **Lawsuit**, imported from a publication supplier, that may start a **Deadline**.
_Avoid_: Intimação (one kind of Publication), clipping, andamento

**Deadline** (pt-BR: Prazo):
A date by which the **Tenant** must act in a **Lawsuit** or **Matter**, usually created from a **Publication**.
_Avoid_: Due date (used for **Invoices**), task, compromisso (an agenda appointment is not a Deadline)

## Billing

**Pre-invoice** (pt-BR: Pré-fatura):
The set of billable time, expenses and fees of one or more **Matters** gathered for review and approval before an **Invoice** is issued; it also serves as the preview of that **Invoice**.
_Avoid_: Minuta, draft invoice, pro-forma

**Invoice** (pt-BR: Fatura):
The amount a **Tenant** bills a **Client**, issued from an approved **Pre-invoice**, which becomes a receivable.
_Avoid_: Bill, nota (a nota is the **Service Tax Invoice**)

**Service Tax Invoice** (pt-BR: NFS-e):
The municipal tax document issued for an **Invoice**, as Brazilian law requires.
_Avoid_: Nota fiscal (unqualified), invoice

## Currency

**Functional Currency**:
The currency a **Tenant** keeps its books and tax documents in; BRL for every Brazilian **Tenant**.
_Avoid_: Local currency, base currency

**Billing Currency**:
The currency in which a **Client** is charged on fee tables, rates, expenses and **Invoices**; may differ from the **Functional Currency**.
_Avoid_: Foreign currency, moeda do cliente

**Exchange Rate**:
The recorded rate, PTAX from the Central Bank of Brazil by default or one set by the **Tenant**, used to convert between a **Billing Currency** and the **Functional Currency** on a given date.
_Avoid_: Índice (in SISJURI v11 an índice also covers monetary-correction indexes), quotation
