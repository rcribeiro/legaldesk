# Work groups

A **work group** brings timekeepers together to say who records, changes, deletes and sees whose time. Each timekeeper in a group is a **Leader** or a **Member**: leaders act for members (and, if the group allows it, for each other); members act for no one. A timekeeper can be in several groups. For example, an assistant is the leader and a partner is a member: the assistant records the partner's time.

Groups live in [Administration › Work groups](/work-groups). Every user can look them up; adding and changing them takes a profile with the **Manage work groups** permission (by default, only the **Administrator**).

## Create a group

1. Click **New group**.
2. Enter the **name**. Two groups can't have the same name (case doesn't count).
3. Check what the group is **used for**: Time entries, Expenses, Calendar, Deadlines, Vacation approval, HR and Legal team (indicators). Check at least one.
4. Under **Leader rights over members**, check what leaders may do with members' entries: **Record**, **Change** and **Delete**. Leaders always **see** members' entries.
5. Under **Leader rights over other leaders**, check **Leaders see each other** so leaders see each other's entries and, if you want, choose what one leader may do with another's. Without it, a leader doesn't act for another.
6. Under **Members**, search for the timekeeper by name or initials and choose the **role** (Leader or Member). Only active timekeepers can be added.
7. Click **Save**: the page confirms and goes back to the list.

## Rights apply only to what the group is used for

A leader's rights over members apply **only to the areas checked on the group**. A calendar-only group doesn't let its leader record, change or delete members' time; for that, the group must be used for Time entries. In LegalDesk 12, rights over members applied in any group, even one not used for time; here they don't, so nobody gets access to someone else's time unless the firm decided so.

## What groups change on the Timesheet

In an active group used for **Time entries**, each leader sees the members' time, for the days both were in the group, and records, changes or deletes it as the group's rights allow; on the Timesheet, they choose between themselves and their team and use the **My team** filter. Leaders can also **unlock** the members' closed days when they may change their time (not other leaders', nor those of someone who leads them). **See every timekeeper's time** still applies to any timekeeper, with or without a group; **Record and correct other timekeepers' time** records for anyone but shows only the time that person recorded: for a legal assistant to see all the time of the partner they assist, make them a leader of a group where the partner is a member. See the [Timesheet](/time-entries) guide.

**The group says whose; the role says what.** Leading a group lets a leader **see** the team's time. To **approve**, **reject**, **record or correct** and **unlock** that time, their active role also needs the matching permission (see **Who approves the team's time** in the [Roles](/profiles) guide); among the built-in roles, Sócio revisor, Gerente jurídico and Coordenador have them, and Advogado doesn't. The group's screen warns when a leader has no role that lets them approve, and the migration report lists those leaders.

For now, groups apply to the Timesheet; checking the other areas records what the group is for.

## Change, deactivate and remove

Open the group from the list and change what you need; one **Save** records everything. To take someone out of the group, use the remove button on their row: when you save, the page asks you to confirm. A timekeeper who was deactivated after joining stays on the list, greyed out. The **Since** column shows the day each one joined. Taking someone out ends their membership that day (that day itself no longer counts), and changing someone's role ends the old membership and starts a new one the same day; someone who leaves and comes back starts again. None of it is lost: it stays in the history.

Groups are never deleted: clear **Active** to **deactivate** one. An inactive group gives its leaders no rights, right away; the page asks you to confirm first. To use it again, check Active again.

## Leader and member at once

A timekeeper may be **a leader and a member of the same group**: add them twice, once in each role. They lead the group's members, as any leader, and, as a member, are led by the **other** leaders, who see, record and approve their time with the leader rights over members, even without **Leaders see each other**. A typical case is a senior lawyer who coordinates the juniors and whose time the partner in the same group approves. As in LegalDesk 12, this doesn't apply to **Legal team (indicators)** groups: there each timekeeper is in once and in no other legal team.

**Approval between leaders:** a leader approves another leader's time in the group when the group has **Leaders see each other** on and gives **Change** under **Leader rights over other leaders**. Nobody approves their own time. When the group's roles and rights let two timekeepers approve each other's time (for example, two who are both leaders and members), the group page says so, and the **Migration report** lists the groups brought from LegalDesk 12 in that situation: LegalDesk 12 allowed it, and it was kept.

## Join and leave dates

Each membership has a **first day** (the **Since** column) and, once it ends, a **left on** day. These dates decide **who sees, records and approves the time of which days**: a leader acts on a member's time only for the days when **both** were in the group. Time of a day before the leader joined, or after they (or the member) left, isn't theirs.

- **When you add** someone, the first day is today. You can choose a day **in the past**: for example, so that a new leader approves the months that are still open, set the first day to the start of those months. It can't be after today. Keep in mind the leader gets those days: they see and change the time, approve and undo other leaders' approvals and end older unlocks; so for a first day more than three months back, the page asks you to confirm.
- **To fix** when someone joined, change the **Since** of a current membership and save.
- **To end** a membership on a day already past, fill in **Left on** and save: from that day on the group no longer applies to the timekeeper (that day itself no longer counts). It can't be after today; for someone leaving today, just remove them.
- **When you change the role**, the new role starts today (or on the day you choose in **Since**) and the previous one ends that same day.
- A timekeeper has **one membership at a time per role** in each group: the dates can't overlap another membership of theirs in the same role, current or past. A membership as leader and another as member may exist at the same time (see above).

Past memberships are listed under **Past memberships**, with each one's period, and every date change is in the history, for example `members: +BF (Leader) from 2026-10-01` or `members: BF (Member) from 2026-11-02 → 2026-10-01`.

## History

Each group keeps its **History**: who changed it, when and what, one change per line in the language of the screen, for example "Members: +BF (Member), −CF" (BF joined as a member, CF left) or "Group deactivated". Timekeepers are shown by their initials. The history can't be changed; rows written before this format, and the migration's, show as they were recorded.

## On the timekeeper's page

Each timekeeper's page shows a **Work groups** section: the groups they're in, their role in each and what each group is used for. Click a name to open the group.

## Search, filter and export

Search by name and use the **Active**, **Inactive** and **All** tabs. Under **More filters**, filter by what the group is used for; in **Advanced filter**, combine conditions such as "Expenses is yes" or "Members greater than 10". Click a column heading to sort. **Export** downloads the list as it is on screen, as CSV.

## Migration from LegalDesk 12

Work groups and their members come from LegalDesk 12 as they are: "R" becomes Leader and "I" becomes Member. LegalDesk 12's "Opportunities" and "Legal matters" flags weren't used by any screen and don't come over as areas. Groups whose leaders had rights over members even though the group wasn't used for time entries or expenses show on the **Migration report**: in LegalDesk those rights apply only to what the group is used for, so check whether the group needs Time entries. A member whose timekeeper didn't come over, or whose role was unknown, becomes a **data issue** on the group; it's resolved when you check the members and save the group. Until the cutover, LegalDesk 12 still rules: **each new load replaces any change made here** to the groups that came from it (name, areas, rights, members and Active), and a group deleted there is deactivated here. Make changes in LegalDesk 12 until the cutover, or repeat them here after it. As in LegalDesk 12, a member who came over covers all the time that came over, whatever its date. The **Migration report** also points out expenses-only groups whose leaders had rights over members (in LegalDesk 12 that applied to time too; here it doesn't, unless the group is used for Time entries) and groups where a timekeeper appeared more than once (they're in it once, as a Leader if either row was).
