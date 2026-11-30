# Work Groups: leaders and members, with rights per purpose

LegalDesk 12's Work Groups (`CAD_GRUPOTS`, `CAD_GRUPOTSPROFISSIONAL`) decide who records, changes and deletes time and expenses for whom, who reviews whose timesheet, who approves expenses, whose agenda one sees, who owns judicial deadlines, who approves vacations, who receives notifications and who may touch restricted Dossiers (`docs/legacy/timesheet-policies-research.md` §4). Leaders (Responsável) act on members (Integrante) and, with "see leaders" on, on fellow leaders. The time-entries spec left "Work Groups or a simpler list" as open question 1; the product owner chose to keep Work Groups and fix their gap.

## Decision

1. **A Work Group** (glossary) has a name, an active flag (new: LegalDesk 12 could only delete), **purposes** and members. Each member is a Professional, as **Leader** or **Member**; a Professional can be in many groups. Groups are flat; a hierarchy is several groups.
2. **Purposes** say what the group is for: time entries, expenses, agenda, judicial deadlines, vacation approval, HR, legal team (indicators). LegalDesk 12's "opportunities" and "legal matters" flags have no reader in its code; they are archived, not mapped.
3. **Leaders' rights**, per group: over members — record, change, delete; over fellow leaders — see, and record, change, delete when see is on. Members have no rights over anyone.
4. **Rights apply only through the purpose.** A leader's rights over a member's time entries come only from groups with the time-entries purpose, and over expenses only from groups with the expenses purpose. LegalDesk 12 ignored the purpose for rights over members (`TimesheetManagingHelper.cs:66-82`); this fixes it.
5. **What groups drive:** recording and seeing time and expenses for others (the Professional picker and lists show one's own plus managed Professionals); Time Approval of members' entries (ADR-0042); expense approval; whose agenda one sees; who may change deadline appointments; vacation approval and HR screens; notifications to leaders; and, in Legal, the groups allowed on restricted Dossiers. Each consumer asks `IWorkGroupDirectory` (`TimeExpense.Contracts`): "may actor A do R for Professional P for purpose X", "whom does A manage for X".
6. **Ownership:** Work Groups live in Time & Expense, next to Professionals; Users with the Permission `work-groups.manage` (new; the Administrator Profile, ADR-0036) maintain them. Every membership change is in the group's history.
7. **Migration:** LegalDesk 12's groups and members map one to one; SISJURI's hierarchy already arrives flattened through LegalDesk 12. Groups whose rights over members would change under item 4 are listed in the Readiness Scan and the Migration Report as an Intentional Divergence.

## Considered options

- **A simple "may record for" list per Professional.** Rejected: Work Groups also drive review, expenses, agenda, deadlines, vacation and restricted Dossiers; a second mechanism would duplicate them.
- **Keep LegalDesk 12's behaviour for members exactly.** Rejected: a group made for the agenda silently lets its leader edit members' time, which nobody configures on purpose.
- **Hierarchical groups (SISJURI).** Rejected: LegalDesk 12 already flattened them and nobody asked for the hierarchy back.

## Consequences

- Work Groups narrow recording and seeing time for others to a team, as ADR-0036's consequences foresee; `time-entries.record-for-others` and `time-entries.view-all` keep granting it for anyone (ADR-0042).
- Agenda, deadlines, vacation and restricted Dossiers use the directory when their slices arrive.

## Amendment (2026-11-30): memberships have periods

*Decided by the coordinator on the review of the first slice; to be confirmed by the product owner.*

A membership has a **first day** and, once it ends, the **day it ended** (`joined_on`, `left_on`): removing a Professional ends it that day, adding them again starts a new one, and changing a role ends the old membership and starts one with the new role. Nothing is deleted, so the history of who led whom stays. A Leader's rights over a record of a given day (a Time Entry's day) need **both** memberships, the Leader's and the other's, to cover that day in the same active group with the purpose: a Leader added today gets no rights over days before they led, and a Leader who left keeps none over days after. Every check that uses Work Groups (the directory, seeing time, "Minha equipe", the time Datasets, Cut-off Unlocks) applies it. The Pre-load starts every migrated membership on a floor date (1900-01-01), since in LegalDesk 12 a membership covered all time; LegalDesk 12's own date stays in the group's history row and the Legacy Archive (docs/specs/work-groups.md, "Pre-load").

## Amendment (2026-11-30): Pre-load of duplicate and removed memberships

*Decided by the coordinator on the review of the Pre-load; to be confirmed by the product owner.*

When LegalDesk 12 lists the same Professional twice in one group, the Pre-load keeps one membership, as Leader if either row was, and reports the group once in the Migration Report as the Intentional Divergence `work-group-duplicate-member`. Until the Cutover LegalDesk 12 is authoritative (ADR-0017): each load sets every migrated group's settings, active flag and members as LegalDesk 12 has them, replacing changes made here, and a group LegalDesk 12 no longer has is deactivated with a history row (`work-group-deleted-in-source`), never deleted.

## Amendment (2026-11-30): membership dates set in the editor

*Decided by the product owner; the limits are the coordinator's, to be confirmed.*

The admin who adds a member or a Leader sets the membership's **first day**: today by default, or a day **in the past**, so that a new Leader takes over months still open (approving and seeing their Members' days from then on, under the first amendment's rule that both memberships must cover the day). The first day of a current membership can be corrected, and a membership can be **ended on a past day** (the day it ends is no longer covered). Limits: a first day or an end is **never after today** (a future change is made on its day: the editor never shows someone as a member before they are); an end comes after the first day; a new role starts on or after the current one's first day (the old one ends that day); and a Professional has **one membership per group and role on any day**, so periods of the same Professional, group and role never overlap (a Leader may also be a Member, next amendment). Ended memberships are shown read-only with their periods; nothing is deleted, and each change is a history row with its dates (`+BF (Leader) from 2026-10-01`, `BF (Member) from 2026-11-02 → 2026-10-01`, `-BF on 2026-11-10`). The Pre-load's floor date (first amendment) is unchanged. A role change whose new role starts the day the membership did changes that membership's role (no ended membership covering no day).

**Backdating grants the past.** A first day moved or set back gives the Leader every right the group gives over those days, as if they had led then: seeing and changing the Members' time, approving and undoing approvals made by other Leaders, and listing and ending older Cut-off Unlocks of those days. So only Users with `work-groups.manage` set dates, every date change is a history row (who, when, from and to), and the editor asks for a confirmation (DS dialog) before saving a first day more than three months before today.

## Amendment (2026-11-30): Leader and Member at once

*Decided by the product owner (LegalDesk 12's behaviour; evidence in `docs/legacy/timesheet-policies-research.md` §4 and the cited `TimesheetManagingHelper.cs:30-86`).*

A Professional may be **both a Leader and a Member of the same group**: two memberships, one per role, each with its own period and history (the model the editor already has; the "one current membership per Professional and group" index becomes one per Professional, group **and role**). Such a Professional leads the group's Members with the Leaders' rights, as any Leader; and, as a Member, is led by the group's **other** Leaders with the rights over members (record, change, delete as set), who see, record for and **approve** their time, whatever "Leaders see each other" says. A typical case is a senior lawyer who coordinates the juniors and whose own time the partner of the same group reviews. A swap of a Professional's only role for the other still ends the old membership the day the new one starts.

**Fellow Leaders approve each other's time** when the group lets Leaders see each other **and** gives Leaders the **change** right over other Leaders (LegalDesk 12's review needed the list and the change right, `RevisaoTimesheetViewsController.cs:160-174`); without it, only Members' time is approved through the group. Nobody approves their own time without `time-entries.approve-any` (unchanged). Two people may thus approve each other's time (both Leader and Member, or fellow Leaders with see and change); LegalDesk 12 allowed it and it stays, but it is shown: the Work Group editor notes when a group's roles and rights allow it, and the Pre-load and Readiness Scan report such groups (`work-group-mutual-approval`). A Leader who is also a Member counts, for "no mutual unlocking" (ADR-0042 amendment), only through memberships the other has rights over (as a Member, or as a Leader when Leaders see each other).

**LegalDesk 12's one exception stays:** in a group used for the **legal team** (indicators) a Professional is there once, in one role, and in no other legal-team group (`GrupoTrabalhoEquipeJuridicaDuplicidade.cs:26-66`); the editor refuses it (`legal-team-duplicate`), also when the purpose is turned on over such members.

**Pre-load:** a Professional listed as R and as I in one group keeps both memberships; only the same role twice is collapsed into one, and that is what `work-group-duplicate-member` now reports. This replaces the earlier amendment's "Leader if either row was".

## Amendment (2026-12-01): Leadership is scope, not authority

Product owner, with ADR-0036 §11 (`docs/specs/access-by-permission.md`). A Work Group says **whose** records a Leader acts on; the Leader's Active Profile says **what** they may do with them. Seeing Members' time needs only the group's See right (the Tenant Admin configured it). Every action needs a Permission as well: approving and undoing `time-entries.approve`, rejecting `time-entries.reject`, recording, changing and deleting Members' time `time-entries.edit-team` (with `time-entries.record` and the group's right), creating and ending their Cut-off Unlocks `time-entries.unlock-team-periods` (with the change right). Holding `time-entries.record` no longer suffices: a lawyer who leads a group with only the Advogado Profile sees the team's time and can't approve it. The Work Group editor shows the Leaders whose Profiles grant neither approve nor reject, and the Readiness Scan reports them (`leader-cannot-approve`).
