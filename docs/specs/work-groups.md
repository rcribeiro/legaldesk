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
| members | Integrantes | Members | Integrantes | Professional + Leader or Member | a Professional once per group; inactive Professionals stay listed, greyed |

## Rights

`IWorkGroupDirectory.Can(actor, right, professional, purpose)` is true when the actor's Professional is the same Professional, or when there is an **active** group with that **purpose** where the actor is a Leader and:
- the other is a Member and `leadersOverMembers` includes the right, or
- the other is a Leader, `leadersSeeLeaders` is on and `leadersOverLeaders` includes the right (`see` needs only `leadersSeeLeaders`).

Leaders always **see** their members' records for the group's purposes. Members never act on others. The purpose is required on both branches (LegalDesk 12 skipped it for members, `TimesheetManagingHelper.cs:66-82`). Permissions of the Active Profile (ADR-0036: `time-entries.record-for-others`, `time-entries.view-all`, `time-entries.approve-any`) are checked before groups.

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

## Acceptance Examples

Professionals BF (`bruno.lawyer`), CF, DF, EF. Group "Contencioso" (timeEntries): CF and DF leaders, BF member; leaders over members record/change; leaders see leaders on, rights over leaders: record. Group "Agenda Sócios" (agenda only): EF leader, BF member, leaders over members record/change/delete.

1. **Leader records for a member.** CF records time for BF: accepted. CF deletes it: refused `not-your-professional` (no delete right).
2. **Peer leaders.** CF records for DF: accepted (rights over leaders: record); CF changes DF's entry: refused.
3. **Members act on no one.** BF records for CF: refused.
4. **Purpose required (the fix).** EF records time for BF: refused, because "Agenda Sócios" has no timeEntries purpose. In LegalDesk 12 it was allowed; the Readiness Scan lists such groups (`work-group-member-rights-purpose`).
5. **Picker and lists.** CF's Timesheet picker offers CF, BF and DF; BF's offers BF only; CF sees BF's and DF's entries, BF sees only his own.
6. **Inactive group.** Deactivating "Contencioso" removes CF's rights over BF at once.
7. **Approval.** CF approves BF's entry (ADR-0042); BF can't approve CF's.

## Pre-load (LegalDesk 12)

| New | LegalDesk 12 | Rule |
|---|---|---|
| work_group | `CAD_GRUPOTS` | purposes from the flags; `GRUPO_OPORTUNIDADES`, `ASSUNTO_JURIDICO` archived only (no reader in LegalDesk 12's code) |
| members | `CAD_GRUPOTSPROFISSIONAL` (`TIPO` R/I) | R → Leader, I → Member; unknown → Member with a Data Issue |
| restricted Dossier links | `JUR_RESTRICAO_ASSUNTO` | when Legal's restricted Dossiers exist |

Intentional Divergence `work-group-member-rights-purpose`: groups with member rights on but neither timeEntries nor expenses purpose.

## Implementation plan (PR-sized, in order)

1. **Work Groups**: entities, history, admin screens and Professional tab with Feature Guides. *(feature)*
2. **`IWorkGroupDirectory`** and its use in Time Entries: record/see for managed Professionals, picker, list filters; narrows `time-entries.record-for-others` and `view-all` to teams for Profiles without them. *(feature)*
3. **Pre-load** with the divergence. *(feature)*
4. Agenda, deadlines, vacation, restricted Dossiers and notifications use the directory in their own slices.
