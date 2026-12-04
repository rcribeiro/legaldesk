# Spec: Access by Permission (read gates, review authority, built-in Profiles)

**Status:** Accepted 2026-12-01 (product owner), from the permissions audit of 2026-11-30. ADR-0036 (amendment §11 "Every behaviour a Permission"), ADR-0043 (amendment "Leadership is scope, not authority") and ADR-0053 (§3 corrected) decide it; this Spec lists the Permissions, the built-in grants, the gated endpoints and the order of work. Wording follows `GLOSSARY.md` and `docs/terminology.md`; legacy evidence is cited as `file:line` (ADR-0014).

Abbreviations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `O4` = `LD/Banco de dados/Oracle/Instalação LegalDesk 04 - Dados Oficiais.sql`.

## 1. Status and scope

**In:** read Permissions for billing data, billing details of time, Professionals' internal details, Work Groups, Matter origination and full CPFs; per-action Permissions for team review (approve, reject, edit the team's time, unlock the team's periods, unlock one's own periods) replacing the rules "Work Group Leader + `time-entries.record` ⇒ may" and "Administrator Profile ⇒ may unlock own days"; two new built-in Profiles (Coordenador, Gerente jurídico); the grants of every built-in Profile; the migrations that keep everyone's screens; Readiness Scan findings; guard-rail tests.

**Out:** Rates, valuation and Pre-bill amounts (their Permissions are reserved here, §3.1; their Specs gate their reads); Layouts per Profile (ADR-0036 Consequences); the Profiles Pre-load from LegalDesk 12 (`SIS_PERFIL`, not mapped yet; §6).

**In plain words.** What a User may **see** is now decided by their Profile, as what they may **change** already was. A lawyer no longer sees how the firm bills a Client (its Billing Arrangements, Fee Types, the Matter's Billing card), how their own hours are billed (Billable Time, billed-as Professional), colleagues' Categories, the Matter's origination or a Client's full CPF; the billing and administration Profiles do. Reviewing a team's hours is also a Permission: leading a Work Group says **whose** time a User looks after, the Profile says **what** they may do with it. Plain lawyers, paralegals, trainees, secretaries and billing clerks record time; supervising attorneys and practice group leaders approve it. Nothing depends on a Profile's name: every rule is a Permission a Tenant Admin may give to or take from any Profile.

## 2. Terms

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Built-in Profile *Coordinator* (`coordinator`) | Coordenador | Supervising attorney | Coordinador | Leads a team (Work Group): approves, rejects and corrects the team's time. Firms that say "Supervisor" rename it |
| Built-in Profile *Practice group leader* (`practice-group-leader`) | Gerente jurídico | Practice group leader | Gerente jurídico | Heads a practice area: reviews the quality of everyone's time, unlocks periods, sees all time; no billing data |
| Billing details of time | Dados de faturamento das horas | Billing details of time | Datos de facturación de las horas | Billable Time, billed-as Professional, Billing Review state, billing status, on a Pre-bill (§3.3) |

"Gerente" alone collides with finance roles; LegalDesk 12 firms say *Gerente jurídico* or *Gerente de área*. *Coordenador* is the usual LegalDesk 12 firm profile name for team leads (`docs/legacy/timesheet-policies-research.md` §1). en: "Supervising attorney" and "Practice group leader" are the North American law firm titles; es: *Coordinador*, *Gerente jurídico* (South American firms).

## 3. Behaviour

### 3.1 New Permissions

Keys join `Permissions` (`Identity.Contracts`), never renamed (ADR-0036 §4). Labels on the Profiles screen:

| Key | pt-BR | en | es | Lets a User |
|---|---|---|---|---|
| `billing-arrangements.view` | Ver regras de faturamento | View billing arrangements | Ver acuerdos de facturación | read Billing Arrangements (list, detail, history, export), Fee Types, a Matter's Billing card, a Client's E-billing card, the coverage check |
| `time-entries.view-billing` | Ver dados de faturamento das horas | View billing details of time | Ver datos de facturación de las horas | see the billing details of the Time Entries they see (§3.3) |
| `time-entries.approve` | Aprovar horas | Approve time | Aprobar horas | approve, and undo an approval or rejection, on their routes (team, Matter) |
| `time-entries.reject` | Recusar horas | Reject time | Rechazar horas | reject with reasons, on their routes |
| `time-entries.edit-team` | Lançar e alterar horas da equipe | Record and edit team time | Registrar y editar horas del equipo | record, change, delete the time of those they lead, as far as the Work Group's rights allow |
| `time-entries.unlock-team-periods` | Desbloquear períodos da equipe | Unlock team periods | Desbloquear períodos del equipo | create and end Cut-off Unlocks for the Members they lead with the change right (ADR-0042 amendment) |
| `time-entries.unlock-own-periods` | Desbloquear os próprios períodos | Unlock own periods | Desbloquear tus propios períodos | create, list and end Cut-off Unlocks for their own Professional; needs no other Permission |
| `professionals.view-details` | Ver dados internos dos profissionais | View professionals' internal details | Ver datos internos de los profesionales | see a Professional's Category, partner flag, hours per day, Professional Periods and their history, Notes and Custom Fields; read Categories |
| `work-groups.view` | Ver grupos de trabalho | View work groups | Ver grupos de trabajo | read every Work Group; without it, only the groups one belongs to |
| `matters.view-origination` | Ver originação dos casos | View matter origination | Ver originación de los asuntos | see the Originating Professional of Matters (and of Clients, when it ships) |
| `persons.view-tax-ids` | Ver CPF completo | View full CPF | Ver CPF completo | see full CPFs on screen; without it a CPF shows masked (`***.456.789-**`) |
| `billing.view-amounts` | Ver valores de faturamento | View billing amounts | Ver importes de facturación | money on any billing screen, Dataset or export (ADR-0041, Pre-bill) |
| `rates.view` | Ver valores de hora | View rates | Ver tarifas | Rate Tables, Matter Rate Terms and Rate Rules (ADR-0039) |
| `rates.edit` | Alterar tabelas e exceções de honorários | Edit rates and rate exceptions | Editar tarifas y excepciones | change Rate Tables, Matter Rate Terms and Rate Rules (`rates-and-valuation.md` §3) |

The Spec keys of `time-review-by-matter.md` §3.10 (billing review set) are unchanged; only their built-in grants are corrected (that Spec, §3.10).

### 3.2 Built-in Profiles and their Permissions

Columns: Adm = Administrador (has everything, always), Sóc = Sócio revisor, Ger = Gerente jurídico (new), Coo = Coordenador (new), Adv = Advogado, Paralegal, Estagiário, Sec = Secretariado, Fat = Faturista, AdmF = Administrador de faturamento, Fin = Administrador financeiro, RO = Somente consulta. ✓ granted; – not; *existing* = already granted today.

| Permission | Sóc | Ger | Coo | Adv | Sec | Fat | AdmF | Fin | RO |
|---|---|---|---|---|---|---|---|---|---|
| `billing-arrangements.view` | ✓ | – | – | – | – | ✓ | ✓ | ✓ | – |
| `billing-arrangements.edit`, `.fee-types` | – | – | – | – | – | as today | as today | – | – |
| `billing-issues.view` (#111) | ✓ | – | – | – | – | ✓ | ✓ | – | – |
| `time-entries.view-billing` | ✓ | – | – | – | – | ✓ | ✓ | – | – |
| `time-entries.view-all` | *existing* | ✓ | – | – | – | *existing* | ✓ (ADR-0053) | – | – |
| `time-entries.record` | *existing* | ✓ | ✓ | *existing* | *existing* | *existing* | – | – | – |
| `time-entries.record-for-others` | – | – | – | – | *existing* | *existing* | – | – | – |
| `time-entries.approve`, `.reject` | ✓ | ✓ | ✓ | – | – | – | – | – | – |
| `time-entries.approve-any` | *existing* | ✓ | – | – | – | – | – | – | – |
| `time-entries.edit-team` | ✓ | ✓ | ✓ | – | ✓ | – | – | – | – |
| `time-entries.unlock-team-periods` | ✓ | ✓ | ✓ | – | – | – | – | – | – |
| `time-entries.unlock-periods`, `.manage-reclassification` | *existing* | ✓ | – | – | – | *existing* | – | – | – |
| `time-entries.unlock-own-periods` | – | – | – | – | – | – | – | – | – |
| billing review set (`time-review-by-matter.md` §3.10) | ✓ | – | – | – | – | – | – | – | – |
| `time-entries.set-billable`, `.change-billed-as` | *existing* | – | – | – | – | *existing* | `set-billable` *existing* | – | – |
| `professionals.view-details` | ✓ | ✓ | – | – | – | ✓ | ✓ | ✓ | – |
| `work-groups.view` | ✓ | ✓ | ✓ | – | – | – | – | – | – |
| `matters.view-origination` | ✓ | – | – | – | – | ✓ | ✓ | ✓ | – |
| `persons.view-tax-ids` | – | – | – | – | – | ✓ | ✓ | ✓ | – |
| `billing.view-amounts`, `rates.view` (`rates-and-valuation.md` §3) | ✓ | – | – | – | – | ✓ | ✓ | ✓ (amounts) | – |
| `rates.edit` (`rates-and-valuation.md` §3) | – | – | – | – | – | ✓ | ✓ | – | – |
| `prebills.review-own` (`prebill-review.md` §3.13; owner 2026-12-04) | ✓ | ✓ | ✓ | – | – | – (`review-edit`) | – (`review-edit`) | – | – |

Why:
- **Advogado, Paralegal, Estagiário and Secretariado don't approve or reject** (owner, 2026-12-01), nor does the **Faturista**: billing corrects what it bills through the billing review and the Pre-bill, not the quality of the record. A lawyer who leads a Work Group sees the team's time (the group's See right) and approves only with a Profile that holds `approve`/`reject`: the Tenant gives them Coordenador or edits Advogado.
- **Sócio revisor keeps the billing review** (ADR-0053). Gerente jurídico and Coordenador review quality only and never see billing data: lawyer-managers don't learn how hours are billed.
- **Secretariado** keeps recording for the people it assists and corrects their time through Work Groups (`edit-team`); it no longer sees every partner's hours (§3.4).
- **Administrador financeiro** reads billing data and full CPFs (receivables, NFS-e) but no time.
- **Somente consulta** stays empty: it consults Clients and Matters without the gated fields and cards.
- The two new Profiles are editable seeds; neither is the default.

### 3.3 What each read gate hides

A gate hides data **on the server**: the field is absent (null) from the API, its list filter and sort are refused (422 `field-not-permitted`, as LegalDesk 12's `SensitiveQueryGuard`, `LD/.ia/lgpd.md`), its export column is dropped, its Dataset dimensions and measures are refused, and the history text omits it. A card or menu whose data is gated is not rendered nor fetched; the page around it is never refused.

| Gate | Hidden without it |
|---|---|
| `billing-arrangements.view` (or `.edit`, `.fee-types`) | `GET /api/billing-arrangements`, `/{id}`, `/{id}/history` and its export; `GET /api/fee-types`, `/{id}` and export; `GET /api/matters/{id}/billing-coverage` and the Matter's Billing card; `GET /api/clients/{id}/ebilling-profile` and the Client's E-billing card (`/api/time-entries/ebilling-context` stays open: the Timesheet needs it); `GET /api/billing-issues/coverage-check/{id}` (also `billing-issues.view`); menu Faturamento › Regras de faturamento; Dashboard Datasets with billing data |
| `time-entries.view-billing` | on every Time Entry the User sees, own included: Billable Time and "follows" flag, billed-as Professional, Billing Review state, billing status (Unbilled / Billed / Written off), on a Pre-bill, fixed-fee reviewed; the billing kind rows of the approval history; Dataset dimensions `billable`, `billingStatus`, `onPreBill` and measure `billableMinutes`; Widget `time.unbilled` (also needs `view-all`). **Kept for everyone:** the plain billable flag (Cobrável) on the entries they see, read-only, as LegalDesk 12's Timesheet shows it to the lawyer (`LD/.ia/manual-advogado/index.html:289`, Timesheet — Lançamento, field "Cobrável": "Vem marcado como cobrável por padrão"); and a `locked` flag with a neutral reason ("já faturado ou em pré-fatura" becomes "bloqueado pelo faturamento") so a User knows why an entry can't change |
| `professionals.view-details` | Category, partner flag, hours per day, Periods and history, Notes, Custom Fields of Professionals (list, detail, history, export, filters); `GET /api/professional-categories`. The directory (initials, name, bar number, office, practice group, status) stays open; the Responsible Partner picker still filters by partner or reviewer on the server without returning the flag |
| `work-groups.view` (or `.manage`) | groups the User doesn't belong to (list, detail, history, export); members' groups read-only for the rest |
| `matters.view-origination` | Originating Professional on Matters (list column, filter, sort, export, detail, history text); Client origination when it ships. Responsible Partner, Requesting Professional and Matter Reviewer stay visible |
| `persons.view-tax-ids` | full CPF on screen (Clients list and detail, Person pickers, Payors); masked as the export already is. CNPJ is public and never masked. Editing a CPF needs the edit Permission and shows it in full to that editor only while typing a new one |

**Billable Time on the Timesheet.** ADR-0053's Tenant Setting `timeExpense.showBillableTimeOnTimesheet` (LegalDesk 12 `TIMESHEET_EXIBIR_TEMPO_REVISADO`, "apenas informativo", `LD/.ia/manual-advogado/index.html:289`) now means: when on, each User also sees the Billable Time **of their own entries** on the Timesheet, read-only, without `view-billing`. Off (default), only `view-billing` holders see it. Billed-as and billing status always need `view-billing`.

### 3.4 Team authority (replaces hard-coded rules)

| Action | Before | Now |
|---|---|---|
| Approve, undo (team route) | Leader of the worker on the day + `time-entries.record` | Leader on the day + `time-entries.approve` |
| Reject (team route) | same | Leader on the day + `time-entries.reject` |
| Revisão de horas list and menu | `record` or `approve-any` | `approve`, `reject` or `approve-any` |
| Record, change, delete a team member's time | `record` + the Work Group right | `edit-team` + `record` + the Work Group right |
| Cut-off Unlock for a led Member | `record` + Leader with the change right, no mutual unlocking | `unlock-team-periods` + the same Work Group conditions |
| Cut-off Unlock of one's own Professional | Active Profile is the Administrator | `unlock-own-periods` alone (owner, 2026-12-01: no other unlock Permission or Work Group needed); it also lists and ends one's own unlocks |
| See everyone's time | `view-all`, `record-for-others` or `approve-any` | `view-all` or `approve-any`. `record-for-others` records for any active Professional and shows the entries the User recorded for others, plus their own and their Work Group scope; the Timesheet's Cut-off status for a Professional they record for shows that Professional's closes and unlocks |

Refusals: missing Permission 403 `approval-not-permitted` (approve/reject), `team-edit-not-permitted`, `unlock-not-permitted`; no route 403 `not-your-team` (as built). The privileged-Profile guard (ADR-0036 §6) and the Keycloak `tenant-admin` bootstrap (§2) stay: they are safeguards, not business roles.

**Work Group editor.** Shows, per group with the time-entries purpose, the Leaders whose Profiles (any they hold) grant neither `approve` nor `reject`: "Lideram o grupo mas não podem aprovar: Bruno (Advogado)". The Work Groups and Profiles Feature Guides explain the split.

### 3.5 Migrations (Identity)

One migration per step, both providers, history rows by `system`, following `AdminProfilesSeed` and `RegistersAndBillableDefaultsSeed`:
- **New built-ins** (`coordinator`, `practice-group-leader`): inserted `WHERE NOT EXISTS built_in_key`; on a name clash the name gets " (LegalDesk)".
- **Grants to built-ins**: rows whose `built_in_key` still exists, `NOT EXISTS` the permission (a Tenant that removed a built-in or already granted it is untouched). Nothing is revoked from a built-in Profile in this Spec; if a later step must revoke, it does so only on Profiles nobody edited since they shipped (pristine test on `access_change`).
- **New view Permissions keep everyone's screens**: each is also granted to every Profile, **built-in or custom**, that already holds a Permission to edit the same data: `billing-arrangements.view` ← `billing-arrangements.edit`, `.fee-types`; `time-entries.view-billing` ← `set-billable`, `change-billed-as` and the billing review set; `professionals.view-details` ← `professionals.manage`; `work-groups.view` ← `work-groups.manage`; `matters.view-origination` ← `matters.edit`; `persons.view-tax-ids` ← `clients.edit`, `clients.export-tax-ids`, `persons.merge`, `professionals.manage`.
- **Approve/reject** are new keys granted to Sócio revisor, Gerente jurídico and Coordenador only. Leaders whose Profile has `record` but not `approve` stop approving: the migration does not compensate silently; the Readiness Scan and a Tenant Admin banner on Perfis list them (§3.6). `edit-team` and `unlock-team-periods` likewise.
- Each Down appends compensating history rows and removes exactly what its Up granted; a second Down changes nothing.
- **Read gates for the new built-ins**: `work-groups.view` (Coordenador, Gerente jurídico) and `professionals.view-details` (Gerente jurídico) are granted by step 6's migration together with those keys, to the rows whose `built_in_key` still exists.
- **Profiles screen banner**: Tenant Admins see, at the top of Administração › Perfis, the Leaders of active time-entries groups who can't approve or unlock their team's time with any Profile they hold (`GET /api/work-groups/leaders-without-permissions`, `profiles.manage` or `work-groups.manage`; at most 100 listed, with the total).

### 3.6 Readiness Scan findings (Migration Report, Time & Expense and Identity)

Reported by the Work Groups Pre-load step for each active time-entries group (warnings, with the legacy group id; texts in `features/migration-report/messages.ts`), and live on the Profiles screen (§3.5):
- `work-group-leader-cannot-approve`: a Leader whose sign-in holds no Profile with `approve`, `reject` or `approve-any` (or has no sign-in).
- `work-group-leader-cannot-edit-team`: the group gives Leaders rights over members and a Leader holds no Profile with `edit-team`.
- `work-group-leader-cannot-unlock`: the group gives Leaders the change right and a Leader holds no Profile with `unlock-team-periods` or `unlock-periods`.
- `work-group-leader-default-profile`: a Leader whose sign-in was given no Profile (acts with the default).
- `recordsForOthersUnscoped` (step 4; a total of the Work Groups step, a count only): Users holding `record-for-others` without `view-all` or `approve-any` who lead no active time-entries group (they will see only what they record).
- `reviewer-without-billing-review` (`time-review-by-matter.md` plan step 4): Responsible Partners, Matter Reviewers and Other Reviewers whose Users hold no Profile with `time-entries.billing-review` (ADR-0053 Consequences).
Codes and counts only, with legacy ids; never personal data (ADR-0025).

### 3.7 Small fixes (same audit)

- `GET /api/persons?taxId=` needs `clients.edit`, `matters.edit`, `professionals.manage`, `billing-arrangements.edit` or `persons.merge` (its callers); `GET /api/persons/cnpj/{cnpj}` needs `clients.edit`, `billing-arrangements.edit` or `professionals.manage` (cost of the external call).
- `GET /api/data-issues/record/{entity}/{id}` asks the owning module whether the caller may read the record (`IDataIssueRecords.CanReadAsync`); 404 otherwise; an issue on a gated field (billing, origination, CPF) needs that field's Permission.
- Every `IListExportSource.Permissions` equals its list endpoint's read gate (test).
- Only Identity's bootstrap (and the Export's sign-in record) reads `LegalDeskRoles` or `IsInRole`; `ActsAsAdministrator` only in Identity (architecture test).

### 3.8 Audit

Permission grants by migration and by Tenant Admins are `access_change` rows, as today. A refused read is not logged (it returns 403/404/422 like any refusal).

## 4. Volumes and performance

**Expected volumes per Tenant:**
| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `profile` | 10–20 | 60 | 150 |
| `profile_permission` | 200 | 1,500 | 5,000 |
| `tenant_user` | 50–300 | 3,000 | 6,000 |
| `work_group_member` | 200 | 5,000 | 15,000 |
| `time_entry` | 500,000 | 5 million | 25 million |
| `matter` | 20,000 | 300,000 (mass litigation) | 2 million |

**Queries and indexes:** Permissions come from `IAccess`, resolved once per request from the Active Profile (indexed by `profile_id`); no new query per record. Read gates are endpoint requirements or a projection choice (fields set to null in the same query, or columns left out of the SELECT/export); filter and sort refusals happen before any query. Team authority uses the existing Work Group checks (`TeamAuthority`, indexed by Professional and group). Data Issues per record adds one keyed lookup through the owning module (`CanReadAsync` on one id: the module's primary key and its scope predicate). `record-for-others` scope adds `OR created_by = @me` to the Time Entry list predicate: served by a new index `(created_by, day)` on `time_entry` (both migrations, `RecordedByIndex`: CONCURRENTLY on PostgreSQL and ONLINE on Oracle, safe to run again, as `UnbilledTimeIndexWithBillableTime`) because Secretaries list by day. Migrations are `INSERT … SELECT` over `profile` (< 150 rows). Readiness Scan: one pass over active Work Group memberships (≤ 15,000) and the Matter review route's distinct Professionals (≤ 6,000), joined in memory with Users' Profiles (≤ 6,000 × few).

**Pagination:** each list keeps its keyset pagination. The Users list (Perfis › Usuários) pages by sign-in name (`after` = the last sign-in name shown, the primary key's order) and the access History newest first by `(occurred_at, id)` (index `ix_access_change_occurred_at_id`, migration `AccessChangeKeyset`; the history only grows): both keyset pages, never OFFSET (ADR-0048), counting the total on the first page only (or `count=true`), with query budgets `GET /api/access/users (a later page)` and `GET /api/access/changes (a later page)`. The Readiness Scan reports counts plus at most 200 examples per finding.

**Memory per request:** unchanged on the server (the same pages); the browser fetches less (no Billing card or E-billing card without the gate). The Readiness Scan holds ≤ 21,000 small rows (< 5 MB).

**Time and timeouts:** read gates add no measurable time (< 1 ms per request); Data Issues per record + 1 keyed query (< 5 ms). Readiness Scan findings < 2 s at the largest Tenant, in the worker with the other findings. Migrations < 1 s per Tenant.

**Load on others:** none beyond the Time Entry list's new predicate for Users with `record-for-others` and without `view-all` (Secretaries only); others' plans are unchanged.

**How it is tested:** API tests per gated endpoint × built-in Profile (`SensitiveEndpointMatrixTests`, table-driven: Advogado and Somente consulta refused or fields absent; the granted Profiles see them), with field presence, filter/sort 422 and export columns; team authority tests (Advogado Leader 403 on single and bulk approve/reject, Coordenador Leader 200, Coordenador non-Leader `not-your-team`, unlock by Advogado Leader 403, own unlock without `unlock-own-periods` 403); migration tests (built-ins and a custom Profile with the edit key get the view key; a removed built-in is untouched; Down restores); `ExportSourceParityTests`; architecture test on roles; e2e: Advogado opens a Matter without the Billing card, has no Regras de faturamento menu; the Timesheet shows Cobrável but no Billable Time. CI runs PostgreSQL and Oracle. Time Entry list with the `record-for-others` predicate on the performance suite's 5-million-entry Tenant: first page < 300 ms.

## 5. Acceptance Examples

Synthetic Tenant. Users: `bruno.lawyer` (Advogado; Professional BF), `diego.partner` (Advogado; Leader of Work Group "Contencioso", BF Member, rights record/change), `carla.partner` (Sócio revisor), `cora.coord` (Coordenador; Leader of "Tributário", Member EF), `gina.manager` (Gerente jurídico), `sara.secretary` (Secretariado; Leader of "Secretaria do Dr. Diego" with record/change, Member DF), `fatima.billing` (Administrador de faturamento), `fabio.clerk` (Faturista), `filipe.finance` (Administrador financeiro), `rita.readonly` (Somente consulta). Client "Empresa Fictícia Ltda" (CNPJ), Client "João Fictício" (CPF 123.456.789-09), Matter M1 with a Billing Arrangement "Hora + êxito", Originating Professional CF.

1. **Arrangements hidden.** `bruno.lawyer` `GET /api/billing-arrangements`: 403; the menu has no Regras de faturamento; M1's page opens without the Billing card and no request to `billing-coverage`. `rita.readonly`: same. `carla.partner`, `fabio.clerk`, `filipe.finance`: 200. Export by `bruno.lawyer`: 403.
2. **Fee Types and E-billing.** `bruno.lawyer` `GET /api/fee-types`: 403; the Client's page has no E-billing card; the Timesheet still loads `ebilling-context`.
3. **Custom Profile keeps its screen.** A Tenant Profile "Contratos" with `billing-arrangements.edit` before the migration has `billing-arrangements.view` after it, with a history row by `system`.
4. **Advogado Leader can't approve.** `diego.partner` approves BF's entry: 403 `approval-not-permitted`; bulk: every item `approval-not-permitted`; he still sees it (See right). Revisão de horas is not in his menu.
5. **Coordenador approves the team only.** `cora.coord` approves EF's entry: 200; BF's: `not-your-team` (or 404 when not visible).
6. **Faturista doesn't approve.** `fabio.clerk` (view-all) approves BF's entry: 403 `approval-not-permitted`.
7. **Gerente jurídico.** `gina.manager` approves BF's entry (`approve-any`): 200; opens BF's entry: no Billable Time, no billed-as, plain Cobrável shown.
8. **Billing details.** `bruno.lawyer` `GET` his own entry: `billable` present, `billableMinutes`, `billedAsProfessionalId`, `billingStatus`, `onPreBill`, `billingReviewStatus` absent; `?filter=billingStatus:eq:Billed`: 422 `field-not-permitted`; export has no billing columns. With `showBillableTimeOnTimesheet` on: his own `billableMinutes` present. `carla.partner`: all present.
9. **Dashboard.** `bruno.lawyer` adds a Widget on `time-entries` with dimension `billingStatus`: refused; `time.unbilled` is not in his catalogue.
10. **Secretary scope.** `sara.secretary` lists time: her own, DF's (group See right) and the entries she recorded for others; not CF's. She records for CF (`record-for-others`): 201, and then sees that entry. She corrects DF's entry: 200 (`edit-team` + change right).
11. **Advogado Leader can't edit or unlock the team.** `diego.partner` changes BF's entry: 403 `team-edit-not-permitted`; creates a Cut-off Unlock for BF: 403 `unlock-not-permitted`. `cora.coord` for EF: 201.
12. **Own unlock.** `carla.partner` (`unlock-periods`) unlocks her own October: 403 (`unlock-own-periods` missing); the Administrator: 201.
13. **Professionals.** `bruno.lawyer` `GET /api/professionals`: no `category`, `partner`, `dailyHours`; `sort=category`: 422; `GET /api/professional-categories`: 403. `filipe.finance`: present.
14. **Work Groups.** `bruno.lawyer` `GET /api/work-groups`: only "Contencioso", read-only. `cora.coord`: all.
15. **Origination.** `bruno.lawyer` `GET /api/matters`: no `originatingProfessional`; `sort=originatingProfessional`: 422; export without the column. `fabio.clerk`: present.
16. **CPF.** `bruno.lawyer` opens "João Fictício": CPF `***.456.789-**`; "Empresa Fictícia Ltda": CNPJ in full. `fatima.billing`: full CPF. `bruno.lawyer` `GET /api/persons?taxId=12345678909`: 403.
17. **Data Issues per record.** `bruno.lawyer` `GET /api/data-issues/record/time-entry/{CF's entry}`: 404; for his own entry: 200 without issues on billing fields.
18. **Readiness Scan.** The scan lists `leader-cannot-approve` for "Contencioso" (DF, Advogado) and `records-for-others-unscoped` 0 (Sara leads a group).

## 6. Pre-load (LegalDesk 12)

No Profiles Pre-load yet. When it ships, LegalDesk 12 profiles become Tenant Profiles one to one with **no** grants inferred; the Readiness Scan proposes grants from evidence: profiles with the *Revisão de Timesheet* actions (`O4:2418-2470`) → `approve`/`reject`; with Contratos/Faturamento menus (`MenuPerfil`) → `billing-arrangements.view`; with `SIS_DICIONARIO_SENSIVEL` rows (`LD/.ia/lgpd.md`) → which read gates to withhold.

## 7. Open questions

None open. Decided by the product owner on 2026-12-01: every behaviour a Permission; the two new built-ins; who approves (not Advogado, Paralegal, Estagiário, Secretariado, Faturista); leadership is scope; timekeepers see only the plain billable flag of their entries (checked against LegalDesk 12, §3.3); CPF masked on screen without `persons.view-tax-ids`; migration grants as §3.5. Answered on 2026-12-01:
- **Billable Time on one's own Timesheet depends on the role**: the Tenant Setting `timeExpense.showBillableTimeOnTimesheet` (ADR-0053, #117) is replaced by a Permission, `time-entries.view-own-billable-time` (pt-BR "Ver o tempo revisado das próprias horas"; en "View billable time of own time"; es "Ver el tiempo facturable de tus propias horas"), granted per Profile. Pre-load: LegalDesk 12's `TIMESHEET_EXIBIR_TEMPO_REVISADO` on grants it to the migrated Profiles. Built in step 5, after #117. §3.3's paragraph "Billable Time on the Timesheet" is superseded by this.
- `record-for-others` shows the entries the User recorded (step 4), LegalDesk 12's `USUARIO_INCLUSAO` included.
- **Administrador financeiro keeps billing reads and full CPFs** (LGPD art. 7, II, and art. 11, II, a: compliance with a legal obligation, NFS-e and receivables); full-CPF reads in exports stay audited as Exports are today (ADR-0048).
- **Demo Users** for Coordenador (leads a demo Work Group) and Gerente jurídico, and automated tests per role: an API matrix of key endpoints × every built-in Profile, and an e2e smoke per demo User (sign in, landing page, one allowed and one forbidden action).

## 8. Delivery plan (PR-sized, in order)

Each step: both migrations where it touches the schema, labels in three languages, the Profiles (and affected) Feature Guides, API tests per gated endpoint and relevant Profile.

1. **Docs** *(internal)*: this Spec, ADR-0036 amendment §11, ADR-0043 and ADR-0042 notes, ADR-0053 §3 and `time-review-by-matter.md` §3.10 corrected, glossary.
2. **`billing-arrangements.view`** *(feature)*: §3.3 first row; migration `BillingArrangementsView`. Examples 1–3.
3. **Team review Permissions and the two built-ins** *(feature)*: `approve`, `reject`, `edit-team`, `unlock-team-periods`, `unlock-own-periods`; `TimeApprovalService`, `CutoffExceptionService`, `TimeEntryService` refusals; Coordenador and Gerente jurídico; nav; Work Group editor warning; Readiness Scan findings of §3.6. Migration `TeamReviewPermissions`. Examples 4–7, 11, 12, 18.
4. **Secretariado scope** *(fix)*: `TimeEntryScope`; index `(created_by, day)`. Example 10.
5. **`time-entries.view-billing`** *(feature)*: field omission, 422, export, history, Dataset field-level gate (`DatasetField.RequiresPermission`), `time.unbilled`. Example 8, 9.
6. **`professionals.view-details` and `work-groups.view`** *(feature)*. Examples 13, 14.
7. **`matters.view-origination`** *(feature)*. Example 15.
8. **CPF masking and small fixes** *(feature)*: `persons.view-tax-ids`, persons lookups, Data Issues per record, coverage-check. Examples 16, 17.
   Built (owner brought it forward on 2026-12-01): `persons.view-tax-ids` masks CPFs in every Client and Person response (list, detail, saves, merge candidates, person lookup, Person API, invoice contacts, payor candidates), refuses `taxId` filter/sort (422 `field-not-permitted`, as every gated list field now, exports included) and CPF search (Clients search, the Matter picker, Person search behind payor and Professional candidates match CNPJs only, the 8-digit CNPJ root included), keeps the stored CPF when the masked value is saved back (Client, Person and merge saves); `GET /api/persons?taxId=` needs a registering Permission and, for a CPF, view-tax-ids, as do merge candidates by CPF; a duplicate CPF on save is refused without naming its holder. Data Issues: an invalid or shared legacy CPF (`invalid-tax-id`, `possible-duplicate`) is masked in the record's issues, the list and its export, whose `legacyValue` filter and sort are refused without view-tax-ids; a Person's label in the list always shows the CPF masked. Grants by migration `GrantViewTaxIds`: Faturista, Adm. de faturamento, Adm. financeiro and every Profile with `clients.edit`, `clients.export-tax-ids`, `persons.merge` or `professionals.manage`; Adm. financeiro also gets `clients.export-tax-ids`.
9. **Guard rails** *(internal)*: `SensitiveEndpointMatrixTests`, `ExportSourceParityTests`, the roles architecture test.
10. **Reserved Permissions** *(internal)*: `billing.view-amounts`, `rates.view` named in ADR-0039/0041 and the rates Spec.
