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
