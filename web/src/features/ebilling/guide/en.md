# E-billing (LEDES codes)

Corporate clients, mostly multinationals, require the firm to bill them through **e-billing**: a file in a **LEDES** format, with each time entry classified by **task and activity codes** (the UTBMS codes, such as `L110` and `A102`). In LegalDesk, e-billing is turned on **per client**, and timekeepers recording time on that client's matters pick codes from a predefined list, the **code set**.

## Code sets

**Administration › E-billing codes** holds the firm's code sets. Only roles with the permission **Manage e-billing codes and clients' e-billing** (among the built-in roles: Administrator and Billing administrator) change this page.

- **Official sets:** the UTBMS codes published by the LEDES Oversight Committee (utbms.com), ready to use: **Litigation** (5 phases and 29 tasks, ABA 1997) and **Counseling** (4 codes, ABA 1997), each with the 11 ABA **activity** codes (1997). Click **Activate** to copy the set into your firm. The copy keeps its source, version and the ABA's copyright notice, which always shows with the set.
- **Your own set:** click **New code set**, enter a **key** (up to 30 characters, no spaces) and a name, and add the codes. Use it for codes a client defined (for example, `X900` to `X998`).
- **Codes:** each code has a **type** (phase, task, activity or expense), the **code** (up to 10 characters, the LEDES XML limit) and a name. In a set with phases, every task belongs to a phase. The four Counseling codes, `C100` to `C400`, are used as tasks without a phase: the LEDES file carries them in the task code field.

Nothing is deleted: a set or a code is **deactivated**. A phase is deactivated only after its tasks, and a task is reactivated only while its phase is active. A deactivated code can no longer be chosen on new or edited entries, and a deactivated set can't be chosen for a client anew. A set's key never changes once created.

## Turning on a client's e-billing

On the client page, in the **E-billing** section, click **Change e-billing**, then:

1. Check **Uses e-billing**.
2. Choose the **code set** the client uses.
3. Choose the **LEDES format** the client receives (1998B, 1998BI V2 or V5, XML 2.0, 2.1 or 2.2).
4. Under **Required codes**, check what the client requires: **task** and **activity** (both, by default) and **expense** (for expenses, once they exist).
5. Click **Save**.

## Recording time with codes

When the matter chosen in **Record time** belongs to an e-billing client, an **E-billing** section shows three fields: **Phase**, **Task code** and **Activity code**. Type part of the code or the name and pick from the list (arrow keys and Enter work too).

- Choosing a **task** fills in its **phase**. Choosing a **phase** shows only that phase's tasks; a phase without a task is not accepted.
- Changing the matter clears the codes: the other client may use another code set.
- The codes the client requires carry the usual asterisk.
- The system checks on save: each code must exist and be **active** in the client's code set; the task must be in the chosen phase; an activity needs a task ("Activity Codes should not be used without Task Codes", a LEDES rule); and the required codes must be filled in.
- On matters of clients without e-billing, codes are not saved.

## Why codes never change afterwards

Codes are **copied** onto the entry as text, with the code set's key. So renaming or deactivating a code, or changing the client's code set, **never changes** time already recorded.

As a result, **editing** an entry whose code was deactivated, or moving it to a matter of a client with another code set, requires choosing active codes of the current set. Entries recorded before e-billing was turned on have no codes; editing them requires the codes.

On the **Timesheet**, the **E-billing** column shows each entry's task and activity, and the **advanced filter** finds entries by code set, phase, task or activity (for example, "Task code is empty"). The export includes the four columns.

## Recommended billing increment

E-billing clients usually expect time in tenths of an hour (0.1 h). Use a 6-minute billing increment so the hours in the LEDES file match the invoice amounts exactly. The firm's billing increment is in **Administration › Settings**.
