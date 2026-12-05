# Workflow template

In **Administration › Workflow template**, your firm's administrators choose **how the firm bills**. A template sets, in one step, the permissions of the **built-in roles** (Reviewing partner, Lawyer, Billing specialist and the others) and a few billing settings. Before applying, you see every change and choose which ones to apply; you can switch templates whenever you like.

## What a workflow template is

A workflow template is a starting point for your firm's roles: who generates the prebills, who reviews them, who issues the draft invoices. It doesn't add hidden rules: once applied, LegalDesk works only from each role's permissions and the settings, exactly as if you had checked the same boxes in **Administration › Roles**. So you can still adjust any role by hand afterwards.

The top of the page says which template is applied, which version, when and by whom, and how many **firm adjustments** were made since. While no template has been applied, roles follow LegalDesk's defaults, which are the same as **Centralized billing**.

## Centralized billing or small firm?

|                                                                    | Centralized billing                                                                                                               | Small firm                                              |
| ------------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------- |
| **Generates the prebills**                                         | Billing specialist and Billing administrator                                                                                      | Also the Reviewing partner and the Lawyer               |
| **Reviews the prebills**                                           | Each partner, practice group leader or coordinator reviews the matters they are responsible for; billing staff review any of them | The Reviewing partner and the Lawyer review any prebill |
| **Forwards and issues the draft invoices**                         | Billing specialist and Billing administrator                                                                                      | Also the Reviewing partner and the Lawyer               |
| **Adds clients and matters**                                       | Billing specialist and Billing administrator                                                                                      | Also the Reviewing partner and the Lawyer               |
| **Cancels prebills, changes billing arrangements and rate tables** | Billing specialist and Billing administrator                                                                                      | Also the Reviewing partner (not the Lawyer)             |

**Centralized billing** suits a firm with a billing team: billing staff generate and issue, and each partner reviews only their own matters. **Small firm** suits a firm without one, where lawyers and partners do it all; acts that can't be undone or that affect the whole firm stay with the partner, who also changes fee types and reviews time on any matter. Both templates leave the billing settings the same.

On each card, **Who does what** shows the roles for each step, and **See details** opens each role's full list of permissions, with the same names as the Roles page.

## Answering the questions

Not sure which template to choose? Click **Answer 5 questions** (here or in the notice on Home). There are five questions, one at a time:

1. Who generates prebills?
2. Who reviews each matter's prebill?
3. Must every prebill be reviewed before invoicing?
4. Who issues draft invoices and invoices?
5. Will lawyers and partners also record payments and handle collections?

The first answer picks the template; the others adjust what each role can do. At the end, LegalDesk shows its suggestion (the template and each adjustment, with the role and the permission), and **See preview** opens the usual preview: nothing changes until you apply, and you can uncheck any item.

Some answers take effect only once the matching feature is available; the question says so when that's the case. The same answers always give the same suggestion.

Adjustments that come from your answers are marked as **firm adjustments**: if you later apply the template without answering the questions, they start unchecked and are undone only if you check them. To change an answer, answer the questions again. The history shows the answers of each application.

## Choosing or switching templates

1. Click **Choose this template** (or **Apply again** on the template already applied).
2. The preview shows, for each built-in role, what it gains (**+**) and loses (**−**), and then the settings, with the current and the new value. The counter says how many changes will be applied.
3. Uncheck what you don't want to apply. Some changes go together: whoever can change something must be able to see it, so checking a change permission also checks its view permission, and unchecking a view unchecks what depends on it.
4. Click **Apply**. The page confirms how many permissions and settings changed and how many firm adjustments were kept.

If the preview says **Nothing to change**, your firm already follows the template. If someone changed a role or the settings while the preview was open, nothing is applied: the page tells you and shows the updated preview for you to check and apply again.

Each application is kept in the **History**, with who applied it, when, what was applied and what was kept. In the history of **Administration › Roles**, changes made by a template show "by the … template".

## What happens to your firm's adjustments

A **firm adjustment** is something your firm decided and the template didn't: a permission checked or unchecked by hand on a built-in role, or a setting carried over from the previous system during migration ("value from the previous system"). In the preview, an adjustment is marked **firm adjustment**, with the date and who made it, and it **starts unchecked**: a template never undoes what your firm changed unless you check it.

A template also never touches:

- **roles your firm created**;
- the **Administrator** role;
- each user's roles (who holds which role).

If your firm deleted a built-in role, the preview says so and the template doesn't recreate it; the rest is applied. If, after applying, no role other than Administrator could do a step (generate, review, forward or issue), the preview warns you first.

A built-in role that your firm allowed to manage roles is **privileged**: only someone acting with the Administrator role can change it through a template. For everyone else, its changes show as locked, with the reason.

## Prebills without a separate reviewer in a small firm

In a small firm, whoever bills also reviews. To review the prebills of their own matters, a lawyer must be able to be the matter's responsible partner: in **Timekeepers**, mark their timekeeper record as **Partner** or **Reviewer**. Even when reviewing, they change the billing of their own time only on the matters they review, and never change whose name the time is billed under.

## When a template has a new version

LegalDesk may release a new version of a template, for example when a new feature arrives. The page shows **There is a new version of this template** with **See what changes**, which opens the new version's preview. **Nothing changes until you apply it.**

## Who can apply a template

You need both permissions **Manage roles and users' roles** and **Configure fields and pages**, because a template changes roles and settings. Someone who holds only one of them sees the menu item locked, with the reason.

The first time, an administrator sees the question "How does your firm bill?" on **Home**. **Choose a template** opens this page; **Decide later** hides the message for you only.
