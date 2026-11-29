# Roles

A **role** is a set of **permissions**: what a user may do in LegalDesk. Each user can have **several roles** and picks the one they act as at the **top right** of the screen; only the **active role's** permissions count. Users without a role act as the **default role**.

## Switch roles

1. Click your role's name at the top right.
2. Pick another role from the list. LegalDesk confirms ("You're now acting as Faturista") and goes back to Home with the new permissions.

The switch is recorded in the history and also applies in your other tabs and devices.

## Built-in roles

Your firm starts with these roles. Their names are in Portuguese, like the rest of your firm's data; rename them as you like.

| Role                                 | What it can do                                                                                                              |
| ------------------------------------ | --------------------------------------------------------------------------------------------------------------------------- |
| **Administrador** (administrator)    | Everything, including roles, users and configuration, and isn't bound by the time entry rules. Can't be changed or deleted. |
| **Sócio revisor** (partner/reviewer) | Adds and changes clients and matters, records their own time, sees everyone's time and changes the billed-as timekeeper.    |
| **Advogado** (lawyer; default)       | Adds and changes clients and matters and records their own time.                                                            |
| **Paralegal**                        | Adds and changes clients and matters and records their own time.                                                            |
| **Estagiário** (law clerk/intern)    | Records their own time and looks up clients and matters.                                                                    |
| **Secretariado** (legal secretary)   | Adds and changes clients and matters and records time for other timekeepers (for example, for a partner).                   |
| **Faturista** (billing clerk)        | Sees and corrects everyone's time, changes the billed-as timekeeper and has the exceptions to the time entry rules.         |
| **Somente consulta** (read-only)     | Looks things up without changing anything.                                                                                  |

Advogado, Paralegal, Estagiário, Secretariado and Sócio revisor are **bound by the time entry rules**. You can rename, change or delete any role except Administrador.

## Create or change a role

In **Administration › Roles**:

1. Click **New role**, or **Actions › Edit role** on an existing one. **Duplicate** starts a new role with another role's permissions.
2. Enter a **name** (unique) and, optionally, a **description**.
3. Check **Default role** if it should apply to users who don't have a role yet. Only one role is the default.
4. Check the **permissions**, grouped under Administration, Records, Time and **Exceptions to time entry rules**.
5. Click **Save**.

A role that any user holds can't be deleted: take it away from them first (the menu says how many hold it).

## Exceptions to time entry rules

Users with these permissions aren't bound by the matching rule. Give them to whoever corrects time entries, such as the billing team:

- **May record time in a closed matter**: records time after the matter's close date.
- **May record time in a closed period**: records time in a cut-off period that has closed (applies once cut-off periods are set up).
- **May exceed the classification's daily limit** (applies once daily limits are set up).

**Change the billed-as timekeeper** is a separate permission: nobody changes who their own time is billed as, even with it.

## Give users roles

The **Users** tab lists the users who have signed in to LegalDesk or have been given a role.

1. Search by user name, name or email, or filter by role.
2. In **Actions › Change roles**, check the user's roles and click **Save**.
3. For someone who hasn't signed in yet, click **Give a user a role** and enter the user name they sign in with.

Anyone whose sign-in account carries your firm's administrator role always holds Administrador, so your firm is never left without someone who can manage roles.

## History

The **History** tab shows every change to roles and users' roles, and every switch of active role, with who did it, when and what changed (for example, "+May record time in a closed matter").
