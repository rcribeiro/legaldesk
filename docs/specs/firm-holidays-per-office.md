# Spec: Firm Holidays per Office (Calendar, slice 2)

## 1. Status and scope

Follows ADR-0054 (which amends ADR-0042 §2 and its consequences on holidays), ADR-0031, ADR-0032, ADR-0033, ADR-0040, ADR-0044. Builds on the Calendar module of `docs/specs/timesheet-policies.md` plan step 1.

**In:** a Holiday Scope on every Firm Holiday; a location on every Office; per-Office calendars for the Cut-off (every kind, tolerances, rolling close, Grace Window, Unlocks, Reclassification Windows, status banner), the holiday guard, the Hours Target and Missing Time; partial days; "counts for legal deadlines"; the national holidays by law and the four Easter-based suggestions; a curated state/municipal list; CSV import; the yearly reminder job and its Tenant Setting; the Pre-load of `CAD_FERIADO` per Office, Office locations and `RCR.CALENDARIO` (archived); Administração › Feriados with scope and Office filters and each Office's calendar.

**Out:** an Office's own time zone (data-only change later); the Court Holiday Calendar (court recess, court suspensions; it will read "counts for legal deadlines"); Deadlines; Vacation rules.

**In plain words.** Each holiday says where it applies: the whole firm, the whole country, one state, one city or one Office. An Office's calendar is every holiday that applies to it. A lawyer's time is checked against the calendar of the Office they belonged to that month, so a São Paulo holiday moves the São Paulo close and the São Paulo Hours Target only. National holidays are filled in from the law in two clicks; Carnival, Ash Wednesday, Corpus Christi and Good Friday are offered but left for the firm to tick.

## 2. Terms

| Term | pt-BR | en (UI) | es | Meaning |
|---|---|---|---|---|
| **Holiday Scope** (new) | Abrangência | Applies to | Alcance | Where a Firm Holiday applies: whole firm, national, state, municipal, one Office (ADR-0054 §1) |
| whole firm | Todo o escritório | Whole firm | Todo el estudio | scope `firm` |
| national | Nacional | National | Nacional | scope `national` |
| state | Estadual | State | Estatal | scope `state` |
| municipal | Municipal | Municipal | Municipal | scope `municipality` |
| one Office | Da unidade | One office | De la oficina | scope `office` |
| Office calendar | Calendário da unidade | Office calendar | Calendario de la oficina | The Business Days of one Office (ADR-0054 §3) |
| hours off | Horas sem expediente | Hours off | Horas sin actividad | A partial-day holiday's hours (ADR-0054 §7) |
| counts for legal deadlines | Conta para prazos | Counts for deadlines | Cuenta para plazos | LegalDesk 12 `CONTA_PRAZO_JURIDICO` |

`GLOSSARY.md` gains **Holiday Scope** and updates **Firm Holiday** and **Business Day**.

## 3. Behaviour

### 3.1 Model

`firm_holiday` (Calendar) gains:

| Column | Type | Rules |
|---|---|---|
| `scope` | varchar(20) NOT NULL default `Firm` | `Firm`, `National`, `State`, `Municipality`, `Office` (CHECK, `HasAllowedValues`; the API uses the same names) |
| `country_code` | char(2) null | set only for `national` |
| `uf` | char(2) null | set only for `state` |
| `municipality_code` | char(7) null | set only for `municipality`; FK to Localities' `municipality` (ADR-0031, raw SQL) |
| `office_id` | uuid null | set only for `office`; FK to Legal's `office` (Calendar now after Legal) |
| `scope_key` | varchar(60) NOT NULL | `firm`, `national:BR`, `state:SP`, `municipality:3550308`, `office:{guid}`; unique `(scope_key, holiday_date, every_year)` replaces `(holiday_date, every_year)` |
| `hours_off` | decimal(4,2) null | 0 < h < 24; null = the whole day (LegalDesk 12 `QUANTIDADE_HORAS`) |
| `counts_for_deadlines` | bool NOT NULL default false | LegalDesk 12 `CONTA_PRAZO_JURIDICO` = 'S' |
| `code` | varchar(50) null | integration code (`CODIGO`); unique when set (a unique index on a nullable column: both databases accept many NULLs) |
| `source` | varchar(20) NOT NULL default `Manual` | `Manual`, `Law`, `Curated`, `Import`, `Preload` (CHECK) |
| `name` | varchar(200) | widened from 100 (LegalDesk 12 `DESCRICAO` is 200) |

A CHECK makes exactly the scope's key column non-null (integrity, ADR-0003). Existing rows: `Firm`, `scope_key = 'firm'`, `source = 'Manual'`, or `'Preload'` when they have a legacy key.

`office` (Legal) gains `country_code` char(2) NOT NULL default `BR` and `municipality_code` char(7) null (FK to Localities; allowed only when the country is `BR`, CHECK). The UF is the Municipality's.

The rule "one holiday per day" (and today's dated-vs-yearly clash checks) applies **within one scope key**: a dated holiday on a yearly holiday's day and month of the same scope key is refused as today; holidays of different scope keys on the same day are both kept.

Within one scope key, the dated-vs-yearly clash (walkthrough I-01, 2026-12-02): a dated holiday on a yearly holiday's day and month is refused `duplicate-yearly-holiday` (param `name`); a yearly holiday is refused `duplicate-dated-holiday` (params `name`, `date`) only when a dated holiday on its day and month falls in the Tenant's current year or later, since past dated rows are history and the Cut-off may forbid deleting them. An edit that keeps the day, the kind and the scope (a rename) is not checked again and does not ask the Cut-off guards, so a migrated pair stays editable. The Pre-load keeps both rows of such a pair and warns `holiday-dated-on-yearly-day` on the dated one.

### 3.2 Which calendar

- `IBusinessDays.GetAsync(officeId)` returns the Office's calendar (ADR-0054 §3); an unknown or null Office, the Tenant calendar (whole firm + national `BR`).
- `IBusinessDays.GetAllAsync()` returns `BusinessCalendars`: the Tenant calendar and every Office's (built once per cache refresh), for code that loops over Professionals; `Forget()` drops the cache after an Office moves.
- `BusinessCalendar` keeps its shape and gains `PartialHoursOff(day)` (`decimal?`: the hours off when every holiday that day is partial; null = not a holiday or a whole-day one).
- A Professional's calendar on a day: `For(professional.PeriodFor(day).OfficeId)`.
- Cache: holidays and Office locations per Tenant for 30 s (`calendar:holidays:{schema}`), forgotten at once on this instance by a holiday change or an Office location change.

### 3.3 Consumers

| Consumer | Calendar |
|---|---|
| Cut-off on save, duplicate and delete (`period-closed`) | the entry's Professional's calendar for the entry's day (and the stored day on edit) |
| Rolling close and `requireCompleteDays` | same |
| Grace Window (`rejectedGraceDays`) | the worker's calendar for the entry's day |
| Cut-off Unlocks and Reclassification Windows (closed-day checks) | the Professional's calendar; a window spanning several Professionals checks each one's |
| Cut-off status (`GET /api/time-entries/cutoff/status`) | the asked Professional's (default: the signed-in User's) for today's month; response gains `officeId`, `officeName` (null: Tenant calendar) |
| `CutoffHolidayGuard` | every touched Office's before/after; refusal `holiday-in-closed-period` with `params.office` (the Office's name, or empty for the Tenant calendar) |
| Hours Target, Missing Time (Dashboard `IWorkingDays`, `ProfessionalDaysDataset`) | per Professional and day, the period's Office; expected minutes per day = hours per day − hours off (≥ 0) on a partial holiday, 0 on a whole holiday or weekend |
| `GET /api/business-days?from&to&officeId` | that Office's (default the Tenant's); each holiday gains `scope` and `hoursOff` |

### 3.4 Guard

`FirmHolidayChange` becomes `(IReadOnlyList<OfficeCalendarChange> Offices, IReadOnlyList<FirmHolidayDay> Touched)` with `OfficeCalendarChange(Guid? OfficeId, string? OfficeName, BusinessCalendar Before, BusinessCalendar After)`; only calendars whose set of days changed are listed. A change of an Office's location (`PUT /api/reference-lists/offices/{id}`) asks the same guards through `IOfficeCalendarGuard` (`Calendar.Contracts`) before saving.

### 3.5 National holidays by law

`BrazilianHolidays.For(year)` (pure, Calendar Domain), for 2003 onwards (Lei 10.607/2002 in force from 19 Dec 2002):

| Day | Law | From |
|---|---|---|
| 1 Jan Confraternização Universal | Lei 662/1949, art. 1 (Lei 10.607/2002) | 2003 |
| 21 Apr Tiradentes | same | 2003 |
| 1 May Dia do Trabalho | same | 2003 |
| 7 Sep Independência do Brasil | same | 2003 |
| 12 Oct Nossa Senhora Aparecida | Lei 6.802/1980, art. 1 | 2003 |
| 2 Nov Finados | Lei 662/1949, art. 1 (Lei 10.607/2002) | 2003 |
| 15 Nov Proclamação da República | same | 2003 |
| 20 Nov Dia Nacional de Zumbi e da Consciência Negra | Lei 14.759/2023, art. 1 | 2024 |
| 25 Dec Natal | Lei 662/1949, art. 1 (Lei 10.607/2002) | 2003 |

Suggestions (ticked by default, owner 2026-12-01), from Easter Sunday (Gregorian computus): Carnival Monday (−48 days) and Tuesday (−47), Ash Wednesday (−46), Good Friday (−2; municipal by Lei 9.093/1995 art. 2), Corpus Christi (+60). Unit tests check Easter for 2003–2040 against the published dates and every year's set.

### 3.6 Curated state and municipal list

`src/Platform/Calendar/Data/holidays-br-20261201.csv`: `scope,uf,municipality_code,month,day,name,law,source_url`. Only rows whose law was read at its official source. First row: SP, 9 July, "Revolução Constitucionalista de 1932 (data magna do Estado)", Lei estadual 9.497/1997 art. 1. New rows need the law cited and the Domain Expert's review (they are rules, ADR-0046).

### 3.7 Import

`POST /api/firm-holidays/import/preview` (`configuration.manage`) with `year` and optionally a CSV (≤ 1 MB, ≤ 2,000 lines; columns `date,name,scope,uf,municipality_code,office_code,every_year,hours_off,counts_for_deadlines`): returns the lines (by-law national days, the four suggestions, the curated rows for the UFs and Municipalities of the Tenant's Offices, then the CSV's), each `new`, `exists` or `refused` (with the refusal code), with `suggested` and `ticked`. `POST /api/firm-holidays/import` with the year, the CSV and the keys of the ticked lines: the server builds the lines again (nothing else the browser sends is trusted), validates them together, asks the guards once for all of them (a line refused alone is left out with its refusal) and saves the rest in one transaction; the answer lists created and refused lines. Nothing is fetched from the network.

### 3.8 Yearly reminder

A periodic job per Tenant (every 6 hours, acting from 1 November; once per year, recorded in `calendar_reminder`): when some of next year's national days by law aren't a holiday in any scope (LegalDesk 12 firms kept them as whole-firm or Office copies), notify the Users holding `configuration.manage` and the sign-in Administrators (`IUserDirectory.HoldersOfAsync`; kind `calendar.holidays`, link `/firm-holidays?year=…`). With `calendar.autoAddNationalHolidays` on (Tenant Setting, boolean, default off; Administração › Configurações), add the missing by-law national days instead (`source = Law`) and notify what was added. Idempotent: running twice adds nothing.

### 3.9 Screens

- **Administração › Feriados do escritório** (`/admin/firm-holidays`): year selector; status tabs by scope with counts; filter chip **Unidade** (shows that Office's calendar: every holiday that applies to it, each with a scope chip); **Abrangência**; **Origem**. Row actions: editar, excluir (destructive confirm). "Importar feriados" opens the import dialog (§3.7). The dialog for a holiday: date, every year, name, Abrangência (UF select, Municipality picker `place-fields`, Office select), Horas sem expediente, Conta para prazos, Código.
- **Office form** (Reference Lists): Localização (country, Municipality); the Office list gains Município and UF columns, filters and CSV export.
- **Timesheet banner**: names the Office whose calendar applies, or "feriados gerais" when none.

### 3.10 Permissions and audit

Reading: any signed-in User. Changing holidays, importing and Office locations: `configuration.manage`, as today. Every create, change, delete and import line is audited with who, when, before and after.

## 4. Volumes and performance

**Expected volumes per Tenant:**

| Table | Typical now | Largest now | Largest in 5 years |
|---|---|---|---|
| `firm_holiday` | 300 (5 Offices × 15 years of LegalDesk 12 copies × ~4) | 1,100 | 10,000 (30 Offices × 20 years of copies, plus ~100 scoped rows a year) |
| `office` | 3 | 15 | 50 |
| Professionals counted by the Dashboard | 100 | 2,000 | 4,000 |

**Queries and indexes:** the calendar load reads every holiday's day, yearly flag, scope key, name and hours off, and every Office's id, name, country and Municipality (two queries, no filter) once per Tenant per 30 s. Unique `(scope_key, holiday_date, every_year)` serves the duplicate check; `(holiday_date)` the year list (dated rows of a year + yearly rows); `(legacy_source, legacy_id)` the Pre-load; `(code)` unique. The year list reads at most a few hundred rows and needs no paging.

**Pagination:** none: a year's list is returned whole (≤ 500 rows even in the worst case); the import preview ≤ 2,000 lines.

**Memory per request:** the cached `BusinessCalendars`: ≤ 10,000 holidays × ~100 B ≈ 1 MB worst, typically < 50 KB; each Office's `BusinessCalendar` hashes ≤ its own holidays. Browser: one year's list (≤ 500 rows), the import preview (≤ 2,000 lines).

**Time and timeouts:** calendar build for 50 Offices × 10,000 rows < 50 ms (tested); a save's Cut-off check is a cache hit and ≤ 60 `AddBusinessDays` steps; the guard recomputes closes only for touched Offices (≤ 51 calendars) < 20 ms; import ≤ 2,000 lines validated together, guarded once and saved in one transaction < 2 s (tested with 2,000 CSV lines); the yearly job ≤ 20 rows per Tenant. All in the request, except the job (worker).

**Load on others:** none beyond one cached read per Tenant per 30 s; no locks held across requests.

**How it is tested:** unit tests (generator 2003–2040, Easter, `BusinessCalendars` union per scope, partial days in the Hours Target, guard per Office); API tests with two Offices (São Paulo and Rio de Janeiro) for the cut-off, the guard, the status banner and the Hours Target; a Pre-load test against the synthetic legacy with firm-wide and Office rows; a calendar build test with 10,000 rows and 50 Offices under 50 ms; PostgreSQL and Oracle in CI.

## 5. Acceptance Examples

Offices: SP (Municipality 3550308, São Paulo/SP) and RJ (3304557, Rio de Janeiro/RJ); Professional Ana in SP in November 2027 and RJ from December 2027; Bia with no Office. Holidays: national 25 Dec (yearly), state SP 9 Jul (yearly), office RJ 20 Jan 2028 (dated), whole firm 24 Dec 2027 (dated, hours off 4).

1. SP's calendar 2027 has 9 Jul and 25 Dec; RJ's has 25 Dec, not 9 Jul. The Tenant calendar has 25 Dec and 24 Dec.
2. Monthly close with tolerance 2 business days, June 2027 (last day Wednesday 30 Jun): closes at the end of Friday 2 Jul in both Offices. July 2027 (last day Saturday 31 Jul): Monday 2 Aug and Tuesday 3 Aug, so the end of 3 Aug in both. January 2028 for Ana is counted on RJ's calendar, whatever her Office today.
3. Rolling close N = 2 on Tuesday 13 Jul 2027: the 2nd business day before today is Thursday 8 Jul in SP (Friday 9 Jul is SP's holiday) and Friday 9 Jul in RJ, so an RJ Professional's 9 Jul is closed and an SP Professional's is not.
4. Creating an SP state holiday on a day SP has already closed is refused `holiday-in-closed-period` naming "SP"; the same day for RJ only (scope office RJ) is allowed if RJ hasn't closed it.
5. Ana's Hours Target for December 2027 (8 h/day, RJ): 24 Dec is a whole-firm holiday with 4 hours off: that day expects 4 h; 25 Dec is a Saturday.
6. Bia (no Office) is counted on the Tenant calendar; the Timesheet banner says "feriados gerais".
7. Moving SP's Municipality to Campinas while SP has a closed period that 9 Jul shaped is refused with the same code.
8. Import for 2028 lists the nine national days and the five suggested days, all ticked; unticking Carnival leaves it out.
9. Pre-load: two `CAD_FERIADO` rows on 25 Dec 2025, one with `ID_ESCRITORIO` of SP and one null, become two holidays (office SP, whole firm); `QUANTIDADE_HORAS` 4 becomes hours off 4; `CONTA_PRAZO_JURIDICO` 'S' becomes counts for deadlines.

## 6. Pre-load

Office location (`legal.reference-lists`): `CAD_ESCRITORIO.ID_PAIS` → `country_code` (unknown → `BR` with Data Issue `office-country-unknown`), `ID_CIDADE` (`CAD_CIDADE`) → `municipality_code` by the ADR-0032 matcher; no match → Data Issue `office-municipality-not-found` with the legacy value (the Office still migrates). `ID_ESTADO` without a city → Data Issue `office-municipality-not-found`.

Firm Holidays (`calendar.firm-holidays`, Order 95, after the Reference Lists at 90):

| Legacy | New | Notes |
|---|---|---|
| `ID_FERIADO` | legacy key | |
| `DIA`, `MES`, `ANO` (fallback `DATA`) | `holiday_date`, `every_year` | `ANO` wins over `TIPO`; a disagreement warns `holiday-type-mismatch` |
| `ID_ESCRITORIO` null / set | `firm` / `office` + `office_id` | Office not migrated → Problem `holiday-office-not-found` (rerun after the Reference Lists) |
| `DESCRICAO` | `name` (200) | no truncation |
| `QUANTIDADE_HORAS` | `hours_off` | ≤ 0 or ≥ 24 → whole day with warning `holiday-hours-invalid` |
| `CONTA_PRAZO_JURIDICO` | `counts_for_deadlines` | 'S' → true |
| `CODIGO` | `code` | a repeated code: second one empty, warning `holiday-code-repeated` |
| `TIPO`, `CODIGO2`, audit | archived | |
| `RCR.CALENDARIO` (SISJURI) | archived only | synchronised into `CAD_FERIADO` by `SSJR.LDESK_SYNC_TAEIUD_FERIADO` |

`holiday-same-day` stays only within one scope key (two rows of one Office on one day): the second is merged and archived. `office-holiday-tenant-wide` is removed. Intentional Divergences: `holiday-office-of-month` (the Office of the month, not the current one), `holiday-no-office-tenant` (a Professional without an Office uses the Tenant calendar), `holiday-yearly-counted` (yearly and whole-firm rows count everywhere).

## 7. Open questions

**Domain Expert** (legacy evidence cited):

None left.

**Decided (owner, 2026-12-01):** the suggested days (Carnival, Ash Wednesday, Good Friday, Corpus Christi) start ticked in the import; a partial-day holiday reduces the expected hours, as built (`QUANTIDADE_HORAS` read as hours off, as `sis_fn_horasuteis_advg` does); every Professional Period must have an Office and a Practice Group, so the Tenant calendar for a Professional without an Office remains only for legacy rows still missing one (Pre-load Data Issue; a follow-up PR makes both required on create and edit).

## 8. Delivery plan (PR-sized, in order)

1. ADR-0054, this Spec, glossary. *(internal)*
2. Office location: Legal migrations ×2, Office form and list columns, `ReferenceListsPreload` mapping and Data Issues, `IOfficeLocations` in `Legal.Contracts`, guide. *(feature)*
3. Calendar scopes (server): migrations ×2, Calendar after Legal (`ModuleOrderTests`), scope model and validation, `BusinessCalendars`, `GetAllAsync`, per-Office cache, guard per Office, Office location guard, API filters, Pre-load remap. Consumers still use the Tenant calendar. *(feature)*
4. Consumers per Office: Cut-off, Grace, Unlocks, Windows, status, guard naming the Office, Dashboard Hours Target and Missing Time with partial days, Intentional Divergences. *(feature)*
5. Web Feriados screen: scope and Office filters, Office calendar, dialog, banner by Office, guides, tours, Rule Note, golden cases. *(feature)*
6. National holidays by law, suggestions, curated list, CSV import, reminder job and Tenant Setting. *(feature)*

**As built (2026-12-01):** steps 2–6 are #123, #124, #125, #127 and #128. Still to do: the Help Reference Rule Note "Feriados" and its golden Help Assistant cases (their folders don't exist yet); an Office's own time zone; the Court Holiday Calendar reading "counts for deadlines"; more curated state and municipal rows, each with its law read at the official source and reviewed by the Domain Expert.
