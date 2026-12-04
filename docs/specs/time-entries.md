# Spec: Time Entries (Time & Expense, slice 2: recording)

> **Changed by ADR-0053** (`docs/specs/time-review-by-matter.md`): the billable flag and the billed-as Professional are no longer set on the Timesheet or by `PUT`; entries gain Billable Time and a Billing Review; `reviewed` below is LegalDesk 12's fixed-fee review lock.

This slice lets a Professional record time: **Time Entries** and the **Activity Types** they use, the **Timesheet** screen, and the Pre-load of LegalDesk 12's entries. ADR-0034 decides how time and days are stored; ADR-0033 how a month's work is classified; ADR-0044 the Tenant Settings (Billing Increment, Complementary Time Client), the Daily Hour Limit and Decimal Hours. Wording follows `GLOSSARY.md` and `docs/terminology.md`. The legacy research is `docs/legacy/professionals-time-mapping.md` (§2.3, §2.4, §3, §5).

**Out of this slice:** valuing entries (rates, ADR-0033 §1), review and approval (`FLUXO_APROVACAO`, rejection reasons), reviewed and productive time, write-offs, pre-bills, shared entries (`FAT_TIMESHEETVINCULADO`), timers, cut-off periods, e-billing codes, practice groups, vacation scheduling, exemptions from the Daily Hour Limit by permission (with profiles). Each is either another slice or an open question below.

Abbreviations for citations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `DDL` = `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`, `MAN` = `LD/.ia/manual-advogado/index.html`.

## Activity Type

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| name | Nome | Name | Nombre | text ≤ 100 | yes | Unique per Tenant ignoring case, for new or renamed types. Checked by the application only: LegalDesk 12 has no unique name, so migrated duplicates stay and there is no database index (two admins saving the same new name at the same instant could both succeed; harmless, and fixable by renaming) |
| active | Ativo | Active | Activo | yes/no | default yes | Inactive: can't be used on a Time Entry, new or edited (RN-191, `TimesheetViewsController.cs:159`) |

A Tenant Admin list (`/api/activity-types`), like Categories: create, edit, deactivate and reactivate; no delete. Any User reads it (the picker needs it).

**Why it is in this slice:** every legacy entry has one (`FAT_TIMESHEET.ID_TIPOATIVIDADE` is NOT NULL with a foreign key, DDL:10470), so entries can't be migrated without it. Its other legacy fields wait for the slices that use them: billable S/N/Z and "zero reviewed time" (Billing), default narrative and names per language (`CAD_IDIOMA_ATIVIDADE`), practice areas (RN-189, when Matters have one). All are archived.

## Time Entry

| Field | pt-BR | en (UI) | es | Type | Required | Rules |
|---|---|---|---|---|---|---|
| professional | Profissional | Timekeeper | Profesional | Professional | yes | Active (any end date refuses, `LancamentoProfissionalInativo.cs:28-43`). Who may choose whom: below |
| billedAs | Profissional revisado | Billed as | Facturado como | Professional | default the worker | The worker unless a User whose Active Profile grants `time-entries.change-billed-as` sets another (403 `billed-as-not-permitted` otherwise), never on their own time (403 `billed-as-own-time`; ADR-0036 §8). The legacy timesheet screen always sets the worker (`TimesheetViewsController.cs:161-162, 468, 596`); pre-bill review changes it. On edit it follows the worker while it was the worker. Sending the current value is not a change |
| matter | Caso | Matter | Asunto | Matter (Legal) | yes | Not with time entries blocked; if closed, only days up to its close date (below) |
| activityType | Tipo de atividade | Activity type | Tipo de actividad | Activity Type | yes | Active |
| workedOn | Data | Date | Fecha | date | yes, default today | Not in the future, except on the Complementary Time Client's Matters (`TimesheetFuturo.cs:55-72`) |
| minutes | Tempo | Time | Tiempo | whole minutes | yes | More than 0; rounded **up** to the Billing Increment (Tenant Setting, default 10) on save; at most 1,440; at most 24 hours per Professional per day, and at most the Daily Hour Limit of the Category of the entry's month |
| narrative | Descrição | Narrative | Descripción | text ≤ 4,000 | yes | What the Client reads (`DESCRICAO` VARCHAR2(4000) NOT NULL) |
| note | Observação | Internal note | Nota interna | text ≤ 2,000 | no | Never shown to the Client (`OBSERVACAO`) |
| billable | Cobrável | Billable | Facturable | yes/no | default yes | Set or changed only by a User whose Active Profile grants `time-entries.set-billable` (ADR-0036 §8 amendment): otherwise a new entry takes the default and an edit keeps the stored value; sending another value is refused (403 `billable-not-permitted`, or 422 with every problem). Not sent: the default on create, the stored value on edit. Duplicate copies the source's value. Like the billed-as Professional, a request that changes only this flag (and the billed-as Professional) needs no right to record that Professional's time, so a reviewing partner marks someone else's time non-billable. Never on the User's own time, like the billed-as Professional (403 `billable-own-time`). Unlike a billed-as-only change, a billable change on a closed day is not exempt from the Cut-off: it needs a Cut-off Unlock, a Reclassification Window covering the entry or `time-entries.closed-period`, and the pass is audited (ADR-0042 §4). The default is yes, as LegalDesk 12: its entry screen never sets the flag (`TimesheetView.cs` has none; `Timesheet.cs:128-134` default "S"; DDL `FAT_TIMESHEET.COBRAVEL DEFAULT 'S'`). Whether billable time is charged is decided at billing from the Activity Type and the Matter (`fat_fn_tempocob_flag`), in the Billing slice |
| billingStatus | Situação | Billing status | Estado | Unbilled / Billed / WrittenOff | read only | Every new entry is Unbilled. Billed and written-off come from the legacy system (`SITUACAO` P/F/W) |
| reviewed, onPreBill | Revisado; Em pré-fatura | Reviewed; On a prebill | Revisado; En prefactura | yes/no | read only | From the legacy system (`REVISAO_FATURAMENTO`; `ID_PREFATURA` or `ID_REVISAO_FIXO`) |
| locked | Bloqueado | Locked | Bloqueado | yes/no | derived | Not Unbilled, or reviewed, or on a pre-bill: can't be edited or deleted (RN-157, RN-158, RN-159, RN-195) |

### Rules, decided from the legacy code

- **Time entries blocked on the Matter** refuse create, edit and delete (`LD/Rule/Faturamento/CasoBloqueado.cs:12,26-72`): `matter-time-entries-blocked`. An edit that moves an entry off a blocked Matter is refused too. The legacy rule reads only the new Matter; "blocked" means no change to that Matter's entries (RN-137), so the stored Matter is checked as well.
- **A closed Matter accepts time up to its close date.** The legacy refuses only when `closeDate + QTD_DIAS_ENCERRAMENTO_CASO < entry date`, with the tolerance defaulting to 0 (`CasoEncerrado.cs:41-48, 113-124`). So late entries for work done before closing are accepted: `matter-closed` otherwise, unless the User's Active Profile grants the exemption `time-entries.closed-matter` (the Administrator and Faturista built-in Profiles do; LegalDesk 12 switched `CasoEncerrado` off per profile; ADR-0036). A closed Matter without a close date (possible in migrated data) accepts any day, as the legacy does (`GetCaso` returns null, so `encerrado` is false). The tolerance becomes a Tenant Setting.
- **No future day,** in the Tenant's time zone (`TimesheetFuturo.cs`): `future-date`. **Decided (ADR-0044):** the Matters of the **Complementary Time Client** (Tenant Setting, LegalDesk 12 `CLIENTE_TEMPOCOMP`) accept future days, as in the legacy rule; the form says so when such a Matter is chosen.
- **At most 24 hours per Professional per calendar day** (RN-187, `Timesheet24Horas.cs:34-43`), counting every entry of that day, the edited one once: `day-over-24h`. The legacy compares exact instants; calendar days are what it means (ADR-0034 §5). A save locks the Professional's row before it sums the day (a no-op UPDATE in the save's transaction, the same on PostgreSQL and Oracle), so two concurrent saves can't both pass the check.
- **Rounding up to the Billing Increment** (RN-200; MAN, "Timesheet": "o tempo é arredondado para cima em múltiplos da UT"): the Tenant Setting `timeExpense.billingIncrementMinutes`, 1 to 60, default 10 (ADR-0044). Always, whatever the display format: the "fractional hours" exception is not kept (open question 6, decided).
- **The daily checks (24 hours, Daily Hour Limit) apply when a save adds time to a day:** a new entry, one moved to another Professional or day, or a longer one. An edit that adds no time is accepted even on a migrated day already over a limit.
- **Stored minutes never change unless the time is retyped,** also after the Billing Increment changes; the form sends the stored minutes while the time field still shows them. A **duplicate** is a new entry, so its time is rounded up to the current increment.
- **Daily Hour Limit** of the Category (ADR-0044; LegalDesk 12 `TimesheetEstagiario.cs:51-80`): the day's entries of the Professional, the saved one counted once, may not exceed the limit of **the Category in the Professional Period of the entry's month**: `over-daily-hour-limit`. LegalDesk 12 reads the Professional's current Category; that bug is not carried over. Checked under the same Professional row lock as the 24-hour rule, so concurrent saves can't pass it together. Profiles granting `time-entries.over-daily-cap` (built-in Administrador and Faturista) are exempt (`TimeEntryService.IsExemptFromDailyHourLimit`).
- **An inactive Professional** can't get new or changed entries (RN-155): `professional-inactive`.
- **An inactive Activity Type** can't be used, also when editing an old entry (RN-191; `TimesheetViewsController.cs:159`, "Não é possível inserir/editar um timesheet com o 'Tipo de Atividade' inativo"): `activity-type-inactive`.
- **Locked entries** can't be edited or deleted: `entry-locked`.
- **The Category is not stored:** it is the Professional Period's of the entry's month (ADR-0033 §4, ADR-0034 §6).

### Who may record for whom

It depends on the User's Active Profile (ADR-0036):

- `time-entries.record`: records, edits, duplicates and deletes the time of the Professional linked to their sign-in (`GET /api/professionals/me`, ADR-0033 §3). A User without a Professional records nothing (403 `not-your-professional`), as in LegalDesk 12 (`TimesheetManagedProfessional.cs:28-30`). Without the Permission at all: 403 `time-entries-not-permitted`.
- `time-entries.record-for-others`: records and sees anyone's (built-in Secretariado, Faturista, Administrador).
- `time-entries.view-all`: sees anyone's (built-in Sócio revisor, Faturista, Administrador). Everybody else sees only their own Professional's.
- Recording for colleagues through Work Groups (`TimesheetManagedProfessional.cs:39-47`, RN-202) is open question 1.

### Edit, duplicate, delete

- **Edit** with the `version` read (409 when stale), under every rule of a new entry. A valid save resolves the entry's migration Data Issues. A time sent unchanged keeps its stored minutes, so editing another field of a migrated entry doesn't re-round its legacy time (ADR-0034 §3); a changed time is rounded up like a new one.
- **Duplicate** (LegalDesk 12 "Replicar"): a new entry with the same Professional, Matter, Activity Type, time, narrative, note and billable flag, on the given day (default today), under every rule of a new entry. The billed-as Professional is the worker, as legacy copies do (`TimesheetViewsController.cs:468`).
- **Delete** needs the `version` read (`?version=`; 422 without it, 409 when stale) and is a physical removal, as in LegalDesk 12 (`terminology.md`: *Excluir* = physical removal). Allowed while the entry is not locked and its Matter doesn't have time entries blocked. There is no billing yet; once there is, an entry on a pre-bill is locked and can't be deleted.

### List and totals (`GET /api/time-entries`)

- **Filters:** Professional, Matter, Client, date range (`from`, `to`), with Data Issues. A User's list is always their own Professional's.
- **Totals** of the filtered entries: minutes and billable minutes; **per day** when the range spans at most 62 days (the week view).
- **Order and paging:** newest day first, then newest created; 50 per page by default, at most 200. Pages are keyset pages, never `OFFSET` (ADR-0048): the response's `next` cursor goes back as `after`, in any order the User picks (the id ends every order).
- **Volumes and performance (list):** up to 10 million entries per Tenant in 5 years (`time_entry`); the first page is the count, the sums, the per-day sums (≤ 62 days) and one page query of `pageSize + 1` rows after the cursor; the next pages are the page query only (the browser keeps the first page's totals; `count=true` asks again, for a page opened from a link or after an edit). The default order (`worked_on DESC, created_at DESC, id ASC`) seeks on the `(worked_on, created_at)` index through a one-parameter range on the day (`worked_on <= @day`, an index condition), the ties after it decided by the moment and the id (or `(professional_id, worked_on)` for one Professional); another order is one top-N sort of the filtered set per page, the same cost at page 1 and page 1,000, where `OFFSET` sorted and skipped every row before the page. One page (≤ 201 rows) in memory on the server and in the browser. Tested by `ListQueryApiTests` (every order walked across ties, PostgreSQL and Oracle; query budgets for the first and the next pages) and the e2e Timesheet list.
- No status tabs: every entry recorded here is Unbilled; migrated billed or written-off entries show a badge and a lock.

### API

`GET/POST /api/time-entries`, `GET/PUT/DELETE /api/time-entries/{id}` (`DELETE ?version=`), `POST /api/time-entries/{id}/duplicate` (`{ workedOn? }`), `GET /api/time-entries/settings` (`{ incrementMinutes, display: "HM", maxMinutesPerDay, complementaryTimeClientId, vacationMatterId }`, any User); `GET/POST /api/activity-types`, `GET/PUT /api/activity-types/{id}`. Problems are 422 with `{ path, code, message }`; a permission refusal is 403 with the same shape.

### Screen

`web/src/features/time-entries` (Feature Guide in `guide/`), following `docs/ux/reference-patterns.md`:
- **Timesheet** (Tempo › Timesheet): my week by default (Monday to Sunday), a tile per day with its total, the week's total and billable total, and the list. Tenant Admins filter by Professional.
- **Quick add "Lançar horas"** on the Timesheet, from "+ Novo › Lançamento de horas", and from the Matter (row "Ações" and the Matter screen; disabled with the reason when time entries are blocked; for a closed Matter the day is limited to its close date). After saving, a confirmation shows, and the form keeps the Professional and the day for the next entry.
- **Time is typed** as `1:30`, `1,5`, `1.5`, `1h30`, `90m`, or a bare number of hours (`2`, as LegalDesk 12's hh:mm field reads `02`). The rounded time shows before saving. Typed decimal hours become whole minutes by the Decimal Hours rule (below), then round up.
- **The week's total** shows h:mm and Decimal Hours.

## Tenant Settings (ADR-0044)

Profiles with `configuration.manage` set them in **Administração › Configurações** (`web/src/features/tenant-settings`, `GET/PUT /api/configuration/settings` with the version read; `GET /api/configuration/settings/history` for the audit). Each change publishes a new configuration version and is audited with the values before and after. Publishing a draft or rolling back never changes them, unless the rollback asks for `includeSettings`. A stored Client or Matter that no longer passes its checks is a warning on the screen and has no effect (no Matter accepts future days).

| Setting | pt-BR | en (UI) | es | Type | Default | Rules | LegalDesk 12 |
|---|---|---|---|---|---|---|---|
| `timeExpense.billingIncrementMinutes` | Unidade de tempo (minutos) | Billing increment (minutes) | Unidad de tiempo (minutos) | whole number | 10 | 1 to 60 (`out-of-range`) | `UT_QUANT_MINUTOS` |
| `timeExpense.complementaryTimeClientId` | Cliente de tempo complementar | Complementary time client | Cliente de tiempo complementario | Client | none | Must exist (`client-not-found`) | `CLIENTE_TEMPOCOMP` (a `CAD_CLIENTE` id; SISJURI `CLITSLANCFUT`, a code) |
| `timeExpense.vacationMatterId` | Caso de férias | Vacation matter | Asunto de vacaciones | Matter | none | A Matter of the Complementary Time Client (`vacation-matter-not-of-client`) | `CASO_FERIAS` (a `CAD_CASO` id) |

**Decimal Hours** (ADR-0044): minutes / 60 to two decimals, halves away from zero, from a total of minutes (10 → 0.17, 90 → 1.50); decimal hours to minutes: to the nearest minute, halves away from zero. `Durations` (`TimeExpense.Contracts`) and `duration.ts` run the same cases (`tests/conformance/durations.json`).
- **Activity Types** (Administração › Tipos de atividade), like Categories.

## Acceptance Examples

Synthetic Tenant: Professionals BF (Bruno, linked to `bruno.lawyer`) and CF (Carla, no sign-in), Category ADV, Client "Empresa Fictícia Ltda" with the Matter "Consultoria Fictícia", Activity Type "Pesquisa". Each is in `tests/Host.Api.Tests/TimeEntryApiTestBase.cs`.

1. **Quick add with rounding.** Bruno records 65 minutes yesterday: the entry has 70 minutes, is billed as BF and is Unbilled.
2. **Week totals.** With 70 + 30 (not billable) minutes yesterday and 60 today, the week shows 3 entries, 160 minutes, 130 billable, and days `yesterday: 100`, `today: 60`.
3. **Who for whom.** Bruno recording for Carla gets 403 `not-your-professional`; the Tenant Admin can. Bruno's list shows only his entry, also when asking for Carla's; Carla's entry is 404 for him. A User without a Professional records nothing and sees an empty list.
4. **Refusals:** tomorrow `future-date`; 0 minutes `invalid-duration`; a blank narrative `required`; an inactive Activity Type `activity-type-inactive`; an inactive Professional `professional-inactive`.
5. **24 hours a day.** With 1,400 minutes on a day, 50 more are refused (`day-over-24h`), 40 more are accepted, and re-saving the 1,400-minute entry is accepted.
6. **Blocked Matter.** After blocking time entries, a new entry and deleting an old one are refused (`matter-time-entries-blocked`).
7. **Closed Matter.** Closed ten days ago: an entry the day after the close date is refused (`matter-closed`); one on the close date is accepted.
8. **Edit, duplicate, delete.** Editing with the version read works and a stale version gets 409. Duplicating copies to today. Deleting returns 204. A billed entry is `locked`, and editing or deleting it is refused (`entry-locked`).
9. **Activity Types.** A User without the Tenant Admin role can't create one (403); `audiência` when "Audiência" exists is refused (`duplicate-name`); a stale version gets 409; an inactive type is not in `?active=true`.
10. **Tenant Settings.** A User can't read or change them (403). The Tenant Admin sees the default increment 10; 0 and 61 are refused (`out-of-range`), an unknown Client (`client-not-found`), a Vacation Matter of another Client (`vacation-matter-not-of-client`). With an increment of 6, the firm's internal Client and its Matter "Férias", 7 minutes become 12; an entry next week on "Férias" is accepted and one on "Consultoria Fictícia" is refused (`future-date`). A change based on an older version gets 409; the same values again publish nothing; a null value sets the default back.
11. **Daily Hour Limit.** Category EST with 6 hours (more than 24 is refused, `invalid-daily-limit`); Bruno is EST from this month and ADV before. This month: 300 minutes, then 70 more refused (`over-daily-hour-limit`), 60 more accepted. A migrated day at 420 minutes: fixing the narrative is accepted, 10 more minutes refused. Last month: 600 minutes accepted (ADV has no limit). Four concurrent saves of 120 minutes never pass 360. Bruno as Advogado is refused past the limit; Administrador and Faturista record past it; nobody past 24 hours.
12. **Stored minutes.** A migrated 65-minute entry keeps 65 when its narrative is edited; after the increment changes to 15, an entry of 70 keeps 70 when edited, and a retyped 71 becomes 75.
13. **Settings never change as a side effect.** Publishing a draft without settings and rolling back to a version without them keep the increment; a rollback with `includeSettings` restores the default; the audit lists exactly the two changes. A Vacation Matter moved to another Client is a warning, doesn't block changing the increment, and accepts no future day.

## Pre-load of the Tenant Settings (`TimeExpenseSettingsPreload`, order 210)

Reads `SIS_PREFERENCIA` (`NOME`, `VALOR`; the lowest licence) for `UT_QUANT_MINUTOS`, `CLIENTE_TEMPOCOMP` and `CASO_FERIAS`, which allow no profile or User exception (`EXCECAO_*` = 'N', Dados Oficiais.sql:5923, 5977, 6956), and sets the three settings in one change; a rerun that changes nothing publishes nothing, and **the legacy value wins until the Cutover**: a value set on the settings screen before then is reset by the next Pre-load. Every preference read counts as updated in the Migration Report. Problems it relays (a setting its module refuses) are explained there (`problem:<code>`). A value that can't be mapped leaves the default, as an Intentional Divergence: `billing-increment-not-mapped` (not 1 to 60), `complementary-time-client-not-migrated`, `vacation-matter-not-mapped` (not migrated or not that Client's). In a Readiness Scan only the increment is checked (Clients and Matters aren't written yet). SISJURI v11's UT is always 10 minutes (`TimeSheetF.pas:98`); its `CLITSLANCFUT` reaches LegalDesk 12's preference through the sync. The Category's `LIMITE_HORAS` is mapped by the Professionals step (`docs/specs/professionals.md`).

## Pre-load (`TimeEntriesPreload`, order 300, after Professionals)

**Mapping** (LegalDesk 12; every other column is archived):

| New | LegalDesk 12 | Rule |
|---|---|---|
| activity_type.name, active | CAD_TIPOATIVIDADE.DESCRICAO, ATIVO | `ATIVO = 'N'` is inactive |
| time_entry.professional_id | FAT_TIMESHEET.ID_PROFISSIONAL_TRAB | by legacy key |
| billed_as_professional_id | ID_PROFISSIONAL_REV | by legacy key |
| matter_id | ID_CASO | by legacy key (Legal's `ldesk.cad_caso`) |
| activity_type_id | ID_TIPOATIVIDADE | by legacy key |
| worked_on | DATA | the date in the offset it was stored with (`TO_CHAR(DATA, 'YYYY-MM-DD')`) |
| duration_minutes | HORA_TRABALHADA (minutes) | not re-rounded; a fraction rounds up (Data Issue); ≤ 0 → 0 and > 1,440 → 1,440 (Data Issues) |
| narrative | DESCRICAO | blank → empty (Data Issue; required on the next edit) |
| note | OBSERVACAO | |
| billable | COBRAVEL | `'N'` is not billable |
| billing_status | SITUACAO | P Unbilled, F Billed, W WrittenOff; anything else Billed (locked) with a Data Issue |
| reviewed | REVISAO_FATURAMENTO | `'S'` |
| on_pre_bill | ID_PREFATURA, ID_REVISAO_FIXO | either set |

**Not mapped yet (archived):** reviewed and productive time (`HORA_REVISADA`, `HORA_PRODUTIVA`), the review flow and rejection, flat-fee, e-billing, Dossier event and commitment links, practice group, after-hours, the derived rate and currency, write-off batch, hours balance, sync stamps. SISJURI v11's `RCR.TIME_SHEET` and `RCR.ATIVIDADE` are archived; LegalDesk 12 carries what the sync brought from them.

**Archived tables** (ADR-0030): `FAT_TIMESHEET`, `CAD_TIPOATIVIDADE` (mapped), `FAT_TIMESHEETVINCULADO`, `FAT_TIMESHEET_FLUXO_APROV`, `CAD_MOTIVO_REPROVACAO`, `FAT_TIMESHEET_PENDENCIA`, `FAT_TIMESHEET_PAGADOR`, `FAT_EXCECAO_CORTE_TIMESHEET`, `SIS_TSMONITOR_DESBLOQUEIO`, `SIS_CRONOMETRO`, `FAT_CASO_FAVORITO`, `CAD_IDIOMA_ATIVIDADE`, `CAD_AREA_ATIVIDADE`, `RCR.TIME_SHEET`, `RCR.ATIVIDADE`. Not the cut-off log (`FAT_TIMESHEET_CORTE_LOG`). Pre-bill links (`FAT_PREFATURA_TIMESHEET`), hours balances and per-Matter activity exceptions join with Billing.

**Rows that can't exist here are blocking problems**, not Data Issues on placeholders (ADR-0031 consequences): `matter-not-migrated`, `professional-not-migrated`, `billed-as-professional-not-migrated`, `activity-type-not-migrated`, `missing-date`. Every one of these references is NOT NULL with a foreign key in LegalDesk 12 (DDL:10463-10530), so a missing target is either a Matter or Professional that its own step refused (already blocking the Cutover; fixing it there fixes the entry on the next run) or a damaged copy. A placeholder Matter or Professional would put invented billing data on real hours. In a dry run nothing was written by the earlier steps, so only a reference missing in the legacy database itself counts.

**Data Issues** (entity `time-entry`, ADR-0028): `fractional-minutes`, `zero-duration`, `duration-over-24h`, `narrative-missing`, `narrative-too-long`, `unknown-billing-status`, with the legacy value except for text. A valid edit resolves them. Migrated entries are not checked against the 24-hour day, blocked Matters or closed Matters: those rules apply to new and changed entries, and the legacy history is migrated as it is.

**Reruns.** Until the Cutover the legacy system is authoritative (ADR-0017): a rerun overwrites the values of a migrated entry edited here, and a Data Issue resolved here is raised again (reopened) if the legacy row still has the problem; one fixed in the legacy system is resolved. Entries created here are never touched.

**Volume.** Firms have hundreds of thousands to millions of entries. The step streams the legacy query (`ORDER BY ID_TIMESHEET`) and works in batches of 1,000 rows: it looks up that batch's Matters and existing entries by legacy key (IN lists of 500), saves, synchronises that batch's Data Issues and clears the change tracker, so memory stays flat. Professionals and Activity Types (thousands at most) are read once. A rerun matches by legacy key and writes only rows whose values changed. `IDataIssues.SyncMigrationIssuesAsync` now reads only the given records' issues, so calling it per batch is cheap. Reconciliation totals: rows per billing status, minutes per status and in all, and the legacy minutes read (`legacyMinutes`); `minutes` differs from it exactly by the repaired values.

**Later work, noted:** the Legacy Archive copies `FAT_TIMESHEET` row by row; at this volume it needs bulk loading and comparing in the database (ADR-0030, consequences). Entries deleted in the legacy system after a Pre-load stay here until the Delta handles deletions (ADR-0017).

## Amendment 2026-12-02: Productive Time and deferral (with `docs/specs/prebill-review.md`)

This Spec owns two new fields on the Time Entry. The Pre-bill review and *Revisão por caso* only edit them.

| Field | Column | pt-BR | en (UI) | es | Rules |
|---|---|---|---|---|---|
| productiveMinutes | `productive_minutes` (int, nullable; CHECK 0–1,440) | Tempo produtivo | Productive time | Tiempo productivo | Null follows Worked Time. It is set only by a review action (`time-entries.edit-productive-time`), rounded up to the Billing Increment, and never above Worked Time (`productive-above-worked`; LegalDesk 12 BackOffice `TEMPO_PRODUTIVO_MAIOR_QUE_TRABALHADO`; Domain Expert to confirm, `prebill-review.md` §7 D5). It never changes an amount. Productivity reports read `productive_minutes ?? duration_minutes`. Pre-load: LegalDesk 12 `HORA_PRODUTIVA`, null when equal to `HORA_TRABALHADA` (as `TR` §6 does for Billable Time) |
| deferredUntil | `deferred_until` (date, nullable) | Acumulado até | Held until | Diferido hasta | Set when a Pre-bill review's deferral is released (`prebill-review.md` §3.6). A batch whose period ends before it skips the entry. Cleared when the entry is put on a Pre-bill |

- **List fields** (Time entries list): `productiveMinutes` (range filter, sort, export "Tempo produtivo") and `deferredUntil` (filter, sort, export "Acumulado até"). Both are shown only to Users who see Billable Time (`TR` §8 step 1 visibility rule). Sorting everyone's entries by them scans the period, as for `billableMinutes`.
- **Tenant Setting** `timeExpense.showProductiveTime` (default off; LegalDesk 12 `EXIBIR_TEMPO_PRODUTIVO_PREFAT`): when it is off, Productive Time is not shown on the Timesheet, *Revisão por caso* or the Pre-bill.
- **Worked Time 0:** an entry created by a Pre-bill Defer split (`prebill-review.md` §3.6, ADR-0057 §4) has Worked Time 0 and only Billable Time. It is the one exception to "More than 0" above. It can't be created or edited to 0 through `POST/PUT /api/time-entries`, and any CHECK on `duration_minutes` allows 0.
- **Migrations:** both columns in both providers, added nullable with no backfill.

## Open questions for the Domain Expert

Each was researched first; only what the code doesn't answer is asked.

1. **Recording and seeing time for colleagues.** *Checked:* `TimesheetManagedProfessional.cs` (the actor must be the worker or have Work Group authority, per action: `TimesheetManagingHelper.CanManageProfessional`), MAN-CAD "Grupo de Trabalho" (include / change / delete flags for team members and peers), RN-202. *Built:* Permissions on Profiles (ADR-0036): own Professional with `time-entries.record`, anyone with `time-entries.record-for-others`, seeing anyone's with `time-entries.view-all`. *Question:* keep Work Groups (they also drive review, expenses, agenda and restricted Dossiers), or a simpler "may record for" list per Professional? **Answered:** keep Work Groups, with rights only through the group's purpose (ADR-0043, `docs/specs/work-groups.md`); the Permissions stay for anyone.
2. **Who may set a different billed-as Professional, and when?** *Checked:* the timesheet screen never sends one (`TimesheetViewsController.cs:161`); pre-bill review edits it (BKO 12 §4); valuation uses it (`PD_TimeLD_tabh`). *Decided by the product owner (2026-11-29):* a Permission on Profiles (`time-entries.change-billed-as`, built-in Sócio revisor, Faturista and Administrador), never on one's own time (ADR-0036 §8). *Question left:* once pre-bill review exists, should changing it outside the review stay allowed?
3. ~~Future days for one Client~~ **Decided by the product owner (ADR-0044):** kept, as two Tenant Settings: the Complementary Time Client, whose Matters alone accept future days, and its Vacation Matter. Vacation scheduling comes later.
4. **Cut-off periods** (professionals spec, question 10) are not enforced yet: entries of any past day can be recorded and changed. *Question:* which policy firms use, before entries go live. **Answered:** LegalDesk 12's kinds plus semi-monthly (ADR-0042, `docs/specs/timesheet-policies.md`). The exemption already exists as a Permission (`time-entries.closed-period`, ADR-0036).
5. ~~Category daily cap~~ **Decided by the product owner (ADR-0044):** kept as the Category's Daily Hour Limit, read through the Professional Period of the entry's month. Profiles granting `time-entries.over-daily-cap` (ADR-0036) are exempt.
6. ~~Fractional hours and rounding~~ **Decided by the product owner (ADR-0044):** time is always rounded up to the Billing Increment; one Decimal Hours rule for display and billing.
