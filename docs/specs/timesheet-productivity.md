# Spec: Timesheet productivity (Time & Expense, slice 4)

Timers, copying and replicating entries, Missing Time reminders, Narrative Suggestions and Shortcuts, the week grid and the month calendar, Scheduled Vacations and Shared Entries: the tools that let a Professional record a day's time in less than a minute and never forget a day.

Abbreviations: `LD` = `/mnt/e/Projetos/_trunk/LegalDesk`, `TVC` = `LD/WebAPI/Controllers/OData/TimesheetViewsController.cs`, `TSJS` = `LD/Web/Areas/Timesheet/Scripts`, `DDL` = `LD/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql`, `O4` = `LD/Banco de dados/Oracle/Instalação LegalDesk 04 - Dados Oficiais.sql`, `MAN` = `LD/.ia/manual-advogado/index.html`, `PTM` = `docs/legacy/professionals-time-mapping.md`.

## 1. Status and scope

**Status:** Draft for review (2026-12-01). Follows ADR-0033 (Professional Periods), ADR-0034 (whole minutes, calendar days), ADR-0036 (Permissions), ADR-0037 (e-billing codes copied onto entries), ADR-0042 (Cut-off, Time Approval), ADR-0043 (Work Groups), ADR-0044 (Tenant Settings, Billing Increment), ADR-0047 §4/§10 (job runner, Notifications), ADR-0053 (Worked Time), ADR-0054 (Office calendars). Every entry these tools create goes through `TimeEntryService` and so under **every** rule of `time-entries.md` and `timesheet-policies.md` (24 hours, Daily Hour Limit, Cut-off, blocked and closed Matters, future days, rounding, Work Group rights); no tool has a shortcut past them.

**In:** (1) Timers; (2) copy to a date, replicate over business days, copy last week; (4) Missing Time Reminders; (5) replicate one entry across Matters; (6) Narrative Suggestions and the Activity Type's Default Narrative; (7) the week grid; (8) the month calendar; (9) Narrative Shortcuts (initials and the firm's term list); Scheduled Vacations; (3) Shared Entries. Numbers are the owner's list.

**Out (deferred by the owner):** capture from Outlook / Microsoft 365 and AI draft entries from captured activity. Also out: the HR vacation balance and its legal periods (`CAD_PROFISSIONAL` férias columns, PTM:76), mobile apps, a desktop timer app.

**In plain words.** A lawyer starts a timer when the phone rings, pauses it for another call, and turns it into an entry with one click; the timer keeps running if the laptop closes and shows on the phone's browser too. Recurring work (a weekly meeting, daily court checks) is copied to the right days in one step, skipping weekends and the firm's holidays. Each evening on a business day, whoever has not recorded their expected hours gets a reminder at the time they chose. The narrative field proposes what they wrote last time on that Matter, expands "BF" to "Bruno Fictício" and "pi" to "petição inicial", and Tab accepts. A week grid lets them type hours per Matter and day like a spreadsheet; a month calendar shows each day's percentage of expected hours coloured by approval. Vacation is booked once and fills the Vacation Matter. When three lawyers attend a meeting, one records it and the others accept a copy.

**Where we go beyond the competitors** (Clio, Smokeball, Intapp Time, Toggl, Harvest, Clockify; public product documentation, 2026):
| Area | Them | Us |
|---|---|---|
| Timers | Clio/Toggl: several timers, one running; Harvest: one; idle detection only in Toggl/Clockify desktop apps | Several per User, one running, **server-side** (any tab or device), idle detection in the browser with keep / discard / split, the rounded time shown live, and the save goes through the same Cut-off and daily rules so no surprise at save |
| Copy | Harvest/Clockify: copy last week; Clio: duplicate one | Copy to a date, to a range of **business days of the Professional's Office calendar** (holidays and partial days known), copy last week, and one entry across several Matters with each Matter's own e-billing codes, partial success and a retry list |
| Reminders | Clio/Harvest: a fixed e-mail; Intapp: firm rule | Against the **Hours Target** of each day (Professional Period hours, Office holidays, half days), only on business days, at the time each User chooses, in the app and by e-mail, one click to the missing day |
| Narratives | Intapp: dictionaries; Clio: templates | Own earlier narratives on the Matter + the Activity Type's default, inline ghost text with Tab, initials to names, the firm's term list, all in three languages' UI |
| Views | Harvest/Clockify: week grid; Clio: calendar | Week grid with Favourite Matters as rows, keyboard-first; month calendar with % of Hours Target and approval colours |
| Shared time | Intapp only (meetings) | Shared Entries with accept/edit/reject, kept in sync while pending |

## 2. Terms (glossary proposals)

Added to `GLOSSARY.md` § Time in this Spec's PR (definitions there):

| Term | pt-BR | en (UI) | es |
|---|---|---|---|
| Timer | Cronômetro | Timer | Cronómetro |
| Idle Time | Tempo ocioso | Idle time | Tiempo inactivo |
| Missing Time Reminder | Lembrete de horas | Missing time reminder | Recordatorio de horas |
| Narrative Suggestion | Sugestão de descrição | Suggestion | Sugerencia de descripción |
| Default Narrative | Descrição padrão | Default narrative | Descripción predeterminada |
| Narrative Shortcut | Termo de substituição | Text shortcut | Atajo de texto |
| Scheduled Vacation | Férias agendadas | Scheduled vacation | Vacaciones programadas |
| Shared Entry | Lançamento vinculado | Shared entry | Registro compartido |

Screens, not terms: Grade semanal / Week grid / Cuadrícula semanal; Calendário mensal / Month calendar / Calendario mensual.

Words, not new terms: *Copiar para data* / Copy to date / Copiar a fecha; *Replicar em dias úteis* / Repeat on business days / Repetir en días hábiles; *Copiar semana anterior* / Copy last week / Copiar semana anterior; *Replicar em casos* / Copy to matters / Copiar a asuntos (terminology.md "Copy / replicate entry": en Duplicate).

## 3. Behaviour

Common rules for every tool that creates or changes entries:
- **Who:** the same as a single entry: own Professional with `time-entries.record`, others through a Work Group (time entries purpose, `edit-team`) or `time-entries.record-for-others` (`time-entries.md` "Who may record for whom"). Every created entry's `created_by` is the User.
- **Rules:** each entry is saved by `TimeEntryService` with every rule; a refused day or Matter is reported with its problem codes, never silently skipped.
- **Batches** (copy to days, copy last week, copy to Matters, vacation): each entry is checked and saved **on its own**, in one request; the answer lists per item `{ sourceId, workedOn, ok, entryId?, problems[] }` and the number `created`. Partial success is the norm (LegalDesk 12 also saves each day on its own); the screen shows what was created and a **retry list** of the refused ones, editable and resubmittable. At most **62 entries per request** (`too-many`, 422) and **50 Matters** per copy to Matters, both in one place (`TimeEntryBatches.MaxItems`, `MaxMatters`) for the product owner to change.
- **Rounding:** minutes from a Timer or typed in a cell round up to the Billing Increment on save (`Durations.RoundUp`), never earlier; the UI shows the rounded value before saving.

### 3.1 Timers (owner's item 1)

**Model** `timer` (TimeExpense):
| Field | pt-BR | en | es | Rules |
|---|---|---|---|---|
| owner | — | — | — | the User's sign-in; only they see and drive it |
| professional | Profissional | Timekeeper | Profesional | the User's own, or one they may record for; checked again at save |
| matter, activityType, narrative, note | Caso, Tipo de atividade, Descrição, Observação | | | optional while running; narrative ≤ 4,000, note ≤ 2,000 |
| workedOn | Data | Date | Fecha | the day the Timer started in the Tenant's time zone; editable |
| title | Título | Label | Título | optional ≤ 100, shown when no Matter yet |
| elapsedSeconds | — | — | — | seconds counted before the current run |
| runningSince | — | — | — | server time the current run started; null when paused |
| version | | | | optimistic concurrency (`IVersioned`) |

- **LegalDesk 12** (`LD/Web/Scripts/modules/timer.main.js`, `timer.model.js`, `LD/Web/Hubs/NotificationHub.cs`): many timers per Professional, starting one pauses the others (`stopRemaining`, timer.main.js:109-113, 132, 158), no limit; state in `SIS_CRONOMETRO` through a SignalR hub in a serializable transaction, other sessions told to reload (NotificationHub.cs:442-546); elapsed in ms, `TempoInicial` + `TempoTranscorrido` (DDL:10920-10959), counting on while the browser is closed (timer.model.js:181-187); a draft entry with today's date (timer.main.js:437-439); saved through the edit form, time rounded up to the UT (`Web/Scripts/global.ld.js:791-803`); the timer deleted when its entry is inserted (`LD/Rule/Faturamento/TimesheetCronometro.cs:28`, RN-193, MAN:433-437). **No idle handling, no maximum, no midnight stop** (none in timer.*.js or the hub). Only Users with a Professional get timers (timer.main.js:231).
- **Several per User, one running.** Starting or resuming one pauses the running one in the same transaction. Enforced by a nullable `running_owner` column (the owner while running, null otherwise) with a **unique index** (NULLs never collide on PostgreSQL or Oracle, like `professional.login`), so two tabs racing can't both run one. At most **20 Timers per User** (`too-many-timers`).
- **Elapsed** = `elapsedSeconds + (now − runningSince)`, from the **server clock** (`TimeProvider`); the browser only displays it, corrected by the server's `now` in each response. Survives closing tabs, other devices and restarts.
- **Actions** (`/api/timers`): `GET` (mine, with `now`), `POST` (create, optionally started), `PUT /{id}` (fields, version), `POST /{id}/start`, `/pause`, `/discard-idle { idleFrom }` (removes the seconds since `idleFrom` and pauses; `idleFrom` must be within the current run), `/split-idle { idleFrom }` (moves those seconds into a new paused Timer), `/adjust { seconds }` (set elapsed, 0 to 86,400), `DELETE /{id}?version=`, `POST /{id}/save` (pauses, creates the Time Entry, deletes the Timer in the same transaction: LegalDesk 12 RN-193, PTM:206).
- **Save as entry**: prefilled form with the Timer's fields; time = elapsed including the running part, in whole minutes rounded **up** (a started minute counts), then up to the Billing Increment; zero seconds is `invalid-duration`. The Timer's day is the entry's day: a Timer that ran across midnight saves on its **start day** unless changed, with a note in the form ("O cronômetro passou da meia-noite: o lançamento fica no dia em que começou"), as LegalDesk 12 dates the timer's draft entry when it is created and never moves it (`timer.main.js:437-439`); more than 1,440 minutes is refused (`invalid-duration`) and the form says to split it.
- **Long runs:** a Timer running more than 10 hours shows a warning (one constant in the web, `TIMER_WARN_AFTER_HOURS`); nothing stops it on the server (a job that stops timers would surprise users across time zones). Elapsed is capped at 86,400 s for saving.
- **Idle detection** (browser): with the preference "Perguntar sobre tempo ocioso" on (default on, threshold 10 minutes, 5–120), the app tracks the last keyboard, mouse or touch activity across its tabs (`BroadcastChannel`; no Idle Detection API permission prompt). When a Timer is running and the User returns after the threshold, a dialog asks: **Manter** (keep), **Descartar o tempo ocioso** (discard-idle), **Mover para um novo cronômetro** (split-idle). Without an answer the Timer keeps running. Another device's activity does not count (documented in the guide).
- **Header widget** (shell, all pages): the running Timer's Matter or label and elapsed time, play/pause, "Salvar" and a menu of the other Timers; nothing when the User has no Professional. **Keyboard:** `Alt+Shift+T` start/pause the last Timer (creates one when none), `Alt+Shift+S` open "save as entry"; listed in the help panel. The widget is a tiny eager component (≤ 3 kB gzip) whose menu and dialogs are lazy.
- **Refusals:** `timer-not-found` (404 also for another User's), `too-many-timers`, `idle-out-of-range`, 409 stale version.
- **Audit:** none for Timers (drafts); the entry saved from it is audited as any entry, with `source: "timer"`.

### 3.2 Copy to a date, repeat on business days, copy last week (item 2)

- **Copy to date** (`POST /api/time-entries/{id}/duplicate`, existing, `{ workedOn }`): already built; the menu offers a date picker instead of "today" only.
- **Repeat on business days** (`POST /api/time-entries/{id}/repeat { from, to, weekdays?, includeNonBusinessDays? }`): copies of the entry for every day in `from..to` (at most 62 days) that is a **Business Day** of the Professional's Office calendar for that month (`IBusinessDays`, ADR-0054); a partial holiday counts as a business day. `weekdays` narrows (e.g. every Monday). `includeNonBusinessDays` (default false) adds weekends and holidays (a weekend court duty). The source day itself is skipped. Same fields as a duplicate. Answer per day. LegalDesk 12 `ReplicarTsData` (TVC:685-839): "dias úteis" or "todos os dias" (`dias` U/T, :730-745), business days Monday to Friday minus the holidays of the Professional's Office (`LD/Rule/Helpers/DiaUtilHelper.cs:21`, TVC:715-728), one transaction per day with errors listed and the loop continuing (:794-839), future days refused one by one (MAN:786); no range limit on the server (we cap at 62 days). Its copies don't get `COPIADO='S'` (the flag is set on the source, TVC:784, a bug not carried over).
- **Copied entries are marked** `copiedFrom` (the source entry's id, LegalDesk 12 `COPIADO`, TVC:597): a list field (filter "Copiado", export), not sortable. A copy's Billable Time, billed-as and every review state start fresh, as LegalDesk 12 resets reviewed and productive time to the worked time and the reviewer to the worker (TVC:593-603).
- **Copy last week** (`POST /api/time-entries/copy-week { professionalId, fromWeek, toWeek }`): copies each entry of the Professional's source week (Monday–Sunday) to the same weekday of the target week; Copying only last week's **rows** (Matter, Activity Type, Narrative, no time; Harvest's "copy rows") belongs to the Week Grid (§3.6, step 8) and creates nothing on the server. Entries of days that are not business days in the target week are offered in the retry list. At most 62 entries (`too-many`).
- **Move** (LegalDesk 12 `Move`, TVC:637) is an edit of the day; not a new tool.

### 3.3 Missing Time Reminders (item 4)

- **Periodic job** `time-entries.missing-time-reminder` (`IPeriodicJob`, every 15 minutes per Tenant). For each Professional with a sign-in, active, whose reminder is on: if **now**, in the Tenant's time zone, has passed their reminder time today, today is a **Business Day** of their Office calendar, and no reminder was sent to them today, it computes **Missing Time** over the Missing Time window (from the first open day, `IOpenPeriods`, to yesterday, plus today when the reminder time is at or after 17:00 and the preference "incluir o dia de hoje" is on) with `HoursTarget.ExpectedDays` (Professional Periods, Office holidays, partial days) and the recorded Worked Time per day. If any day lacks time, it notifies the User: kind `time-entries.missing-time`, values `{ days, missing (h:mm), firstDay }`, link `/time-entries?from=<firstDay>&view=month`, in the app and by e-mail (e-mail on by default; each User turns either off in Preferências › Notificações).
- **Quiet days:** nothing on weekends and holidays of the Professional's calendar, before their first Professional Period, after they left, or on a Scheduled Vacation day.
- **Idempotent:** a row `missing_time_notice (day, kind, login)` (PK) written in the same transaction as the notification, so several workers or reruns send at most one per User per day.
- **User preferences** (`/api/me/preferences`): `time-entries.reminder` (default on), `time-entries.reminder-time` (`HH:mm`, default 17:30, 06:00–23:00), `time-entries.reminder-today` (default off). Changed in Preferências › Notificações, beside the kind's switches.
- **Tenant Setting** `timeExpense.missingTimeReminders` (on by default; off stops the job for the Tenant) and `timeExpense.missingTimeToleranceMinutes` (0–120, default 0: a day missing at most this many minutes doesn't count; the TS Monitor's day tolerance has no equivalent: the window is the Cut-off's open period).
- **Leader digest** (decided by the owner, 2026-12-01): a Professional who leads a Work Group with the time-entries purpose gets a digest of the Missing Time of the Members **they may see** on those days (`IWorkGroupDirectory`, both memberships covering the day, as Time Approval; never other groups' Members, never Leaders unless the group lets Leaders see each other). Kind `time-entries.team-missing-time`, in the app and by e-mail (e-mail on by default), values `{ members, days, missing }`, link `/time-entries?professionalId=team&view=month`; the e-mail lists each Member's initials, days and missing h:mm (initials only: no record data beyond what the kind's text says, ADR-0048 §7). **Frequency** per Leader (preference `time-entries.team-digest`): `daily` (default; on business days, at the Leader's reminder time), `weekly` (Mondays, for the week before) or `off` (opt-out); Members with nothing missing are left out and an empty digest is not sent. Idempotent like the reminder (one table for both, `missing_time_notice (day, kind, login)`). Built in the Missing Time Reminders PR (step 4).
- **LegalDesk 12's TS Monitor** is not a reminder but a **block**: an external client asks `MonitorController.TSValido` (`LD/WebAPI/Controllers/MonitorController.cs:65-257`) whether to lock the User out, checking business days of the Office calendar from the last cut-off to yesterday against `HorasDia × 60` (:174-241), blocking when the days since the first missing day exceed `MONITOR_TOLERANCIA` (default 0, `LD/Rule/Helpers/PeriodoCorteHelper.cs:33`), with per-User unlock dates (`SIS_TSMONITOR_DESBLOQUEIO`, DDL:3353-3363). No LegalDesk 12 job e-mails anyone (`LDWorker/trunk/AppSettings.config:40-80` lists none). Here the block is the Cut-off's rolling close with "Block while days are incomplete" (ADR-0042), and the reminder is new. `MONITOR_TOLERANCIA` and the unlock table are archived, not mapped.

### 3.4 Copy one entry to several Matters (item 5)

`POST /api/time-entries/{id}/copy-to-matters { items: [{ matterId, minutes?, narrative?, ebilling? }] }` (at most 50 Matters): a copy of the entry on each Matter, same day, Activity Type and narrative unless overridden, each with **that Matter's e-billing codes** (the form loads `/api/time-entries/ebilling-context?matterId=` per Matter and asks for codes only where the Matter's E-billing Profile requires them, ADR-0037). LegalDesk 12 `ReplicarTs` (TVC:395-534): one transaction per Matter, failures listed and the rest saved (:425-534); codes cleared when the target Client doesn't use e-billing (:433-455), the codes sent per Matter applied only when all four are given (:478-489); the screen asks for codes when the Client differs or the source has none, otherwise uses the Client's defaults (`TSJS/replicar-ts.js:233-286`), the same Matter can't be added twice (:183-188), successful rows leave the list and failures stay (:337-387); no limit (we cap at 50). Its option to copy the Shared Entries too (`copiarVinculados`, TVC:607-625) is kept: "Copiar também os vínculos" offers the copies to the same colleagues. Minutes may be split ("dividir o tempo igualmente": total / n rounded **up** to the Billing Increment for each, so the total may grow by at most n−1 increments; the screen shows the resulting total before saving; empty rows don't count, and a retry of refused rows keeps each row's share of the original split). Answer per Matter; the retry list keeps refused rows with their fields.

### 3.5 Narrative Suggestions and Default Narrative (item 6)

- **Default Narrative** on the Activity Type: new field `defaultNarrative` (Descrição padrão / Default narrative / Descripción predeterminada, ≤ 4,000, optional), edited on Administração › Tipos de atividade. Long text: not a list filter or sort field, but in the CSV export. When the User picks an Activity Type and the narrative is empty (or still the previous type's default), it fills it.
- **Suggestions** (`GET /api/time-entries/narrative-suggestions?professionalId=&matterId=&activityTypeId=`): up to 10 distinct narratives the Professional wrote on that Matter in the last 180 days, most recent first, then the Activity Type's default; only for a Professional the User may record for. The browser filters them by the typed prefix (case and accent insensitive) and shows the best as **ghost text**; **Tab** accepts, **Esc** dismisses, `Alt+↓` lists all. Never other Professionals' narratives (they may be confidential between teams). **Differs from LegalDesk 12** on purpose (owner's brief): `SuggestDescriptionTimesheet` (TVC:107-137) takes the Matter's entries of **anyone** from the 1st of the month to yesterday, oldest first, no limit or dedup (its Professional parameter is unused, :113-127); the browser shows a ghost text per word and Tab replaces the whole narrative (`TSJS/edit.js:659-692`). We keep the ghost text and Tab, complete the whole narrative from the typed prefix, and bound the read.
- **Default Narrative in LegalDesk 12:** `CAD_TIPOATIVIDADE.DESCRICAO_PADRAO` VARCHAR2(2000) (DDL:4038) with per-language overrides in `CAD_IDIOMA_ATIVIDADE` (DDL:4205-4222), filling an empty narrative in the Matter's report language (`TSJS/diario.dinamica.js:1976-1989`). Here: the base text now; the per-language texts are archived until Matters carry a report language (then a `defaultNarratives` map by language).

### 3.6 Week Grid (item 7)

A Timesheet view (`/time-entries?view=week-grid`): rows = Matters (the Professional's **Favourite Matters** first, then Matters with time that week, then rows added with "+ Caso"), columns Monday–Sunday with the day's total and the Hours Target; cells show the sum of Worked Time on that Matter and day.
- **Keyboard first:** arrows move; typing a time in an empty cell opens an inline row form under the grid with Activity Type (the last used on that Matter, else the Professional's last) and Narrative (Suggestions apply), Enter saves; in a cell with one entry, typing changes its time (an edit with the version read); in a cell with several entries, Enter lists them. `Ctrl+D` copies the cell to the right (next day).
- **LegalDesk 12** (`TSJS/semanal.js`): rows by Client → Matter with day and week totals (:223-300), up to 2,000 Favourite Matters merged in as empty rows (:320-360, 715-732), a click on a cell opens the entry form prefilled with that day and Matter (:683-713), day headers marked rejected when any entry is Rejected and approved when all are (:196-221); **no keyboard handling and no expected hours**. We add both.
- **Data:** `GET /api/time-entries?professionalId=&from=&to=` (existing, one week, ≤ 200 rows) and the favourites (`matter-lookup`); no new endpoint.
- Disabled cells say why (closed period, future day, blocked or closed Matter) from `/cutoff/status` and the Matter state.

### 3.7 Month Calendar (item 8)

`/time-entries?view=month`: a calendar of the month; each day shows recorded time, the **% of the Hours Target** (none on non-working days; a holiday is labelled) and a colour by approval: all Approved (success), any Rejected (destructive), otherwise Pending (neutral); a ring marks days with Missing Time. Clicking a day opens the Timesheet on that day. LegalDesk 12 splits this over two screens: the month calendar with approval colours (`TSJS/mensal.js:52-82, 145-148`) and "Pendências mensal" with a pie per day against `HorasDia` — under 26%, under 76%, up to 100%, over 100% (`TSJS/pendencias.js:442-503, 700-731`; holidays with hours use them, :486-500). We show both on one calendar: the % bar uses the same four bands (destructive, warning, success, info tokens), the approval state is a separate icon so colour is never the only signal (WCAG 1.4.1). `GET /api/time-entries/month?professionalId=&month=YYYY-MM` returns per day `{ day, minutes, expectedMinutes, pending, approved, rejected, holiday? }`, computed with `HoursTarget` like the Widgets (one grouped query).

### 3.8 Narrative Shortcuts (item 9)

- **LegalDesk 12** (`TSJS/edit.js:711-828`; MAN:589): F8 replaces the Professional initials before the cursor (or the selection) with the Person's full name, F9 a term of `CAD_TERMOS_SUBSTITUICAO` (`TERMO` VARCHAR2(50), `SUBSTITUICAO` VARCHAR2(4000), `ATIVO`, `UNIQUE (TERMO, ATIVO)`, DDL:4868-4911) with its replacement; the token is upper-cased before the lookup (:739-741); keys are preferences `TS_ATALHO_SIGLA_PROFISSIONAL` F8 and `TS_ATALHO_TERMO_SUBSTITUICAO` F9, the whole feature `TS_HABILITA_ATALHOS_SUBSTITUICAO` S (O4:100529-100535); not found shows a 3-second message (:820-828).
- **Tenant list** `narrative_shortcut`: abbreviation (≤ 50, no spaces; unique among active ones ignoring case and accents, `duplicate-abbreviation`), expansion (≤ 4,000), active; Administração › Termos de substituição (`configuration.manage`), list with filter, sort and CSV export. Any User reads the active ones (`GET /api/narrative-shortcuts?active=true`, ≤ 2,000, cached by the browser for the session with an ETag).
- **Expansion in the Narrative field:** when the word before the cursor matches an abbreviation or a Professional's **initials** (active Professionals, from the picker's directory), the ghost text shows the expansion and **Tab** replaces the word (one model with Suggestions); **F9** (terms) and **F8** (initials) also replace it, as LegalDesk 12 users know; a User may switch the automatic hint off (preference `time-entries.shortcut-hint`) and keep only the keys. The Tenant Setting `timeExpense.narrativeShortcuts` (default on) switches the feature off for the firm (`TS_HABILITA_ATALHOS_SUBSTITUICAO`, mapped by the settings Pre-load). Case: an all-caps abbreviation keeps the expansion as stored; matching ignores case. Undo with `Ctrl+Z` restores the word.

### 3.9 Scheduled Vacations

- **Model** `scheduled_vacation`: professional, from, to (≤ 62 days), hours per day (default the Professional Period's daily hours of each day; or a fixed value 0.5–24), note, status (Scheduled, Canceled), created by, version.
- **Who:** the Professional's User for themselves, Leaders of a Work Group with the **vacation** purpose and `time-entries.edit-team`, or `time-entries.record-for-others`.
- **Effect:** for each Business Day of the Professional's calendar in the range (partial holiday: the hours that remain), a Time Entry on the **Vacation Matter** (Tenant Setting, required: `vacation-matter-not-set`) with the Activity Type of the new Tenant Setting `timeExpense.vacationActivityTypeId` (required: `vacation-activity-type-not-set`), narrative "Férias" in the firm's language (editable default), not billable. Future days are allowed because the Vacation Matter belongs to the Complementary Time Client (ADR-0044). Each entry links back (`scheduled_vacation_id`). Days already holding other time are still filled (the 24-hour and Daily Hour Limit rules decide); refused days are reported.
- **Change or cancel:** shortening or canceling deletes the linked entries of the removed days that are still changeable (not Approved, not locked, open period); others are reported and stay.
- **LegalDesk 12** (`LDWorker/trunk/CadastroBasico/LancamentoTimesheetFerias.cs`, cron 00:00/08:00/16:00 weekdays, `AppSettings.config:70`): from a vacation request (`CAD_AGENDAMENTO_FERIAS`) approved by manager and HR, the requester fills an entry **template** (Matter of the Complementary Time Client, time, Activity Type, narrative; `Web/Areas/CadastroBasico/Scripts/AgendamentoDeFerias/index.js:508-717`); the job inserts one entry per day (:161-179), skipping weekends and holidays **only when the Professional's hours per day are 8** and ignoring the Office (:213-255), skipping days that already have time on that Client (:181-212), in one transaction with errors only logged (:78-89), and never undoing anything when the vacation changes. It also reuses the last request's dates for every request (:134-159, a bug). We keep the template idea (Matter defaults to the Vacation Matter, any Matter of the Complementary Time Client allowed; Activity Type, time per day and narrative editable), fix the calendar (Office Business Days, partial days) and add change and cancel. `HORAS_DISPONIVEL` (O4:6964) only feeds managerial availability reports (`Instalação LegalDesk 02 - Objetos.sql:30359-30374`): not used here. Approval of the request is the HR slice's (open question 3).
- **Skipped days:** a day that already has time on the Complementary Time Client is skipped (reported `already-recorded`), as LegalDesk 12.
- **How vacation days count elsewhere (researched 2026-12-01; LegalDesk 12 does the same):** a vacation entry is time like any other. The Hours Target is not lowered on vacation days; the entries cover it (LegalDesk 12 `pendencias.js:438-469, 641-644` and `MonitorController.cs:183-241` read every entry with no Matter filter and know no vacation). So the Missing Time Reminders and the Month Calendar need nothing of their own. The entries are **Pending** Time Approval like any other (`Timesheet.cs:243-245`, FLUXO_APROVACAO 'P'; the worker job only suppresses the "managed Professional" rule, `LancamentoTimesheetFerias.cs:170-176`). Future days pass because the Vacation Matter belongs to the Complementary Time Client (`TimesheetFuturo.cs:55-73`); the Cut-off only closes past days.
- **Billable:** the default, as LegalDesk 12's template entry (Cobravel 'S'); the internal Client is never billed.
- **Absences** (`CAD_PROFISSIONAL_AUSENCIA`, FA/FE/L, synced from SISJURI v11 `RCR.AUSENCIA`; "BackOffice LegalDesk 01 - Estrutura Dados.sql":1678-1728) reduce nothing in LegalDesk 12 outside management reports (`GERENC_PROFISSIONAL_AUSENCIA`); they belong to the HR slice and stay archived.
- **LegalDesk 12's request flow** (`CAD_AGENDAMENTO_FERIAS`: SITUACAO EA/F/R/CA, manager then HR approval, `AgendamentoDeFeriasViewsController.cs:489-709`, `AtualizaSolicitacaoSituacao.cs:51-67`) is not rebuilt (owner: booking without approval until the HR slice); a canceled LegalDesk 12 request never removed its entries, which we do.
- The Missing Time Reminder and the Month Calendar treat vacation days as recorded.

### 3.10 Shared Entries (item 3)

LegalDesk 12 (`FAT_TIMESHEETVINCULADO`, DDL:10715-10762; `LD/Rule/Faturamento/TsVinculadosNotificacao.cs`, `TSVinculadosSync.cs`; `LD/WebAPI/Controllers/OData/TimesheetVinculadoViewsController.cs`; RN-209, MAN:545-549) is followed, with the gaps noted.
- **Offer:** on a new or edited entry the worker adds colleagues ("Vincular profissionais"): active Professionals (TVC:306-329; `TSJS/vinculados-modal.js:23-30`), not themselves, at most 20, each once per entry (LegalDesk 12 has no unique constraint; we add one). A colleague without a sign-in is refused (`professional-has-no-user`, MAN "O profissional {sigla} ainda não é usuário do sistema", PTM:42); LegalDesk 12 silently sends no notice (TsVinculadosNotificacao.cs:78). Removing a colleague from the entry withdraws a pending offer; an accepted one stays (TVC:347-376). Options per offer: keep time in sync, keep narrative in sync (`SINCRONIZA_TEMPO`, `SINCRONIZA_DESCRICAO`, default on). The Tenant Setting `timeExpense.shareWithTechnicalOnly` (default off) limits the picker as `FILTRAR_PROFISSIONAL_TECNICO_AO_VINCULAR` does, once the Professional has that flag.
- **Model** `shared_entry`: source entry, colleague Professional, status (Pending, Accepted, Rejected, Withdrawn), sync flags, the colleague's entry once accepted (`ID_TIMESHEET_NOVO`), who and when for each step, rejection note, version.
- **No entry exists for the colleague until they accept** (as LegalDesk 12: `ID_TIMESHEET_NOVO` is null while pending), so a pending offer never counts as their time or bills anything; it shows the source entry's **current** data.
- **Notification** to the colleague's User: kind `time-entries.shared`, in-app (e-mail off by default), link `/time-entries/shared` (LegalDesk 12 "shared-ts", TsVinculadosNotificacao.cs:72-106; withdrawn when the offer leaves Pending, :109-128).
- **Inbox** (Tempo › Lançamentos vinculados; list with status tabs and counts, keyset): each offer shows the source's Matter, day, time, narrative and who offered.
  - **Aceitar** creates the colleague's entry: same Matter, Activity Type, day, time, narrative and note; worker and billed-as the colleague; billable default; review states fresh (`AcceptSharedTS`, TimesheetVinculadoViewsController.cs:46-106), under every rule; e-billing codes asked only when the Matter requires them. Bulk accept up to 50, answered per offer.
  - **Editar e aceitar** opens the form prefilled; saving accepts and turns both sync flags off (TVC:173-220).
  - **Recusar** with an optional note keeps the offer as Rejected (LegalDesk 12 deletes the row, :109-130; we keep it so the offerer sees the answer).
- **Sync after acceptance** (TSVinculadosSync.cs:118-181): while the colleague's entry is unchanged and still **Pending** Time Approval, an edit of the source's time and/or narrative (per flag) is copied to it, through every rule (a refused sync leaves the colleague's entry as it was and tells the offerer); once the colleague edits it, or it is approved or rejected, its flags turn off for good. A sync never loops back.
- **Deletion:** deleting the source withdraws pending offers; accepted entries stay (TSVinculadosSync.cs:99-113). Deleting the colleague's entry marks the offer Withdrawn. Moving the source to another day: pending offers follow; accepted links stop syncing (LegalDesk 12 deletes accepted links on Move, TVC:660-682).
- **Who sees:** the offerer sees each offer's status on the source entry; the colleague sees their offers; whoever may record for the colleague may answer for them.

### 3.11 Permissions

No new Permission: every action is recording time and uses the existing ones. Narrative Shortcuts' admin uses `configuration.manage`.

### 3.12 API summary

`/api/timers` (§3.1); `POST /api/time-entries/{id}/repeat`, `POST /api/time-entries/copy-week`, `POST /api/time-entries/{id}/copy-to-matters`, `GET /api/time-entries/narrative-suggestions`, `GET /api/time-entries/month`; `GET/POST /api/narrative-shortcuts`, `GET/PUT /api/narrative-shortcuts/{id}`; `GET/POST /api/scheduled-vacations`, `GET/PUT /api/scheduled-vacations/{id}`, `POST /api/scheduled-vacations/{id}/cancel`; `GET /api/shared-entries?status=&after=`, `POST /api/shared-entries/{id}/accept|reject`, `POST /api/shared-entries/accept` (bulk). Problems: 422 `{ path, code, message }`; 403 for permissions.

### 3.13 Screens and guides

All in `web/src/features/time-entries` (Timer widget in `web/src/features/timers`, mounted by the shell), with messages in pt-BR, en, es, Guided Tours for each new page or view and Feature Guide sections: timers and idle time, copying (why a holiday is skipped), reminders (why no reminder on a holiday, how to change the time), suggestions and shortcuts, the grid and calendar (what the colours mean), vacations, shared entries (why the colleague's time doesn't count until accepted).

## 4. Volumes and performance

**Expected volumes per Tenant** (assumption from `timesheet-policies.md`: up to 2,000 Professionals, about 1,000 entries a year each; LegalDesk 12 counts of `SIS_CRONOMETRO`, `FAT_TIMESHEETVINCULADO`, `CAD_TERMOS_SUBSTITUICAO` confirmed by the Readiness Scan):

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| timer | 200 | 10,000 (≤ 20 per User) | 40,000 |
| missing_time_notice (reminders and digests, kept 90 days) | 5,500 | 140,000 | 210,000 |
| narrative_shortcut | 100 | 2,000 | 2,000 (capped) |
| scheduled_vacation | 300 a year | 4,000 a year | 20,000 |
| shared_entry (unique `(source_entry_id, colleague_professional_id)`) | 10,000 | 200,000 (≈ 5% of entries have 2 colleagues) | 2,000,000 |
| time_entry (unchanged; vacation and copies add rows already counted) | 300,000 | 5,000,000 | 20,000,000 |

**Queries and indexes:**
- *Timers:* `owner = :login` (new index `timer (owner)`), ≤ 20 rows; start: unique index `timer (running_owner)`; save: PK.
- *Repeat / copy week / copy to Matters / vacation:* ≤ 62 saves per request, each through `TimeEntryService` (the Professional row lock per save, the day's sum on `(professional_id, worked_on)`); the calendar from the 30-second cache (`IBusinessDays`); Matter states for ≤ 50 Matters in one `IN` query; e-billing contexts once per distinct Matter. **Measured** (PostgreSQL): a 62-day repeat runs 325 commands, about 5 per copy (the Professional's lock, the day's sum, the e-billing check, the insert, the transaction) plus the batch's reference data read once; budget `POST /api/time-entries/{id}/repeat (62 days)` 330 (Oracle 400, until measured there). Copy to Matters primes the batch memo with the one `IN` read of its Matters, so each copy reads none; budget `POST /api/time-entries/{id}/copy-to-matters (10 matters)` 80: **measured** 78 commands with an Idempotency-Key (2 for the keys, then about 7.6 per copy: the lock, the day's sum, the e-billing check, the entry and its key, the transaction); Oracle 100 until measured there (the key's insert is a command of its own).
- *Idempotency:* repeat, copy week and copy to Matters take an optional `Idempotency-Key` header (at most 100 characters; the dialogs send one per dialog, and copy last week one per week and Professional until it is answered). Each saved copy stores `copy_request_key` (SHA-256 of User, key and the copy's day or Matter, 64 characters; the entry's id; created at) in the entry's own transaction, so a retry after a timeout or a crash answers the copies already saved and tries only the others. Two commands per keyed request (purge of keys older than a day on the `created_at` index; one lookup of at most 62 keys) and one insert per copy. Rows: the copies of one day, at most a few thousand per Tenant; memory per request ≤ 62 short strings.
- *Reminder job:* per Tenant every 15 min: the Professionals with a sign-in (≤ 2,000, one query, `professional (login)` unique index), their preferences (one query, `user_preference (name, login)`), today's sent rows (PK range `missing_time_reminder (day, login)`); only for the Users due now (most runs: none), the recorded minutes per day `SUM(worked_minutes) GROUP BY professional_id, worked_on WHERE professional_id IN (≤ 500) AND worked_on BETWEEN :windowStart AND :today` on `(professional_id, worked_on)`: ≤ 500 × 31 days × ~5 entries ≈ 80,000 index entries, under 300 ms; batches of 500 Professionals.
- *Leader digest:* the Leaders due now (from `work_group_member` by role Leader, one query, ≤ 2,000), their Members on the window's days through the directory's in-memory branches (as the review list), then the same grouped day sums for those Members (IN lists of 500); a Leader's digest reuses the sums already read for the Members' own reminders in the same run.
- *Narrative Suggestions:* `professional_id = :p AND worked_on >= today − 180 AND matter_id = :m` on `(professional_id, worked_on)` (≈ 500 rows of one Professional), projecting `narrative, worked_on, created_at`, distinct in memory, top 10. A new index `(professional_id, matter_id, worked_on)` is **not** added: the existing range is small (measured in the performance suite; added if p95 > 50 ms).
- *Week Grid:* the existing list for one week (≤ 200 rows) and favourites (≤ 100).
- *Month Calendar:* `GROUP BY worked_on, approval_status` for one Professional and month on `(professional_id, worked_on)` (≤ 93 groups from ≤ 300 rows) plus `HoursTarget` in memory.
- *Narrative Shortcuts:* whole active list ≤ 2,000 rows (unique index `(abbreviation_key)`), admin list paged 50 by keyset on `(abbreviation_key, id)`.
- *Shared Entries:* inbox `colleague_professional_id = :p AND status = :s ORDER BY created_at DESC, id DESC` (new index `shared_entry (colleague_professional_id, status, created_at, id)`, keyset 50); by source `shared_entry (source_entry_id)` (new) for sync and the offerer's view (≤ 20 rows); counts per status on the same index.
- *Scheduled Vacations:* `(professional_id, from)` (new), ≤ 100 per Professional; linked entries by a new `time_entry (scheduled_vacation_id)` index (nullable; only vacation entries non-null).

**Pagination:** Shared Entries inbox and the shortcuts admin list keyset (50, ≤ 200); everything else is bounded (≤ 20 timers, ≤ 62 batch items, ≤ 10 suggestions, one week or month).

**Memory per request:** server: a batch holds ≤ 62 tracked entries and the calendar (a few hundred kB); the reminder job ≤ 500 Professionals with ≤ 31 day sums each (< 2 MB) per batch; browser: the week (≤ 200 entries), the month (≤ 31 day rows), ≤ 2,000 shortcuts (< 100 kB), ≤ 20 timers. The header widget polls nothing while idle: it reads `/api/timers` on load, on window focus, and every 60 s only while a Timer runs and the page is visible.

**Time and timeouts:** single actions < 100 ms; a 62-entry batch < 2 s (each save ≈ 20 ms; well under the 60 s proxy timeout); the reminder job's run per Tenant < 1 s in a quiet slot, < 5 s when 2,000 Users are due at 17:30; suggestions < 50 ms; month < 100 ms.

**Load on others:** a batch takes the Professional row lock once per save (short), never across saves; concurrent single saves of the same Professional wait milliseconds. The reminder job reads indexed ranges only and writes ≤ 2,000 notifications a day per Tenant (e-mails through the light job slots, ADR-0047 §10).

**How it is tested:** API tests (PostgreSQL; CI also Oracle) for every Acceptance Example; unit tests for elapsed, idle and rounding, the repeat calendar (holidays, partial days, Office change mid-range), the reminder's due-time and quiet-day rules; e2e for the header Timer, the grid's keyboard path, the calendar, Tab acceptance and the shared inbox; performance suite cases (reminder job over 2,000 Professionals and 5 M entries: < 5 s; suggestions p95 < 50 ms).

## 5. Acceptance Examples

Synthetic Tenant as `time-entries.md` (BF `bruno.lawyer`, CF Carla, Client "Empresa Fictícia Ltda", Matters "Consultoria Fictícia" and "Contencioso Fictício", Activity Types "Pesquisa", "Reunião"), increment 10, holidays 2027-01-01 and a half day 2026-12-24 (4 h off), BF's period 8 h/day.

1. **Timer basics.** BF starts timer A, then B: A is paused, B runs. Two concurrent starts of A and B leave exactly one running. 21st Timer: `too-many-timers`.
2. **Timer across devices.** Started at 09:00:00, read at 09:12:30 from another session: elapsed 750 s. Saved at 09:12:30: entry of 13 → 20 minutes; the Timer is gone.
3. **Idle.** Running since 09:00, idle from 09:20, BF returns at 10:05 and discards idle: elapsed 1,200 s, paused. Split instead: A has 1,200 s, a new paused Timer has 2,700 s.
4. **Repeat on business days.** An entry on Mon 2026-12-21 repeated to 2026-12-21..2027-01-04: copies on 22, 23, 24 (half day counts), 28, 29, 30, 31 Dec and 4 Jan; not 25 Dec (national holiday), weekends or 1 Jan. With an open Cut-off ending 31 Dec only, copies in a closed period come back `period-closed` in the retry list while the rest are saved.
5. **Copy last week.** Last week's 5 entries copy to this week's same weekdays; the one of a weekday that is a holiday this week comes back in the retry list (`not-business-day`).
6. **Copy to Matters.** 90 minutes split across 2 Matters: 50 + 50 (total 100 shown before saving). One Matter has time entries blocked: that row returns `matter-time-entries-blocked`, the other is saved; the Matter whose E-billing Profile requires codes without them returns `ebilling-codes-required`.
7. **Reminder.** BF's reminder at 17:30, on Tue 2026-12-01 at 17:31 with 6 h recorded Monday: one notification "1 dia, faltam 2:00". A rerun at 17:46 sends nothing. On Sat nothing. On 2026-12-24 the target is 4 h. A day of Scheduled Vacation isn't missing.
8. **Suggestions.** BF wrote "Análise do contrato" and "Reunião com o cliente" on the Matter; typing "an" shows "Análise do contrato" as ghost text, Tab accepts. CF's narratives never appear for BF. A new "Reunião" entry with an empty narrative gets the type's default.
9. **Shortcuts.** "pi" → "petição inicial" with Tab or F9; "BF" + F8 → "Bruno Fictício"; an inactive term doesn't expand; a duplicate "PI" is refused (`duplicate-abbreviation`).
10. **Week grid.** Typing `1:30` in Tuesday × "Consultoria Fictícia" and a narrative saves an entry of 90 minutes; typing `2` in a cell with one entry updates it to 120 with the version read.
11. **Month calendar.** December shows 1 Dec 75% (6 of 8 h, pending), 24 Dec target 4 h, 25 Dec holiday, a fully approved day in the success colour.
12. **Vacation.** BF schedules 2026-12-28..2027-01-08: entries of 8 h on 9 business days on "Férias" (1 Jan skipped); shortening to 2027-01-05 deletes the 3 later entries; an Approved one stays and is reported.
13. **Shared Entry.** BF offers a 60-minute "Reunião" to CF's User (Carla has a sign-in in this example): Carla gets a notification; BF changes it to 90 minutes: the pending offer shows 90; Carla accepts: her own 90-minute entry exists, Pending; BF changes it to 120: Carla's follows; Carla edits her narrative: BF's next change doesn't touch it. A rejected offer shows as Rejected to BF. Offering to a Professional without a sign-in is refused (`professional-has-no-user`).

## 6. Pre-load (LegalDesk 12)

| Step | Legacy | New | Rules |
|---|---|---|---|
| `TimersPreload` (order 320) | `SIS_CRONOMETRO` | `timer` | Every row (DDL:10920-10959): owner = the Professional's User, `TITULO`, elapsed = `TEMPO_TRANSCORRIDO` ms / 1,000; a running one (`ATIVO='S'`) migrates **paused** with the time up to the Pre-load added (as LegalDesk 12 adds it on reload, timer.model.js:181-187), capped at 86,400 s, with a warning `timer-was-running`; the `CAMPOS` JSON draft maps Matter, Activity Type, day, narrative and note by legacy key, and an unknown key leaves the field empty with the warning `timer-draft-unmapped` (Timers are drafts: warnings in the Migration Report, not Data Issues); migrated Professionals get their sign-in after the Pre-load, so the Timer waits **unclaimed** and the Professional's User claims it on their first list |
| `ActivityTypeDefaultsPreload` (in `TimeEntriesPreload`) | `CAD_TIPOATIVIDADE` default description; `CAD_IDIOMA_ATIVIDADE` | `activity_type.default_narrative` | The pt-BR (or only) text; other languages stay archived |
| `NarrativeShortcutsPreload` (order 330) | `CAD_TERMOS_SUBSTITUICAO` | `narrative_shortcut` | Every row (`TERMO`, `SUBSTITUICAO`, `ATIVO`); LegalDesk 12 allows one active and one inactive row per term, so inactive duplicates migrate as they are; terms longer than 50 can't exist |
| `SharedEntriesPreload` (order 340, after entries) | `FAT_TIMESHEETVINCULADO` | `shared_entry` | Every row by legacy key; Accepted keep the colleague's entry link; `SITUACAO` P → Pending (no colleague entry), A → Accepted with `ID_TIMESHEET_NOVO` by legacy key (its sync flags as stored), anything else Pending with a Data Issue `unknown-shared-status`; an origin or colleague entry not migrated is a blocking problem like the entries' own; rejected offers don't exist in LegalDesk 12 (deleted) |
| `ScheduledVacationsPreload` (order 350) | `CAD_AGENDAMENTO_FERIAS` | `scheduled_vacation` | Only requests approved (`SITUACAO='F'`, `APROVACAO_GESTOR`/`APROVACAO_RH`='A') with a template and `TIMESHEET_FINALIZADO='N'`, whose entries LegalDesk 12 hasn't created yet: they become Scheduled Vacations from the template and create their entries after the Cutover. Finished ones are already Time Entries. Every request and column is archived for the HR slice; a template that can't be read is a Data Issue `vacation-template-unmapped` |
| Reminders | `SIS_TSMONITOR_DESBLOQUEIO`, `MONITOR_TOLERANCIA` | none | Archived (ADR-0030); the TS Monitor block is replaced by the Cut-off. `FAT_TIMESHEET_PENDENCIA` (daily sources from e-mail, documents, appointments, DDL:13079-13132) belongs to the deferred capture work and stays archived |
| `TimeExpenseSettingsPreload` (existing) | `TS_HABILITA_ATALHOS_SUBSTITUICAO` | `timeExpense.narrativeShortcuts` | S/N |

All columns of these tables are archived first (ADR-0029/0030); column names and constraints are confirmed against DDL in each step's PR.

## 7. Open questions

1. ~~Timer across midnight~~ **Decided by the owner (2026-12-01):** saved on its start day, with a note; the User may change it (LegalDesk 12 dates the draft when the timer is created, `timer.main.js:437-439`).
2. ~~Missing Time for leaders~~ **Decided by the owner (2026-12-01):** yes, a daily or weekly digest with opt-out, only Members the Leader may see (§3.3), in step 4.
3. **Vacation approval:** LegalDesk 12 creates entries from approved requests (leaders of `GRUPO_AGEND_FERIAS` groups). Do firms need the request/approval step before entries, or is booking by the Professional or their leader enough for the MVP? **Decided by the owner (2026-12-01):** booking without approval until the HR slice exists.
4. **Shared time and billing:** when both the offerer and the colleagues bill the same meeting to the Client, is that always intended, or do some firms mark the copies non-billable by default? *Checked:* LegalDesk 12 sets the accepted copy billable (TVC:188-191) with no option. **Decided by the owner (2026-12-01):** billable, as LegalDesk 12; billing review decides.

## 8. Delivery plan (PR-sized, in order; each `feature` unless noted)

0. This Spec and the glossary entries (`internal`, docs only).
1. **Copy to date, repeat on business days, copy last week** (item 2): API + menu dialogs + retry list + guide.
2. **Timers API** (item 1): `timer` table (both migrations), endpoints, tests, Pre-load of `SIS_CRONOMETRO`.
3. **Timer web**: header widget, shortcuts, idle dialog, save as entry, guide and tour.
4. **Missing Time Reminders** (item 4): job, notification kind, preferences, Tenant Settings, guide.
5. **Narrative Suggestions and Default Narrative** (item 6): field + migrations + Pre-load mapping, endpoint, ghost text with Tab.
6. **Copy to Matters** (item 5) with per-Matter e-billing codes and the retry list.
7. **Month Calendar** (item 8).
8. **Week Grid** (item 7).
9. **Narrative Shortcuts** (item 9): table, admin screen, Pre-load, expansion.
10. **Scheduled Vacations**: table, setting, endpoints, screen.
11. **Shared Entries API + Pre-load** (item 3).
12. **Shared Entries web**: offer on the form, inbox, notification.
