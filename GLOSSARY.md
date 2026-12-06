# LegalDesk Platform

The single platform that replaces SISJURI v11 (back-office) and LegalDesk 12 (front-office) for law firms, sold as SaaS or installed on a customer's own infrastructure.

## Product and programme

**LegalDesk**:
The new platform: today's front-office extended with the back-office, in one product sold as SaaS or installed by the customer. Its first generation, starting with the MVP, is marketed as **LegalDesk 2027**.
_Avoid_: SISJURI, SISJURI One, LegalDesk Next, LegalDesk 13, "the rewrite"; and never "LegalDesk" alone for today's front-office (that is **LegalDesk 12**)

**SISJURI v11**:
The legacy back-office (billing, finance, accounting, controllership) that the new platform replaces.
_Avoid_: Sisjuri (unqualified), BCS, SISJURI (TOTVS's brand for the legacy solution, not used for the new platform)

**LegalDesk 12**:
Today's front-office (version line 12.1.x: legal matters, timesheet, pre-invoicing, budgeting and more), which the new **LegalDesk** replaces.
_Avoid_: LegalDesk (unqualified), LD, front

**Development Partner**:
Legal Desk, the software company that builds the new **LegalDesk** and supplies its engineers, designer and **Domain Expert**.
_Avoid_: LegalDesk (that is a product, not the company), juriTIs, vendor, fábrica

**Legacy Solution**:
**SISJURI v11** and **LegalDesk 12** together, as installed for a **Tenant** today.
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

**Data Issue** (pt-BR: Pendência de cadastro; es: Pendiente de registro):
A flag on a record that was migrated with imperfect legacy data, such as an invalid CPF, a possible duplicate **Person** or an inferred date. The **Tenant** owns it and resolves it by fixing the record or accepting it with a reason (ADR-0028).
_Avoid_: Migration error (the row was migrated), warning, problem (a problem blocks the **Cutover**)

**Legacy Archive** (pt-BR: Arquivo do sistema anterior; es: Archivo del sistema anterior):
A read-only copy of every row and every column of the **Legacy Solution** tables the new platform takes over (its entities, their child tables and their SISJURI v11 counterparts, never logs or other products' tables), kept in the **Tenant** so no column is lost at the **Cutover**, even before it is mapped (ADR-0029, ADR-0030).
_Avoid_: Backup, dump, staging tables

**Migration Report** (pt-BR: Relatório de Migração; es: Informe de Migración):
What a **Tenant** receives and signs at its **Cutover**: the reconciliation proving every legacy row was accounted for, its **Data Issues** by type, and the **Intentional Divergences** that affect it (ADR-0028).
_Avoid_: Readiness Scan (that comes before the Cutover), migration log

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

**User Preference**:
A choice a **User** makes about their own screens, such as which **Guided Tours** they have seen or whether the menu is collapsed, kept on the server so it follows them across browsers. Never business data.
_Avoid_: Setting (that is **Tenant** configuration), profile (that is a **Profile**)

**Help Assistant**:
The in-app AI assistant that answers a **User**'s questions with links to **Features** and their **Guided Tours**, and hands off to human support when it cannot. At level 1 it answers only from **Feature Guides** and the **Help Reference**, never from Tenant data or developer documents (ADR-0046).
_Avoid_: Chatbot, copilot, bot

**Help Reference**:
The user documentation that belongs to no single **Feature**, in pt-BR, en and es: the glossary in user words and **Rule Notes**. Shipped with each release and checked by CI like a **Feature Guide** (ADR-0046).
_Avoid_: Knowledge base, FAQ, Regulation Reference (that is the **Domain Expert**'s developer source)

**Rule Note**:
A short **Help Reference** topic explaining, in user words, a legal or tax rule the platform applies, citing the law and stating the date its rules are as of. The **Domain Expert** approves it.
_Avoid_: Legislation page, tax table, legal advice

**Setup Checklist**:
The list of steps a new **Tenant** completes to start operating, such as company data, NFS-e certificate, bank accounts, data import and inviting **Users**.
_Avoid_: Wizard, implantação, onboarding (unqualified)

## Operations

**Tenant Admin**:
The area of the app where a **Tenant**'s administrators manage its **Users**, **Tenant Settings**, **Custom Fields**, consents and subscription.
_Avoid_: Settings page, backoffice, admin panel (unqualified)

**Profile** (pt-BR: Perfil; es: Perfil; English UI: Role):
A named set of **Permissions** that a **Tenant**'s administrators give to **Users**, such as Advogado, Faturista or Somente consulta. A User may hold several and acts with one at a time, the **Active Profile**. Every Tenant starts with built-in Profiles it may change, except the Administrator, which can do everything (ADR-0036; LegalDesk 12 `SIS_PERFIL`).
_Avoid_: Role (in code and docs: a role is what a **Person** is to the Tenant; "Role" is only the English UI label), group, user type, Keycloak role (that only signs Users in)

**Active Profile** (pt-BR: Perfil ativo; es: Perfil activo):
The one **Profile** a **User** acts with right now, chosen in the profile switcher at the top right; only its **Permissions** count (ADR-0036).
_Avoid_: Current role, selected role, session profile

**Permission** (pt-BR: Permissão; es: Permiso):
One thing a **Profile** allows, such as changing **Matters**, recording time for other **Professionals** or an exemption from a timesheet rule ("record time in a closed Matter"). The platform checks Permissions, never Profile names (ADR-0036).
_Avoid_: Right, privilege, access (unqualified), rule switch (LegalDesk 12 `SIS_PERFIL_RULE`)

**Built-in Profile** (pt-BR: Perfil padrão; es: Perfil predefinido):
A **Profile** every **Tenant** starts with and may rename, change or delete (except the Administrator): Administrador; Sócio revisor; **Gerente jurídico** (en: Practice group leader; es: Gerente jurídico), who quality-reviews everyone's time without billing data; **Coordenador** (en: Supervising attorney; es: Coordinador), who leads a team and approves and corrects its time; Advogado, Paralegal, Estagiário and Secretariado, who record time and don't approve it; Faturista; Administrador de faturamento; Administrador financeiro; Somente consulta Their names are **Tenant** data in pt-BR (ADR-0036 §5, §10, §11).
_Avoid_: Supervisor (as a separate Profile: firms rename Coordenador), Gerente (unqualified: it reads as a finance role), role

**Workflow Template** (pt-BR: Modelo de operação; es: Modelo de operación; English UI: Workflow template):
A starting set of **Permission** grants for the **Built-in Profiles** and of template-eligible **Tenant Settings**, chosen by a **Tenant**'s administrators when the Tenant is set up and applied again or switched at any time, such as *Faturamento centralizado* (billing staff generate Pre-bills and issue Invoices, partners review) or *Escritório enxuto* (lawyers and partners do it all). Applying one shows every change first and never undoes a change the Tenant made by hand unless the administrator selects it. It is configuration only: no code depends on which one a Tenant chose (ADR-0059).
_Avoid_: Workflow (alone: that is an **Automation**), Modelo de fluxo de trabalho (LegalDesk 12's task automation, an **Automation**), preset, profile template, firm type

**Notification** (pt-BR: Notificação; es: Notificación):
A short message to one **User** that something they asked for finished or needs them (an **Export** is ready, a **Pre-bill Batch** ended), shown in the bell at the top of the screen and, if the User chose it, sent by e-mail. It says only what happened and links to a page of the app, never to a file or to record data. Each User chooses per kind of event how to receive it (ADR-0047 §10).
_Avoid_: Alert (in UI: an alert is a message on the screen), message, aviso (unqualified)

**Export** (pt-BR: Exportação; es: Exportación):
One list (Clients, Matters, Time Entries and so on) written to a file by a **User**, with the filters and order they had on screen and the same **Permissions** and masking as the screen. Up to 10,000 rows it is ready at once; a larger one is prepared in the background and the User is notified. Every Export is recorded (who, which list and filters, when, how many rows) and its file is kept for a few days (ADR-0048).
_Avoid_: Export job (in UI), download (that is fetching the file), extract, dump, report (a report is a Telerik Reporting document)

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

**Person** (pt-BR: Pessoa):
One real individual, company or foreign entity known to a **Tenant**, holding its identity (current name, CPF/CNPJ, registrations), its **Other Names** and its **Contact Points**. **Clients**, **Payors**, **Professionals**, **Invoice Contacts**, **Client Contacts** and **Parties** are roles of a Person; each role chooses which Contact Points it uses (ADR-0024, ADR-0035).
_Avoid_: Party (that is a role in a **Dossier**), contact (also a role), entity, CAD_PESSOA

**Municipality** (pt-BR: Município; es: Municipio):
A Brazilian municipality as IBGE identifies it, by its 7-digit IBGE code, used by every Brazilian address and by invoices and taxes. Reference data, never deleted (ADR-0032).
_Avoid_: City (free text, used only for foreign addresses), cidade

**Payor** (pt-BR: Pagador):
A **Person** who pays a share of the **Invoices** of a **Billing Arrangement**, at a billing address of its own; an arrangement's Payors' shares add up to 100%. Its invoices go to its **Invoice Contacts** (ADR-0024, ADR-0035, ADR-0045).
_Avoid_: Payer (in UI text; North American legal billing says payor), cliente pagador, somente pagador

**Contact Point** (pt-BR: Meio de contato; es: Medio de contacto):
A way to reach a **Person**: a postal address, an e-mail address, a phone number or a **Social Profile**. The Person owns it; each role of the Person chooses which ones it uses, and uses the Person's main one of each kind when it has not chosen. Removing one archives it, never deletes it (ADR-0035).
_Avoid_: Contato (that is a **Client Contact** or **Invoice Contact**, a Person), contact info, endereço (only one kind of Contact Point), CAD_PESSOAENDERECO

**Social Profile** (pt-BR: Rede social; es: Red social):
A **Contact Point** that is a **Person**'s profile on a social network or website, such as LinkedIn or Instagram, kept as typed with an external ID that future integrations fill (ADR-0035).
_Avoid_: Social media (the networks, not one profile), rede social (in code), REDE_SOCIAL

**Other Name** (pt-BR: Outro nome; es: Otro nombre):
A name a **Person** had or is also known by, kept beside its current name: a *former name* (before a marriage or a corporate rename) or an *also known as* (from a merge or typed by a **User**). **Persons** are found by their Other Names too (ADR-0035).
_Avoid_: Alias (in UI text), apelido (that is a **Professional**'s short name), nome social (a distinct legal concept, not modelled), name history

**Invoice Contact** (pt-BR: Contato de faturamento; es: Contacto de facturación; English UI: Billing contact):
A **Person** who receives a **Payor**'s invoices for a **Billing Arrangement**, at the e-mail and optional delivery address of their own that are chosen for it. The Payor itself or someone else, such as an employee of the Payor's accounting firm; exactly one is primary, the addressee (A/C) of the invoice (ADR-0035, ADR-0045).
_Avoid_: Payor (the Payor owes; the Invoice Contact receives), A/C (only its printed form), contato do pagador, billing address (the Payor's own address)

**Client Contact** (pt-BR: Contato; es: Contacto):
A **Person** the **Tenant** deals with at a **Client**, such as its general counsel, as a role with its own chosen **Contact Points** (LegalDesk 12 `CAD_CONTATO`; ADR-0035).
_Avoid_: Contact (unqualified, in code), Contact Point (a way to reach someone, not someone)

**User**:
A person who signs in to the platform on behalf of a **Tenant**, typically a lawyer or staff member. What they may do comes from their **Active Profile**.
_Avoid_: Account, login, profissional (a professional need not be a User)

**Professional** (pt-BR: Profissional; es: Profesional; English UI: Timekeeper):
A **Person** who works for the **Tenant** and whose work is recorded and classified: a partner, associate, paralegal or intern. It carries the initials, **Category**, partner flag and expected daily hours the time entries of a month are classified by, and optionally the sign-in of the **User** it is. A role of a Person (ADR-0024, ADR-0033).
_Avoid_: Timekeeper (in code and docs: it is only the English UI label), lawyer, attorney, advogado (not every Professional is a lawyer), employee, staff, resource, User (a Professional need not sign in, and a User without a Professional can't record time)

**Category** (pt-BR: Categoria; es: Categoría; English UI: Classification):
The seniority class of a **Professional**, such as Partner, Senior Associate, Paralegal or Intern, that a **Tenant** defines. Rate tables give an hourly value per Category, so it must be known for every month a Professional worked.
_Avoid_: Title, rank, cargo, role (a role is what a Person is to the Tenant), level, CATADVG

**Professional Period** (pt-BR: Período do profissional; es: Período del profesional):
The months from which a **Professional**'s **Category**, partner flag and expected daily hours apply, until the next period starts. A month belongs to exactly one period, and time entries are classified by the period of their month (ADR-0033).
_Avoid_: History row, resumo histórico, snapshot, version (a version is the record's concurrency counter)

**Tenant Setting**:
A typed option that changes how the platform behaves for one **Tenant**.
_Avoid_: Preferência, parameter, flag (a feature flag is a release tool, not a setting)

**Reference List** (pt-BR: Tabela de apoio; es: Lista de referencia; English UI: Reference list):
A list a **Tenant** keeps of the codes and names that records point to: **Offices**, **Practice Areas** and their sub-areas, **Practice Groups** and **Client Groups**. Each entry has an optional code, a name in pt-BR with optional English and Spanish names, and an active flag; an entry is deactivated, never deleted, so records keep it.
_Avoid_: Cadastro (unqualified), lookup table, domain table, Custom Field choice list (the options of one Custom Field)

**Localized Name** (pt-BR: Nome por idioma; es: Nombre por idioma):
The name of a record a **Tenant** keeps and **Users** pick or read, such as an **Activity Type**, a **Category** or a **Rejection Reason**: required in the Tenant's **Primary Language**, optional in each other language the platform speaks. A **User** sees it in their language, a **Pre-bill** or Invoice in its invoice language, and either falls back to the Primary Language name when no other is given (ADR-0056).
_Avoid_: Translation (only the optional names are translations), label (that is UI text), multilingual field, i18n name

**Primary Language** (pt-BR: Idioma principal; es: Idioma principal):
The language a **Tenant**'s own data is kept in: every **Localized Name** has a name in it, and screens and e-mails fall back to it. pt-BR for every Tenant during the programme (ADR-0008, ADR-0056).
_Avoid_: Default language (a **User**'s language is their **User Preference**), base language, Tenant locale

**Custom Field**:
An extra field a **Tenant** adds to a standard entity such as a **Client** or **Matter**.
_Avoid_: Campo customizado, user field, extension column

**Custom Record**:
A list of child records whose structure a **Tenant** defines itself and attaches to a standard entity, such as a list of a **Dossier**'s guarantors.
_Avoid_: Custom table, tabela customizada, LDESK_CUSTOM

**Layout**:
The configured arrangement of a screen (sections, tabs, grid columns, filters, header, labels) for an entity, **Dossier Type** and profile.
_Avoid_: Tela customizada, view, form (unqualified)

**Condition**:
A true/false rule a **Tenant** configures, written in CEL and stored as configuration, such as when a field is shown, required or read-only in a **Layout**, which rows a profile may see, or when an **Automation** runs. It reads data and never changes it.
_Avoid_: Regra (unqualified), restrição, CONDICAO, filter (a filter is one use of a Condition), script

**Formula**:
A calculation a **Tenant** configures, written in CEL, that returns a value, such as a monetary correction of a **Claim**. A Formula that returns money ends with an explicit rounding function.
_Avoid_: Fórmula de cálculo, expression (unqualified), script

**Home Dashboard** (pt-BR: Área de trabalho; es: Panel de inicio):
The home screen's arrangement of **Widgets** for one **User** and their **Active Profile**, starting from that Profile's default, which the Tenant's administrators set in **Tenant Admin** (ADR-0040).
_Avoid_: Dashboard (unqualified: LegalDesk 12's "Gerencial › Dashboard" is managerial analytics), painel, home page, Página Inicial (the screen that holds it), DSH_COMPONENTE_USUARIO

**Widget** (pt-BR: Widget; es: Widget):
One tile of the **Home Dashboard** that shows a KPI, a chart or a short list read from a **Dataset**, links to the list behind it and says when its data was computed. It is built into a module or is a **Custom Widget**.
_Avoid_: Componente, card, tile, gadget, report (a report is printed or exported)

**Widget Catalogue** (pt-BR: Catálogo de widgets; es: Catálogo de widgets):
The **Widgets** a **User** may add to their **Home Dashboard**: those whose **Permissions** their **Active Profile** holds, optionally narrowed to chosen **Profiles** in **Tenant Admin**.
_Avoid_: Gallery, store, Área de Trabalho (the LegalDesk 12 admin screen with that name assigns widgets to profiles)

**Dataset** (pt-BR: Conjunto de dados; es: Conjunto de datos):
A read model a module publishes for **Widgets**: the fields that can filter, group and be measured, the **Permission** it needs, and the row scope that limits each **User** to the rows the module's own screens would show them (ADR-0040).
_Avoid_: Source, fonte, query, view, SQL, data source (unqualified)

**Custom Widget** (pt-BR: Widget personalizado; es: Widget personalizado):
A **Widget** that a **User** with the `configuration.manage` **Permission** defines, in **Tenant Admin**, in the **Tenant**'s configuration from a **Dataset**: a **Condition** as its filter, groupings, one measure, a period, a chart type and a title in three languages. It never contains SQL or code.
_Avoid_: Custom query, SQL widget, custom report

**Automation**:
A **Tenant**-configured rule that reacts to an event, checks a **Condition** and performs actions such as creating a **Deadline**, assigning someone, notifying, setting a field or calling a webhook.
_Avoid_: Gatilho, trigger, workflow (one kind of Automation), script

## Legal work

**Matter** (pt-BR: Caso):
A unit of work a **Tenant** performs for a **Client**, against which time, expenses and invoices are recorded; it groups any number of **Dossiers**.
_Avoid_: Pasta, case (in English UI text), job, project

**Matter Code** (pt-BR: Código do caso; es: Código del asunto; English UI: Matter number):
How a **Matter** is written everywhere, built from its Client's code and its number by the Tenant's format (a **Tenant Setting**, e.g. `1023/7` or `000123-045`), unique in the **Tenant** (ADR-0049).
_Avoid_: Pasta, CODIGO_SIMPLIFICADO, case number, process number (a Lawsuit's court number is another thing)

**Matter picker** (pt-BR: Busca de caso; es: Buscador de asuntos; English UI: Matter field):
The one box that finds a **Matter** by its **Matter Code**, its Client's code, CNPJ or CPF, or words of its title or Client, and before typing lists the **Recent Matters** and **Favourite Matters** of the **Professional** whose time is recorded (`docs/specs/matter-search.md`).
_Avoid_: Combo, autocomplete, Pesquisar modal

**Recent Matters** (pt-BR: Recentes; es: Recientes; English UI: Recent):
The **Matters** a **Professional** recorded time on in the last 60 days, newest first; computed from **Time Entries**, never stored.
_Avoid_: History, últimos casos

**Favourite Matter** (pt-BR: Caso favorito; es: Asunto favorito; English UI: Favorite matter):
A **Matter** a **Professional** starred so it is always offered in the **Matter picker** (at most 100 new ones per Professional).
_Avoid_: Bookmark, pinned matter, FAT_CASO_FAVORITO

**Responsible Partner** (pt-BR: Sócio responsável; es: Socio responsable; English UI: Responsible attorney):
The **Professional** answerable for a **Client** or **Matter** and its billing: a partner, or a Professional allowed to review. A Client's is the default for its new Matters.
_Avoid_: Owner, gestor, billing partner (a role in Billing reports), SOCIO_RESPONSAVEL

**Office** (pt-BR: Unidade do escritório; es: Oficina; English UI: Office):
A location of the **Tenant**, with its own business days, where **Matters** are run and **Professionals** are based.
_Avoid_: Escritório alone (it also means the firm), branch, filial, ORGNCODIG

**Practice Area** (pt-BR: Área jurídica; es: Área de práctica; English UI: Practice area):
The area of law of a **Matter** (labour, tax, corporate), with optional sub-areas, that a **Tenant** defines.
_Avoid_: Área (unqualified), department, Dossier Type

**Practice Group** (pt-BR: Grupo jurídico; es: Grupo de práctica; English UI: Practice group):
The team of the **Tenant** a **Professional** belongs to in a month, used to classify time and reports.
_Avoid_: Work Group (rights over others' time), setor, department, team

**Client Group** (pt-BR: Grupo econômico; es: Grupo económico; English UI: Client group):
**Clients** that belong to the same corporate group, for reports and numbering in blocks.
_Avoid_: Grupo de empresas, holding, Work Group

**Origination** (pt-BR: Originação; es: Originación):
The dated credit shares, by origination type, of the **Professionals** who brought a **Client** or **Matter**; its main one is the Matter's Originating Professional.
_Avoid_: Captação, participação (unqualified), PARTPAS

**Dossier** (pt-BR: Assunto):
One legal record of a given **Dossier Type** (a lawsuit, contract, corporate act, opinion or legal request) belonging to a **Matter**.
_Avoid_: Assunto (in code and English text), matter, file, record (unqualified)

**Dossier Type** (pt-BR: Tipo de Assunto):
The definition, maintained as configuration, of which fields, sections, child records, layouts, rules and **Automations** apply to a kind of **Dossier**, with optional variants per profile.
_Avoid_: Área, natureza (these are attributes of a Dossier), template

**Lawsuit** (pt-BR: Processo):
A **Dossier** whose type is a judicial or administrative proceeding.
_Avoid_: Case, action, ação (an ação is one attribute of a Lawsuit)

**Party** (pt-BR: Envolvido; es: Parte):
A **Person**'s role in a **Dossier**, such as plaintiff, defendant or third party, with its own **Name as Filed** (ADR-0035).
_Avoid_: Envolvido (in code and English text), litigant, Person (the Party is a role of one), JUR_ENVOLVIDO

**Name as Filed** (pt-BR: Nome no processo; es: Nombre en el expediente):
The name under which a **Party** appears in that **Dossier**, such as a maiden name in an older **Lawsuit**. It is the **Person**'s current name when the Party is added, and later renames of the Person don't change it unless a **User** says so (ADR-0035).
_Avoid_: Alias, nome social, party name (unqualified), NOMES (LegalDesk 12's search column, rebuilt from the current name)

**Instance** (pt-BR: Desdobramento):
An appeal, incident or higher-court stage that belongs to a **Lawsuit** and has its own court, parties and decision.
_Avoid_: Sub-process, recurso (one kind of Instance), child lawsuit

**Claim** (pt-BR: Pedido):
An amount sought in a **Lawsuit**, with its probable, possible and remote values and their monetary correction.
_Avoid_: Request, petição, demand

**Provision** (pt-BR: Provisão):
The amount a **Client** must recognise in its books for the **Claims** it is likely to lose, per CPC 25 / IAS 37.
_Avoid_: Contingência (unqualified), reserve, risk value

**Court Holiday Calendar**:
The non-working days that count for a **Deadline**: national, state and municipal holidays, the court recess, suspensions decreed by each court, and the **Tenant**'s office holidays.
_Avoid_: Court calendar (in US usage, a court's hearing schedule), Feriados (unqualified), holiday table, business-day calendar

**Publication** (pt-BR: Publicação):
A court gazette notice about a **Lawsuit**, imported from a publication supplier, that may start a **Deadline**.
_Avoid_: Intimação (one kind of Publication), clipping, andamento

**Deadline** (pt-BR: Prazo):
A date by which the **Tenant** must act in a **Lawsuit** or **Matter**, usually created from a **Publication**.
_Avoid_: Due date (used for **Invoices**), task, compromisso (an agenda appointment is not a Deadline)

## Time

**Time Entry** (pt-BR: Lançamento de horas; es: Registro de horas):
A record that a **Professional** worked a number of minutes on a **Matter** on one calendar day, with an **Activity Type**, a **Narrative** and a billable flag. It may be billed as another Professional (LegalDesk 12 "profissional revisado"). Its **Category** comes from the **Professional Period** of its month (ADR-0033, ADR-0034).
_Avoid_: Timesheet (that is the list of a Professional's entries), lançamento de timesheet, apontamento, timecard, hours (unqualified), FAT_TIMESHEET

**Timesheet** (pt-BR: Timesheet; es: Hoja de tiempo):
The screen and list of a **Professional**'s **Time Entries**, by week and day, with their totals. pt-BR users say *timesheet*.
_Avoid_: Time Entry (one record), folha de horas

**Activity Type** (pt-BR: Tipo de atividade; es: Tipo de actividad):
The kind of work a **Time Entry** records, such as research, a hearing or a meeting, from a list the **Tenant** defines.
_Avoid_: Task (a task is something to do), atividade (unqualified), UTBMS code (an e-billing classification), CAD_TIPOATIVIDADE

**Narrative** (pt-BR: Descrição; es: Descripción):
The text of a **Time Entry** that the **Client** reads on the **Pre-bill** and **Invoice**. An internal note is separate and never shown to the Client.
_Avoid_: Description (in English UI and code), complemento, comment

**Expense** (pt-BR: Despesa; es: Gasto):
A cost a **Professional** paid for a **Client**'s **Matter**, recorded with its date, **Expense Type**, currency, amount and **Narrative**, to be billed to that Client once it passes **Expense Approval**. Its **Expense Class** is resolved per billing office when it is billed, never stored on it (`docs/specs/expenses.md`; SISJURI `RCR.DESPESA`, `SSJR.TS_DESPESA`; LegalDesk 12 `FIN_DESPESACLIENTE`, `APT_SOLICITACAODESPESA`).
_Avoid_: Disbursement, cost (unqualified), solicitação de despesa, lançamento de despesa (as the entity's name; "Lançar despesa" is the action), despesa de escritório (a firm's own cost, a Payables record), reembolso (that is a class, not the record), Caixinha (a petty-cash advance)

**Expense Type** (pt-BR: Tipo de despesa; es: Tipo de gasto):
The kind of cost an **Expense** records, such as court fees, travel or copies, from a list the **Tenant** defines with **Localized Names**; it has an **Expense Class** for each **Office**.
_Avoid_: Classificação de despesa (the accounting classification), expense code (an **E-billing Code**), TIPODESP, CAD_TIPODESPESA

**Expense Approval** (pt-BR UI: Aprovação de despesa — Pendente / Aprovada / Recusada; es: Aprobación de gastos):
The review of a recorded **Expense** by an approver before it can be billed; a rejection needs a reason, and correcting a rejected Expense sends it back to Pendente (LegalDesk 12 *Aprovação de Despesa*; Tenant Setting `timeExpense.expenseApprovalRequired`).
_Avoid_: Cancelada (LegalDesk 12's word for rejected; it reads as deleted), **Time Approval** (that is for time), Billing Review, prestação de contas (budget control)

**Billing Increment** (pt-BR: Unidade de tempo, UT; es: Unidad de tiempo):
The number of minutes a **Time Entry**'s time is rounded up to a multiple of, a **Tenant Setting** of 1 to 60 minutes, 10 by default (LegalDesk 12 `UT_QUANT_MINUTOS`; SISJURI v11 counts in UTs of 6 per hour). Time is always rounded up, whatever the display format (ADR-0044).
_Avoid_: UT (in English text and code), time unit, rounding (unqualified)

**Hours Target** (pt-BR: Meta de horas; es: Meta de horas; English UI: Target hours):
The time a **Professional** is expected to record in a period: for each working day, the expected daily hours of that day's **Professional Period**, from the start of their first period. It is compared with all their **Time Entries** in the period (LegalDesk 12 "Horas x Meta").
_Avoid_: Goal, quota, budget (a budget limits a **Matter**'s fees), META_HORAS (a monthly figure used only by managerial allocation)

**Missing Time** (pt-BR: Timesheet atrasado; es: Horas faltantes):
A past working day on which a **Professional** recorded less than the expected daily hours of their **Professional Period**, and how much is missing.
_Avoid_: Late time entry, pending hours, horas pendentes, timesheet atrasado (in code)

**Decimal Hours** (pt-BR: Horas decimais; es: Horas decimales):
A number of minutes shown or used as hours: minutes / 60, rounded to two decimal places with halves away from zero, always from a total of minutes, never summed after converting (10 minutes are 0.17; ADR-0044).
_Avoid_: Fractional hours, HF, hours (unqualified)

**Daily Hour Limit** (pt-BR: Limite de horas por dia; es: Límite de horas por día):
The most time a **Professional** of a **Category** may record on one calendar day, such as 6 hours for trainees; read from the Category of the **Professional Period** of the entry's month (ADR-0044).
_Avoid_: Cap, LIMITE_HORAS, trainee rule, estagiário rule

**Complementary Time Client** (pt-BR: Cliente de tempo complementar; es: Cliente de tiempo complementario):
The **Tenant**'s own internal **Client**, a **Tenant Setting**, whose **Matters** alone accept **Time Entries** on future days, such as scheduled vacation (LegalDesk 12 `CLIENTE_TEMPOCOMP`).
_Avoid_: Internal client (unqualified), CLIENTE_TEMPOCOMP, CLITSLANCFUT

**Vacation Matter** (pt-BR: Caso de férias; es: Asunto de vacaciones):
The **Matter** of the **Complementary Time Client** where vacation time is recorded, a **Tenant Setting** (LegalDesk 12 `CASO_FERIAS`).
_Avoid_: CASO_FERIAS, holiday matter

**Firm Holiday** (pt-BR: Feriado do escritório; es: Feriado del estudio):
A day the **Tenant**'s firm doesn't work, on one date or on the same day and month every year, kept by its administrators (LegalDesk 12 `CAD_FERIADO`). Each has a **Holiday Scope**; an **Office**'s calendar is every Firm Holiday that applies to it (ADR-0054). It may give only some hours off (a partial day). Part of the **Court Holiday Calendar**.
_Avoid_: Feriado (unqualified), holiday table, office closure

**Holiday Scope** (pt-BR: Abrangência; es: Alcance; English UI: Applies to):
Where a **Firm Holiday** applies: the whole firm, the country (national), a state (UF), a municipality (IBGE code) or one **Office** (ADR-0054).
_Avoid_: Holiday type (LegalDesk 12 `TIPO` means yearly or dated), holiday set, calendário (unqualified)

**Business Day** (pt-BR: Dia útil; es: Día hábil):
Monday to Friday, except the **Firm Holidays** of the **Office** whose calendar applies: for a **Professional**'s day, the Office of that month's Professional Period, or the whole-firm and national holidays when there is none (ADR-0054). The **Cut-off**'s tolerance and rolling close count business days, and so does the **Hours Target**.
_Avoid_: Working day (in code), weekday (includes holidays), dia útil forense (counted on the Court Holiday Calendar)

**Cut-off** (pt-BR: Corte de timesheet; es: Cierre de horas):
The **Tenant Setting** that closes past days for recording: monthly, semi-monthly, from a day of the month, weekly or rolling business days, each with a tolerance. A **Time Entry** dated in a closed period can't be created, changed or deleted, except through a **Cut-off Unlock**, a **Reclassification Window**, the **Grace Window** or a **Permission** (ADR-0042).
_Avoid_: Período de corte (in code), lock date, closing (unqualified: a Matter is closed), fechamento

**Cut-off Unlock** (pt-BR: Desbloqueio de período; es: Desbloqueo de período):
The reopening of one closed period for one **Professional** until a deadline, with a reason, by a reviewer (ADR-0042).
_Avoid_: Exception (unqualified), monitor desbloqueio, override

**Reclassification Window** (pt-BR: Janela de reclassificação; es: Ventana de reclasificación):
A time-limited permission to move closed-period **Time Entries** of a Client, Matter or day range to another **Matter** or **Activity Type**, or fix their **Narrative**, without changing their day or minutes (ADR-0042).
_Avoid_: Exceção de corte, transfer (a transfer moves an entry's day)

**Grace Window** (pt-BR: Prazo para correção; es: Plazo de corrección):
The business days after a rejection during which the worker may fix and resubmit a rejected **Time Entry**, even in a closed period (ADR-0042).
_Avoid_: Tolerance (that belongs to the **Cut-off**), fluxo de revisão

**Time Approval** (pt-BR UI: Revisão — Pendente / Aprovado / Recusado; es: Aprobación de horas):
A reviewer's approval or rejection, with reasons, of a **Time Entry**. Approved entries are frozen; rejected ones go back to the worker (ADR-0042).
_Avoid_: Review (unqualified: **Billing Review** is the Matter route's check of what an entry bills, and **Pre-bill** review is another), fluxo de aprovação, sign-off

**Rejection Reason** (pt-BR: Motivo de recusa; es: Motivo de rechazo):
A Tenant Admin's named reason a reviewer picks, one or more, when rejecting a **Time Entry** in **Time Approval** (LegalDesk 12 `CAD_MOTIVO_REPROVACAO`).
_Avoid_: Motivo de reprovação (in the UI), justification (that is the worker's response on resubmitting)

**Worked Time** (pt-BR: Tempo trabalhado; es: Tiempo trabajado):
The minutes a **Time Entry** says the **Professional** worked, as they recorded them (LegalDesk 12 `HORA_TRABALHADA`). Only the worker, or whoever records for them, changes it; no review does. Daily rules and **Hours Targets** count it (ADR-0053).
_Avoid_: Time (unqualified, when Billable Time is also meant), real time, TEMPO_REAL

**Billable Time** (pt-BR: Tempo revisado; es: Tiempo facturable; English UI: Billable time):
The minutes of a **Time Entry** that billing values and bills. It equals the **Worked Time** until a reviewer on the **Matter**'s route sets it, lower or higher, rounded up to the **Billing Increment** (LegalDesk 12 `HORA_REVISADA`; SISJURI v11 `TEMPO_FATU`; ADR-0053).
_Avoid_: Revised time, reviewed time, adjusted time, billed time (that is what an **Invoice** shows), tiempo revisado

**Productive Time** (pt-BR: Tempo produtivo; es: Tiempo productivo):
The minutes of a **Time Entry** that productivity reports count. It equals the **Worked Time** until a reviewer sets it, never above it, and never changes an amount (LegalDesk 12 `HORA_PRODUTIVA`; `docs/specs/time-entries.md`, amendment 2026-12-02).
_Avoid_: Billable Time (what is billed), TEMPO_PROD, useful time

**Billing Review** (pt-BR UI: Revisão por caso — Pendente / Revisado; es: Revisión por asunto; English UI: Matter review — Not reviewed / Reviewed):
The check, by the **Responsible Partner**, the **Matter Reviewer** or the **Other Reviewers** of a **Matter**, of what a **Time Entry** will bill: its **Billable Time** and billable flag. Independent of **Time Approval**; a Reviewed entry's billing fields are frozen until the review is undone, and a change to the entry's record sends it back to Pending (ADR-0053).
_Avoid_: Review (unqualified), Time Approval (that is the quality review), Pre-bill review (that reviews a **Pre-bill**), REVISAO_FATURAMENTO (LegalDesk 12's fixed-fee review flag)

**Matter Reviewer** (pt-BR: Revisor do caso; es: Revisor del asunto; English UI: Matter reviewer):
The **Professional** named on a **Matter** to review its time before billing: a partner or a Professional flagged reviewer (ADR-0051). With the **Responsible Partner** and the **Other Reviewers**, the Matter's route for **Billing Review**.
_Avoid_: Billing reviewer, ID_PROFISSIONAL_REVISOR

**Other Reviewers** (pt-BR: Outros revisores; es: Otros revisores; English UI: Additional reviewers):
Further **Professionals** listed on a **Matter**, besides the **Responsible Partner** and the **Matter Reviewer**, who review its time (LegalDesk 12 "Revisores do Caso", `CAD_CASO_REVISORES`; ADR-0053).
_Avoid_: Revisores do caso (in the UI: it reads as the Matter Reviewer), co-reviewers

**Work Group** (pt-BR: Grupo de trabalho; es: Grupo de trabajo):
A set of **Professionals**, each a Leader or a Member, with purposes (time entries, expenses, agenda, deadlines, vacation, HR, legal team) that decide **whose** records its Leaders see and act on. What a Leader may do with them (approve, reject, edit, unlock) is a **Permission** of their **Active Profile**: leading a group never grants it (ADR-0043, amendment 2026-12-01).
_Avoid_: Team (unqualified), grupo jurídico (a practice group), department, GRUPOTS

**Timer** (pt-BR: Cronômetro; es: Cronómetro):
A stopwatch a **User** runs for a **Professional** they record for, with an optional **Matter**, **Activity Type** and **Narrative**, that becomes a **Time Entry** when saved. A User may keep several; at most one runs. It lives on the server, so it keeps counting with no browser open (LegalDesk 12 `SIS_CRONOMETRO`).
_Avoid_: Stopwatch, clock, running entry, cronometro (in code)

**Idle Time** (pt-BR: Tempo ocioso; es: Tiempo inactivo):
The time a running **Timer** counted while the User's browser saw no activity, which the User keeps, discards or moves to a new Timer when they return.
_Avoid_: Away time, pause (a pause is the User's own action)

**Missing Time Reminder** (pt-BR: Lembrete de horas; es: Recordatorio de horas):
The **Notification** a **Professional**'s User gets on a **Business Day**, at the time they chose, when days they can still complete have **Missing Time**. It replaces LegalDesk 12's TS Monitor e-mails.
_Avoid_: TS Monitor, alert, late notice

**Narrative Suggestion** (pt-BR: Sugestão de descrição; es: Sugerencia de descripción):
A **Narrative** proposed while typing, from the **Professional**'s own earlier **Time Entries** on the same **Matter** or the **Activity Type**'s **Default Narrative**; Tab accepts it.
_Avoid_: Autocomplete (unqualified), template, AI suggestion

**Default Narrative** (pt-BR: Descrição padrão; es: Descripción predeterminada):
The text an **Activity Type** proposes for the **Narrative** of a new **Time Entry**.
_Avoid_: Template, descrição modelo

**Narrative Shortcut** (pt-BR: Termo de substituição; es: Atajo de texto; English UI: Text shortcut):
An abbreviation in the **Tenant**'s list that the **Narrative** field expands to its full text, such as "pi" to "petição inicial" (LegalDesk 12 `CAD_TERMOS_SUBSTITUICAO`). A **Professional**'s initials expand to their name the same way.
_Avoid_: Macro, snippet, dictionary (unqualified), glossary

**Scheduled Vacation** (pt-BR: Férias agendadas; es: Vacaciones programadas):
A **Professional**'s vacation from one date to another, recorded once, which becomes a **Time Entry** on the **Vacation Matter** for each of their **Business Days** in it.
_Avoid_: Leave (unqualified), absence, holiday (a **Firm Holiday** is the firm's)

**Shared Entry** (pt-BR: Lançamento vinculado; es: Registro compartido; English UI: Shared entry):
A **Time Entry** a **Professional** offers to colleagues who did the same work, such as a meeting. Each colleague accepts it (it becomes their own Time Entry), edits it first, or rejects it; nothing counts as the colleague's time until they accept (LegalDesk 12 `FAT_TIMESHEETVINCULADO`, "timesheet vinculado").
_Avoid_: Linked entry (in UI), vinculado (in code), split entry

## Billing

**Billing Arrangement** (pt-BR: Regra de faturamento; es: Acuerdo de facturación):
How some of one **Client**'s work is billed: its **Fee Type**, Billing Currency, invoice language, billing office, discounts, caps, fixed-fee terms, invoice presentation, and its **Payors** with their **Invoice Contacts**. Its **Billing Coverage** says which kinds of items of which **Matters** it bills. A Matter may be in several (fees in one, expenses in another); most have one of their own. **Pre-bills** are emitted per arrangement (ADR-0045).
_Avoid_: Contract, contrato (a contract is also a **Dossier Type**), billing rule (a rule is a **Condition** or a Rate Rule), Billing Agreement, fee arrangement (only its **Fee Type**), billing group, engagement, plano de faturamento, CAD_REGRA_FATURAMENTO, Junção (an allocation grouping for management reports)

**Billing Coverage** (pt-BR: Abrangência; es: Cobertura):
Which **Billing Arrangement** bills which kind of item (fees, flat-fee services, expenses, success fees) of a **Matter**, from which month and until when. For one Matter, kind and month, at most one arrangement covers it; an item with no coverage is not billed (ADR-0045).
_Avoid_: Membership (a Matter is covered per kind, not as a whole), vínculo, routing (the effect, not the setting)

**Billing Stopped** (pt-BR: Cobrança encerrada; es: Facturación suspendida):
On a **Billing Arrangement**, an Item Kind (fees, flat-fee services, expenses, success fees) whose billing is stopped, with a reason: its items stay Unbilled and no **Pre-bill** bills them until the kind is restarted (ADR-0045; SISJURI `ENC_HONOR`, `ENC_DESP`).
_Avoid_: closed (a **Matter** is closed, not its billing), blocked (time entries are blocked on the Matter, a different rule)

**Expense Class** (pt-BR: Classe da despesa; es: Tratamiento fiscal; English UI: Tax treatment):
Whether an **Expense Type** is billed as a **Reimbursable Expense** or a **Taxable Expense**: one per Expense Type and **Office** (the type's default only fills new rows), read with the **Pre-bill**'s billing office when the Expense is billed; with no row for that office the Expense is not billed, as in SISJURI (`SSJR.CAD_TPDESC_ESCRITORIO`). What each class means for taxes needs **Domain Expert** sign-off (`docs/specs/expenses.md` §3.10).
_Avoid_: Tipo de cobrança (also avoided for **Fee Type**), TIPO_COBRANCA, natureza

**Reimbursable Expense** (pt-BR: Despesa reembolsável; es: Gasto reembolsable):
An **Expense** of the Reimbursable **Expense Class**: billed at cost for the **Client**'s account, apart from the fees, and by default left out of the **Service Tax Invoice** (pending Domain Expert sign-off; SISJURI `VALOR_FAT_D`).
_Avoid_: Repasse, nota de débito (no such document is issued), non-taxable (whether it is taxed depends on the municipality and the tax)

**Taxable Expense** (pt-BR: Despesa tributável; es: Gasto gravado):
An **Expense** of the Taxable **Expense Class**: billed as part of the service, so it joins the fees in the taxable base and may carry gross-up and an admin fee set on the **Billing Arrangement** (SISJURI `VALOR_FAT_D_TRIB`, `GROSSUP_DESP_TRIB`, `TXADM_DESP_TRIB`).
_Avoid_: Honorário (it is not a fee), despesa de honorários

**Fee Type** (pt-BR: Tipo de honorário; es: Tipo de honorario):
A **Tenant**'s named kind of fee, such as hourly, hourly with a cap, fixed by instalments or mixed, each tied to one billing method the platform defines and computes. A **Billing Arrangement** has one (ADR-0045).
_Avoid_: Tipo de cobrança, billing method (the platform's computation behind a Fee Type), fee arrangement, TIPOHONORARIO

**Allowance** (pt-BR: Franquia; es: Franquicia):
What the fixed fee of a mixed or minimum-value **Billing Arrangement** includes before hours are billed on top: a value or a number of hours (`docs/specs/billing-methods-m3.md`, proposed).
_Avoid_: Limite (a cap), LIMHORADESC, bank of hours

**Excess Period** (pt-BR: Período de excedente; es: Período de excedente):
For a mixed **Billing Arrangement**, the months whose hours are netted together against the **Allowance** to bill the excess (`docs/specs/billing-methods-m3.md`, proposed).
_Avoid_: PERCOBEXCEDENTE, billing window

**Minimum Period** (pt-BR: Período do valor mínimo; es: Período del valor mínimo):
For a minimum-value **Billing Arrangement**, the months whose hours are compared with one minimum; a period with no hours still bills the minimum (`docs/specs/billing-methods-m3.md`, proposed).
_Avoid_: DATAREFINI/DATAREFFIM, reference period (an instalment's)

**Cap Ledger** (pt-BR: Movimentos do limite; es: Movimientos del tope):
The record of what each **Pre-bill** reserved, and each cancellation gave back, of a **Billing Arrangement**'s overall cap or carried-over amount, and of each reservation an **Invoice** turned into consumption (`Consume`, leaving what remains unchanged) or a *Cancelar e corrigir* turned back into a reservation (`Unconsume`) (`docs/specs/billing-methods-m3.md`, `docs/specs/invoices.md` §3.4, §3.7, proposed).
_Avoid_: Bank of hours (the carried-over amount it records), saldo limite

**Carried Balance** (pt-BR: Saldo a faturar; es: Saldo a facturar):
For a **Billing Arrangement** with a per-invoice cap, the value cut from earlier **Pre-bills** that later ones bill when they fall under the cap (SISJURI's "banco de horas" of `VALORLIMITEFAT`; `docs/specs/billing-methods-m3.md`, proposed).
_Avoid_: Banco de horas (also used for time allowances), credit

**Success Fee** (pt-BR: Honorário de êxito; es: Honorario de éxito):
An amount a **Client** owes when a **Matter** succeeds, with its due date and currency, billed once on a **Pre-bill** of the **Billing Arrangement** that covers the Matter's success fees; several per Matter (SISJURI `RCR.CONDICAOEXITO`). *Deferred (owner, 2026-12-02):* success fees will come from the Lawsuit/Counselling module (Assuntos Jurídicos) later; draft design in `docs/specs/billing-methods-m3b.md` §9.
_Avoid_: Êxito (unqualified), condição de êxito (the terms), honorários de sucumbência (fee-shifting awards paid by the losing party, never billed to the Client), contingency fee (US practice, not the same terms)

**Success-fee Condition** (pt-BR: Condição de êxito; es: Condición de éxito; English UI: Success-fee terms):
What the contract says a **Success Fee** will be, recorded on the **Matter**: a percentage, a percentage by value or year bands, a percentage with a limit, or a closed value with its correction. It never bills anything by itself. *Deferred (owner, 2026-12-02):* with **Success Fee** (`docs/specs/billing-methods-m3b.md` §9).
_Avoid_: DETALHECONDEXITO, quota litis (one kind of it)

**Rate Table** (pt-BR: Tabela de honorários; es: Tarifario):
A **Tenant**'s list of hourly rates per **Category**, in one **Billing Currency**, by month. A **Client** has a default one; each **Matter** uses one through its **Matter Rate Terms**.
_Avoid_: Price list (a list of flat fees is a service table), fee schedule, TABHONOR

**Matter Rate Terms** (pt-BR: Honorários do caso; es: Tarifas del asunto):
A **Matter**'s **Rate Table** and optional flat hourly rate or maximum hourly rate (legacy tariff `F` Único / `L` Limite), by month, and whether a child Matter inherits its parent's **Rate Rules** (ADR-0039). They stay on the Matter, whichever **Billing Arrangements** cover it (ADR-0045).
_Avoid_: Tarifa (unqualified), billing arrangement (that groups Matters for billing, ADR-0045), rate cap or limit for the maximum hourly rate (a cap limits an arrangement's billed amounts, ADR-0045)

**Rate Rule** (pt-BR: Exceção de honorários; es: Excepción de tarifa; English UI: Rate exception):
A dated adjustment of the hourly rate for a **Category** or a **Professional**, set on a **Rate Table**, **Client** or **Matter** and inherited by the Matters below it: a fixed rate, an amount, a percentage or "use the Category rate", stacked on or replacing earlier adjustments (ADR-0039).
_Avoid_: Exception (unqualified), override, discount (a discount is an itemised line of a **Billing Arrangement**'s Pre-bill and Invoice, ADR-0045), EXCHON

**Valuation** (pt-BR: Valorização; es: Valorización):
The hourly rate, currency and value of a **Time Entry**, computed from its inputs by the platform, recomputed when any input changes while the entry is unbilled, and frozen once it is billed (ADR-0041).
_Avoid_: Revalorização (that is one recomputation), price, amount (unqualified)

**Valuation Trace** (pt-BR: Memória de cálculo; es: Detalle del cálculo):
The steps that produced a **Valuation**: the table rate, the Matter's tariff, each **Rate Rule** with its effect, the maximum hourly rate and the floor (ADR-0041).
_Avoid_: Log, audit (the audit trail records who changed inputs), explanation (in code)

**Billing Issue** (pt-BR: Pendência de faturamento; es: Pendiente de facturación):
A condition that stopped one **Billing Arrangement**'s **Pre-bill** from being generated, such as a **Category** with no rate in the **Rate Table** for the month, a missing **Exchange Rate** or discounts above the amount they apply to. It names the cause and links to where to fix it; the rest of the **Pre-bill Batch** proceeds, and it is resolved when re-processing generates the Pre-bill (ADR-0045, ADR-0047).
_Avoid_: Data Issue (a flag on a migrated record that blocks nothing), problema de emissão (LegalDesk 12 BackOffice), error, exception, crítica, warning

**Pre-bill Batch** (pt-BR: Lote de pré-faturas; es: Lote de prefacturas):
One generation of **Pre-bills**, for every **Billing Arrangement** its filter matches (one or thousands), run in the background with one independent unit per arrangement: a **Billing Issue** or a failure ends only that arrangement's unit, and the batch shows its progress, outcomes and the Pre-bills and Billing Issues it produced. It keeps the parameters it was started with, so its failures can be re-run (ADR-0047).
_Avoid_: Run (in UI), job, emissão (unqualified), lote (unqualified: an LD12 BackOffice "lote" is also a bulk review action), processamento lote (SISJURI's PDF export option)

**Batch Filter** (pt-BR: Filtro de lote; es: Filtro de lote):
A named, saved set of criteria (billing attorney, Client, Billing Currency, Fee Type, office and more), Item Kinds and relative periods, owned by one operator and optionally shared, used to start or schedule **Pre-bill Batches**. Firms split billing work among operators by giving each one a filter (ADR-0047).
_Avoid_: Saved search, view, preset, perfil de emissão

**Batch Schedule** (pt-BR: Agendamento de lote; es: Programación de lote):
When a **Batch Filter** runs by itself: once at a date and time, or monthly on a day or a number of business days after the month's **Cut-off** closes; it runs as its owner with the Profile it was saved with (ADR-0047).
_Avoid_: Job, cron, rotina, recurring batch

**Pre-bill** (pt-BR: Pré-fatura):
The set of billable time, expenses and fees of the **Matters** of one **Billing Arrangement** gathered for review and approval before an **Invoice** is issued; it also serves as the preview of that **Invoice**.
_Avoid_: Pre-invoice (a calque of Pré-fatura; North American legal billing says prebill), Minuta, draft invoice, pro-forma

**Section Reviewer** (pt-BR: Revisor do caso na pré-fatura; es: Revisor del asunto en la prefactura; English UI: Matter reviewer):
The **Professional** reviewing one **Matter**'s section of a **Pre-bill**: the current step of an ordered reviewer flow taken at generation from the Matter's route (Matter Reviewer, Responsible Partner, Other Reviewers in their order) or, when it gives nobody who may review, from the next **Reviewer Origin** (only Professionals whose User may review Pre-bills, Permission `prebills.review-own` or `prebills.review-edit`), which can be passed on, delegated, taken over or sent for a second review. Concluding every section makes the Pre-bill *Revisada* (LegalDesk 12 `FAT_PREFATURA_REVISORES`; ADR-0057).
_Avoid_: Matter Reviewer (the Matter's field, which seeds it), revisor (unqualified), approver

**Reviewer Origin** (pt-BR: Origem do revisor; es: Origen del revisor):
Where a **Pre-bill** section's reviewer flow came from at generation: the **Matter**'s route, its parent Matter's route, the **Billing Arrangement**'s **Pre-bill Reviewers**, the Client's **Responsible Partner**, the **Default Pre-bill Reviewer**, or none (*Sem revisor*). The first that gives someone who may review is used (ADR-0060).
_Avoid_: reviewer source, fallback

**Pre-bill Reviewers** (pt-BR: Revisores da pré-fatura; es: Revisores de la prefactura; English UI: Pre-bill reviewers):
The ordered list of **Professionals** on a **Billing Arrangement** who review a section of its **Pre-bill** whose **Matter** route gives nobody who may review; it replaces the route, it is not a final sign-off (ADR-0060).
_Avoid_: arrangement reviewers, billing partner (LegalDesk 12's `ID_PROFISSIONAL_RESP` only seeds it), approvers

**Default Pre-bill Reviewer** (pt-BR: Revisor padrão de pré-faturas; es: Revisor predeterminado de prefacturas; English UI: Default prebill reviewer):
The **Professional**, a **Tenant Setting**, who reviews a **Pre-bill** section when nothing before it in the **Reviewer Origin** order gives someone who may review. Required before the first **Pre-bill Batch** (ADR-0060).
_Avoid_: firm reviewer, fallback reviewer

**Edit Total** (pt-BR: Editar total; es: Ajustar total; English UI: Adjust total):
Typing the amount a **Pre-bill** line, Matter section, Professional's work or the whole Pre-bill should come to; the platform spreads the difference over the lines' **Billable Time** in proportion to their value, rounded to the **Billing Increment**, leaving protected Activity Types alone (LegalDesk 12 "Alterar total do caso"; `docs/specs/prebill-review.md`).
_Avoid_: Discount (a discount is an itemised line), write-down, rateio, ajuste de valor

**Defer** (pt-BR: Acumular; es: Diferir; English UI: Hold for later):
Taking work off a **Pre-bill** for a later one, whole entries or everything above an amount (splitting the entry at the boundary); the lines stay visible until the Pre-bill is forwarded, then their entries are Unbilled again (LegalDesk 12 "Acumulado"; ADR-0057). Everything above an amount is Edit Total's choice **Adiar os mais recentes** (en *Hold recent work for later*; es *Diferir lo más reciente*), LegalDesk 12's *Acumular* operation; "Adiar" is the pt-BR verb of the action, the line's state stays *Acumulado*.
_Avoid_: Accumulate (a calque), postpone, write-off (that is never billed)

**Write-off** (pt-BR: Write-off (W.O.); es: Castigo; English UI: Write-down):
The decision that an unbilled **Time Entry** will never be billed: it becomes Written Off, with a reason and the value it had (LegalDesk 12 `FAT_WO`; `docs/specs/prebill-review.md`).
_Avoid_: Non-billable (the entry may still be billed later or reported), discount, baixa (unqualified)

**Item Stage** (internal; no UI name):
A transaction-scoped table of item ids and routing columns through which one module hands a set of its records to another, so that set-based work never reads another module's tables (ADR-0057 §7).
_Avoid_: Temp table (in docs), staging area, join table

**Fixed-fee Instalment** (pt-BR: Parcela; es: Cuota):
One amount of a **Billing Arrangement**'s fixed-fee terms, with its reference period, due date and **Matter**, billed once on a **Pre-bill** (SISJURI `SSJR.FAT_CONDVENCIMENTOS`; ADR-0045, ADR-0055). The en screens say "Installment".
_Avoid_: Parcelamento (a SISJURI fee type, not one amount), retainer, vencimento

**Draft Invoice** (pt-BR: Minuta; es: Borrador de factura):
The draft of an **Invoice**, laid out with its number, due date, withheld taxes and net amount, sent to the **Client** to approve before the Invoice is issued. A **Pre-bill** is forwarded either for a Draft Invoice or straight for the Invoice; a **Billing Arrangement** can require the draft (SISJURI `RCR.FATURAMINUTA`; LegalDesk 12 `EM`/`ME`; ADR-0047).
_Avoid_: Pre-bill (reviewed inside the firm; the Draft Invoice is approved by the Client), pro-forma, prévia, rascunho

**Invoice** (pt-BR: Fatura):
The amount a **Tenant** bills a **Client**, issued from an approved **Pre-bill** (or its approved **Draft Invoices**) as one Invoice per **Payor**, numbered in an **Invoice Numbering Series**, which becomes a receivable. Never deleted or renumbered; corrected by **Reissue** or by cancelling it (`docs/specs/invoices.md`).
_Avoid_: Bill, nota (a nota is the **Service Tax Invoice**), duplicata (a law firm may not draw one on fees, OAB Code of Ethics art. 52)

**Invoice Numbering Series** (pt-BR: Série de numeração de faturas; es: Serie de numeración de facturas; English UI: Invoice number series):
The sequence an **Invoice**'s number is taken from: one per billing office and kind (standard, and optionally foreign-currency, expenses-only, fees-only), gapless, skipping reserved ranges, continuing the legacy numbers; **Draft Invoices** have their own series per office (SISJURI `FAT_FN_NUMERACAOFATURA`, `FAT_EXCESSAO_NUMFAT`; `docs/specs/invoices.md`).
_Avoid_: Sequence (the database object), série (unqualified: the NFS-e has its own DPS series), numeração da NF

**Payment Terms** (pt-BR: Condição de vencimento; es: Condiciones de pago):
How an **Invoice**'s due date is computed from its issue date: days after issue (calendar or business), then allowed days of the month or week. Set on the **Billing Arrangement** (copied from the **Client**), overridable per **Payor** (SISJURI `FAT_FN_DATAVENC`, `CAD_CLI_DIASVENC`, `CAD_CAS_DIASVENC`).
_Avoid_: Prazo (that is a **Deadline**), vencimento (the date, not the rule), condição de pagamento (the payment method)

**Invoice Template** (pt-BR: Modelo de fatura; es: Modelo de factura):
The layout an **Invoice** and its **Draft Invoice** are printed with: a Telerik Reporting report per language, with optional time detail and cover letter, bound only to the **Invoice Print Model**, never to SQL. Chosen on the **Billing Arrangement**, overridable per **Payor** and per **Pre-bill Batch**. Edited by Tenant administrators in the embedded report designer as a draft that is then published; only the published version prints (LegalDesk 12 "Tipo de relatório").
_Avoid_: Layout (a screen arrangement), relatório (unqualified), report

**Invoice Print Model** (internal; pt-BR UI: Dados da fatura para impressão; es UI: Datos de la factura para impresión):
The documented, versioned data an **Invoice Template** reads to print an **Invoice**, a **Draft Invoice** or a **Pre-bill**'s time detail: built from the **Issuance** and the frozen addressee, every amount already computed by the platform, so a template formats and never computes (`docs/specs/invoices.md` §3.8.2).
_Avoid_: Data source (Telerik's term for how a report gets data), dataset (a **Dashboard** Dataset), view model

**Reissue** (pt-BR: Reemitir; es: Reemitir):
Cancelling one **Invoice** and issuing a new one with a new number and the same amounts, to correct what doesn't change an amount (address, contacts, PO, texts, due date); the new Invoice names the one it replaces (SISJURI `RCR.FATURA_SUBSTITUIDA`).
_Avoid_: Reprint (printing again changes no number), refaturar, substituir (unqualified)

**Issuance** (internal; no UI name):
One issue act of a **Pre-bill**: the Exchange Rates it used and its amounts per Payor, Matter and Item Kind, materialised once; its **Draft Invoices** or **Invoices** point to it, so an issued amount never depends on later code (`docs/specs/invoices.md`).
_Avoid_: Billing Issue (a problem that stops a Pre-bill), emission (that is a Pre-bill's generation)

**Service Tax Invoice** (pt-BR: NFS-e):
The municipal tax document issued for an **Invoice**, as Brazilian law requires.
_Avoid_: Nota fiscal (unqualified), invoice

## E-billing

_Billing Arrangement_, used below, is defined in the Billing section with ADR-0045.

**E-billing** (pt-BR: E-billing; es: Facturación electrónica LEDES):
Sending a **Client**'s **Invoices** as structured files in a **LEDES Format**, with **E-billing Codes** on every line, usually through the Client's **E-billing Vendor** (ADR-0037, ADR-0038).
_Avoid_: Electronic invoice, nota fiscal eletrônica, e-invoicing (these are the **Service Tax Invoice**), faturamento eletrônico, facturación electrónica (unqualified: in Spanish it means tax e-invoicing)

**LEDES Format** (pt-BR: Formato LEDES; es: Formato LEDES):
One published version of the LEDES invoice file standard: 1998B, 1998BI (V2/V5), or LEDES XML E-billing 2.0, 2.1 or 2.2 (`docs/legacy/ledes-formats.md`).
_Avoid_: Layout (a **Layout** is a screen arrangement), LEDES (unqualified, when a version matters), template

**E-billing Vendor** (pt-BR: Plataforma de e-billing; es: Plataforma de e-billing):
The third-party platform a **Client** uses to receive, check and approve outside counsel invoices, such as Legal Tracker, TyMetrix 360°, CounselLink, Collaborati or Brightflag. Kept as product reference data with the settings each one needs (ADR-0038).
_Avoid_: Vendor (unqualified), portal, E-billing Company, Empresa de e-billing (LegalDesk 12's name for a Client's e-billing settings)

**Code Set** (pt-BR: Conjunto de códigos; es: Conjunto de códigos):
A named list of **E-billing Codes** a **Tenant** keeps, such as the UTBMS litigation codes or a Client's own subset. An **E-billing Profile** uses one Code Set (ADR-0037).
_Avoid_: Document, Documento, docpadrão (LegalDesk 12 and SISJURI v11 names), UTBMS (one family of Code Sets), code table

**E-billing Code** (pt-BR: Código de e-billing; es: Código LEDES):
One entry of a **Code Set**, typed as phase, task (under a phase), activity or expense, such as L110 or A102. It is copied as text onto **Time Entries**, expenses and **Invoice** lines.
_Avoid_: Activity Type (the Tenant's own kind of work), UTBMS code (when the set is not UTBMS), task (unqualified)

**E-billing Profile** (pt-BR: Perfil de e-billing; es: Perfil de facturación LEDES):
A **Client**'s e-billing settings: whether e-billing is on, its **Code Set**, required code types, **LEDES Format**, **E-billing Vendor**, IDs and tax IDs. Its **Billing Arrangement** may override any of them, because they apply to a whole **Invoice** (ADR-0045). A **Matter** holds only its client matter ID, and the PO number is the **Payor**'s (ADR-0037).
_Avoid_: E-billing Company, Empresa de e-billing, e-billing configuration (unqualified)

**Timekeeper Classification** (pt-BR: Classificação LEDES; es: Clasificación LEDES):
The LEDES code for a **Professional**'s staff level on e-billing lines, such as PARTNR or ASSOC (LOC 2014 list), mapped from the **Category** of the **Professional Period** of the line's month.
_Avoid_: Category (the Tenant's own seniority class), Classification (that is the English UI label of **Category**), level, PT/AS (former codes, written only when a vendor asks)

**E-billing Mapping** (pt-BR: De-para de e-billing; es: Correspondencia LEDES):
A **Tenant Admin** setting that turns the Tenant's own values into e-billing values: an **Activity Type** into an activity code (with an optional task), an expense type into an expense code, or a **Category** into a **Timekeeper Classification**.
_Avoid_: Relacionamento, RELAC (SISJURI v11 table names), translation

## Currency

**Functional Currency**:
The currency a **Tenant** keeps its books and tax documents in; BRL for every Brazilian **Tenant**.
_Avoid_: Local currency, base currency

**Billing Currency**:
The currency in which a **Client** is charged on fee tables, rates, expenses and **Invoices**; may differ from the **Functional Currency**.
_Avoid_: Foreign currency, moeda do cliente

**Exchange Rate**:
The recorded rate, PTAX from the Central Bank of Brazil by default or one set by the **Tenant**, used to convert between two currencies (a **Billing Currency** and the **Functional Currency**, or two Billing Currencies) on a given date; a **Pre-bill** keeps the rates it used.
_Avoid_: Índice (in SISJURI v11 an índice also covers monetary-correction indexes), quotation, cotação (outside UI text)

**Correction Index** (pt-BR: Índice de correção; es: Índice de reajuste; English UI: Adjustment index):
A published series (IPCA, IGP-M…) or one a **Tenant** keeps, with a value per month, by which fixed amounts are corrected (`docs/specs/billing-methods-m3b.md`, proposed).
_Avoid_: Índice (unqualified), Exchange Rate, TABIND, taxa

**Monetary Correction** (pt-BR: Correção monetária; es: Reajuste por inflación; English UI: Inflation adjustment):
Updating a fixed amount from its base date by a **Correction Index**, or by an **Exchange Rate** pair, at its correction periodicity; computed by the platform when the amount is billed, never typed (ADR-0047 §13c; `docs/specs/billing-methods-m3b.md`, proposed).
_Avoid_: Atualização (unqualified), reajuste in pt-BR UI (Users say correção), VALORATUALIZADO
