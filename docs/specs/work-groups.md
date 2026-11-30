# Spec: Work Groups (Time & Expense)

ADR-0043 decides the model. Legacy research: `docs/legacy/timesheet-policies-research.md` §4. This answers `docs/specs/time-entries.md` open question 1. Abbreviations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `O1` = `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`.

## Work Group

| Field | pt-BR | en (UI) | es | Type | Rules |
|---|---|---|---|---|---|
| name | Nome | Name | Nombre | text ≤ 100 | required; unique per Tenant ignoring case for new or renamed groups |
| active | Ativo | Active | Activo | yes/no | default yes; an inactive group grants nothing |
| purposes | Módulos | Used for | Se usa para | set of: timeEntries, expenses, agenda, deadlines, vacation, hr, legalTeam | at least one (LegalDesk 12 `GRUPO_TIMESHEET`, `GRUPO_DESPESA`, `GRUPO_AGENDA`, `CONTROLE_PRAZO`, `GRUPO_AGEND_FERIAS`, `RH`, `EQUIPE_JURIDICA`, `O1:5641-5690`) |
| leadersOverMembers | Direitos sobre a equipe | Leader rights over members | Derechos sobre los integrantes | record / change / delete | LegalDesk 12 `GRUPO_INCLUI/ALTERA/EXCLUI` |
| leadersSeeLeaders | Visualizar responsáveis | Leaders see each other | Los responsables se ven entre sí | yes/no | `RESP_VISUAL` |
| leadersOverLeaders | Direitos dos responsáveis | Leader rights over other leaders | Derechos entre responsables | record / change / delete | `RESP_INCLUI/ALTERA/EXCLUI`; only with leadersSeeLeaders |
| members | Integrantes | Members | Integrantes | Professional + Leader or Member, since (joined_on; Desde / Since / Desde), until (left_on; Saída em / Left on / Salida el) | a Professional once per group and role on any day (periods of the same Professional, group and role never overlap); a Professional may be Leader **and** Member of the same group (two memberships: they lead the Members and the other Leaders lead them; ADR-0043 amendment "Leader and Member at once"), except in a group with the legalTeam purpose, where each Professional is there once and in no other legal-team group (`legal-team-duplicate`, LegalDesk 12 `GrupoTrabalhoEquipeJuridicaDuplicidade.cs:26-66`); inactive Professionals stay listed, greyed; removing ends the membership that day, adding again starts a new one, swapping a Professional's only role for the other ends one and starts another (ADR-0043 amendment); the admin sets the first day when adding (default today, may be past, never after today), corrects it on a current membership, and may end one on a past day (not after today, after its first day); a new role starts on or after the current one's first day (ADR-0043 amendment "membership dates set in the editor") |

## Rights

`IWorkGroupDirectory.Can(actor, right, professional, purpose)` is true when the actor's Professional is the same Professional, or when there is an **active** group with that **purpose** where the actor is a Leader and:
- the other is a Member and `leadersOverMembers` includes the right, or
- the other is a Leader, `leadersSeeLeaders` is on and `leadersOverLeaders` includes the right (`see` needs only `leadersSeeLeaders`).

A Professional who is Leader and Member of the same group is "the other" on both branches: the Member branch applies whatever `leadersSeeLeaders` says, and the rights on a day are the union of what each covering membership gives (`TeamAuthority.On`). Leaders always **see** their members' records for the group's purposes. Members never act on others. The purpose is required on both branches (LegalDesk 12 skipped it for members, `TimesheetManagingHelper.cs:66-82`). Permissions of the Active Profile (ADR-0036: `time-entries.record-for-others`, `time-entries.view-all`, `time-entries.approve-any`) are checked before groups.

In Time Entries (step 2): recording, changing or deleting through a group also needs `time-entries.record` (and, since 2026-12-01, `time-entries.edit-team`: leadership is scope, not authority, ADR-0043 amendment) on the Active Profile (Somente consulta never records, whatever its groups); a Leader who sees an entry but lacks the right is refused `not-your-professional`. Every check is made for the **entry's day**: the Leader's and the other's memberships must both cover it (ADR-0043 amendment); a change also needs the right on the new day when the day moves, and moving an entry to another Professional needs record for them. An inactive Professional leads no one. The list, the export and the time Datasets of the Home Dashboard (ADR-0040 §1: the list's rule) filter with plain (Professional, days) ranges worked out from the actor's memberships (see "Volumes and performance"), so the time entries index serves them and no subquery runs per entry; `team=true` ("Minha equipe") narrows even Profiles with `view-all` to the same set. `GET /api/professionals/managed?right=&ids=&membersOnly=` answers the pickers, the counts the Timesheet needs (`pageSize=1`, `total`) and the rights behind the rows a page shows (`ids`): each Professional comes with every period in which the User led them and what it allows, so the screen checks each row's own day (a Member who left stays with the old Leader for the earlier days); the screen never loads the whole team. Lists of ids that do reach the database (unlocks, Professionals) are split in IN lists of 500 (Oracle allows 1,000). **Cut-off Unlocks** by Leaders follow ADR-0042's amendment: `time-entries.record`, change rights over a Member on every day of the unlock (one membership period must cover them all), and no mutual unlocking on any of them (`not-your-team` otherwise): the Member must not lead the Leader on those days, that is, be a Leader in an active time-entries group where the Leader is a Member, or a fellow Leader there when Leaders see each other (two people who only lead side by side, Leaders not seeing each other, don't lead one another); a Leader lists and ends only the unlocks whose days they led the Member on, so a new Leader can't end an unlock of days before their time. The Timesheet's Cut-off status shows a Leader the unlocks of days they see. A Member's last membership day is the day before `left_on`: the day they leave is no longer covered. Time Approval (example 7) uses the same `LeadsAsMember` authority when it is built. The `professional-days` Dataset counts expected time for the actor and the team they lead at the period's end: a member who joined or left mid-period is counted for the whole period (recorded time is exact per day).

| Purpose | Used by (now or when the slice arrives) |
|---|---|
| timeEntries | recording, changing, deleting and seeing time for others; the Timesheet Professional picker; Time Approval; Cut-off Unlocks by leaders; notifications about members' time |
| expenses | the same for expenses; expense approval |
| agenda | whose agenda one sees and manages |
| deadlines | leaders may change and delete deadline appointments (LegalDesk 12 `CompromissoControlePrazo`) |
| vacation, hr | vacation approval; HR screens |
| legalTeam | team indicators |
| (any) | Legal's restricted Dossiers list Work Groups allowed per office and practice area (LegalDesk 12 `JUR_RESTRICAO_ASSUNTO`, any member role) |

## Screens and API

**Grupos de trabalho** (Administração): list with search and status tabs (Active, Inactive, All), a group page with purposes, rights and the member list (add Professionals, change role, remove), and on the Professional screen a "Grupos de trabalho" tab with the same links. Maintained by Users with `work-groups.manage` (Administrator Profile). Every change goes to `work_group_history`.
`GET/POST /api/work-groups`, `GET/PUT /api/work-groups/{id}`, `PUT /api/work-groups/{id}/members`, `GET /api/professionals/{id}/work-groups`, `GET /api/professionals/managed?purpose=&right=` (the picker).

Details of the API: `PUT /api/work-groups/{id}` changes the name, active flag, purposes and rights and, when `members` is sent, the member list, in one save (the editor's one Save); `PUT /{id}/members` replaces only the member list; both send the version read (409 otherwise). Each member is `{ professionalId, role, joinedOn?, leftOn? }`: `joinedOn` is the first day (today when new and not sent; unchanged when current and not sent; a current membership's first day moves when it differs), `leftOn` ends the membership that day. Problems on `members[i].joinedOn` / `members[i].leftOn`: `joined-in-future`, `left-in-future`, `left-before-joined`, `role-change-before-start`, `overlapping-membership`; on `members[i].professionalId`: `duplicate-member` (the same Professional twice in the same role), `legal-team-duplicate`. The group's view lists `members` (current, with `joinedOn`) and `pastMembers` (ended, latest first, at most 200, with `joinedOn` and `leftOn`), which the editor shows read-only under "Participações encerradas". Saving a first day more than three months before today asks first (DS confirmation: the Leader gets those days, including undoing other Leaders' approvals and ending older unlocks; ADR-0043 amendment). A native group's name is unique ignoring case and accents also in the database (a partial unique index on the search key; a concurrent duplicate answers `duplicate-name`), and one current membership per Professional, group and role (partial unique index where `left_on` is null). `GET /api/work-groups/{id}/history?before=&pageSize=` lists the group's changes, newest first, 50 a page by keyset (`next` cursor); `GET /api/work-groups/export` is the list as CSV. Reading groups needs only a sign-in (the Professional tab and the pickers show them); every change needs `work-groups.manage`. Rights are sent as lists: `leadersOverMembers: ["Record", "Change", "Delete"]`, purposes as `["TimeEntries", "Expenses", …]`. A Professional added to a group must be active; one who leaves later stays listed, greyed. Every change is a `work_group_history` row: who, when and what (`+Contencioso`, `name: A → B`, `+TimeEntries`, `members: +BF (Member) -CF`, `deactivated`), naming Professionals by initials only; a date other than today is written out (`+BF (Leader) from 2026-10-01`, `CF (Leader) from 2026-11-20 → 2026-11-01`, `-BF (Member) on 2026-11-10`; a removal names the role when the Professional keeps the other one, `-BF (Member)`).

## Volumes and performance

**Expected volumes per Tenant** (assumption from LegalDesk 12 customers' Professional counts; confirmed by the Readiness Scan's row counts of `CAD_GRUPOTS` and `CAD_GRUPOTSPROFISSIONAL`):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| work_group | 20 | 500 | 2,000 |
| work_group_member | 200 | 10,000 (2,000 Professionals × 5 groups) | 80,000 (ended memberships stay) |
| work_group_history | 500 | 20,000 | 200,000 (append-only) |

**Queries and indexes:**
- *Groups list* (`GET /api/work-groups`): reads every group with its member counts (at most 2,000 rows, 40,000 memberships counted in the database by `GROUP BY work_group_id`), then searches, filters, counts the status tabs and sorts in memory, as the Professionals list does. Acceptable: the whole set is a few hundred kB at the largest.
- *Group page*: the group by id (PK), its memberships, current and ended, by `work_group_id` (index `work_group_member (work_group_id)`; at most a few hundred current and, over five years, a few hundred ended per group; the page shows the latest 200 ended ones), their Professionals by id and Persons through `IPersonDirectory` (one call per page).
- *A Professional's groups* (`GET /api/professionals/{id}/work-groups`) and *the Work Group directory*: memberships by `professional_id` (new index `work_group_member (professional_id)`), then the members of the groups where the actor leads, by `work_group_id` (PK). Two queries per request at most: `IWorkGroupDirectory` is scoped to the request and caches the actor's rights per purpose, so a list of 200 entries asks once, not 200 times.
- *History*: by `work_group_id, changed_at` (new index), newest first, 200 rows a page.
- *Team time* (list, export, time Datasets): the directory reads the actor's groups once (above) and works out, in memory, the periods in which they lead each Professional (the overlap of both memberships). The filter is then plain ranges, `professional_id = me OR (professional_id = X AND worked_on >= a AND worked_on < b) OR …`, which the existing index `time_entry (professional_id, worked_on)` seeks branch by branch; a User who leads no one gets `professional_id = me` alone, as before Work Groups. No subquery over the groups runs per entry, so a large Tenant's time entries are never scanned for it. Ranges of one Professional that touch are merged; at most 1,000 ranges (each a few query parameters). Past that, far beyond the volumes above, the filter is the exact correlated subquery over the memberships instead (slower, never wider); each such request is logged as a warning and counted in the `work_groups.visibility_fallback` metric, so a Tenant that needs it shows up before it matters. No new index on `work_group_member` is needed: the directory's lookup is by `professional_id` (indexed) and then by group.

**Pagination:** the groups list pages in memory (25 a page, up to 100) over at most 2,000 rows; the member list of one group is shown whole (at most a few hundred, sorted by role and name); history 50 a page by keyset (`before` = the last row's id); the managed-Professionals picker returns at most 20 matches per search.

**Memory per request:** server: the groups list holds every group and its counts (≤ 2,000 small rows); a group page its members (≤ a few hundred); the directory one dictionary of the actor's managed Professionals per purpose (≤ a few hundred Guids). Browser: one page of groups, one group's members, the picker's 20 matches.

**Time and timeouts:** every request under 300 ms at the largest volume (two indexed queries for the directory, one scan of ≤ 2,000 groups for the list). Saving members replaces at most a few hundred rows in one transaction; the date checks run in memory over the group's memberships already loaded (no query per member). No background jobs. The Pre-load reads `CAD_GRUPOTS` and `CAD_GRUPOTSPROFISSIONAL` whole (≤ 50,000 rows) and saves in one transaction per group.

**Load on others:** one short transaction per save; the directory adds two indexed reads to a time-entries request, well inside the screens' p95 < 300 ms. No locks beyond the saved group's rows.

**How it is tested:** API tests on PostgreSQL (CI runs them on Oracle too) for every Acceptance Example, the purpose fix, the inactive group and the membership dates (example 8); a test that the directory answers from its per-request cache once it has read a leader's groups (two queries per request at most, whatever the number of entries); the Pre-load against the synthetic legacy Oracle, run twice (idempotent).

## Acceptance Examples

Professionals BF (`bruno.lawyer`), CF, DF, EF. Group "Contencioso" (timeEntries): CF and DF leaders, BF member; leaders over members record/change; leaders see leaders on, rights over leaders: record. Group "Agenda Sócios" (agenda only): EF leader, BF member, leaders over members record/change/delete.

1. **Leader records for a member.** CF records time for BF: accepted. CF deletes it: refused `not-your-professional` (no delete right).
2. **Peer leaders.** CF records for DF: accepted (rights over leaders: record); CF changes DF's entry: refused.
3. **Members act on no one.** BF records for CF: refused.
4. **Purpose required (the fix).** EF records time for BF: refused, because "Agenda Sócios" has no timeEntries purpose. In LegalDesk 12 it was allowed; the Readiness Scan lists such groups (`work-group-member-rights-purpose`).
5. **Picker and lists.** CF's Timesheet picker offers CF, BF and DF; BF's offers BF only; CF sees BF's and DF's entries, BF sees only his own.
6. **Inactive group.** Deactivating "Contencioso" removes CF's rights over BF at once.
7. **Approval.** CF approves BF's entry (ADR-0042); BF can't approve CF's.
8. **Membership dates.** On 2026-11-20 the admin creates "Tributário" with CF as Leader (from today) and BF as Member from 2026-11-01: CF can't approve BF's 2026-11-05 entry. A first day of 2026-11-21 is refused (`joined-in-future`). The admin moves CF's first day to 2026-11-01: CF approves it. The admin ends BF's membership on 2026-11-10: BF is listed among the past memberships (2026-11-01 to 2026-11-10); adding him back from 2026-11-09 is refused (`overlapping-membership`), from 2026-11-15 accepted. Each step is one history row with its dates.
9. **Leader and Member at once.** In "Contencioso", DF is a Leader and also a Member: CF approves DF's entry (as a Member, whatever "leaders see each other" says), and DF still approves BF's. Without DF's Member membership, CF approves DF's entry only when the group gives Leaders the change right over other Leaders ("leaders see each other" on). A Professional added twice in the same role is refused `duplicate-member`; in a legal-team group, added twice or already in another legal team, `legal-team-duplicate`.

## Pre-load (LegalDesk 12)

| New | LegalDesk 12 | Rule |
|---|---|---|
| work_group | `CAD_GRUPOTS` | purposes from the flags; `GRUPO_OPORTUNIDADES`, `ASSUNTO_JURIDICO` archived only (no reader in LegalDesk 12's code) |
| members | `CAD_GRUPOTSPROFISSIONAL` (`TIPO` R/I) | R → Leader, I → Member; unknown → Member with a Data Issue |
| restricted Dossier links | `JUR_RESTRICAO_ASSUNTO` | when Legal's restricted Dossiers exist |

Intentional Divergence `work-group-member-rights-purpose`: groups with member rights on but neither timeEntries nor expenses purpose.

Delivered (step 3, `WorkGroupsPreload`, order 220, after the Professionals): matched by `ldesk.cad_grupots` + `ID_GRUPOTS`, so it runs again; until the Cutover each run sets the name, active flag, purposes, rights and members as LegalDesk 12 has them (ADR-0017), replacing edits made here, and a run that changes nothing leaves the group, its version and its history untouched; a change is one `Pre-load: …` history row. One transaction per group. Every migrated membership starts on the floor date 1900-01-01, so it covers every migrated day as LegalDesk 12 did (ADR-0043 amendment); `CAD_GRUPOTSPROFISSIONAL.DATA_INCLUSAO` is kept in the group's "created" history row and in the Legacy Archive. A membership the source drops ends on the load's day; one it adds back starts again from the floor; a role change starts that day. Data Issues on the group (`work-group`), with the legacy value: `work-group-unknown-professional` (the membership's Professional wasn't migrated: left out, the group keeps the others) and `work-group-unknown-role` (TIPO not R/I: Member); saving the members resolves them. Warnings (Intentional Divergences, Migration Report): `work-group-member-rights-purpose` (member rights, neither time entries nor expenses), `work-group-member-rights-expenses-only` (member rights on an expenses-only group: LegalDesk 12 let its leaders change members' time too), `work-group-no-purpose` (only archived flags), `work-group-mutual-approval` (a time-entries group where two Professionals approve each other: two who are Leader and Member, or two Leaders when Leaders see and change each other's time; kept as LegalDesk 12 had it, and the editor shows the same note), `work-group-duplicate-member` (a Professional twice in a group **in the same role**, counted once per group: one membership; R and I for the same Professional are two memberships, Leader and Member at once, as in LegalDesk 12) and `work-group-deleted-in-source` (deactivated, never deleted). Archived: `CAD_GRUPOTS`, `CAD_GRUPOTSPROFISSIONAL`, `RCR.GRUPOSTS`, `RCR.TS_GTSEXCEPTS`.

## Implementation plan (PR-sized, in order)

1. **Work Groups**: entities, history, admin screens and Professional tab with Feature Guides. *(feature)*
2. **`IWorkGroupDirectory`** and its use in Time Entries: record/see for managed Professionals, picker, list filters; narrows `time-entries.record-for-others` and `view-all` to teams for Profiles without them. *(feature)*
3. **Pre-load** with the divergence. *(feature)*
4. Agenda, deadlines, vacation, restricted Dossiers and notifications use the directory in their own slices.
