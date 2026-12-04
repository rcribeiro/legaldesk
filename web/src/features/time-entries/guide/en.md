# Time entries (Timesheet)

A **time entry** records the time a timekeeper worked on a matter on one day: the **matter**, the **activity type**, the **date**, the **time** and the **narrative** (the description of the work the client will see on the invoice). Time entries make up the **Timesheet**, under **Time › Timesheet**, and will be billed later.

## The Timesheet page

The Timesheet shows your time entries, one week at a time. On this page you:

- [record time](#record-time-quickly) with **Record time** and track it with the [timers](#timers);
- see the week as a [list](#the-week) or a [grid](#the-week-grid), or the [month](#the-month-calendar);
- [edit, duplicate, copy and delete](#edit-duplicate-and-delete) entries from each row's **Actions** menu, or copy last week;
- [sort, filter and export](#sort-filter-and-export) the list;
- follow the [timesheet cut-off](#timesheet-cut-off), in the notice above the list, and each entry's [approval](#time-approval), in the **Approval** column.

## Record time quickly

1. In **Timesheet**, click **Record time** (or use **New › Time entry**, or **Record time** in a matter's **Actions** menu or on the matter's page, which fills in the matter for you).
2. Choose the **matter** from your recent matters and favorites, or type its code, the client's CNPJ or words of the title or client (see [Finding the matter](#finding-the-matter)).
3. Choose the **activity type**.
4. Check the **date** (today by default) and enter the **time** (see [How to enter time](#how-to-enter-time)).
5. Write the **narrative**. If you like, click **Add an internal note** for a note the client doesn't see.
6. **Billable** shows read-only: new time is billable, and whether it is charged to the client is decided by the matter's reviewers (the responsible attorney, the matter reviewer and the additional reviewers) when they review the matter's time, not on the form. The same goes for the timekeeper the time is billed as: the one who did the work, unless a matter reviewer changes it.
7. Click **Save time entry**.

The page confirms right away (for example, "Time entry saved: 1:30 on 100/0001 · Advice") and clears the form, keeping the timekeeper and the date, so you can record the next entry immediately.

## Timers

The **timer** in the top bar times a task while you work. Open it to start a new timer (with a label, if you like), pause or resume one, save it as a time entry or delete it. You can keep up to 20 timers; only one runs at a time, so starting one pauses the one that was running.

Timers are kept by LegalDesk, not by your browser: a timer keeps counting if you close the tab or the laptop, and you see the same timers on another computer or phone.

- **Shortcuts:** **Alt+Shift+T** starts or pauses your last timer (or starts a new one), and **Alt+Shift+S** saves it as a time entry.
- **Save as time entry** opens the entry form filled in with the timer's matter, activity, narrative and time. A started minute counts, and the time is rounded up to the firm's billing increment, as for any entry. The entry follows every rule of a new entry; when it is saved, the timer goes away. If it can't be saved, the timer stays.
- **A timer that ran past midnight** records its time on the day it started; the form says so, and you can change the date.
- **Time away:** if a timer is running and you come back after some minutes without using LegalDesk in this browser (10 by default), it asks what to do with that time: keep it, discard it, or move it to a new paused timer.
- A timer running for more than 10 hours shows a warning, in case it was left on by mistake; LegalDesk never stops a timer on its own.

## Finding the matter

When you click the **Matter** field, before typing, up to three groups of up to 10 matters appear:

- **Recent**: the matters the timekeeper recorded time on in the last 60 days, newest first.
- **Favorites**: the matters they starred (☆). Click the star of any matter in the list to add or remove it; each timekeeper has up to 100 favorites. The star shows only when the time belongs to a registered timekeeper.
- **My matters**: the matters where they are the responsible partner, reviewer, requesting or originating timekeeper.

The groups belong to **the timekeeper whose time you are recording**: an assistant recording for a partner sees the partner's recent matters and favorites, not their own.

In the same field you can type:

| You type                                         | It finds                                                                            |
| ------------------------------------------------ | ----------------------------------------------------------------------------------- |
| `1023/7`, `1023-7` or `1023.7`                   | matter 7 of client 1023, first                                                      |
| `1023/`                                          | the matters of client 1023 (the client stays in the field as a filter)              |
| a CNPJ (with or without punctuation) or its root | the matters of the clients with that CNPJ; the root brings every branch             |
| a CPF (with or without punctuation)              | the matters of the clients with that CPF                                            |
| words, such as `avila trab`                      | matters where each word starts a word of the title, the number or the client's name |

Accents and capitals don't matter, and words such as "de", "da" and "e" are ignored. Search matches the **start** of words: `trab` finds "Trabalhista", `balhista` doesn't. Recent matters and favorites come first, then open matters and those with the words in their title.

If you see **Many results**, type another word or choose one of the clients under **Clients found** (**See matters of …**). To remove the client filter, click the **×** next to it or press Backspace.

Matters with **time entries blocked**, or **closed** before the entry's date, are listed but can't be chosen, and the list says why. Inactive matters aren't listed. Searching by case number comes with the Dossiers module.

Use the arrow keys to move through the list, **Enter** to choose and **Esc** to close.

## How to enter time

| You type          | It means                                                       |
| ----------------- | -------------------------------------------------------------- |
| `1:30` or `01:30` | 1 hour 30 minutes                                              |
| `1.5` or `1,5`    | an hour and a half                                             |
| `1h30`, `1h`      | hours, with or without minutes                                 |
| `90m` or `90min`  | 90 minutes                                                     |
| `2`               | 2 hours (a whole number alone means hours, as in LegalDesk 12) |

Time is **rounded up** to the firm's **billing increment**, **10 minutes** by default: `1:01` becomes `1:10` (with 6 minutes, `1:06`). An administrator sets it in **Administration › Settings**. The form shows the rounded value next to the field before you save (for example, "= 1:10").

## Narrative suggestions

While you type a new entry's narrative, LegalDesk suggests the narratives **you** wrote on the same matter in the last 180 days that start with what you typed (ignoring case and accents), newest first; the suggestion shows under the field. **Tab** accepts it, **Alt+↓** shows the next one and **Esc** hides them. Only your own narratives are suggested, never a colleague's.

When you choose an **activity type** that has a **default narrative** (set by administrators in Activity types), it fills an empty narrative, or replaces the previous type's default if you hadn't changed it.

## Rules

- **No future dates:** you can record time for today or earlier days only. The exception is the matters of the **complementary time client** (the firm's own internal client, set in **Administration › Settings**), which accept future dates, for example for scheduled vacation; the form tells you when the chosen matter is one of them.
- **At most 24 hours per day** for each timekeeper, adding up all of that day's entries. Each entry is more than zero and at most 24 hours.
- **The classification's daily hour limit:** if the timekeeper's classification has a limit (for example, 6 hours for interns), the day's total can't go over it. The classification the timekeeper had **in the entry's month** applies, not today's. Roles with the exception **May exceed the classification's daily limit** (Administrador and Faturista, out of the box) aren't bound by it; nobody goes over 24 hours. Editing an entry without adding time to the day is always accepted.
- **Matters with time entries blocked** don't accept time: they show up in the search but can't be picked, and the reason is shown. Ask whoever handles the matter to unblock it.
- **Closed matters** accept time only up to their close date; the form tells you and limits the date. Roles with the exception **May record time in a closed matter** (Administrador and Faturista, out of the box) aren't bound by this. A closed matter with no close date still accepts time, as in LegalDesk 12. For the same reason, **Duplicate to today** is unavailable on entries of a matter closed before today.
- The **narrative** is required (up to 4,000 characters); the internal note takes up to 2,000.
- The **activity type** must be active.
- **Matter with no billing arrangement:** if no billing arrangement covers the matter's fees in the entry's month, the entry is saved anyway, but the page warns that it won't be billed until an arrangement covers it, and billing gets a billing issue (see the Billing arrangements guide).

## Timesheet cut-off

The firm can close past days to time entry (in **Administration › Settings**, **Timesheet cut-off**). Once a day is closed, **nobody records, changes, moves or deletes** its time: an entry on a closed day can't be edited or deleted, and an open entry can't be moved to a closed day. On the **Timesheet**, a notice shows the last closed day and when the next period closes, for example: _The period from 11/1 to 11/30 closes on 12/2 at 12:00._ The form doesn't accept closed dates, and **Edit** and **Delete** are unavailable on those entries, with the reason **closed period**.

The kinds of close, which can be on together (a day is closed once any of them has closed it):

| Close                       | When the period closes                                                                                                                                                                        |
| --------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Monthly**                 | Each month, after its last day plus the grace period. With 2 business days at 12:00, November closes on 12/2 at 12:00.                                                                        |
| **Semi-monthly**            | The 1st to the 15th and the 16th to month-end, each with the grace period.                                                                                                                    |
| **On day**                  | Periods that end on a day of the month, for example 25: 10/26 to 11/25. In shorter months, on the last day.                                                                                   |
| **Weekly**                  | Weeks that start on the day you choose; with Monday, Monday to Sunday. The week closes on that day (with a grace period of 0), for example Monday at 12:00, or that many business days later. |
| **Rolling (business days)** | A day closes once it is that many business days in the past: with 3, on a Wednesday you can no longer record the Friday before.                                                               |

The **grace period** counts **business days** (Monday to Friday, except the firm's holidays) after the period's last day, until the time set; without a time, until the end of that day. With a grace period of 0, the period closes at the end of its last day (the notice shows, for example, _11/30, end of day_). So a holiday within the grace period delays the close: if January 1 is a holiday on a Friday, December's second half with 1 business day of grace closes only on Monday, 1/4.

**Each office has its own business days.** A timekeeper's days are counted on the calendar of the **office** they belonged to that month (the office of their period in the professionals' records): whole-firm holidays, national ones, those of the office's state and municipality, and the office's own. So the same period may close on one day in São Paulo and another in Rio de Janeiro, and a São Paulo state holiday delays only the cut-off of the people there. Someone with no office that month gets the whole-firm and national holidays. The Timesheet notice says which calendar applies to you or, while you record time for another timekeeper, to them. The time to fix rejected entries, unlocks and reclassification windows follow the same rule.

Roles with the exception **May record time in a closed period** (Administrador and Faturista, out of the box) aren't bound by it; the notice tells them so. The matter reviewers' review (billable time, billable, narrative, billed-as timekeeper) doesn't depend on the cut-off either: it doesn't change what the timekeeper recorded. To record or reclassify in a closed period without that exception, ask for an **unlock** or a **reclassification window** (below).

## Unlocks and reclassification

Under **Time › Unlocks and reclassification**, users with the permissions **Unlock closed timesheet periods** or **Open time reclassification windows** (Sócio revisor, Faturista and Administrador, out of the box) open exceptions to the cut-off, always with a **deadline** and a **reason**:

- **Period unlock:** reopens the days you choose (for example, all of November) for **one timekeeper** until the date and time set, at most 30 days ahead (in the firm's time). Only days already closed can be chosen, up to 92 days per unlock, and nobody unlocks their own days without the permission **Unlock their own closed periods** (only Administrador, by default). While it lasts, they record, change and delete time on those days as if they were open; the Timesheet no longer marks them as closed, and the cut-off notice says which days are unlocked and until when.
- **Reclassification window:** lets closed-day entries **move** to another **matter** or **activity type**, or have their **narrative**, **note** and **billable** flag fixed, until the deadline. The **date**, the **time** and the timekeeper **never** change, and nothing can be deleted through it. It can apply to anyone or only to the users listed (sign-in names separated by commas; each must have signed in to LegalDesk before), and be limited to a client, a matter, a timekeeper and a range of entry dates.

**Leaders** of a work group used for time entries can also unlock the days of the group's **members**, even without the permission, when the group lets them **change** the members' time and their role has **Unlock closed periods of team members** (Sócio revisor, Gerente jurídico and Coordenador, by default); never other leaders' days, nor those of someone who leads them in another group; the **Unlock your team's days** link at the bottom of the Timesheet brings you here.

Each list shows the exceptions **In effect** and the **Ended** ones. **End** stops an exception before its deadline, with a confirmation on the row itself; it stays on the list, with who ended it and when. Every entry saved through an unlock, a window or the exception **May record time in a closed period** is recorded with who saved it, when, which exception and its reason.

## Time approval

Time entries go through **approval**: each one is **Pending**, **Approved** or **Rejected**, and the Timesheet shows it in the **Approval** column. Every new entry starts as pending.

**Who approves:** the **leaders** of an active work group used for the Timesheet approve the time of the group's **members**, on the days both were in the group (someone who became a leader today doesn't approve earlier days). A leader approves another leader only when the group has **Leaders see each other** on and gives **Change** among the leader rights, or when that other leader is also a **member** of the group (see the [Work groups](/work-groups) guide); members approve no one. Profiles with the permission **Approve and reject anyone's time, including your own (and see everyone's time)** (the reviewing partner and the Administrator, by default) approve and see everyone's time. To approve as a leader, your role also needs the permissions **Approve the team's time** and **Reject the team's time** (Sócio revisor, Gerente jurídico and Coordenador, by default): leading the group says whose time, the role says what you may do. Without them you see the team's time, but the buttons show disabled with the reason. Without it, **nobody approves their own time**.

In [Time › Time approval](/time-entries/review) you see the entries you may approve in a **period** (at most a year; the page opens from the first day of last month to today), filter by timekeeper and matter, and switch between **Pending**, **Rejected** and **Approved**, each tab with its count. Select entries (or the whole page) and use **Approve** or **Reject**; each row's **Actions** menu also has **Undo** and the approval **History**. If an entry can't be reviewed (for example, because the timekeeper changed it in the meantime), the page says how many and why, and the others are reviewed.

- **Approve** locks the entry's record: the timekeeper no longer changes or deletes it. To fix it, the reviewer uses **Undo** and the entry goes back to pending. Approving doesn't lock billing: the matter's reviewers can still adjust its billable time, whether it is billable and the narrative the client reads.
- **Reject** asks for at least one **reason** from the firm's list and, optionally, a note. The timekeeper is notified in the bell and by e-mail (they can turn the e-mail off under **Preferences › Notifications**).
- Approval **doesn't depend on the timesheet cut-off**: approving, rejecting and undoing work in closed periods too, because they don't change what was recorded.
- **Billed**, **written-off**, **billing-reviewed** or **prebilled** entries don't change approval.

**A rejected entry:** the Timesheet shows its reasons, the note and the **Fix by** deadline. Until then you (or whoever records for you) can fix or delete the entry **even if its day is already closed by the cut-off**; the deadline opens only the entry's own day and doesn't let you move it to another closed day. This time belongs to the timekeeper (and whoever records for them), not to the reviewer who rejected it: the reviewer can't use it to change or delete the entry on a closed day. When you save it, the entry **goes back for review** (pending, marked **Resubmitted**), with the **Response** you write, if any. After the deadline the cut-off rules apply, as to any entry.

**Timekeepers' responses:** a timekeeper who disagrees with a rejection answers by saving the entry with a **Response**; that resubmits it, and it is pending again for you to approve or reject. The **With response** button (also under **More filters**) shows only the pending entries resubmitted with a response, and says how many there are in the period. The response shows on the entry's row, with the earlier rejection's reasons. Rejections that had a justification awaiting your decision in the legacy system arrived this way: pending, with the justification as the response.

The deadline is **2 business days** after the day of the rejection by default (the firm changes it under **Administration › Settings**, **Days to fix rejected entries**; with 0, it lasts until the end of the rejection day). It counts the firm's business days: an entry rejected on a Thursday, with 2 business days, can be fixed until the end of the following Monday.

## Who records time for whom

Each user records time for **their own timekeeper** and sees their own entries (and their team's, if they lead a work group; see below). For that, an administrator must enter the user's sign-in name on the timekeeper's record; until then, the page explains that you can't record time yet.

What else you can do depends on your **active role** (top right; see the Roles guide):

- **Record and correct other timekeepers' time** (built-in roles Secretariado, Faturista and Administrador): you search for the timekeeper by name or initials on the form and filter the Timesheet by timekeeper (your own by default). When you record for someone, the form follows **that timekeeper's** closed days and unlocks. Besides your own and your team's time, you see **the time you recorded** for others; the rest of a partner's time, for example, shows only to those with **See every timekeeper's time** or who lead them in a work group. For time brought over from LegalDesk 12, what counts is who entered it there, by user name.
- **See every timekeeper's time** (Sócio revisor, Faturista, Administrador): you filter the Timesheet by timekeeper.

### Work groups: your team

Without those permissions, [work groups](/work-groups) say for whom else you record and see time. If you're a **leader** in an active group used for **Time entries**:

- on the days both you and the member were in the group, you **see** their time (and the other leaders', if the group has **Leaders see each other**);
- you **record**, **change** or **delete** their time as the group's rights allow: for example, a group with Record and Change lets you enter and correct a member's time, but not delete it;
- on the form, **Timekeeper** searches you and your team; on the Timesheet, **My team** shows your time and your team's together, and the timekeeper filter searches among them.

Rights apply only in groups used for time entries: a calendar-only group gives no access to time. Members record for no one. To record, besides the group, your role needs the permissions **Record their own time** and **Record and edit the team's time** (Sócio revisor, Gerente jurídico, Coordenador and Secretariado, by default). A deactivated group stops applying right away, and an inactive leader no longer acts for the team. Someone who becomes a leader today gets no access to earlier days' time; when a member leaves the group, the leader keeps their time up to the day before they left (the day they leave no longer counts).

Home follows the same rule: your time indicators count the time the Timesheet shows you.

## The week

The Timesheet shows one week at a time, Monday to Sunday. Use **Previous week**, **This week** and **Next week**. Each day shows the time recorded (today is highlighted); click a day to see only its entries, and click it again to go back to the whole week. The **week total**, also in decimal hours (for example, 1:30 = 1.50 hrs, always two decimals, rounded from the total in minutes), and, for users who may see it, the **billable** total appear above the list.

## The week grid

**Grid** (beside **List**, when you see one timekeeper's week) shows the week as a table: a row per matter (your **favorite matters** first, with a star, then the matters with time this week, then those you add with **Add matter**) and a column per day, with the day's total and its target hours at the top. Each cell is the time recorded on that matter and day.

- Type a time in an empty cell (1:30, 1,5, 90m) and press **Enter**: below the grid, choose the **activity type** and write the **narrative**, then save. The time is rounded up to the firm's billing increment, as for any entry.
- In a cell with one entry, typing a new time changes that entry's time. On a cell with several entries, **Enter** lists them, with a link to edit them in the list.
- When the matter is e-billed, the new entry also asks for its **e-billing codes**. The activity type starts as the last one you used.
- **Arrows** move between cells, **Ctrl+D** copies a cell's entries to the next day, **Esc** undoes what you typed.
- A cell can't be typed into when its day is in the future or closed, the matter has time entries blocked, the entry is locked, or the day has several entries on that matter (edit those in the list); the reason shows under the grid when the cell has the focus. While the week loads, or when it has more entries than the grid can show, nothing can be typed.

## The month calendar

**Month** (beside **List** and **Grid**) shows a timekeeper's month as a calendar. Each day shows the time recorded and a bar with how much of the day's **target hours** it covers (the hours a day of the timekeeper's record, less a half-day holiday's hours off): red under 26%, yellow under 76%, green up to 100%, blue above. Weekends and holidays have no target; a holiday shows its name. An icon gives the day's approval: approved, pending or with a rejected entry. Click a day to open the Timesheet on it; the arrows go to the previous or next month.

## Worked time and billable time

Every entry has two times:

- **worked time**, what the timekeeper recorded. Only they (or whoever records time for them) change it; the day's limits (24 hours and the category's daily limit) and hours targets count this time;
- **billable time**, what the client will be billed. It **follows the worked time**: when the timekeeper corrects the time, the billable time changes with it.

Once a reviewer sets the billable time (for example, in LegalDesk 12, before the migration), it **stays as set**, even if the worked time or the date change later (if the entry is **moved to another matter**, it follows the worked time again, since the decision was about the previous matter's bill), and it may be **more** than the worked time (a firm may bill a minimum, for example): the list shows _above worked_. Billable time goes from zero to 24 hours and isn't rounded again if the firm's billing increment changes.

The **billable** total above the list is the billable time of billable entries; the **Unbilled time** indicator on Home adds up billable time too. **How time is billed** depends on the role. Users with the permission **See how time is billed** (Sócio revisor, Faturista and Administrador de faturamento, by default) see billable time, the billed-as timekeeper, the billing status (billed, written off, on a pre-bill) and the billable total, and filter, sort and export by them. With **See the billable time of their own time**, a timekeeper sees only the billable time of their own entries; the firm decides which roles get it. Everyone else sees worked time and whether the entry is **billable**; an entry that can no longer change shows as locked, without saying which billing step locked it. Filtering or sorting by these details without the permission isn't accepted, and exports leave those columns out. Nobody changes billable time on the entry form.

**All dates:** the **Unbilled time** widget on Home opens the Timesheet with every date instead of one week. The heading says **All dates**, the **Total** covers the whole filtered list, and the day tiles are hidden. **This week** goes back to the week view.

## Edit, duplicate and delete

In each entry's **Actions** menu:

- **Edit** opens the entry in the form.
- **Duplicate to today** creates a copy dated today, handy for recurring work. The copy is a new entry, so its time is rounded up to the firm's current billing increment. Editing an entry without retyping its time never changes the saved time.
- **Copy to other days…** copies the entry to **one date** or **repeats** it on several days: choose the first and last day (up to 62 days at a time) and, if you like, only some weekdays (every Monday, for example). Only **business days** of your office's calendar get a copy: weekends and the firm's holidays are skipped (half days count), unless you check **Include weekends and holidays**, for weekend duty for example. The day of the original isn't copied again.
- **Delete** asks you to confirm on the row itself.

- **Copy to other matters…** copies the entry, on the same day, to several matters at once (up to 50), such as a meeting that served several matters. Each row may have its own time and narrative; **Split the time evenly** divides the entry's time among the copies, each part rounded up to the billing increment (so the total may grow a little); the original entry keeps its own time. Each copy takes its own matter's **e-billing codes**: for a matter of another client the form asks for them when that matter requires them; for a matter of the same client the entry's codes are kept. Rows that are copied leave the list; the others stay with the reason, to fix and copy again.

**Copy last week** (above the list, in the week view) copies every entry of the previous week to the same weekday of the week you're viewing, for you or for the timekeeper you're viewing if you may record their time.

Every copy is a new entry and follows every rule of a new one (future days, cut-off, closed or blocked matters, 24 hours and the daily limit). Each day is saved on its own: the ones that pass are created, and the result box lists the ones that weren't, with the reason, so you can pick another date and **Try again**. For example, a weekday that is a holiday in the week you copy to comes back with "not a business day". Future days aren't copied: the box says how many were left out, and the copy window only takes dates up to today. Copies show a **Copied** badge and can be found with the **Copied** filter; the export has a **Copied** column.

Entries that are **billed**, **written off**, **reviewed** or **on a pre-bill** show a **Locked** badge and can't be edited or deleted (the menu says why). This also applies to entries brought over from the previous system in those states. Migrated entries without a narrative need one before they can be saved again.

## E-billing codes

When the matter belongs to a client that **uses e-billing**, **Record time** shows the **E-billing** section, with **Phase**, **Task code** and **Activity code**: type part of the code or the name and pick from the list. Choosing the task fills in its phase. The codes the client requires are mandatory, and they must be active in the client's code set. They are copied onto the entry and never change afterwards, even if the set changes. The Timesheet's **E-billing** column shows the task and the activity. Code sets are maintained by the billing administrator.

## Activity types (administrators)

In [Administration › Activity types](/time-entries/activity-types), add the types that classify each entry (for example, Advice, Hearing, Meeting). Edit a name right in the list. An **inactive** type can no longer be chosen, but entries that already use it keep it. Nothing is deleted. With no active type, nobody can record time. A type may have a **default narrative**, which fills a new entry's empty narrative when the type is chosen. Check **Bills no time** on a type that is never charged (courtesy, internal time): when a reviewer gives an entry that type on a prebill, its billable time becomes 0 and the entry bills nothing, as in LegalDesk 12. The time worked stays, and that entry's billable time can be changed again only after its type is changed.

Check **Keep out of total adjustments** on a type whose time the client follows and expects to see as recorded (for example, client meetings; LegalDesk 12 "Participação do cliente"). When a reviewer adjusts the total of a matter, a timekeeper or the prebill, entries of that type keep their time and the difference is spread over the other entries. The list shows the _Kept out of adjustments_ badge, and the advanced filter finds those types.

## Vacations

In [Time › Vacations](/time-entries/vacations), schedule a vacation once, from its first to its last day (up to 62 days). Each **business day** of your office's calendar in it becomes a time entry on the firm's **vacation matter**, with the hours a day of your record (a half-day holiday gives only the hours left), or the time per day you enter. Weekends and holidays get nothing; a day that already has time on the firm's internal client is left as it is. The entries are **not billable**: vacation time is never charged to a client, and changing or canceling the vacation doesn't change that. Otherwise they are like any other: they count toward your target hours (so no missing-time reminder for those days), go through approval, and may be in the future.

**Change dates** removes the entries of the days that leave the vacation and creates those of the days that join; **Cancel vacation** removes them all. An entry that can no longer change (approved, in a closed period, billed) stays, and the page lists it. The administrator sets the vacation matter and its activity type in Settings. Saving again creates the days that still have no entry (a day refused before, say); a day whose entry you deleted on purpose doesn't come back. Two vacations of the same timekeeper can't share a day.

**Another timekeeper's vacation:** whoever records time for others picks any timekeeper in **Timekeeper**; the leader of a work group for vacations (or time entries) who may edit the team's time picks the group's members. Left empty, the page shows your own.

**No timekeeper record:** vacations belong to a timekeeper. If you have no record and don't record time for others, the page says you need one: ask an administrator to create yours under Time › Timekeepers. If you record time for others, pick the timekeeper in **Timekeeper**; until you do, **Schedule vacation** is disabled.

## Rejection reasons (administrators)

In [Administration › Rejection reasons](/time-entries/rejection-reasons), users who may change the firm's settings add the reasons reviewers choose when rejecting time (for example, _Narrative not detailed enough_ or _Wrong matter_). Edit the name in the list itself. An **inactive** reason no longer shows to reviewers, but stays on past rejections. There is no delete. Without any active reason, time can't be rejected.

## Sort, filter and export

- **Sort:** click a column heading to sort ascending; click again for descending, and once more to go back to the default order. **Shift+click** adds the column as the next sort key (up to three), and a number next to the arrow shows the order. With the keyboard: Tab to the heading and press Enter (Shift+Enter to add).
- **Advanced filter:** click **Advanced filter** and choose the field, the operator (for example _contains_, _is on or after_, _is between_, _is_) and the value. **Add condition** combines several: the list shows only the records that meet every one. For a field with options, check more than one to accept any of them. Then click **Apply filter**.
- Each condition shows as a chip above the list: click its × to remove it, or **Clear filters** to remove them all.
- The sort and filters are part of the page's address. Bookmark it, or send it to a colleague to open the same list.
- Move through the list with **Previous** and **Next** at the bottom; the position (for example "51–100 of 230") shows where you are, and **Per page** sets how many entries each page has. There is no jump to a page number: to reach an entry, narrow the dates, filter or sort by the column you know.
- **Export** creates a CSV file of the list, with the current filters and sort, which opens in Excel. Up to 10,000 rows the file downloads at once; above that, LegalDesk asks whether to export in the background, prepares the file while you keep working and lets you know in the bell when it's ready. Files are in [My exports](/exports). The most is 1,000,000 rows, what a spreadsheet can open.

For example, the week's billable entries longer than two hours: _Billable equals Yes_ and _Worked time (minutes) is greater than 120_. The week's totals follow the filters. The activity types list sorts and filters the same way.

Users who see how time is billed can also filter, sort and export by **productive time** (when the firm shows it) and by **Held until**: the date from which an entry held for a later prebill is billed again.

In the **Matter** filter, type the matter number, the client's CNPJ or words of the title or client, as in the form's Matter field, and tick the matters you want to see.

## Matter review

In **Time › Matter review**, a matter's responsible attorney, matter reviewer and additional reviewers decide **what is billed** for the time recorded on it. The page lists the matters where you hold one of those roles and that have entries in the period, with their worked time, billable time and how many entries are left to review.

**Two times.** Every entry has its **worked time**, which only the timekeeper (or whoever records for them) changes, and its **billable time**, what the client is billed. Billable time follows worked time until a reviewer changes it: they can cut it or raise it (for example, to bill a minimum), rounded up to the firm's billing increment. **Follow the worked time again** undoes the adjustment. Worked time never changes because of the review.

**Two reviews.** **Approval** (Time approval) says whether the entry is right: matter, activity, date, time and narrative. **Matter review** says what to bill: billable time, whether it is billable and the narrative the client reads. Neither waits for the other: an approved entry can still have its billable time adjusted and be marked reviewed, and a matter reviewer can also approve or reject.

**What locks what.** A **reviewed** entry has its billable time, billable flag and narrative locked; use **Undo review** to change them. If the timekeeper changes the entry (anything but the internal note), it goes back to **To review**, because the reviewer saw other facts. Billed, written-off or pre-billed entries don't change. Matter review doesn't depend on the timesheet cut-off: it doesn't change what the timekeeper recorded.

**Your own time.** You review your own time only on the matters you review (as responsible attorney, matter reviewer or additional reviewer), even if you are not a partner. Nobody changes who their own time is billed as.

**Mark all as reviewed** reviews at once, after you confirm the count, every entry of the matter left to review in the period (up to 2,000; choose a shorter period if there are more). If your firm requires it, cutting billable time below the worked time asks for a **reason**, kept in the entry's history.

On the matters list, choose the period (the page opens on the last month) and, if you want, a **client**. When you review many matters and the period is longer than 31 days, the page asks for a client or a shorter period before listing.

The **To review**, **Reviewed** and **All** tabs show the matters with entries in that state in the period; each tab's number counts entries, not matters (when you review many matters, the tabs show no number until you choose a client). Check **Only my matters as responsible attorney** to leave out the matters where you are the matter reviewer or an additional reviewer. When you open a matter's entries, the same tabs separate the entries to review from the reviewed ones.

On a matter's entries you also **approve**, **reject** (with reasons) and **undo the approval**, as in Time approval, and, under **Actions**, **change the billed-as timekeeper** (who the time is billed as), if your role allows it. The row then shows, under the initials of who recorded the time, the ⇄ symbol and the billed-as timekeeper's initials. Nobody approves their own time without the permission to approve everyone's time.

Also on a matter's entries, if your role allows it: **Transfer to another matter** moves the selected entries to another matter (one that accepts time; billable time follows the worked time again and reviewed entries go back to review); **Edit the date** changes an entry's day; and **Record time on this matter** records time for any active timekeeper on this matter. Approved entries don't change matter or date (undo the approval first), and both changes follow the timesheet cut-off: in a closed period a transfer goes through with an unlock or a reclassification window covering the entry, and a date change only with an unlock (a window never moves entries between days).

**Productive time.** If the firm turns on **Show productive time** (Administration › Settings), the list also shows **productive time**, what productivity reports count. It follows the time worked until a reviewer changes it: click it, type the time (rounded up to the firm's billing increment) and save, or use **Follow the worked time again**. It goes from zero up to the time worked, never above, as in LegalDesk 12; and it never changes the amount billed, which comes from billable time. If the timekeeper later lowers the time worked below the productive time set, productive time follows the time worked again. Like billable time, it is locked on a reviewed entry.

The actions depend on your role's permissions (**Review time by matter**, **Edit billable time**, **Edit productive time**, **Edit narratives in review**, **Mark time as billable or non-billable**); the ones it doesn't allow show disabled, with the reason.

## Shared entries

When another timekeeper took part in the same work (a hearing, a meeting), share the entry with them: in the entry's **Actions** menu, **Share with colleagues…**, choose the colleagues and confirm. Only active timekeepers who already sign in get shared entries; you can't share with yourself, and one entry goes to at most 20 colleagues.

Each colleague is notified in the bell and answers in [Time › Shared entries](/time-entries/shared):

- **Accept** creates their entry with the same matter, activity type, date, time and narrative, under every rule of a new entry. Nothing counts as their time before they accept. Up to 50 can be accepted at once.
- **Change and accept** lets them change the time or narrative first; their entry then no longer follows yours.
- **Reject** keeps their answer, with a reason if they give one; you see each colleague's status on your entry.

The tabs separate the entries shared with you: **Pending** (waiting for your answer), **Accepted**, **Rejected** and **Unshared**: the colleague unshared it or deleted their entry before you answered, or you deleted the entry you had accepted. Each tab shows how many there are.

While the colleague's entry is pending review and they haven't changed it, changes to your entry's time or narrative reach theirs (each one if you left it checked when sharing). Once they change their entry, or it is approved or rejected in review, each goes its own way. Deleting your entry unshares the pending ones; accepted entries stay. Accepted entries are billable, like any new entry.

Shared entries go to timekeepers: the page and its menu item show only for people with a timekeeper record. Without one, the page says to ask an administrator for it.

## Text shortcuts

In a new entry's narrative, type a firm abbreviation (such as "mtd") and press **Tab** or **F9**: it becomes its full text. Type a timekeeper's initials and press **F8**: they become the timekeeper's name. Under the field, LegalDesk says what Tab will write; case and accents don't matter. An abbreviation with no shortcut says so and changes nothing.

## Text shortcuts (administrators)

In [Administration › Text shortcuts](/time-entries/narrative-shortcuts), add the abbreviation (one word) and its full text. Only one **active** shortcut may use an abbreviation; an **inactive** one no longer expands. Nothing is deleted.
