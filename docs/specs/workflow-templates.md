# Spec: Workflow Templates (Modelos de operação)

**Status:** Accepted 2026-12-04, from the product owner's decision of 2026-12-04 (option A), the owner's answers to §7 O1-O9 and the interview decision (§3.10), all the same day. ADR-0059 decides it. It follows ADR-0036 (Profiles and Permissions), ADR-0044 (Tenant Settings), ADR-0019 (versioned configuration), ADR-0009 (no per-customer code) and ADR-0046 (guides). Wording follows `GLOSSARY.md` and `docs/terminology.md`. Legacy evidence is cited as `file:line` (ADR-0014).

Abbreviations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`; `AP` = `docs/specs/access-by-permission.md`; `PB` = `docs/specs/prebill-batches.md`; `PE` = `docs/specs/prebill-emission.md`; `PR` = `docs/specs/prebill-review.md`; `TR` = `docs/specs/time-review-by-matter.md`; `IN` = `docs/specs/invoices.md`; `EX` = `docs/specs/expenses.md`.

## 1. Status and scope

**In:**
- the template file format;
- the two first templates, Faturamento centralizado and Escritório enxuto, with every built-in Profile's grants and every template-eligible Setting;
- the preview, confirm and apply flow, with its audit;
- the five-question interview that picks a template and its adjustments (§3.10);
- the screen Administração › Modelo de operação, and the first-use banner until the Setup Checklist exists;
- new template versions;
- Pre-load interaction;
- tests and the second demo Tenant.

**Out:**
- templates written by firms (ADR-0059, Considered options); "save my setup as a template" for Legal Desk staff and implementation partners comes later (§8);
- creating or deleting Profiles from a template;
- Settings that are firm policy: Billing Increment, Cut-off, numbering, rounding, exchange rate rules;
- the Setup Checklist itself, which gets this as its first step when it ships;
- payments and collections, whose Permissions join both templates in the PRs that create them (§3.2, rule 4).

**In plain words.** When a firm starts on LegalDesk, its administrator answers one question: *how does the firm bill?*
- **Faturamento centralizado:** billing staff generate the pré-faturas, each partner reviews their own Matters, and the billing staff issue the minutas and faturas. This is how LegalDesk is set up out of the box.
- **Escritório enxuto:** the lawyers and partners do it all: they record and review their time, generate and review the pré-faturas, and issue minutas and faturas. A partner, or the lawyer who generated the pré-fatura, may also send it on without a separate review.

Choosing a model ticks the right permissions on the ready-made Profiles (Sócio revisor, Advogado and the others) and sets the few settings that go with that way of working. Nothing else changes. Afterwards the administrator may still change any permission or setting. Before anything changes, the screen shows exactly what will change. Anything the firm adjusted by hand is never undone unless the administrator ticks it.

## 2. Terms

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| Workflow Template | Modelo de operação | Workflow template | Modelo de operación | A starting set of Permission grants for the built-in Profiles and of template-eligible Tenant Settings that a Tenant applies, and may apply again or switch, at any time (ADR-0059). Names decided 2026-12-04 by the owner, §7 O4 |
| Faturamento centralizado (`centralized-billing`) | Faturamento centralizado | Centralized billing | Facturación centralizada | The template for firms with billing staff; equals the seeded grants |
| Escritório enxuto (`small-firm`) | Escritório enxuto | Small firm | Estudio pequeño | The template for firms without billing staff, where lawyers and partners bill |
| Template application | Aplicação do modelo | Template application | Aplicación del modelo | One confirmed apply: what changed, what was kept, by whom, when |
| Custom change (Spec term, not a glossary entry) | Ajuste do escritório | Firm adjustment | Ajuste del estudio | A grant or Setting whose current value differs from its baseline (§3.6), or whose baseline came from the Pre-load: the firm chose it, not a template or a migration |

**Wording.** LegalDesk 12 users already know *Modelo de fluxo de trabalho* as the engine that creates tasks when a processo or andamento is saved (`LD/.ia/manual-regras/index.html:4949-4957`; `LD/.ia/manual-cadastros/index.html:725`). The platform calls that an **Automation**, whose glossary entry lists "workflow" under _Avoid_. The pt-BR name is therefore *Modelo de operação* (and es *Modelo de operación*). The English name keeps the owner's *Workflow Template*, always with "template", never "workflow" alone (§7 O4). en *Small firm* is the North American term (solo and small firm practice). es *Estudio* follows `docs/terminology.md` (Tenant = *estudio jurídico*).

## 3. Behaviour

### 3.1 The template file

`src/Platform/Configuration/WorkflowTemplates/<key>.json`, embedded in the assembly and validated against `workflow-template.schema.json` in the same folder:

```json
{
  "key": "small-firm",
  "version": 1,
  "name": { "pt-BR": "Escritório enxuto", "en": "Small firm", "es": "Estudio pequeño" },
  "summary": { "pt-BR": "…", "en": "…", "es": "…" },
  "scope": ["billing-arrangements.view", "prebills.*", "draft-invoices.*", "…"],
  "outOfScope": ["profiles.manage", "invoice-series.manage", "…"],
  "pending": { "invoices.issue": "invoices.md plan step 4", "prebill-batches.skip-review": "prebill-batches.md plan step 12" },
  "grants": {
    "partner": ["prebills.view", "prebills.review-own", "…"],
    "lawyer": ["…"]
  },
  "settings": {
    "billing.holdPrebillsUntilTimeReviewed": false,
    "billing.draftApprovalRequired": true
  }
}
```

Rules:
- `scope` and `outOfScope` together list every key of `Permissions` (`Identity.Contracts`), with no overlap. A family wildcard (`prebills.*`) covers the keys that exist when the file is validated.
- **Declared-future keys.** A key decided in a Spec but not yet in `Permissions` (the "Ships with" column of §3.2) may appear in `scope`, `outOfScope` or `grants` only if `pending` names it with the PR or plan step that ships it. The loader ignores pending keys, so preview and apply never touch them. CI fails on a key that is neither in the catalogue nor pending, and on a pending key that is already in the catalogue: the shipping PR moves it out of `pending`, which is when its grants start to apply.
- **What the engine PR's v1 files contain** (§8 step 2): every key shipped at that time, with the grants of §3.2-§3.3, and every other key of these tables as pending. So until `prebill-batches.skip-review` and `invoices.issue` ship, Escritório enxuto's "no review" path and its Invoice issue are not available, and Examples 9-10 run when they ship.
- `grants` has an entry for every built-in `built_in_key` except `administrator`. Each entry is the full set of in-scope Permissions that Profile grants. Any in-scope Permission not listed is not granted.
- `settings` names only Settings whose module marks them `TemplateEligible`, with a valid value; a Setting not yet built is listed in `pending` the same way. A Setting not listed is not touched.
- `version` increases on every released change to the file, including moving a key out of `pending` when it ships (that activates its grants, so Tenants get the new-version banner and Notification of §3.7). Files are immutable per version: Git keeps the history, and each application stores the content it applied (§3.6).

### 3.2 Faturamento centralizado (`centralized-billing`)

Columns: Sóc = Sócio revisor, Ger = Gerente jurídico, Coo = Coordenador, Adv = Advogado, Par = Paralegal, Est = Estagiário, Sec = Secretariado, Fat = Faturista, AdmF = Administrador de faturamento, Fin = Administrador financeiro, RO = Somente consulta. The Administrador has every Permission and is not part of any template. ✓ granted, – not granted. A row with several keys grants them together. A key starting with `.` belongs to the family of the first key in its row.

Each cell of a shipped key is the grant the migrations seed today (checked against the seed migrations, 2026-12-04). Each cell of a key not shipped yet is the grant decided in the Spec named in **Source**, and **Ships with** says when it arrives (§3.1, declared-future keys). This template is those decisions gathered in one place, and it adds nothing.

| Permission | Sóc | Ger | Coo | Adv | Par | Est | Sec | Fat | AdmF | Fin | RO | Source | Ships with |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| **Billing reads** | | | | | | | | | | | | | |
| `billing-arrangements.view` | ✓ | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | AP §3.2 | shipped |
| `billing.view-amounts` | ✓ | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | AP §3.2 | shipped |
| `rates.view` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 | shipped |
| `time-entries.view-billing` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 | shipped |
| `billing-issues.view` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 | shipped |
| **Registries** | | | | | | | | | | | | | |
| `clients.edit`, `matters.edit` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | ADR-0036 §8 | shipped |
| `billing-arrangements.edit` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 | shipped |
| `billing-arrangements.fee-types` | – | – | – | – | – | – | – | – | ✓ | – | – | AP §3.2 | shipped |
| `rates.edit` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 | shipped |
| **Pre-bill batches** | | | | | | | | | | | | | |
| `prebill-batches.run` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PB §10 | shipped |
| `prebill-batches.schedule` | – | – | – | – | – | – | – | ✓ | – | – | – | PB §10 | PB plan (schedules) |
| `prebill-batches.view-all` | – | – | – | – | – | – | – | ✓ | – | – | – | seed `PrebillCoreSql`; PB §10 differs (O9) | shipped |
| `prebill-batches.manage-all` | – | – | – | – | – | – | – | ✓ | – | – | – | PB §10 | PB plan (manage-all) |
| `prebill-batches.skip-review` | – | – | – | – | – | – | – | ✓ | – | – | – | PB §10 | PB plan step 12 |
| **Pre-bills** | | | | | | | | | | | | | |
| `prebills.view` | ✓ | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | PE §3.12 | shipped |
| `prebills.review-own` | ✓ | ✓ | ✓ | – | – | – | – | – | – | – | – | PR §3.13 (O11) | billing/prebill-reviewer-permission (PR O11) |
| `prebills.review-edit` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 | shipped |
| `prebills.lower-total` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 | PR plan step 10 |
| `prebills.raise-total` | ✓ | – | – | – | – | – | – | – | ✓ | – | – | PR §3.13 | PR plan step 10 |
| `prebills.delegate` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 | shipped |
| `prebills.forward`, `prebills.recall` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 | shipped |
| `prebills.cancel` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PE §3.12 | shipped |
| **Time review** | | | | | | | | | | | | | |
| `time-entries.view-all` | ✓ | ✓ | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2, TR §3.10 | shipped |
| `time-entries.approve`, `time-entries.reject` | ✓ | ✓ | ✓ | – | – | – | – | – | – | – | – | AP §3.2 | shipped |
| `time-entries.approve-any` | ✓ | ✓ | – | – | – | – | – | – | – | – | – | AP §3.2 | shipped |
| `time-entries.billing-review` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | TR §3.10, PR §3.13 | shipped |
| `time-entries.billing-review-any` | – | – | – | – | – | – | – | – | – | – | – | TR §3.10 | shipped |
| `time-entries.edit-billable-time`, `.edit-narrative`, `.transfer`, `.edit-day`, `.record-on-review` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | TR §3.10, PR §3.13 | shipped |
| `time-entries.set-billable` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | ADR-0036 §8 | shipped |
| `time-entries.change-billed-as` | ✓ | – | – | – | – | – | – | ✓ | – | – | – | ADR-0036 §8 | shipped |
| `time-entries.change-activity-type`, `.write-off`, `.edit-productive-time` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 | `.write-off`: PR plan step 9; others shipped |
| **Expenses** | | | | | | | | | | | | | |
| `expenses.record` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – | – | – | EX §3.13 | expenses plan |
| `expenses.record-for-others` | – | – | – | – | – | – | ✓ | ✓ | – | – | – | EX §3.13 | expenses plan |
| `expenses.view-all` | ✓ | ✓ | – | – | – | – | – | ✓ | ✓ | – | – | EX §3.13 | expenses plan |
| `expenses.approve` | ✓ | – | ✓ | – | – | – | – | ✓ | – | – | – | EX §3.13 | expenses plan |
| `expenses.set-billable`, `.write-off`, `.edit-narrative` | ✓ | – | – | – | – | – | – | ✓ | – | – | – | EX §3.13 | expenses plan |
| `expenses.transfer` | – | – | – | – | – | – | – | ✓ | – | – | – | EX §3.13 | expenses plan |
| `expenses.closed-matter` | – | – | – | – | – | – | – | ✓ | – | – | – | EX §3.13 | expenses plan |
| **Draft Invoices and Invoices** | | | | | | | | | | | | | |
| `invoices.view` | – | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | seed `DraftInvoicesSql` (IN §3.13: Sóc sees own documents by visibility, no grant) | shipped |
| `draft-invoices.issue`, `draft-invoices.approve` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 | shipped |
| `draft-invoices.cancel` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 | shipped |
| `invoices.issue`, `invoices.send` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 | IN plan steps 4 (issue) and 6 (send) |
| `invoices.reissue` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 | IN plan step 7 |
| `invoices.cancel` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 | IN plan step 7 |

The Expenses cells of Administrador de faturamento and Administrador financeiro follow §7 O8 (decided 2026-12-04): `EX` §3.13's "Administradores" means the Administrador only. `prebill-batches.view-all` follows the seed, as `PB` §10 now does (§7 O9).

**Expenses follow the fee path** (*Decided 2026-12-04 by the owner*, §7 O2). A Pre-bill with expenses is reviewed, skipped, forwarded and issued exactly as a fee Pre-bill, in every template. The `expenses.*` rows say only who records, approves and reviews expenses. `timeExpense.expenseApprovalRequired` (`EX` D8) is not a template value: it keeps its Tenant default and is changed on Administração › Configurações.

**Template-eligible Settings:**

| Setting | Value | Built | Source |
|---|---|---|---|
| `billing.holdPrebillsUntilTimeReviewed` (Reter pré-faturas até a revisão das horas) | off | yes | ADR-0053 §8, default |
| `billing.draftApprovalRequired` (Exigir aprovação da minuta antes da fatura) | on | yes | `IN` §3.1, default; SISJURI `APROVACAOMINUTA` |

**Rules for every template:**
1. **The billing flow it enables.**
   - The Faturista generates (`prebill-batches.run`).
   - Each Pre-bill section's flow is the Matter's Matter Reviewer, Responsible Partner and Other Reviewers (in that order, ADR-0060 §1) who hold `prebills.review-own` or `prebills.review-edit` (`PR` §3.2, O11).
   - A partner reviews several of their Matters on one Pre-bill, hands a section to another partner (Delegar, which needs `review-own` for one's own section), or asks for a second review (*Pedir segunda revisão*), always to someone who holds `review-own`.
   - The Faturista forwards, and billing staff issue Draft Invoices and Invoices.
   - A **senior lawyer** reviews only when given a Profile that holds `prebills.review-own`: Coordenador, or `review-own` added to a Profile of the Tenant's own (§7 O6).
2. **Out of scope** (listed in the file's `outOfScope`, never changed by any template):
   - `profiles.manage`, `configuration.manage`, `data-issues.manage`, `migration-report.manage`, `exports.view-all`, `indicators.manage`;
   - `persons.merge`, `professionals.manage`, `activity-types.manage`, `work-groups.manage`, `work-groups.view`, `professionals.view-details`, `matters.view-origination`;
   - `persons.view-tax-ids`, `clients.export-tax-ids`, `clients.export-contacts`;
   - `ebilling.manage`, `invoice-series.manage`, `invoice-templates.manage`, `expense-types.manage`, `billing-issues.dismiss`;
   - `time-entries.record`, `.record-for-others`, `.edit-team`, `.closed-matter`, `.closed-period`, `.over-daily-cap`, `.unlock-periods`, `.unlock-team-periods`, `.unlock-own-periods`, `.manage-reclassification`, `.view-own-billable-time`.
3. **View follows edit** (`AP` §3.5) holds in every row: whoever holds a `prebills.*` action holds `prebills.view`, whoever holds a `draft-invoices.*` or `invoices.*` action holds `invoices.view`, and whoever holds a billing action on time holds `time-entries.view-billing`. A test checks it (§4).
4. **A new Permission.** The PR that adds it puts it in every template, in scope with its grants or in `outOfScope`. Its Spec's built-in grant table is the Faturamento centralizado column.

### 3.3 Escritório enxuto (`small-firm`)

Only Sócio revisor and Advogado differ from Faturamento centralizado. A changed cell is in **bold**, and the last column says what changed. Every other Profile keeps Faturamento centralizado's grants, so a small firm with one secretary or one billing clerk still works.

| Permission | Sóc | Ger | Coo | Adv | Par | Est | Sec | Fat | AdmF | Fin | RO | Changed from centralizado |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| **Billing reads** | | | | | | | | | | | | |
| `billing-arrangements.view` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | ✓ | – | +Adv |
| `billing.view-amounts` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | ✓ | – | +Adv |
| `rates.view` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `time-entries.view-billing` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `billing-issues.view` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| **Registries** | | | | | | | | | | | | |
| `clients.edit`, `matters.edit` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `billing-arrangements.edit` | **✓** | – | – | – | – | – | – | ✓ | ✓ | – | – | +Sóc |
| `billing-arrangements.fee-types` | **✓** | – | – | – | – | – | – | – | ✓ | – | – | +Sóc |
| `rates.edit` | **✓** | – | – | – | – | – | – | ✓ | ✓ | – | – | +Sóc |
| **Pre-bill batches** | | | | | | | | | | | | |
| `prebill-batches.run` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `prebill-batches.schedule` | **✓** | – | – | – | – | – | – | ✓ | – | – | – | +Sóc |
| `prebill-batches.view-all` | **✓** | – | – | **✓** | – | – | – | ✓ | – | – | – | +Sóc +Adv |
| `prebill-batches.manage-all` | **✓** | – | – | – | – | – | – | ✓ | – | – | – | +Sóc |
| `prebill-batches.skip-review` | **✓** | – | – | **✓** | – | – | – | ✓ | – | – | – | +Sóc +Adv |
| **Pre-bills** | | | | | | | | | | | | |
| `prebills.view` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | ✓ | – | +Adv |
| `prebills.review-own` | ✓ | ✓ | ✓ | **✓** | – | – | – | – | – | – | – | +Adv |
| `prebills.review-edit` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `prebills.lower-total` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `prebills.raise-total` | ✓ | – | – | **✓** | – | – | – | – | ✓ | – | – | +Adv |
| `prebills.delegate` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `prebills.forward`, `prebills.recall` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `prebills.cancel` | **✓** | – | – | – | – | – | – | ✓ | ✓ | – | – | +Sóc |
| **Time review** | | | | | | | | | | | | |
| `time-entries.view-all` | ✓ | ✓ | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `time-entries.approve`, `time-entries.reject` | ✓ | ✓ | ✓ | – | – | – | – | – | – | – | – | – |
| `time-entries.approve-any` | ✓ | ✓ | – | – | – | – | – | – | – | – | – | – |
| `time-entries.billing-review` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `time-entries.billing-review-any` | **✓** | – | – | – | – | – | – | – | – | – | – | +Sóc |
| `time-entries.edit-billable-time`, `.edit-narrative`, `.transfer`, `.edit-day`, `.record-on-review` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `time-entries.set-billable` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `time-entries.change-billed-as` | ✓ | – | – | **✓** | – | – | – | ✓ | – | – | – | +Adv |
| `time-entries.change-activity-type`, `.write-off`, `.edit-productive-time` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| **Expenses** | | | | | | | | | | | | |
| `expenses.record` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – | – | – | – |
| `expenses.record-for-others` | – | – | – | – | – | – | ✓ | ✓ | – | – | – | – |
| `expenses.view-all` | ✓ | ✓ | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `expenses.approve` | ✓ | – | ✓ | **✓** | – | – | – | ✓ | – | – | – | +Adv |
| `expenses.set-billable`, `.write-off`, `.edit-narrative` | ✓ | – | – | **✓** | – | – | – | ✓ | – | – | – | +Adv |
| `expenses.transfer` | **✓** | – | – | **✓** | – | – | – | ✓ | – | – | – | +Sóc +Adv |
| `expenses.closed-matter` | **✓** | – | – | – | – | – | – | ✓ | – | – | – | +Sóc |
| **Draft Invoices and Invoices** | | | | | | | | | | | | |
| `invoices.view` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | ✓ | – | +Sóc +Adv |
| `draft-invoices.issue`, `draft-invoices.approve` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `draft-invoices.cancel` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `invoices.issue`, `invoices.send` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `invoices.reissue` | **✓** | – | – | – | – | – | – | ✓ | ✓ | – | – | +Sóc |
| `invoices.cancel` | **✓** | – | – | – | – | – | – | ✓ | ✓ | – | – | +Sóc |

**Template-eligible Settings:**

| Setting | Value | Why |
|---|---|---|
| `billing.holdPrebillsUntilTimeReviewed` | off | The lawyer who generates the Pre-bill is usually the one who reviews the time: holding the Pre-bill would only add a step |
| `billing.draftApprovalRequired` | on | This is the **Client's** approval of a minuta, not an internal review. It only matters for arrangements that require a Draft Invoice (`draftRequired`, `IN` §3.2). *Decided 2026-12-04 by the owner, §7 O3* |

**What "review optional" means here.** No new billing rule is needed (*Decided 2026-12-04 by the owner, §7 O1*). The template only says who may act. The Pre-bill keeps its states, guards and audit (`PR` §3.3, `IN` §3.1). There are two paths:
- **Review by the same person.** A lawyer or partner generates the batch (`prebill-batches.run`). Their Matters' sections come to them as Section Reviewer, because they are the Matter's Responsible Partner (or Matter Reviewer) and now hold `prebills.review-own`. A lawyer is a Matter's Responsible Partner only if their Professional is a partner or allowed to review (GLOSSARY Responsible Partner, ADR-0051). The template doesn't set that Professional data; the Feature Guide tells the firm to mark it. They conclude, which also marks their own time Reviewed: ADR-0053 §6 allows billing actions on one's own time on one's own Matter route. Then they forward (`prebills.forward`) and issue (`invoices.issue`). A section with nobody in its flow is acted on by any `prebills.review-edit` holder, who is any lawyer here.
- **No review** (once `prebill-batches.skip-review` ships, `PB` plan step 12). The person generating chooses the initial status *Encaminhada para faturar* (or *para minuta*) in the batch dialog, which `prebill-batches.skip-review` allows (`PB` §3.3; SISJURI `cbSituacao` 1 / 2 / 4, `EPFD:668`; LegalDesk 12 `P` / `EM` / `EF`). The Pre-bills skip review and their history says "revisão dispensada". The batch dialog still proposes *Em revisão* by default.

Not allowed in any template, since these are rules and not Permissions:
- approving one's own expense (`approve-own`);
- the billed-as Professional on one's own time (`billed-as-own-time`);
- billing actions on one's own time outside one's Matter route (`billable-own-time`, `cannot-review-own`).
A solo lawyer is the Responsible Partner of their Matters, so none of these stops them.

### 3.4 Setup screen: Administração › Modelo de operação

Route `/admin/workflow-template` in `web/src/routes.ts`, menu Administração, after Perfis. Visible with `profiles.manage` **and** `configuration.manage`. With only one of them, the menu item shows disabled with the reason "Aplicar um modelo altera perfis e configurações: você precisa das duas permissões". The screen follows `docs/ux/reference-patterns.md`: one scroll, LegalDesk 12 density.

- **Header:** the current state, in one line:
  - "Modelo aplicado: Escritório enxuto (versão 1), em 04/12/2026 por ana.admin · 3 ajustes do escritório desde então";
  - with no application: "Nenhum modelo aplicado. Os perfis seguem o padrão do LegalDesk, igual a Faturamento centralizado".
  - When a newer version of the applied template exists, a banner says "Há uma versão nova deste modelo" with **Ver o que muda**.
- **Template cards**, one per template, side by side. Each card has:
  - the name and the summary in user words;
  - a "Quem faz o quê" list of 4 lines: generates the pré-faturas, reviews, issues minutas and faturas, approves expenses;
  - **Ver detalhes**, which expands the grant table of §3.2 or §3.3 in user words: the Profile names and Permission labels of the Profiles screen, not keys;
  - **Escolher este modelo**, which is the primary action, or **Aplicar de novo** on the applied one.
- **Preview dialog** (§3.5), then the confirmation banner: "Modelo aplicado: {n} permissões alteradas em {p} perfis e {s} configurações. {k} ajustes do escritório mantidos." (counts from the apply's answer).
- **Histórico** section: the template applications, newest first, keyset by `(applied_at, id)`, each expandable to the items applied and kept. Each item links to the Profile or Setting history.
- **Empty state of Histórico:** "Nenhum modelo aplicado ainda. Escolha acima como o escritório fatura; você poderá trocar depois."
- **First use** (before the Setup Checklist ships): a Tenant Admin of a Tenant with no application sees a banner on Início:
  - text: "Como o escritório fatura? Escolha um modelo de operação para ajustar os perfis em um passo.";
  - **Escolher modelo** opens the screen, and **Decidir depois** hides the banner for that User through a User Preference.
  - When the Setup Checklist ships, this becomes its first step and the banner goes away.
- **Guided Tour** of the page, with a step on each of: the header state, the template cards, Ver detalhes, Escolher este modelo, the preview dialog's custom-change marks (an `optional` step, shown when there are any), and Histórico.

### 3.5 Preview, confirm, apply

- `GET /api/workflow-templates`: the templates (key, version, names, summaries, the grant tables with labels), the applied one and its version, and whether a newer version exists. Needs `profiles.manage` and `configuration.manage`.
- `GET /api/workflow-templates/{key}/preview`: the items, grouped by Profile and then Settings. Each item has:
  - `{ id, kind: grant|revoke|setting, profile (builtInKey, current name), permission | setting, current, target, custom: { changedAt?, changedBy? }, selected }`;
  - the versions read: `accessGeneration`, each touched Profile's `version`, the `configurationVersion`;
  - notices: "Perfil Faturista excluído pelo escritório: o modelo não o recria", and a built-in that was renamed, shown by its current name with the tag "perfil padrão".
  - `custom` is set by the baseline (§3.6). `changedAt` and `changedBy` come from the latest `access_change` row of that Profile or `tenant_setting_change` row of that Setting (indexes in §4), for display only.
  - **Privileged Profiles.** A built-in Profile that grants `profiles.manage` (the Tenant may have added it) is privileged (ADR-0036 §6). When the User's Active Profile is not the Administrator, its items are shown disabled with the reason "Perfil privilegiado: só quem atua como Administrador pode alterá-lo" and are never selected.
- **Dialog:**
  - one section per Profile, with additions ("+ Revisar qualquer pré-fatura") and removals ("− Emitir faturas");
  - a Settings section with each Setting's current and new value ("Reter pré-faturas até a revisão das horas: Não → Sim"); it is empty between the two first templates, whose Settings agree;
  - items with `custom` are marked "ajuste do escritório em 12/11/2026 por ana.admin" and start unticked;
  - a counter "Serão aplicadas {n} de {m} alterações", and buttons **Aplicar** and **Cancelar**;
  - an empty preview says "Nada a mudar: o escritório já segue este modelo".
- `POST /api/workflow-templates/{key}/apply` takes `{ version, selectedItemIds, accessGeneration, profileVersions, configurationVersion }` and an `Idempotency-Key`. In one transaction it:
  1. takes explicit row locks (`SELECT … FOR UPDATE`, portable as ADR-0026) in a fixed order: the touched `profile` rows by id, then the `access_generation` row, then the configuration publish lock. The Profiles screen itself is optimistic (versions); these locks only make the bulk write atomic against a concurrent apply, and the version checks of step 2 still catch a concurrent Profile edit;
  2. checks the versions, else 409 `stale`;
  3. re-validates each Setting through its module (`ITenantSettingsProvider`), else 422 `{ path, code, message }`;
  4. writes the grants through `IProfileGrants.ApplyAsync(plan, source, transaction)`, below;
  5. publishes one configuration version with the Setting changes (`tenant_setting_change` rows, source);
  6. inserts the `workflow_template_application` row and updates the baseline (§3.6).
- **`IProfileGrants` applies the same rules as the Profiles screen** (`ProfileService`), not a lighter path:
  - the privileged-Profile guard of ADR-0036 §6: a selected item on a privileged Profile by a User whose Active Profile isn't the Administrator is refused, 403 `administrator-only`, and nothing is written;
  - view follows edit (`AP` §3.5): a plan that would leave an edit Permission without its view (a ticked view removal with the edit kept) is refused, 422 `view-follows-edit`; the preview pairs such items so they are ticked together;
  - each touched Profile's `version` is incremented, so a Profile editor open on it gets 409 `stale` on save;
  - one `access_change` row per Profile, with the source, and `access_generation` incremented once.
  It returns the application with its counts.
- The same Tenant Admin applying twice with the same `Idempotency-Key` gets the first answer. Two Tenant Admins applying at once: one wins, and the other gets 409 `stale`.
- **The Administrator Profile, custom Profiles and Users' Profiles are never in a plan.** A plan whose result would leave no built-in Profile (other than the Administrador) able to generate, review or issue (for example, because the Tenant deleted them) is still allowed. The preview then warns, for each step nobody can do, "Nenhum perfil além do Administrador poderá emitir faturas".

### 3.6 Data

`workflow_template_application` (Configuration, both migrations, `ToTable(this.PortableTable(...))`):
- `id`;
- `template_key`, `template_version`;
- `applied_by` (sign-in), `applied_at`;
- `items_applied`, `items_kept`: JSON, each `{ profile, permission | setting, from, to }`;
- `template_content`: JSON, the file as applied;
- `resulting_state`: JSON, the resulting in-scope state (ADR-0059 §2): for each built-in Profile in the plan its in-scope Permissions after the apply, and each template Setting's value after it;
- `configuration_version`;
- `interview_version`, `interview_answers`: JSON, null when the template was chosen without the interview (§3.10).
Index `(applied_at, id)`. The table is append-only: no update, no delete.

`workflow_template_baseline` (Configuration, both migrations): one row per item that has a recorded baseline, `(subject, item)` unique, where `subject` is a built-in Profile's `built_in_key` or `settings`, and `item` a Permission key or a Setting key; `value` (granted / not granted, or the Setting's value), `origin` (`template`, `interview`, `preload`), `recorded_at`, `application_id` (null for `preload`). No history text is read:
- **An application** writes a baseline row for **every in-scope item of every built-in Profile in the plan's scope and every template Setting**, at its resulting value (`origin = template`, or `interview` for an interview adjustment, §3.10), whether or not the item changed. Only the items the Tenant Admin left unticked keep their old row, so they stay custom changes. An item that already equalled the template thus gets a row, and a later hand change to it is detected (≤ 3,000 rows per application).
- **The Pre-load** writes a baseline row with `origin = preload` for each template-eligible Setting it maps (for example `APROVACAOMINUTA` → `billing.draftApprovalRequired`), **whatever the value**, even one equal to the default.
- **No row** (an item that entered a template's scope after the last application, such as a Permission a release added and its migration granted per ADR-0036 §4; or a Tenant that never applied a template): the baseline is Faturamento centralizado's value in the current release for a grant (what the migrations grant), and the Setting's default for a Setting.
- **Custom change** = `origin` is `preload`, or `origin` is `interview` and the apply is a plain template (§3.10), or the current value ≠ the baseline value. So a migrated Setting is never selected by default, even when it equals the default, and a grant made by a migration is not mistaken for a firm adjustment.

`access_change.source` and `tenant_setting_change.source` are new nullable columns (≤ 100), `workflow-template:<key>@<version>`. The Profiles and Settings history screens show "pelo modelo Escritório enxuto (versão 1)". `IProfileGrants` is in `Identity.Contracts`, and Configuration already references `Identity.Contracts`, so no new module reference is needed.

### 3.7 New template versions

- A released file with a higher `version` than the Tenant's last application shows the banner of §3.4. Each Tenant Admin gets one Notification per new version: "O modelo Escritório enxuto tem uma versão nova; veja o que muda".
- Its preview is the normal preview of the new version. Nothing is applied until a Tenant Admin confirms.
- A migration that grants a new Permission to built-in Profiles still follows ADR-0036 §4, which gives Faturamento centralizado's grants. On an Escritório enxuto Tenant the new version's preview then offers the enxuto grants of that Permission.

### 3.10 Interview (Assistente de escolha)

*Decided 2026-12-04 by the owner.* Instead of reading two grant tables, a Tenant Admin may answer five plain questions. The answers pick the closest template and add a few **adjustments**, which are in-scope grants on built-in Profiles. The result then goes through the normal preview and confirm (§3.5). The interview is **not** a way to write templates: its questions, answers and mapping are a reviewed file in the repository (`src/Platform/Configuration/WorkflowTemplates/interview.json`, with its own `version` and schema), released like the templates (ADR-0059 §9).

**Questions** (one per step; each answer has a one-line explanation; "Por que perguntamos?" opens the matching Feature Guide section):

| # | pt-BR | en | es | Answers (pt-BR / en / es) |
|---|---|---|---|---|
| Q1 `generates` | Quem gera as pré-faturas? | Who generates prebills? | ¿Quién genera las prefacturas? | `billing-staff`: A equipe de faturamento / The billing staff / El equipo de facturación · `lawyers`: Os próprios advogados e sócios / The lawyers and partners themselves / Los propios abogados y socios |
| Q2 `reviews` | Quem revisa a pré-fatura de cada caso? | Who reviews each matter's prebill? | ¿Quién revisa la prefactura de cada asunto? | `partners`: Sócios e gestores (Sócio revisor, Gerente jurídico, Coordenador) / Partners and managers (Partner reviewer, Practice group leader, Supervising attorney) / Socios y gestores (Socio revisor, Gerente jurídico, Coordinador) · `matter-lawyers`: O advogado ou sócio responsável pelo caso / The responsible lawyer or partner / El abogado o socio responsable del asunto · `any-lawyer`: Qualquer advogado ou sócio / Any lawyer or partner / Cualquier abogado o socio |
| Q3 `reviewRequired` | Toda pré-fatura precisa ser revisada antes da fatura? | Must every prebill be reviewed before invoicing? | ¿Toda prefactura debe revisarse antes de facturar? | `yes`: Sim, sempre; só o Administrador pode dispensar / Yes, always; only the Administrator may skip it / Sí, siempre; solo el Administrador puede omitirla · `optional`: Não, quem gera pode dispensar a revisão / No, whoever generates may skip review / No, quien genera puede omitir la revisión. Shown with "vale quando a dispensa de revisão estiver disponível" while `prebill-batches.skip-review` is pending |
| Q4 `issues` | Quem emite minutas e faturas? | Who issues draft invoices and invoices? | ¿Quién emite borradores y facturas? | `billing-staff`: A equipe de faturamento / The billing staff / El equipo de facturación · `partners`: Os sócios / Partners / Los socios · `lawyers`: Advogados e sócios / Lawyers and partners / Abogados y socios |
| Q5 `finance` | Os advogados e sócios também vão registrar recebimentos e fazer a cobrança? | Will lawyers and partners also record payments and handle collections? | ¿Los abogados y socios también registrarán cobros y harán la cobranza? | `no`: Não, há equipe financeira / No, there is finance staff / No, hay equipo financiero · `yes`: Sim / Yes / Sí. Shown with "vale quando recebimentos e cobrança estiverem disponíveis" while those Permissions are pending |

**Mapping** (a function of the answers and the template files only, never of the Tenant's current grants; every adjustment closed under view follows edit; exact keys; Sóc = Sócio revisor, Adv = Advogado, Fat = Faturista, AdmF = Administrador de faturamento; a "+" on a key the template already grants, or a "−" on one it doesn't, is not an item):

| Answer | Template / adjustment |
|---|---|
| Q1 `billing-staff` | Faturamento centralizado |
| Q1 `lawyers` | Escritório enxuto |
| Q2 `partners` | centralizado: none (the seed already gives `prebills.review-own` to Sóc, Gerente jurídico and Coordenador, owner O11 in `PR`) · enxuto: on Adv − `prebills.review-own`, `prebills.review-edit`, `prebills.lower-total`, `prebills.raise-total`, `prebills.delegate` |
| Q2 `matter-lawyers` | centralizado: on Adv + `prebills.review-own`, `time-entries.view-billing`, `time-entries.billing-review`, `.edit-billable-time`, `.edit-narrative`, `.set-billable`, `.transfer`, `.edit-day`, `.record-on-review`, `.change-activity-type`, `.write-off`, `.edit-productive-time` (acting only on Matters where they are on the route) · enxuto: on Adv − `prebills.review-edit` |
| Q2 `any-lawyer` | centralizado: as `matter-lawyers`, plus on Adv + `prebills.review-edit`, `prebills.view` · enxuto: none |
| Q3 `yes` | − `prebill-batches.skip-review` on every built-in Profile the chosen template grants it to: centralizado Fat; enxuto Sóc, Adv, Fat. The summary says "Ninguém além do Administrador poderá dispensar a revisão" |
| Q3 `optional` | + `prebill-batches.skip-review` on the built-in Profiles to which the chosen template grants `prebill-batches.run`: centralizado Fat (already) and AdmF; enxuto Sóc, Adv, Fat (already) and AdmF |
| Q4 `billing-staff` | centralizado: none · enxuto: on Sóc − `draft-invoices.issue`, `.approve`, `.cancel`, `invoices.issue`, `.send`, `.reissue`, `.cancel`; on Adv the same except `invoices.reissue` and `invoices.cancel` (not granted). Both keep `invoices.view` and `prebills.forward` |
| Q4 `partners` | centralizado: on Sóc + `invoices.view`, `prebills.view`, `prebills.forward`, `draft-invoices.issue`, `.approve`, `invoices.issue`, `.send` (Sóc already has `prebills.view`, so it is not an item) · enxuto: on Adv − `draft-invoices.issue`, `.approve`, `.cancel`, `invoices.issue`, `.send`; Adv keeps `invoices.view` (to follow the Client's invoices) and `prebills.forward` (finishes the review and sends it on) |
| Q4 `lawyers` | centralizado: on Sóc and Adv + `invoices.view`, `prebills.view`, `prebills.forward`, `draft-invoices.issue`, `.approve`, `invoices.issue`, `.send` (`prebills.view` because view follows edit: Adv gains `prebills.forward`) · enxuto: none |
| Q5 `yes` | + the operational `payments.*` and `receivables.*` on Sóc and Adv when they ship (pending until then; the answer is stored and the interview's new version proposes them) |
| Q5 `no` | none |

The summary step says "Sugerimos **Escritório enxuto** com 3 ajustes (7 permissões)": one adjustment per answer that changes something, each listing its Permissions in user words; **Ver prévia** opens §3.5's dialog. Adjustments are items like the template's, ticked unless they would undo a custom change.

**Records and baseline.** The application row stores `interview_version` and `interview_answers` (JSON `{ question: answer }`). Adjustment items get baseline `origin = interview`. How an `interview` row counts depends on what is being applied:
- **a plain template** (no answers): an `interview` row is a custom change, like `preload`, so re-applying the template never undoes an answer by default (Example 17);
- **the interview again**: `interview` rows are compared by value, like `template` rows, because the new answers supersede the old ones. A changed answer's items are ticked (Example 18). Hand changes made after the interview still differ from their baseline and stay unticked.

**API:**
- `GET /api/workflow-templates/interview`: the questions, answers and labels, version.
- `POST /api/workflow-templates/interview/plan` `{ version, answers }`: the chosen template key and the adjustments; 422 `invalid-answer` for an unknown key, 409 `stale` for an old version.
- `POST /api/workflow-templates/{key}/preview` `{ version, answers }`: the preview of the template as the answers adjust it (same refusals, and 422 `invalid-answer` when the answers choose another template). Apply takes the same answers as `interviewVersion` and `answers`; the server plans again in the apply transaction and never reads adjustments from the client.
- The preview and apply of §3.5 take optional `{ interviewVersion, answers }`. The server recomputes the adjustments from the answers; it never accepts adjustments from the client.

**Screens:** the interview is a five-step dialog (progress "2 de 5", Voltar / Avançar, keyboard and screen-reader friendly, one question per step, the first answer focused). Entry points: **Responder 5 perguntas** on the Início banner (beside **Escolher modelo**) and later as the Setup Checklist's first step; and on Administração › Modelo de operação, above the template cards, with a Guided Tour step. An answer left empty disables Avançar with "Escolha uma resposta para continuar".

### 3.8 Permissions

No new Permission. Applying needs both `profiles.manage` and `configuration.manage`, because a template changes Profiles and Settings (ADR-0044). Templates never grant `profiles.manage` (out of scope), but a Tenant may have added it to a built-in Profile; such a Profile is privileged and only a User acting as the Administrator changes it through a template (§3.5, ADR-0036 §6).

### 3.9 Audit

Every change is an `access_change` or `tenant_setting_change` row with its source, plus the append-only application row. A preview isn't recorded.

## 4. Volumes and performance

**Expected volumes per Tenant:**

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `profile` (built-in in a plan) | 12 | 12 | 20 (new built-ins) |
| `profile_permission` (whole Tenant) | 200 | 1,500 | 5,000 |
| In-scope Permissions per template | 60 | 60 | 150 |
| Items in one preview (12 × in-scope + Settings) | ≤ 750 | ≤ 750 | ≤ 3,000 |
| `workflow_template_application` | 1–3 | 20 | 100 |
| `workflow_template_baseline` | 0–750 | 750 | 3,000 |
| `access_change` (read for display only) | 500 | 20,000 | 100,000 |
| `tenant_setting_change` (read for display only) | 50 | 1,000 | 5,000 |
| Template files in a release | 2 | 2 | 10, each ≤ 50 KB |

**Queries and indexes:**
- Preview: one query for the built-in Profiles and their grants (`profile` by `built_in_key`, `profile_permission` by `profile_id`, existing indexes), one read of the published configuration (cached, ADR-0044), the latest application (index `(applied_at, id)`, first row), the baseline (≤ 3,000 rows, one query), and for display the latest `access_change` per touched Profile (≤ 20 keyed reads on a **new index `(profile_id, occurred_at)`** on `access_change`, both migrations; today only `(occurred_at, id)` exists, which would scan the history backwards for a Profile not changed recently) and the latest `tenant_setting_change` per template Setting (≤ 10 keyed reads on a **new index `(setting_key, version_number)`**, both migrations).
- Apply: ≤ 3,000 inserts and deletes on `profile_permission` (batched, one statement per Profile and kind), ≤ 20 `access_change` rows (one per Profile, as today) and ≤ 20 Profile version updates, one configuration publish, one application insert, ≤ 3,000 baseline upserts (batched).
- No query scans a large table. Templates are parsed once per process from embedded resources into an immutable object. They are not Tenant data, and not a cache keyed by Tenant.

**Pagination:** Histórico pages by keyset `(applied_at, id)`, 25 per page, with the count on the first page. A preview is bounded (≤ 3,000 items) and returned whole.

**Memory per request:**
- Server: preview ≤ 3,000 small items (< 1 MB); apply the same plus ≤ 3,000 baseline rows written in batches (< 1 MB).
- Browser: one preview (< 1 MB), the grant tables of ≤ 10 templates (< 500 KB), one Histórico page.

**Time and timeouts:** preview < 200 ms, apply < 1 s at the largest volume, both in the request. The apply transaction holds row locks on ≤ 20 `profile` rows, the access generation row and the configuration publish lock for < 1 s. No worker job.

**Load on others:** the access generation bump makes every User's next request resolve access again (one keyed query each, ADR-0036 §3), which is the same cost as any Profile edit. The configuration publish clears the settings cache (ADR-0044 §1). No effect on list screens' p95.

**How it is tested:**
- Unit: the file schema; the coverage of scope and `outOfScope` over the Permission catalogue, with declared-future keys (§3.1: unknown and not pending fails; pending but shipped fails); known `built_in_key`s; Settings that exist (or are pending), are `TemplateEligible` and have valid values; "view follows edit"; flow completeness over shipped keys (some built-in Profile holds `prebill-batches.run`, `prebills.review-own` or `review-edit`, `prebills.forward`, `draft-invoices.issue`, and `invoices.issue` once shipped); the diff and custom-change computation, property tests:
  - apply(T) then preview(T) is empty; apply(A), apply(B), apply(A) with everything selected gives A's state; custom items start unselected;
  - a Setting with a `preload` baseline equal to the default is custom and unselected;
  - an item that already equalled the template when it was applied gets a `template` baseline row; if the firm later changes it by hand, it is custom, and re-applying the template offers to undo it unticked (the case of re-review item 1: `prebills.view` added to Advogado by hand, `small-firm` applied, then removed by hand);
  - an interview adjustment (`interview` origin) is custom in a later preview of the plain template, and is compared by value when the interview is applied again: answering Q4 `partners` then re-running with Q4 `lawyers` ticks "+ Emitir faturas" on Advogado; a hand change made after the first interview stays unticked;
  - for every one of the 72 answer combinations the plan is the same whatever the Tenant's current grants (a function of answers and files only);
  - a Permission that entered the scope after the last application, granted by its migration per ADR-0036 §4, is not custom; its revoke on switching to Escritório enxuto (when enxuto differs) is selected.
- **Architecture** (`tests/Architecture.Tests`): only the `WorkflowTemplates` namespace of the Configuration module references `WorkflowTemplateApplication`, `WorkflowTemplateBaseline` or the applied template key; `Configuration.Contracts` exposes no member returning the applied key; no other module references the template files. **Web:** an ESLint `no-restricted-imports` rule lets only `web/src/features/workflow-templates` import its `api.ts` (the `applied` field), so no screen branches on the template.
- API, PostgreSQL and Oracle (`WorkflowTemplateApiTests`):
  - on a freshly migrated Tenant, Faturamento centralizado previews empty;
  - the Examples of §5;
  - 409 `stale`, and the idempotent replay;
  - 403 with only one of the two Permissions; 403 `administrator-only` on a privileged built-in (Example 13); 422 `view-follows-edit`; a Profile edited concurrently gets 409 on save;
  - the `access_change` and `tenant_setting_change` sources.
- `SensitiveEndpointMatrixTests` parameterised per template: the expected matrix comes from the template file applied to a Tenant.
- e2e (§8 step 4):
  - on the `demo` Tenant (Faturamento centralizado), `diego.billing` generates; `carla.partner` reviews two Matters on one Pre-bill, delegates one to another partner, and asks `lucas.coordinator` for a second review; `diego.billing` forwards and issues the Draft Invoice;
  - on the `demo-small` Tenant (Escritório enxuto), a lawyer generates, reviews their own section, forwards and issues the Invoice; then generates a batch *Encaminhada para faturar* and issues without review;
  - a third flow applies a template through the screen and checks the preview's custom-change marks.
- Performance: no case needed (bounded sizes above). The 3,000-item preview is a unit-test fixture with a 200 ms assertion.

## 5. Acceptance Examples

Synthetic Tenant, built-in Profiles as seeded. Users: `ana.admin` (Administrador), `carla.partner` (Sócio revisor), `bruno.lawyer` (Advogado), `diego.billing` (Faturista), `elisa.billingadmin` (Administrador de faturamento, neither `configuration.manage` nor `profiles.manage`).

1. **Fresh Tenant, centralizado.** `ana.admin` previews `centralized-billing`: "Nada a mudar". Applying records an application with 0 items, and the header says "Modelo aplicado: Faturamento centralizado (versão 1)".
2. **Switch to enxuto.** The preview lists, for Sócio revisor, + Revisar qualquer pré-fatura, + Emitir faturas, + Cancelar faturas and the rest of §3.3, and for Advogado the same without the cancels, the reissue, `billing-review-any`, batch management and the billing registries (Billing Arrangements, Fee Types, rates); Advogado does get + Cadastrar clientes and + Cadastrar casos. No Setting changes (both templates agree). Every item is selected. After applying, `bruno.lawyer` sees Faturamento › Pré-faturas and *Gerar pré-faturas*. The Profiles history shows one row per Profile, "pelo modelo Escritório enxuto (versão 1)".
3. **Custom change kept.** After step 2, `ana.admin` removes "Cancelar faturas" from Sócio revisor by hand, then applies `small-firm` again. The preview has one item, "+ Cancelar faturas", marked "ajuste do escritório em … por ana.admin" and unticked. Applying with it unticked changes nothing and records "1 ajuste mantido".
4. **Switch back.** `ana.admin` applies `centralized-billing`. Removals on Advogado (− Emitir faturas, …) are ticked. Applying restores the seeded grants, except the custom change of example 3, which is unticked.
5. **Stale.** `ana.admin` opens the preview. Another Tenant Admin then adds a Permission to Advogado. Apply gets 409 `stale`, and the screen shows "Os perfis mudaram desde a prévia" with the new preview.
6. **Permissions.** A Tenant Profile "Configurador" holds `configuration.manage` only; its User sees the menu item disabled with its reason, and `POST …/apply` gets 403. `elisa.billingadmin` (Administrador de faturamento, neither Permission) doesn't see the menu item.
7. **Untouched.** A custom Profile "Contratos" and the Administrador are absent from every preview. Users' Profiles are unchanged after any apply.
8. **Deleted built-in.** The Tenant deleted Faturista. The preview shows "Perfil Faturista excluído pelo escritório: o modelo não o recria", and the other items apply.
9. **Enxuto flow** (`demo-small`, once `invoices.issue` ships). `bruno.lawyer` (Advogado; his Professional is marked as allowed to review, so he can be and is M1's Responsible Partner, ADR-0051) generates November's batch. M1's section has Bruno as Section Reviewer. He cuts 30 minutes of his own entry (allowed, he is on M1's route), concludes, forwards and issues Invoice 1001. He can't cancel it (no `invoices.cancel`): the action is disabled with "Seu perfil não permite cancelar faturas". `carla.partner` cancels it.
10. **No review** (`demo-small`, once `prebill-batches.skip-review` ships). `bruno.lawyer` starts a batch with *Encaminhada para faturar*. The Pre-bills start forwarded, with the history "revisão dispensada", and he issues them.
11. **Centralizado flow** (`demo`). `diego.billing` generates. `carla.partner` reviews M1 and M2 on Pre-bill 7001, delegates M2 to another partner, and asks `lucas.coordinator` (Coordenador, `review-own`) for a second review of M1. Asking `bruno.lawyer` is refused, and the picker doesn't list him. `diego.billing` forwards and issues the Draft Invoice.
12. **New version.** Release 1.1 ships `small-firm` version 2, which adds `payments.record` to Sócio revisor and Advogado. A Tenant on version 1 gets the banner and a Notification. Its preview shows the two additions. Nothing changes until `ana.admin` applies.
13. **Privileged built-in.** The Tenant added `profiles.manage` to Sócio revisor. `marina.manager`, a Tenant Admin acting with a custom Profile that holds `profiles.manage` and `configuration.manage`, previews `small-firm`: Sócio revisor's items are disabled with "Perfil privilegiado: só quem atua como Administrador pode alterá-lo"; an API call selecting them gets 403 `administrator-only` and nothing is written. `ana.admin` (Administrador) applies them.
14. **Migrated Setting kept.** The Pre-load mapped `APROVACAOMINUTA = S` → `billing.draftApprovalRequired` on (equal to the default) with a `preload` baseline. A template whose value were off shows that item as "valor do sistema anterior", unticked. (Both shipped templates keep it on, so this runs with a test template.)
15. **Permission added by a release.** Release 1.2 adds `receivables.record`; its migration grants it to the Administrador financeiro (ADR-0036 §4). A Tenant that applied `small-firm` version 2 previews version 3: the Administrador financeiro's grant is not marked as an adjustment (no baseline row, so the baseline is Faturamento centralizado's value, which the migration granted), and the additions for Sócio revisor and Advogado are ticked.
16. **Interview picks enxuto with adjustments.** On a fresh Tenant, `ana.admin` answers Q1 `lawyers`, Q2 `matter-lawyers`, Q3 `optional`, Q4 `partners`, Q5 `no`. The summary says "Sugerimos Escritório enxuto com 3 ajustes (7 permissões)":
    - Q2: − Revisar qualquer pré-fatura on Advogado (reviews only their Matters);
    - Q3: + Lotes de pré-faturas: dispensar revisão on Administrador de faturamento;
    - Q4: − Emitir minutas, − Registrar aprovação de minutas, − Cancelar minutas, − Emitir faturas, − Enviar faturas e minutas ao cliente on Advogado, who keeps Ver faturas e minutas and Encaminhar pré-faturas.
    The preview shows the enxuto items plus these; applying records the answers, and the history shows them.
17. **Answers never undone silently.** After example 16, applying plain `small-firm` shows "+ Revisar qualquer pré-fatura" on Advogado as "ajuste do escritório (respostas do assistente)", unticked.
18. **A new answer supersedes the old one.** After example 16, `ana.admin` runs the interview again and changes only Q4 to `lawyers`. The preview shows "+ Emitir faturas" and the other four Q4 items on Advogado **ticked**; the Q2 and Q3 items don't appear (unchanged). Had she also removed "Encaminhar pré-faturas" from Advogado by hand in between, that item would show as an adjustment, unticked.

## 6. Pre-load

- The Pre-load never applies a template (ADR-0059 §8). Profiles migrated from LegalDesk 12 `SIS_PERFIL` (when the Profiles step ships, `AP` §6) are custom Profiles, so templates never touch them.
- Each template-eligible Setting mapped from a legacy preference (for example SISJURI `APROVACAOMINUTA` → `billing.draftApprovalRequired`, `PaymentTermsPreload`) gets a baseline row with `origin = preload`, whatever its value (§3.6). It is therefore a **custom change** in every later preview, unticked, even when it equals the default.
- The **Readiness Scan** suggests a template with the finding `workflow-template-suggestion`. It counts, over the last 12 months of legacy data, the Users who issued pré-faturas or faturas whose legacy profile also records time. Mostly the same people suggests Escritório enxuto, and separate billing users suggest Faturamento centralizado. Codes and counts only (ADR-0025). The Tenant Admin decides after the Pre-load, on this screen.
- No legacy table is taken over by this Feature, so it adds no Legacy Archive scope.

## 7. Open questions (for the product owner)

All answered by the owner on 2026-12-04 (kept as history).

- **O1. "Review optional" in Escritório enxuto: what happens to a Pre-bill nobody reviews?**
  - Checked:
    - SISJURI lets the batch choose the initial status (1 in review, 2 for minuta, 4 for fatura, `EPFD:668`, `PB` §3.3);
    - LegalDesk 12 does the same with `P` / `EM` / `EF` and lets the current reviewer of any Matter forward (`BKO/10-estados-e-regras.md:20-48`, `PR` §3.3);
    - neither auto-concludes.
  - Options:
    - **(a)** no new rule: the generator reviews their own sections and forwards, or skips review per batch with `prebill-batches.skip-review`, granted to both Profiles in this template (§3.3);
    - (b) (a) plus a template-eligible Tenant Setting `billing.batchInitialStatusDefault` (enxuto: *Encaminhada para faturar*), so skipping is the proposed choice;
    - (c) auto-conclude the sections whose reviewer is the User who generated the batch.
  - **Recommendation (a):** it adds no billing rule and keeps the review visible. (b) can come later if pilot firms ask. (c) hides review acts from the history.
  - *Decided 2026-12-04 by the owner.* (a).
- **O2. Expenses in the templates.**
  - Checked: SISJURI and LegalDesk 12 approve expenses (`LANC:416-471`; `SDC:431-500`), and SISJURI bills only the Finance-fed ledger (`DespesaDM.pas:139-152`), as cited in `EX` §7 D8. The expenses Spec made approval a setting, default on (`EX` D8, owner 2026-12-04). Neither legacy system has a small-firm mode.
  - Recommended then: expense approval off for Escritório enxuto, on for Faturamento centralizado.
  - **Decided 2026-12-04 by the owner, differently:** Pre-bills with expenses are issued by the same rule as fee Pre-bills in every template: the same review, skip-review, forward and issue path, with no separate expense path per template. So **a template sets no expense-specific rule**, and `timeExpense.expenseApprovalRequired` (`EX` D8) is **not a template value**: it keeps its Tenant default (on) and is changed only on Administração › Configurações. This agrees with `EX` §3.3 and D8, which are unchanged; `EX` records it. The `expenses.*` grants of §3.2-§3.3 stay: they say who may record, approve and review expenses, not how expense Pre-bills are issued.
- **O3. Client approval of Draft Invoices in Escritório enxuto.**
  - Checked: SISJURI `APROVACAOMINUTA` (`BF/Frames/EmissaoFaturaSelecaoFA.pas:360-365`, `IN` §3.1).
  - **Recommendation: keep on.** It is the Client's approval, applies only to arrangements with `draftRequired`, and the firm chose a minuta for that arrangement.
  - *Decided 2026-12-04 by the owner.* Keep on.
- **O4. Name.**
  - LegalDesk 12's *Modelo de fluxo de trabalho* is the task automation engine (`LD/.ia/manual-regras/index.html:4949-4957`), and the glossary's Automation entry avoids "workflow".
  - **Recommendation:** pt-BR **Modelo de operação**, es **Modelo de operación**, and en keeps **Workflow Template** (owner's term, never "workflow" alone). Alternative: en "Operating template", so all three languages agree.
  - *Decided 2026-12-04 by the owner.* *Modelo de operação* / *Modelo de operación* / *Workflow Template*.
- **O5. How much an Advogado does in Escritório enxuto.**
  - Checked: LegalDesk 12 keeps the pré-fatura grants apart, `ALTERAR, EMITIR, CANCELAR, WO` (`BKO/03-permissoes.md:70-80`, `IN` §3.13), and "o revisor atual não cancela" (`BKO/10-estados-e-regras.md:40`).
  - **Recommendation:** the Advogado generates, reviews any Pre-bill, forwards, recalls and issues and sends Draft Invoices and Invoices. They also register Clients and Matters and see billing data. Only the Sócio revisor cancels or reissues Invoices, cancels Pre-bills, changes Billing Arrangements, Fee Types and rates, manages everyone's batches and schedules, and reviews any Matter's time (`billing-review-any`) (§3.3).
  - *Decided 2026-12-04 by the owner.* As recommended.
  - *Correction 2026-12-04 (review of the engine PR):* the §3.3 table, the §3.10 Q4 rows and Examples 16 and 18 had given `invoices.reissue` to the Advogado, against this decision and Example 2. They now follow O5: only the Sócio revisor reissues.
- **O6. A "senior lawyer" Profile for the second review in Faturamento centralizado.**
  - Checked: LegalDesk 12 ships no lawyer or billing profiles; each customer builds its own `SIS_PERFIL` rows (ADR-0036 Context), and *Coordenador* is the usual firm profile for team leads (`docs/legacy/timesheet-policies-research.md` §1, `AP` §2). Its pré-fatura grants are per action, not per seniority (`BKO/03-permissoes.md:70-80`).
  - **Recommendation:** no new built-in Profile. Give the senior lawyer Coordenador, or add `prebills.review-own` to a Profile of the Tenant's own.
  - *Decided 2026-12-04 by the owner.* No new built-in Profile.
- **O7. Existing Tenants** (the `demo` Tenant, the pilot).
  - **Recommendation:** no automatic application. They show "Nenhum modelo aplicado… igual a Faturamento centralizado" until a Tenant Admin applies one.
  - *Decided 2026-12-04 by the owner.* No automatic application.
- **O8. Expenses grants of the two administrator Profiles.** `EX` §3.13 granted several `expenses.*` keys to "Administradores", while its `expense-types.manage` row listed "Administradores, Administrador de faturamento" separately, so it could mean the Administrador only, or also the Administrador de faturamento and/or the Administrador financeiro.
  - *Decided 2026-12-04 by the owner, as recommended:* the Administrador only (it has everything anyway); the Administrador de faturamento gets `expenses.view-all` (it already sees all time) and nothing that records or approves (ADR-0036 §10 keeps it off operational work); the Administrador financeiro gets nothing. `EX` §3.13 now says so; the expenses PR applies it to its migration and both template files.
- **O9. `prebill-batches.view-all` for the Sócio revisor (Spec and code differed).** `PB` §10 listed Administrador and Sócio revisor; the seed (`PrebillCoreSql.cs:27-31`) grants it to the Faturista only.
  - *Decided 2026-12-04 by the owner, as recommended:* `PB` §10 corrected to the seed (a partner follows their own Pre-bills through *Minhas revisões*, not every batch). The template follows the seed.

## 8. Delivery plan (PR-sized)

1. **Docs** *(internal)*: this Spec, ADR-0059, the glossary and terminology entries.
2. **Engine** *(feature)*:
   - the schema and the two files: shipped keys with their grants, every other key of §3.2-§3.3 as pending (§3.1); each shipping PR moves its keys out of `pending`;
   - the loader;
   - `TemplateEligible` on the two Settings;
   - `workflow_template_application`, `workflow_template_baseline`, the two `source` columns and the indexes `access_change (profile_id, occurred_at)` and `tenant_setting_change (setting_key, version_number)` (both migrations); the Pre-load writes `preload` baselines for the Settings it maps;
   - `IProfileGrants` with the Profiles screen's rules (guard, view follows edit, version bump, lock order);
   - the architecture test and the web import rule of §4;
   - the preview and apply API, and the history text "pelo modelo …";
   - unit and API tests, and `SensitiveEndpointMatrixTests` per template;
   - a row in `scripts/oracle-shard-timings.tsv` for each new test class.
   Examples 1–8, 12–15.
3. **Screen** *(feature)*: Administração › Modelo de operação, the Início banner (User Preference), the Notification of a new version, and the Feature Guide (outline below), Guided Tour and field help in pt-BR, en and es; golden Help Assistant cases. Examples 2–6 in e2e.
3b. **Interview** *(feature, after step 3)*: `interview.json` and schema, the plan endpoint, the answers on the application row and the `interview` baseline origin, the five-step dialog and its entry points, the Feature Guide section and Guided Tour step in pt-BR, en and es. Tests: a unit table over all 72 answer combinations (2 × 3 × 2 × 3 × 2), each giving one deterministic plan that keeps view follows edit and flow completeness (someone generates, someone reviews or may skip, someone issues); API tests for `invalid-answer`, `stale` and a client that sends its own adjustments (ignored); e2e: answer the five questions (the apply answered from the network, since e2e shares the demo Tenant; the API tests apply for real), see "Sugerimos Escritório enxuto com N ajustes", apply, and check the history shows the answers. Examples 16–18.
4. **Demo Tenant `demo-small` and the e2e flows** *(internal)*: `make seed` provisions it with Escritório enxuto and its demo Users. Examples 9–11.
5. **Readiness Scan suggestion** *(feature, with the Profiles Pre-load)*: §6.
6. **Setup Checklist step** *(feature, with the Setup Checklist)*: the banner becomes its first step.

**Later (not now; owner 2026-12-04):** *Salvar minha configuração como modelo*, for Legal Desk staff and implementation partners only: it exports a Tenant's built-in Profiles' in-scope grants and template Settings as a template file, which is then released through the same repository review (ADR-0059 §7). Firms never author templates in the app.

**Feature Guide outline** (`web/src/features/workflow-templates/guide/{pt-BR,en,es}.md`, user words, no developer material, ADR-0046):

| Section | pt-BR | en | es | Content |
|---|---|---|---|---|
| What it is | O que é um modelo de operação | What a workflow template is | Qué es un modelo de operación | One choice that sets the ready-made Profiles and a few settings for how the firm bills; it can be changed later |
| The two templates | Faturamento centralizado ou escritório enxuto? | Centralized billing or small firm? | ¿Facturación centralizada o estudio pequeño? | Who generates, reviews, issues and approves in each; how to tell which fits |
| Choosing and changing | Escolher ou trocar o modelo | Choosing or switching templates | Elegir o cambiar el modelo | The preview, ticked and unticked items, applying, the history |
| Your adjustments | O que acontece com os ajustes do escritório | What happens to your firm's adjustments | Qué pasa con los ajustes del estudio | Never undone unless ticked; Profiles of your own and the Administrador never change |
| Review without a reviewer | Pré-fatura sem revisão no escritório enxuto | Prebills without review in a small firm | Prefacturas sin revisión en un estudio pequeño | Reviewing one's own Matters (mark your Professional as partner or allowed to review, so you can be the Responsible Partner), or "dispensar revisão" in the batch; what is still never allowed on one's own time |
| New versions | Quando o modelo ganha uma versão nova | When a template has a new version | Cuando el modelo tiene una versión nueva | The banner and Notification; nothing changes until you apply |
| The five questions | Responder às perguntas | Answering the questions | Responder las preguntas | What each question means, how the answers pick a template and adjustments, and that the preview still shows everything first |
| Who can do this | Quem pode aplicar um modelo | Who can apply a template | Quién puede aplicar un modelo | Both Permissions, and why |
