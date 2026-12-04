# Roles

A **role** is a set of **permissions**: what a user may do in LegalDesk. Each user can have **several roles** and picks the one they act as at the **top right** of the screen; only the **active role's** permissions count. Users without a role act as the **default role**.

## Switch roles

1. Click your role's name at the top right. On a phone or a narrow window, it is in your account menu (the person icon).
2. Pick another role from the list. LegalDesk confirms ("You're now acting as Faturista") and goes back to Home with the new permissions.

The switch is recorded in the history and also applies in your other tabs and devices.

## Built-in roles

Your firm starts with these roles. Their names are in Portuguese, like the rest of your firm's data; rename them as you like.

| Role                                                     | What it can do                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| -------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Administrador** (administrator)                        | Everything, including roles, users and configuration, and isn't bound by the time entry rules. Can't be changed or deleted.                                                                                                                                                                                                                                                                                                                                                                                                                                                                           |
| **Sócio revisor** (partner/reviewer)                     | Records their own time, sees everyone's time, approves and rejects time (including time of people they don't lead), records, corrects and unlocks their team's time, changes the billed-as timekeeper, marks time as billable or non-billable and holds the matter review permissions. Looks up clients and matters.                                                                                                                                                                                                                                                                                  |
| **Gerente jurídico** (practice group leader)             | Records their own time, sees everyone's time, approves and rejects anyone's time, records, corrects and unlocks their team's time and unlocks periods. Doesn't see billing details.                                                                                                                                                                                                                                                                                                                                                                                                                   |
| **Coordenador** (supervising attorney)                   | Records their own time and, for the team they lead in work groups, approves, rejects, records, corrects and unlocks time. Use it for supervisors too.                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| **Advogado** (lawyer; default)                           | Records their own time and looks up clients and matters. Doesn't approve time, even when leading a work group.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| **Paralegal**                                            | Records their own time and looks up clients and matters. Doesn't approve time, even when leading a work group.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| **Estagiário** (law clerk/intern)                        | Records their own time and looks up clients and matters. Doesn't approve time, even when leading a work group.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| **Secretariado** (legal secretary)                       | Records time for other timekeepers (for example, for a partner), corrects the time of the people they assist as work groups allow and looks up clients and matters. Doesn't approve time.                                                                                                                                                                                                                                                                                                                                                                                                             |
| **Faturista** (billing clerk)                            | Adds and changes clients and matters, sees and corrects everyone's time, marks it as billable or non-billable, changes the billed-as timekeeper and has the exceptions to the time entry rules. Exports full CPFs from the clients list and changes billing arrangements. Maintains rate tables and rate exceptions, and currencies, exchange rates and adjustment indexes; generates, reviews and cancels pre-bills.                                                                                                                                                                                 |
| **Somente consulta** (read-only)                         | Looks things up without changing anything.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| **Administrador de faturamento** (billing administrator) | Keeps the billing records: adds and changes clients and matters, merges duplicate people, adds activity types and fee types, changes billing arrangements and marks time as billable or non-billable, manages e-billing codes and clients' e-billing; exports full CPFs. Maintains rate tables and rate exceptions, and currencies, exchange rates and adjustment indexes. Generates pre-bills, reviews any pre-bill (including changing entries in review), delegates, returns and cancels pre-bills. Sees everyone's time, but outside a pre-bill doesn't record or review other timekeepers' time. |
| **Administrador financeiro** (finance administrator)     | Records currencies, exchange rates and adjustment indexes, views pre-bills and billing arrangements, sees billing amounts, and sees and exports full CPFs.                                                                                                                                                                                                                                                                                                                                                                                                                                            |

Only **Administrador**, **Sócio revisor**, **Faturista**, **Administrador de faturamento** and **Administrador financeiro** see billing arrangements, fee types, each matter's Billing card, clients' e-billing and, on the matters list, which arrangement bills each matter (permission **View billing arrangements**; those who change arrangements or fee types see them too).

Advogado, Paralegal, Estagiário, Secretariado, Coordenador, Gerente jurídico, Sócio revisor and the billing and finance administrators are **bound by the time entry rules**. You can rename, change or delete any role except Administrador.

## Who approves the team's time

Leading a **work group** says **whose** time you look after; your **active role** says **what** you may do with it. Each action has its permission:

- **Approve the team's time** (and undo the review) and **Reject the team's time**: on **Time review**, for the members you lead.
- **Record and edit the team's time**: record, correct and delete your members' time, as far as the group's rights for leaders allow.
- **Unlock closed periods of team members**: create and end unlocks for the members you lead with the right to change their time.
- **Unlock their own closed periods**: only Administrador among the built-in roles.

A leader whose role lacks these permissions **sees** the team's time but doesn't approve, correct or unlock it: the button shows disabled with the reason. Among the built-in roles, **Sócio revisor**, **Gerente jurídico** and **Coordenador** approve; Advogado, Paralegal, Estagiário, Secretariado and Faturista record time but don't approve it. For a lawyer who supervises a team to approve, give them the **Coordenador** role (they switch roles at the top right) or check the permissions on their role. At the top of the **Roles** screen, a notice lists the work group leaders who, with the roles they hold, can't approve or unlock their team's time.

## Who sees how time is billed

The permission **See how time is billed** shows, on the time a user sees, billable time, the billed-as timekeeper and the billing status, and lets them filter, sort, export and chart by them; among the built-in roles, Sócio revisor, Faturista and Administrador de faturamento have it (and every role that marks time billable or changes the billed-as timekeeper). **See the billable time of their own time** shows each timekeeper only the billable time of their own entries: no built-in role has it; check it on the roles that should see it. Without either, a user sees worked time and whether the entry is billable.

## Create or change a role

In **Administration › Roles**:

1. Click **New role**, or **Actions › Edit role** on an existing one. **Duplicate** starts a new role with another role's permissions.
2. Enter a **name** (unique) and, optionally, a **description**.
3. Check **Default role** if it should apply to users who don't have a role yet. Only one role is the default.
4. Check the **permissions**, grouped under Administration, Records, Billing, Time and **Exceptions to time entry rules**.
5. Click **Save** in the bar at the bottom, or press **Ctrl+S**. You stay on the role, and the bar shows "All saved at" and the time.

**How the role page works.** Every section is on one page that scrolls by itself; the header and the save bar stay where they are.

- **Sections, on the left** (a strip at the top on a phone): click a section to go straight to it; outside a text field, **Alt+↓** and **Alt+↑** go to the next and previous one. The section you're in is highlighted. A **red number** says how many of its fields you need to check; an **amber dot**, that it has changes not saved yet.
- **Unsaved changes:** an amber dot follows the name of each field or permission you changed. If you go back to the saved value, the dot goes away.
- **Save bar, at the bottom:** says how many changes aren't saved and, under **Check:**, the fields with a problem; click a name to go to the field. **Discard** (or **Esc**) puts everything back to what is saved, after you confirm.
- **Leaving without saving:** if you try to leave the page with unsaved changes (through the **Back to roles** link, another link, the menu, **+ New** or the browser's Back button), LegalDesk asks first; with no changes, you leave straight away. Closing or reloading the tab also asks, in the browser's own words.
- **Summary, on the right** (on wide screens): how many users hold the role, how many permissions are checked and who changed it last.
- The **Administrador** role is read-only: the bar says why it can't be changed.

A role that any user holds can't be deleted: take it away from them first (the menu says how many hold it). The **default role** can't be deleted or stop being the default either: to change it, make another role the default. In the list, the default also shows how many users without a role act as it.

**Roles that manage roles.** Administrador and any role with the permission **Manage roles and users' roles** can be created, changed, deleted, given or taken away only by someone **acting as Administrador**. That way nobody raises their own access.

## Exceptions to time entry rules

Users with these permissions aren't bound by the matching rule. Give them to whoever corrects time entries, such as the billing team:

- **May record time in a closed matter**: records time after the matter's close date.
- **May record time in a closed period**: records time in a cut-off period that has closed (applies once cut-off periods are set up).
- **May exceed the classification's daily limit** (applies once daily limits are set up).

**Who adds clients and matters.** Among the built-in roles, only **Faturista**, **Administrador de faturamento** and Administrador add and change clients and matters; the others look them up. To change that, tick **Add and change clients** and **Add and change matters** on the role.

**Mark time as billable or non-billable** is a separate permission too, held by Administrador, Administrador de faturamento, Faturista and Sócio revisor. It applies when reviewing time, on the matters where the user's timekeeper is the responsible attorney, the matter reviewer or an additional reviewer (or with **Review time on every matter**); on the entry form, the **Billable** box is read-only. Nobody marks their own time, except on the matters they review.

**Billing issues.** Seeing the [billing issues](/billing-issues) list belongs to Faturista, Sócio revisor, Administrador de faturamento and Administrador; dismissing and reopening issues, to Faturista and Administrador.

**Review my matters on prebills** comes with Sócio revisor, Gerente jurídico and Coordenador: only its holders are put in their matters' review flow when a prebill is generated, receive reassigned matters or second-review requests, and act as the matter's reviewer. Advogado, Paralegal, Estagiário and Secretariado don't have it: at a firm where associates review their own prebills, add it to the Advogado profile. Taking it off a profile counts at once: users of that profile stay the reviewer of the matters they already have, but can no longer act on them. Users with several profiles are put in review flows when any of them has the permission, but see and review pre-bills only while that profile is active.

**Review any prebill** comes with Faturista and Administrador de faturamento: its holders write billing instructions and invoice texts for the whole prebill, for a payor and for any matter on the prebill.

**Matter review.** Among the built-in roles, these permissions belong to **Sócio revisor**: **Review time by matter**, **Edit billable time**, **Edit narratives in review**, **Transfer time to another matter**, **Edit the date in review** and **Record time from matter review**. They apply on the matters where the user's timekeeper is the responsible attorney, the matter reviewer or one of the additional reviewers. **Edit productive time** (the time productivity reports count, never more than the time worked) comes with Sócio revisor, Faturista and Administrador de faturamento; on matter review it also applies only on the matters the user's timekeeper reviews. **Review time on every matter** stays with Administrador only; give it to another role only if its users should review billing on any matter. A partner who uses the Advogado role needs Sócio revisor (or these permissions on their role) to review.

**Prebill review.** The same permissions apply to changing time on a prebill, on the matters the user reviews there. **Change activity type in review** comes with Sócio revisor, Faturista and Administrador de faturamento. Faturista and Administrador de faturamento also get **Review time by matter**, **Edit billable time**, **Edit narratives in review**, **Transfer time to another matter**, **Edit the date in review** and **Record time from matter review**, because they make on the prebill the changes the partners ask for; outside a prebill they review nothing.

**Change the billed-as timekeeper** is a separate permission: it also applies when reviewing time, on the matters the user reviews. Nobody changes who their own time is billed as. Administrador has all of these permissions.

## Give users roles

The **Users** tab lists the users who have signed in to LegalDesk or have been given a role.

Move through the list with **Previous** and **Next** at the bottom; the position (for example "11–20 of 70") shows where you are, and **Per page** sets how many rows each page has. There is no jump to a page number: to reach a user, search by user name, name or email.

1. Search by user name, name or email, or filter by role.
2. In **Actions › Change roles**, check the user's roles and click **Save**.
3. For someone who isn't on the list, click **Give a user a role**, enter the user name they sign in with and click **Continue**. If they already have roles, they show up checked for you to change.

If someone else changed the user's roles while you were editing, LegalDesk tells you and asks you to reload instead of overwriting them.

Anyone whose sign-in account carries your firm's administrator role shows as **Administrador (sign-in account)**: they always hold Administrador, which can't be taken away here. The last user with Administrador checked can't lose it either: give it to someone else first.

## History

The **History** tab shows every change to roles and users' roles, and every switch of active role, with who did it, when and what changed (for example, "+May record time in a closed matter").

Move through the list with **Previous** and **Next** at the bottom; the position (for example "11–20 of 70") shows where you are, and **Per page** sets how many rows each page has. There is no jump to a page number: to reach an older change, keep going with **Next**; the newest changes come first.
