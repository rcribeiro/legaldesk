# Spec: Workflow Templates (Modelos de operação)

**Status:** Proposed 2026-12-04, from the product owner's decision of 2026-12-04 (option A). ADR-0059 decides it. It follows ADR-0036 (Profiles and Permissions), ADR-0044 (Tenant Settings), ADR-0019 (versioned configuration), ADR-0009 (no per-customer code) and ADR-0046 (guides). Wording follows `GLOSSARY.md` and `docs/terminology.md`. Legacy evidence is cited as `file:line` (ADR-0014).

Abbreviations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`; `AP` = `docs/specs/access-by-permission.md`; `PB` = `docs/specs/prebill-batches.md`; `PE` = `docs/specs/prebill-emission.md`; `PR` = `docs/specs/prebill-review.md`; `TR` = `docs/specs/time-review-by-matter.md`; `IN` = `docs/specs/invoices.md`; `EX` = `docs/specs/expenses.md`.

## 1. Status and scope

**In:**
- the template file format;
- the two first templates, Faturamento centralizado and Escritório enxuto, with every built-in Profile's grants and every workflow Setting;
- the preview, confirm and apply flow, with its audit;
- the screen Administração › Modelo de operação, and the first-use banner until the Setup Checklist exists;
- new template versions;
- Pre-load interaction;
- tests and the second demo Tenant.

**Out:**
- templates written by Tenant Admins (ADR-0059, Considered options);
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
| Workflow Template | Modelo de operação | Workflow template | Modelo de operación | A starting set of Permission grants for the built-in Profiles and of workflow Tenant Settings that a Tenant applies, and may apply again or switch, at any time (ADR-0059). Proposed glossary entry, §7 O4 |
| Faturamento centralizado (`centralized-billing`) | Faturamento centralizado | Centralized billing | Facturación centralizada | The template for firms with billing staff; equals the seeded grants |
| Escritório enxuto (`small-firm`) | Escritório enxuto | Small firm | Estudio pequeño | The template for firms without billing staff, where lawyers and partners bill |
| Template application | Aplicação do modelo | Template application | Aplicación del modelo | One confirmed apply: what changed, what was kept, by whom, when |
| Custom change | Ajuste do escritório | Firm adjustment | Ajuste del estudio | A grant or Setting whose current value differs from the last application (or from the seed), so the Tenant changed it by hand |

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
- `grants` has an entry for every built-in `built_in_key` except `administrator`. Each entry is the full set of in-scope Permissions that Profile grants. Any in-scope Permission not listed is not granted.
- `settings` names only Settings whose module marks them `TemplateEligible`, with a valid value. A Setting not listed is not touched.
- `version` increases on every released change to the file. Files are immutable per version: Git keeps the history, and each application stores the content it applied (§3.6).

### 3.2 Faturamento centralizado (`centralized-billing`)

Columns: Sóc = Sócio revisor, Ger = Gerente jurídico, Coo = Coordenador, Adv = Advogado, Par = Paralegal, Est = Estagiário, Sec = Secretariado, Fat = Faturista, AdmF = Administrador de faturamento, Fin = Administrador financeiro, RO = Somente consulta. The Administrador has every Permission and is not part of any template. ✓ granted, – not granted. A row with several keys grants them together. A key starting with `.` belongs to the family of the first key in its row.

Each cell is the built-in grant decided in the Spec named in **Source**. This template is those decisions gathered in one place, and it adds nothing. Where a Spec's grant has not shipped yet, the template file gains the row in the PR that ships the Permission (rule 4 below).

| Permission | Sóc | Ger | Coo | Adv | Par | Est | Sec | Fat | AdmF | Fin | RO | Source |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| **Billing reads** | | | | | | | | | | | | |
| `billing-arrangements.view` | ✓ | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | AP §3.2 |
| `billing.view-amounts` | ✓ | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | AP §3.2 |
| `rates.view` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 |
| `time-entries.view-billing` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 |
| `billing-issues.view` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 |
| **Registries** | | | | | | | | | | | | |
| `clients.edit`, `matters.edit` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | ADR-0036 §8 |
| `billing-arrangements.edit` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 |
| `billing-arrangements.fee-types` | – | – | – | – | – | – | – | – | ✓ | – | – | AP §3.2 |
| `rates.edit` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2 |
| **Pre-bill batches** | | | | | | | | | | | | |
| `prebill-batches.run` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PB §10 |
| `prebill-batches.schedule` | – | – | – | – | – | – | – | ✓ | – | – | – | PB §10 |
| `prebill-batches.view-all` | ✓ | – | – | – | – | – | – | ✓ | – | – | – | PB §10 |
| `prebill-batches.manage-all` | – | – | – | – | – | – | – | ✓ | – | – | – | PB §10 |
| `prebill-batches.skip-review` | – | – | – | – | – | – | – | ✓ | – | – | – | PB §10 |
| **Pre-bills** | | | | | | | | | | | | |
| `prebills.view` | ✓ | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | PE §3.12 |
| `prebills.review-own` | ✓ | ✓ | ✓ | – | – | – | – | – | – | – | – | PR §3.13 (O11) |
| `prebills.review-edit` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 |
| `prebills.lower-total` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 |
| `prebills.raise-total` | ✓ | – | – | – | – | – | – | – | ✓ | – | – | PR §3.13 |
| `prebills.delegate` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 |
| `prebills.forward`, `prebills.recall` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 |
| `prebills.cancel` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | PE §3.12 |
| **Time review** | | | | | | | | | | | | |
| `time-entries.view-all` | ✓ | ✓ | – | – | – | – | – | ✓ | ✓ | – | – | AP §3.2, TR §3.10 |
| `time-entries.approve`, `time-entries.reject` | ✓ | ✓ | ✓ | – | – | – | – | – | – | – | – | AP §3.2 |
| `time-entries.approve-any` | ✓ | ✓ | – | – | – | – | – | – | – | – | – | AP §3.2 |
| `time-entries.billing-review` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | TR §3.10, PR §3.13 |
| `time-entries.billing-review-any` | – | – | – | – | – | – | – | – | – | – | – | TR §3.10 |
| `time-entries.edit-billable-time`, `.edit-narrative`, `.transfer`, `.edit-day`, `.record-on-review` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | TR §3.10, PR §3.13 |
| `time-entries.set-billable` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | ADR-0036 §8 |
| `time-entries.change-billed-as` | ✓ | – | – | – | – | – | – | ✓ | – | – | – | ADR-0036 §8 |
| `time-entries.change-activity-type`, `.write-off`, `.edit-productive-time` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | PR §3.13 |
| **Expenses** | | | | | | | | | | | | |
| `expenses.record` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – | – | EX §3.13 |
| `expenses.record-for-others` | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | – | EX §3.13 |
| `expenses.view-all` | ✓ | ✓ | – | – | – | – | – | ✓ | ✓ | – | – | EX §3.13 |
| `expenses.approve` | ✓ | – | ✓ | – | – | – | – | ✓ | ✓ | – | – | EX §3.13 |
| `expenses.set-billable`, `.write-off`, `.edit-narrative` | ✓ | – | – | – | – | – | – | ✓ | ✓ | – | – | EX §3.13 |
| `expenses.transfer` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | EX §3.13 |
| `expenses.closed-matter` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | EX §3.13 |
| **Draft Invoices and Invoices** | | | | | | | | | | | | |
| `invoices.view` | ✓ | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | IN §3.13 |
| `draft-invoices.issue`, `draft-invoices.approve` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 |
| `draft-invoices.cancel` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 |
| `invoices.issue`, `invoices.send` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 |
| `invoices.reissue` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 |
| `invoices.cancel` | – | – | – | – | – | – | – | ✓ | ✓ | – | – | IN §3.13 |

The Expenses rows read `EX` §3.13's "Administradores" as the Administrador de faturamento (the Administrador has everything anyway). The expenses PR confirms this when it adds the keys.

**Workflow Settings:**

| Setting | Value | Built | Source |
|---|---|---|---|
| `billing.holdPrebillsUntilTimeReviewed` (Reter pré-faturas até a revisão das horas) | off | yes | ADR-0053 §8, default |
| `billing.draftApprovalRequired` (Exigir aprovação da minuta antes da fatura) | on | yes | `IN` §3.1, default; SISJURI `APROVACAOMINUTA` |
| `timeExpense.expenseApprovalRequired` (Exigir aprovação de despesas) | on | with expenses | `EX` §3.3, default |

**Rules for every template:**
1. **The workflow it enables.**
   - The Faturista generates (`prebill-batches.run`).
   - Each Pre-bill section's flow is the Matter's Responsible Partner, Matter Reviewer and Other Reviewers who hold `prebills.review-own` or `prebills.review-edit` (`PR` §3.2, O11).
   - A partner reviews several of their Matters on one Pre-bill, hands a section to another partner (Delegar, which needs nothing for one's own section), or asks for a second review (*Concluir e pedir segunda revisão*), always to someone who holds `review-own`.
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
| `prebill-batches.view-all` | ✓ | – | – | **✓** | – | – | – | ✓ | – | – | – | +Adv |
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
| `expenses.record` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | – | – | – |
| `expenses.record-for-others` | – | – | – | – | – | – | ✓ | ✓ | ✓ | – | – | – |
| `expenses.view-all` | ✓ | ✓ | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `expenses.approve` | ✓ | – | ✓ | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `expenses.set-billable`, `.write-off`, `.edit-narrative` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Adv |
| `expenses.transfer` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `expenses.closed-matter` | **✓** | – | – | – | – | – | – | ✓ | ✓ | – | – | +Sóc |
| **Draft Invoices and Invoices** | | | | | | | | | | | | |
| `invoices.view` | ✓ | – | – | **✓** | – | – | – | ✓ | ✓ | ✓ | – | +Adv |
| `draft-invoices.issue`, `draft-invoices.approve` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `draft-invoices.cancel` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `invoices.issue`, `invoices.send` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `invoices.reissue` | **✓** | – | – | **✓** | – | – | – | ✓ | ✓ | – | – | +Sóc +Adv |
| `invoices.cancel` | **✓** | – | – | – | – | – | – | ✓ | ✓ | – | – | +Sóc |

**Workflow Settings:**

| Setting | Value | Why |
|---|---|---|
| `billing.holdPrebillsUntilTimeReviewed` | off | The lawyer who generates the Pre-bill is usually the one who reviews the time: holding the Pre-bill would only add a step |
| `billing.draftApprovalRequired` | on | This is the **Client's** approval of a minuta, not an internal review. It only matters for arrangements that require a Draft Invoice (`draftRequired`, `IN` §3.2). *Default, owner to confirm, §7 O3* |
| `timeExpense.expenseApprovalRequired` | **off** | Nobody approves expenses in a firm of a few lawyers. Off, each saved expense is approved by the system and recorded as such (`EX` §3.3). *Default, owner to confirm, §7 O2* |

**What "review optional" means here.** No new billing rule is needed (*Default, owner to confirm, §7 O1*). The template only says who may act. The Pre-bill keeps its states, guards and audit (`PR` §3.3, `IN` §3.1). There are two paths:
- **Review by the same person.** A lawyer or partner generates the batch (`prebill-batches.run`). Their Matters' sections come to them as Section Reviewer, because they are the Responsible Partner and now hold `prebills.review-own`. They conclude, which also marks their own time Reviewed: ADR-0053 §6 allows billing actions on one's own time on one's own Matter route. Then they forward (`prebills.forward`) and issue (`invoices.issue`). A section with nobody in its flow is acted on by any `prebills.review-edit` holder, who is any lawyer here.
- **No review.** The person generating chooses the initial status *Encaminhada para faturar* (or *para minuta*) in the batch dialog, which `prebill-batches.skip-review` allows (`PB` §3.3; SISJURI `cbSituacao` 1 / 2 / 4, `EPFD:668`; LegalDesk 12 `P` / `EM` / `EF`). The Pre-bills skip review and their history says "revisão dispensada". The batch dialog still proposes *Em revisão* by default.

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
- **Preview dialog** (§3.5), then the confirmation banner: "Modelo aplicado: 46 permissões alteradas em 2 perfis e 2 configurações. 3 ajustes do escritório mantidos."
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
  - `custom` is set as ADR-0059 §3. `changedAt` and `changedBy` come from the latest `access_change` or `tenant_setting_change` row for that Profile or Setting, for display only.
- **Dialog:**
  - one section per Profile, with additions ("+ Revisar qualquer pré-fatura") and removals ("− Emitir faturas");
  - a Settings section showing "Exigir aprovação de despesas: Sim → Não";
  - items with `custom` are marked "ajuste do escritório em 12/11/2026 por ana.admin" and start unticked;
  - a counter "Serão aplicadas 44 de 47 alterações", and buttons **Aplicar** and **Cancelar**;
  - an empty preview says "Nada a mudar: o escritório já segue este modelo".
- `POST /api/workflow-templates/{key}/apply` takes `{ version, selectedItemIds, accessGeneration, profileVersions, configurationVersion }` and an `Idempotency-Key`. In one transaction it:
  1. checks the versions, else 409 `stale`;
  2. re-validates each Setting through its module (`ITenantSettingsProvider`), else 422 `{ path, code, message }`;
  3. writes the grants through `IProfileGrants.ApplyAsync(plan, source, transaction)`, which writes the `access_change` rows and bumps `access_generation` once;
  4. publishes one configuration version with the Setting changes (`tenant_setting_change` rows, source);
  5. inserts the `workflow_template_application` row.
  It returns the application with its counts.
- The same Tenant Admin applying twice with the same `Idempotency-Key` gets the first answer. Two Tenant Admins applying at once: one wins, and the other gets 409 `stale`.
- **The Administrator Profile, custom Profiles and Users' Profiles are never in a plan.** A plan whose result would leave no built-in Profile (other than the Administrador) able to generate, review or issue (for example, because the Tenant deleted them) is still allowed. The preview then warns, for each step nobody can do, "Nenhum perfil além do Administrador poderá emitir faturas".

### 3.6 Data

`workflow_template_application` (Configuration, both migrations, `ToTable(this.PortableTable(...))`):
- `id`;
- `template_key`, `template_version`;
- `applied_by` (sign-in), `applied_at`;
- `items_applied`, `items_kept`: JSON, each `{ profile, permission | setting, from, to }`;
- `resulting_state`: JSON, the in-scope grants per built-in Profile and the template's Setting values after the apply;
- `template_content`: JSON, the file as applied;
- `configuration_version`.
Index `(applied_at, id)`. The table is append-only: no update, no delete.

`access_change.source` and `tenant_setting_change.source` are new nullable columns (≤ 100), `workflow-template:<key>@<version>`. The Profiles and Settings history screens show "pelo modelo Escritório enxuto (versão 1)". `IProfileGrants` is in `Identity.Contracts`, and Configuration already references `Identity.Contracts`, so no new module reference is needed.

### 3.7 New template versions

- A released file with a higher `version` than the Tenant's last application shows the banner of §3.4. Each Tenant Admin gets one Notification per new version: "O modelo Escritório enxuto tem uma versão nova; veja o que muda".
- Its preview is the normal preview of the new version. Nothing is applied until a Tenant Admin confirms.
- A migration that grants a new Permission to built-in Profiles still follows ADR-0036 §4, which gives Faturamento centralizado's grants. On an Escritório enxuto Tenant the new version's preview then offers the enxuto grants of that Permission.

### 3.8 Permissions

No new Permission. Applying needs both `profiles.manage` and `configuration.manage`, because a template changes Profiles (ADR-0036 §6: a template never touches a privileged Profile, so the `administrator-only` guard is never hit) and Settings (ADR-0044).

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
| Template files in a release | 2 | 2 | 10, each ≤ 50 KB |

**Queries and indexes:**
- Preview: one query for the built-in Profiles and their grants (`profile` by `built_in_key`, `profile_permission` by `profile_id`, existing indexes), one read of the published configuration (cached, ADR-0044), the latest application (index `(applied_at, id)`, first row), and the latest `access_change` per touched Profile and Setting for display (existing `ix_access_change_occurred_at_id` plus the Profile filter, ≤ 20 Profiles).
- Apply: ≤ 3,000 inserts and deletes on `profile_permission` (batched, one statement per Profile and kind), ≤ 20 `access_change` rows (one per Profile, as today), one configuration publish, one application insert.
- No query scans a large table. Templates are parsed once per process from embedded resources into an immutable object. They are not Tenant data, and not a cache keyed by Tenant.

**Pagination:** Histórico pages by keyset `(applied_at, id)`, 25 per page, with the count on the first page. A preview is bounded (≤ 3,000 items) and returned whole.

**Memory per request:**
- Server: preview ≤ 3,000 small items (< 1 MB); apply the same plus the snapshot JSON (< 200 KB).
- Browser: one preview (< 1 MB), the grant tables of ≤ 10 templates (< 500 KB), one Histórico page.

**Time and timeouts:** preview < 200 ms, apply < 1 s at the largest volume, both in the request. The apply transaction holds row locks on ≤ 20 `profile` rows, the access generation row and the configuration publish lock for < 1 s. No worker job.

**Load on others:** the access generation bump makes every User's next request resolve access again (one keyed query each, ADR-0036 §3), which is the same cost as any Profile edit. The configuration publish clears the settings cache (ADR-0044 §1). No effect on list screens' p95.

**How it is tested:**
- Unit: the file schema; the coverage of scope and `outOfScope` over the Permission catalogue; known `built_in_key`s; Settings that exist, are `TemplateEligible` and have valid values; "view follows edit"; workflow completeness (some built-in Profile holds `prebill-batches.run`, `prebills.review-own` or `review-edit`, `prebills.forward`, `draft-invoices.issue` and `invoices.issue`); the diff and custom-change computation (property test: apply(T) then preview(T) is empty; apply(A), apply(B), apply(A) with everything selected gives A's state; custom items start unselected).
- API, PostgreSQL and Oracle (`WorkflowTemplateApiTests`):
  - on a freshly migrated Tenant, Faturamento centralizado previews empty;
  - the Examples of §5;
  - 409 `stale`, and the idempotent replay;
  - 403 with only one of the two Permissions;
  - the `access_change` and `tenant_setting_change` sources.
- `SensitiveEndpointMatrixTests` parameterised per template: the expected matrix comes from the template file applied to a Tenant.
- e2e (§8 step 4):
  - on the `demo` Tenant (Faturamento centralizado), `diego.billing` generates; `carla.partner` reviews two Matters on one Pre-bill, delegates one to another partner, and asks `lucas.coordinator` for a second review; `diego.billing` forwards and issues the Draft Invoice;
  - on the `demo-small` Tenant (Escritório enxuto), a lawyer generates, reviews their own section, forwards and issues the Invoice; then generates a batch *Encaminhada para faturar* and issues without review;
  - a third flow applies a template through the screen and checks the preview's custom-change marks.
- Performance: no case needed (bounded sizes above). The 3,000-item preview is a unit-test fixture with a 200 ms assertion.

## 5. Acceptance Examples

Synthetic Tenant, built-in Profiles as seeded. Users: `ana.admin` (Administrador), `carla.partner` (Sócio revisor), `bruno.lawyer` (Advogado), `diego.billing` (Faturista), `elisa.billingadmin` (Administrador de faturamento, holds `configuration.manage` but not `profiles.manage`).

1. **Fresh Tenant, centralizado.** `ana.admin` previews `centralized-billing`: "Nada a mudar". Applying records an application with 0 items, and the header says "Modelo aplicado: Faturamento centralizado (versão 1)".
2. **Switch to enxuto.** The preview lists, for Sócio revisor, + Revisar qualquer pré-fatura, + Emitir faturas, + Cancelar faturas and the rest of §3.3, and for Advogado the same without the cancels and registries. Settings: "Exigir aprovação de despesas: Sim → Não". Every item is selected. After applying, `bruno.lawyer` sees Faturamento › Pré-faturas and *Gerar pré-faturas*. The Profiles history shows one row per Profile, "pelo modelo Escritório enxuto (versão 1)".
3. **Custom change kept.** After step 2, `ana.admin` removes "Cancelar faturas" from Sócio revisor by hand, then applies `small-firm` again. The preview has one item, "+ Cancelar faturas", marked "ajuste do escritório em … por ana.admin" and unticked. Applying with it unticked changes nothing and records "1 ajuste mantido".
4. **Switch back.** `ana.admin` applies `centralized-billing`. Removals on Advogado (− Emitir faturas, …) are ticked. The Setting "Exigir aprovação de despesas: Não → Sim" is ticked, because it was set by the template and not by hand. Applying restores the seeded grants, except the custom change of example 3, which is unticked.
5. **Stale.** `ana.admin` opens the preview. Another Tenant Admin then adds a Permission to Advogado. Apply gets 409 `stale`, and the screen shows "Os perfis mudaram desde a prévia" with the new preview.
6. **Permissions.** `elisa.billingadmin` sees the menu item disabled with its reason. `POST …/apply` gets 403.
7. **Untouched.** A custom Profile "Contratos" and the Administrador are absent from every preview. Users' Profiles are unchanged after any apply.
8. **Deleted built-in.** The Tenant deleted Faturista. The preview shows "Perfil Faturista excluído pelo escritório: o modelo não o recria", and the other items apply.
9. **Enxuto flow** (`demo-small`). `bruno.lawyer` (Advogado, Responsible Partner of M1) generates November's batch. M1's section has Bruno as Section Reviewer. He cuts 30 minutes of his own entry (allowed, he is on M1's route), concludes, forwards and issues Invoice 1001. He can't cancel it (no `invoices.cancel`): the action is disabled with "Seu perfil não permite cancelar faturas". `carla.partner` cancels it.
10. **No review** (`demo-small`). `bruno.lawyer` starts a batch with *Encaminhada para faturar*. The Pre-bills start forwarded, with the history "revisão dispensada", and he issues them.
11. **Centralizado flow** (`demo`). `diego.billing` generates. `carla.partner` reviews M1 and M2 on Pre-bill 7001, delegates M2 to another partner, and asks `lucas.coordinator` (Coordenador, `review-own`) for a second review of M1. Asking `bruno.lawyer` is refused, and the picker doesn't list him. `diego.billing` forwards and issues the Draft Invoice.
12. **New version.** Release 1.1 ships `small-firm` version 2, which adds `payments.record` to Sócio revisor and Advogado. A Tenant on version 1 gets the banner and a Notification. Its preview shows the two additions. Nothing changes until `ana.admin` applies.

## 6. Pre-load

- The Pre-load never applies a template (ADR-0059 §8). Profiles migrated from LegalDesk 12 `SIS_PERFIL` (when the Profiles step ships, `AP` §6) are custom Profiles, so templates never touch them.
- Settings mapped from legacy preferences (for example SISJURI `APROVACAOMINUTA` → `billing.draftApprovalRequired`) differ from the seed and so count as **custom changes**. A later template preview leaves them unticked.
- The **Readiness Scan** suggests a template with the finding `workflow-template-suggestion`. It counts, over the last 12 months of legacy data, the Users who issued pré-faturas or faturas whose legacy profile also records time. Mostly the same people suggests Escritório enxuto, and separate billing users suggest Faturamento centralizado. Codes and counts only (ADR-0025). The Tenant Admin decides after the Pre-load, on this screen.
- No legacy table is taken over by this Feature, so it adds no Legacy Archive scope.

## 7. Open questions (for the product owner)

Each has a default the docs above already use.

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
- **O2. Expense approval off in Escritório enxuto.**
  - Checked: SISJURI bills only approved and paid requests (`EX` §1, §3.3). The expenses Spec made approval a Setting, default on (`EX` D8).
  - **Recommendation: off** for Escritório enxuto (expenses auto-approved and recorded so), on for Faturamento centralizado.
- **O3. Client approval of Draft Invoices in Escritório enxuto.**
  - Checked: SISJURI `APROVACAOMINUTA` (`BF/Frames/EmissaoFaturaSelecaoFA.pas:360-365`, `IN` §3.1).
  - **Recommendation: keep on.** It is the Client's approval, applies only to arrangements with `draftRequired`, and the firm chose a minuta for that arrangement.
- **O4. Name.**
  - LegalDesk 12's *Modelo de fluxo de trabalho* is the task automation engine (`LD/.ia/manual-regras/index.html:4949-4957`), and the glossary's Automation entry avoids "workflow".
  - **Recommendation:** pt-BR **Modelo de operação**, es **Modelo de operación**, and en keeps **Workflow Template** (owner's term, never "workflow" alone). Alternative: en "Operating template", so all three languages agree.
- **O5. How much an Advogado does in Escritório enxuto.**
  - Checked: LegalDesk 12 keeps the pré-fatura grants apart, `ALTERAR, EMITIR, CANCELAR, WO` (`BKO/03-permissoes.md:70-80`, `IN` §3.13), and "o revisor atual não cancela" (`BKO/10-estados-e-regras.md:40`).
  - **Recommendation:** the Advogado generates, reviews any Pre-bill, forwards, recalls and issues and sends Draft Invoices and Invoices. They also register Clients and Matters and see billing data. Only the Sócio revisor cancels or reissues Invoices, cancels Pre-bills, changes Billing Arrangements, Fee Types and rates, manages everyone's batches and schedules, and reviews any Matter's time (`billing-review-any`) (§3.3).
- **O6. A "senior lawyer" Profile for the second review in Faturamento centralizado.**
  - **Recommendation:** no new built-in Profile. Give the senior lawyer Coordenador, or add `prebills.review-own` to a Profile of the Tenant's own. Owner: is a built-in "Advogado sênior" wanted instead?
- **O7. Existing Tenants** (the `demo` Tenant, the pilot).
  - **Recommendation:** no automatic application. They show "Nenhum modelo aplicado… igual a Faturamento centralizado" until a Tenant Admin applies one.

## 8. Delivery plan (PR-sized)

1. **Docs** *(internal)*: this Spec, ADR-0059, the glossary and terminology entries.
2. **Engine** *(feature)*:
   - the schema and the two files (with the Permissions shipped so far; later Permissions join with their PRs);
   - the loader;
   - `IProfileGrants`;
   - `TemplateEligible` on the three Settings (the third with expenses);
   - `workflow_template_application` and the two `source` columns (both migrations);
   - the preview and apply API, and the history text "pelo modelo …";
   - unit and API tests, and `SensitiveEndpointMatrixTests` per template;
   - a row in `scripts/oracle-shard-timings.tsv` for each new test class.
   Examples 1–8, 12.
3. **Screen** *(feature)*: Administração › Modelo de operação, the Início banner (User Preference), the Notification of a new version, and the Feature Guide (outline below), Guided Tour and field help in pt-BR, en and es; golden Help Assistant cases. Examples 2–6 in e2e.
4. **Demo Tenant `demo-small` and the e2e flows** *(internal)*: `make seed` provisions it with Escritório enxuto and its demo Users. Examples 9–11.
5. **Readiness Scan suggestion** *(feature, with the Profiles Pre-load)*: §6.
6. **Setup Checklist step** *(feature, with the Setup Checklist)*: the banner becomes its first step.

**Feature Guide outline** (`web/src/features/workflow-templates/guide/{pt-BR,en,es}.md`, user words, no developer material, ADR-0046):

| Section | pt-BR | en | es | Content |
|---|---|---|---|---|
| What it is | O que é um modelo de operação | What a workflow template is | Qué es un modelo de operación | One choice that sets the ready-made Profiles and a few settings for how the firm bills; it can be changed later |
| The two templates | Faturamento centralizado ou escritório enxuto? | Centralized billing or small firm? | ¿Facturación centralizada o estudio pequeño? | Who generates, reviews, issues and approves in each; how to tell which fits |
| Choosing and changing | Escolher ou trocar o modelo | Choosing or switching templates | Elegir o cambiar el modelo | The preview, ticked and unticked items, applying, the history |
| Your adjustments | O que acontece com os ajustes do escritório | What happens to your firm's adjustments | Qué pasa con los ajustes del estudio | Never undone unless ticked; Profiles of your own and the Administrador never change |
| Review without a reviewer | Pré-fatura sem revisão no escritório enxuto | Prebills without review in a small firm | Prefacturas sin revisión en un estudio pequeño | Reviewing one's own Matters, or "dispensar revisão" in the batch; what is still never allowed on one's own time |
| New versions | Quando o modelo ganha uma versão nova | When a template has a new version | Cuando el modelo tiene una versión nueva | The banner and Notification; nothing changes until you apply |
| Who can do this | Quem pode aplicar um modelo | Who can apply a template | Quién puede aplicar un modelo | Both Permissions, and why |
