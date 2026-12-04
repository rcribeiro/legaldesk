# Workflow Templates: a starting set of Profile grants and template-eligible Tenant Settings, chosen per Tenant

**Status:** Accepted 2026-12-04. Decided by the product owner on 2026-12-04 (option A: "Workflow Templates, chosen when a Tenant is set up and changeable later"); the owner answered the Spec's questions O1-O7 the same day (`docs/specs/workflow-templates.md` §7). Two Spec items stay open (O8 expenses grants of the administrator Profiles, O9 a Spec/code drift on `prebill-batches.view-all`); neither changes this decision.

**Extends:** ADR-0036 (Profiles and Permissions: a template is one more way a Tenant Admin changes the built-in Profiles' grants, recorded like any other change) and ADR-0044 (Tenant Settings: applying a template publishes one configuration version with its Settings). **Follows:** ADR-0009 (configuration, never per-customer code), ADR-0019 (versioned configuration), ADR-0013 and ADR-0046 (Feature Guides).

## Context

Law firms bill in two broad ways, and the platform's built-in Profiles fit only one of them.

- **A structured firm** has billing staff. The Faturista generates Pre-bills. Each partner reviews the Matters they are responsible for, often several on one Pre-bill, hands a Matter to another partner, or asks a senior lawyer for a second review. Billing staff then issue the Draft Invoices and Invoices. The built-in Profiles of ADR-0036 §5, §10 and §11, and the grants in `access-by-permission.md` §3.2, `prebill-review.md` §3.13, `invoices.md` §3.13 and `expenses.md` §3.13, describe this firm.
- **A very small firm** has no billing staff. Its lawyers and partners record and review their own time, generate and review Pre-bills, issue Draft Invoices and Invoices, and will later record payments and run collections. Review is often optional, or done by the same person who generates the Pre-bill. Today such a firm must tick dozens of Permissions on Sócio revisor and Advogado by hand (more than 40 Permissions over 6 screens of the Profile editor) and find the few Settings that matter. A new firm that has to run "alone, guided by the Setup Checklist" (PLAN, MVP month 2) can't be expected to do that.

LegalDesk 12 has no such presets: every customer builds its profiles by hand (`SIS_PERFIL`, ADR-0036 Context), and consultants configure each installation. SISJURI v11 hard-codes its billing flow and gives access by menu. Neither is a model to copy here.

The owner asked for presets that a Tenant chooses when it is set up and may change later, with any Permission or Setting still editable afterwards, and with **no code branch per firm type** (ADR-0009).

## Decision

1. **A Workflow Template is data, not code.** It is a named, versioned file in the repository that states:
   - its **scope**: the Permissions it governs (§4);
   - for each **built-in Profile**, identified by `built_in_key` (never by name, which the Tenant may change), the exact set of in-scope Permissions it grants;
   - the value of each **template-eligible Setting** it governs: Tenant Settings that a module has declared eligible for templates (§4);
   - its names and descriptions in pt-BR, en and es, for the setup screen and the Feature Guide.
   No code reads which template a Tenant chose. Every behaviour still comes from the Active Profile's Permissions (ADR-0036 §3-§4) and from Tenant Settings (ADR-0044). A Tenant that ticks the same Permissions and Settings by hand behaves exactly like one that applied the template. An architecture test forbids any code path other than the Workflow Templates Feature from reading the applied template's key.

2. **Applying a template is one audited change of the Tenant's data, never a silent one.**
   - **Preview.** The platform compares the template with the Tenant's current state. For each built-in Profile it lists the in-scope Permissions to add and to remove, and for each template-eligible Setting its current and new value. Each item says whether it is a **custom change** (a Spec term, *ajuste do escritório*): a value the firm chose rather than a template or a migration (§3).
   - **Confirm.** The Tenant Admin confirms the items to apply. Additions, removals and Setting changes that are not custom changes are selected by default. **Custom changes are never selected by default**: the Tenant Admin must select each one to undo it. Nothing outside the template's scope changes. No custom Profile changes, and Users' Profiles don't change.
   - **Apply.** One database transaction writes the grants (Identity, through `IProfileGrants`, which enforces the same rules as the Profiles screen: the privileged-Profile guard of ADR-0036 §6, view follows edit, each touched Profile's version incremented, the same lock order) and publishes one configuration version holding only the Setting changes (ADR-0044 §1). It increments the access generation once (ADR-0036 §3), so the new grants take effect on every instance at the next request. It records an application row: template key and version, who applied it and when, the items applied and declined, and the resulting in-scope state. The Configuration module runs the application and calls Identity through a contract that enlists in its transaction, as `IPrebillItems` does in Time & Expense.
   - **Stale.** The confirmation carries the versions read: the Profiles' versions, the access generation and the configuration version. If anything changed since the preview, the apply is refused with 409 `stale` and the preview is shown again.
   - **Audit.** Each Profile change is an `access_change` row and each Setting change a `tenant_setting_change` row, as today. Both are attributed to the Tenant Admin, with the source `workflow-template:<key>@<version>`, so the Profiles history and the Settings history say why each change happened. The application rows form an append-only list on the template screen.
   - Applying the same template again with every item accepted leaves nothing to change: the second preview is empty. Switching templates follows the same flow. Every change the switch makes is listed before anything is written.

3. **"Custom change" is decided by a recorded baseline per item, never by parsing history text.** A baseline row per in-scope grant of each built-in Profile and per template-eligible Setting holds the value the platform last set and where it came from:
   - an **application** records the items it applied (`template`); an item the Tenant Admin left unticked keeps its old baseline;
   - the **Pre-load** records each template-eligible Setting it maps from a legacy preference (`preload`), whatever the value, even one equal to the default;
   - an item with **no row** (a Tenant that never applied a template, or a Permission that entered the scope after the last application and was granted by its migration per ADR-0036 §4) has as baseline Faturamento centralizado's value in the current release for a grant, which is what the migrations grant, and the Setting's default for a Setting.
   An item is a custom change when its baseline came from the Pre-load, or when its current value differs from the baseline. So a migrated legacy choice is never overridden by default, even when it equals the default, and a grant made by a migration is never mistaken for a firm adjustment. Profiles and Settings are small (≤ 150 Profiles, ≤ 5,000 grants, ≤ 3,000 baseline rows per Tenant), so the comparison runs in memory in milliseconds.

4. **What a template may and may not contain.**
   - **May:** in-scope Permission grants for built-in Profiles. In-scope means the Permission families of the billing flow: billing reads (`billing-arrangements.view`, `billing.view-amounts`, `rates.view`, `time-entries.view-billing`, `billing-issues.view`), the registries a small firm keeps itself (`clients.edit`, `matters.edit`, `billing-arrangements.edit`, `billing-arrangements.fee-types`, `rates.edit`), `prebill-batches.*`, `prebills.*`, the time-review and billing-review actions in `time-entries.*`, `expenses.*` except `expense-types.manage`, `draft-invoices.*`, the operational `invoices.*`, and, when they ship, the operational `payments.*` and `receivables.*`. It may also contain values of Tenant Settings that their module declares **template-eligible** in its `ITenantSettingsProvider`, validated by that module as any Settings change is.
   - **May not:** code, Conditions or Formulas; new Permissions or Settings, since a template only uses those that exist; changes to the Administrator, which always has every Permission (ADR-0036 §5); custom Profiles; Users' Profiles or the default Profile; creating, renaming or deleting Profiles; Permissions outside the scope, such as administration, registries outside the billing flow (`invoice-series.manage`, `invoice-templates.manage`, `expense-types.manage`, `ebilling.manage`), timesheet exemptions, privacy reads (`persons.view-tax-ids`, the `clients.export-*`) and Cut-off unlocks; Settings that are firm policy rather than billing flow, such as the Billing Increment, the Cut-off, numbering and rounding; and any business rule. The rules that protect billing stay rules for every Tenant: no billing action on one's own time outside one's Matter route (ADR-0053 §6), never the billed-as Professional of one's own time (ADR-0036 §8), no approving one's own expense (`expenses.md` §3.3), and the forward, issue and lock guards. A template only says **who** may act, never **what** an act does. In particular, Pre-bills with expenses are generated, reviewed, forwarded and issued by the same path as fee Pre-bills in every template, and no template sets an expense-specific rule or the expense approval Setting (owner, 2026-12-04).
   - A Permission or Setting the scope doesn't name is never touched. Every Permission in the catalogue is either in a template's scope or on that template's explicit out-of-scope list. A test fails when a new Permission is in neither (§7), so the PR that adds a Permission decides its grant in every template.

5. **The first two templates** (full grant tables in the Spec, §3.2-§3.3):
   - **Faturamento centralizado** (en *Centralized billing*, es *Facturación centralizada*), key `centralized-billing`. Its grants are exactly the built-in grants that the migrations seed today; keys not shipped yet carry the grants their Specs decided, as pending. A new Tenant that chooses it changes nothing, and an existing Tenant that applies it gets back the shipped defaults, except for its custom changes, which stay unless the Tenant Admin selects them.
   - **Escritório enxuto** (en *Small firm*, es *Estudio pequeño*), key `small-firm`. Sócio revisor and Advogado get the generation, review, forward, Draft Invoice and Invoice Permissions, and the billing reads they need for them. Only the Sócio revisor gets the irreversible or firm-wide ones (cancel an Invoice or a Pre-bill, change rates and Billing Arrangements). The other built-in Profiles keep the Faturamento centralizado grants, so a small firm with one secretary or one billing clerk still works.

6. **Choosing and changing.**
   - A Tenant Admin (`profiles.manage` and `configuration.manage`, both needed because the template changes Profiles and Settings) chooses a template on the first step of the Setup Checklist. Until the Setup Checklist ships, a banner on Início offers the choice to Tenant Admins of a Tenant with no application.
   - Later, the choice is under **Administração › Modelo de operação**. A Tenant that never chooses keeps the seeded grants, which are Faturamento centralizado.
   - A template never grants `profiles.manage` and never changes the Administrator Profile. But a Tenant may have added `profiles.manage` to a built-in Profile in scope, which makes it privileged (ADR-0036 §6). Its items are then applied only by a User whose Active Profile is the Administrator; anyone else sees them disabled with the reason, and an apply that includes them is refused with 403 `administrator-only`.

7. **New templates and new versions are added like code.** Each template is a JSON file under `src/Platform/Configuration/WorkflowTemplates/` with a JSON Schema. It is reviewed in a PR with the Spec table it implements and released with the platform (ADR-0018). Releasing a changed template increments its `version`. A Tenant whose last application used an older version sees, on the template screen and in a Notification to its Tenant Admins, "a new version of the template is available" with its preview. **Nothing is applied automatically.** A migration that adds a new Permission keeps granting it to built-in Profiles per ADR-0036 §4, and those grants are Faturamento centralizado's.
   CI checks every template file:
   - it matches the schema, and every `built_in_key` exists; every Permission or Setting key exists, or is declared **pending** with the PR or plan step that ships it (pending keys are ignored when applying; a pending key that has shipped fails CI, so the shipping PR activates its grants);
   - every Permission in the catalogue is in scope or explicitly out of scope;
   - every Setting is template-eligible and its value valid;
   - "view follows edit" holds for its grants (`access-by-permission.md` §3.5);
   - flow completeness over the shipped keys: some built-in Profile can generate, review, forward and issue, so no Pre-bill is stranded;
   - Faturamento centralizado on a freshly migrated schema previews empty;
   - the sensitive-endpoint matrix (`SensitiveEndpointMatrixTests`) passes with each template's grants;
   - one e2e flow per template runs on its own synthetic demo Tenant;
   - an architecture test (server and web) keeps the applied template's key inside the Workflow Templates Feature (§1).

8. **Pre-load.** The Pre-load never applies a template. Profiles migrated from LegalDesk 12 (when that step ships) are custom Profiles, which templates never touch. The Readiness Scan suggests a template from evidence: who issues and reviews pré-faturas in the legacy data, reported as counts and codes only (ADR-0025). The Tenant Admin chooses after the Pre-load. Settings carried over from legacy preferences, such as `APROVACAOMINUTA` → `billing.draftApprovalRequired`, get a `preload` baseline (§3), so they are custom changes in every preview and a template never overrides a migrated choice by default.

## Considered options

- **Profiles only: ship more built-in Profiles** (for example "Advogado faz tudo") and let the Tenant assign them. Rejected:
  - the Settings, such as holding Pre-bills until time is reviewed, would still be found and set by hand;
  - a small firm's lawyer would hold two Profiles and switch between "lawyer" and "lawyer who bills" all day, which is what ADR-0036's Active Profile makes deliberate and a two-person firm finds absurd;
  - every new Permission would need a decision for even more built-in Profiles.
  A template edits the existing built-in Profiles instead, so Users keep one Profile.
- **A workflow engine** (configurable states, steps and approvers for Pre-bills and Invoices, as BPM products or LegalDesk 12's Fluig integration do). Rejected:
  - the Pre-bill and Invoice states, guards and lock order are billing rules (ADR-0055, ADR-0057, `invoices.md` §3.1) that must be identical for every Tenant to be auditable and testable on PostgreSQL and Oracle;
  - a configurable flow would let a Tenant skip a guard or reorder a lock;
  - the difference between the two kinds of firm is who may act, which Permissions already express, plus a few switches, which Tenant Settings already express;
  - Automations (ADR-0020) remain the place for firm-specific reactions to events.
- **A template as a live link** ("this Tenant follows the template", re-applied on every release). Rejected: a release would change a firm's access without anyone at the firm choosing it, and it would overwrite custom changes. This is the silent change the owner excluded.
- **Profiles and grants stored in the configuration document** so that a template is one configuration version. Rejected: ADR-0036 §1 keeps Profiles in Identity tables, where the access cache, the privileged-Profile guard and `access_change` work. Moving them would supersede ADR-0036 for no user benefit. One transaction over both stores gives the same result.
- **Templates per Tenant, written by Tenant Admins.** Not now. A Tenant's own configuration export and import (ADR-0019) already copies a set-up between a sandbox and production. A Tenant-authored template is a later step, with the same file format, if partners or resellers ask for it.

## Consequences

- New: the `WorkflowTemplates` folder and schema; the `workflow_template_application` and `workflow_template_baseline` tables (Configuration, both migrations); indexes `access_change (profile_id, occurred_at)` and `tenant_setting_change (setting_key, version_number)` for the preview's "changed by" display; `IProfileGrants` (`Identity.Contracts`, which applies a grant plan in the caller's transaction and records `access_change` with a source); a `TemplateEligible` flag on Setting definitions; a `source` column on `access_change` and `tenant_setting_change` (nullable, both migrations); the page Administração › Modelo de operação, with its Feature Guide and Guided Tour in three languages.
- Every PR that adds a Permission or a template-eligible Setting updates every template file, enforced by the coverage test. Every Spec's built-in grant table is the Faturamento centralizado column of that template.
- `prebill-review.md` §3.13's note "A Workflow Template chosen per firm type may later change these defaults" points here.
- Two synthetic demo Tenants: `demo` (Faturamento centralizado, as today) and `demo-small` (Escritório enxuto), seeded by `make seed`, for e2e.
- Support can tell from the template screen which template and version a Tenant applied and what it changed since, without reading Tenant data.
