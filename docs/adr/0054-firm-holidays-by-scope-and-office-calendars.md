# Firm Holidays by scope; each Office has its own calendar

**Status:** Accepted 2026-12-01 (product owner). Amends ADR-0042 §2 ("until offices exist, the Tenant's") and its consequences on holidays (the interim Tenant-wide list, the BrasilAPI import); the rest of ADR-0042 still applies. Uses ADR-0031 (cross-module foreign keys), ADR-0032 (IBGE Municipalities), ADR-0033 (Professional Periods), ADR-0044 (Tenant Settings). Behaviour, screens, Pre-load, Acceptance Examples and plan: `docs/specs/firm-holidays-per-office.md`.

## Context

Business days decide when the Cut-off closes a period, how long a Grace Window lasts, and how many hours the Hours Target and Missing Time expect (ADR-0040, ADR-0042). Today the Calendar module keeps **one Tenant-wide list** of Firm Holidays and `IBusinessDays.GetAsync(officeId)` ignores the Office. ADR-0042 already decided the direction once Offices exist: a São Paulo holiday may not be one in Rio de Janeiro.

The legacy systems are already per Office:

- LegalDesk 12 `CAD_FERIADO` (`_trunk/LegalDesk/Banco de dados/Oracle/Instalação LegalDesk 01 - Estrutura Dados.sql:7202-7267`): each row is firm-wide (`ID_ESCRITORIO` null) or one Office's; `TIPO` (yearly or dated), `QUANTIDADE_HORAS` (partial days), `CONTA_PRAZO_JURIDICO` (still counts for legal deadlines), `CODIGO` (integration), `DESCRICAO` up to 200. The cut-off (`Rule/Helpers/PeriodoCorteHelper.cs`, `Rule/Helpers/DiaUtilHelper.cs`) counts business days on the calendar of the entry's Professional's Office; the managerial expected hours (`Instalação LegalDesk 02 - Objetos.sql:1691-1767`, `sis_fn_horasuteis_advg`) on the Office of the month's history row, subtracting `nvl(QUANTIDADE_HORAS, horas_dia)` per weekday holiday.
- SISJURI v11 `RCR.CALENDARIO` ("Armazena os feriados por Escritório", primary key `(DATA, ESCRITORIO)`) is synchronised into `CAD_FERIADO`; `RCR.FN_PROXDIAUTIL(dia, orgncodig, n)` is the "Corte TS" next business day per Office.
- `CAD_ESCRITORIO` keeps the Office's country, state and city; the platform's Office (a Reference List, `src/Modules/Legal/Domain/ReferenceLists.cs`) has no location yet.

National holidays are fixed by federal law; state and municipal ones by each state's and municipality's laws, with no official machine-readable list. The free APIs tried (BrasilAPI, Nager.Date) list Carnival and Corpus Christi as national holidays, which no federal law makes them.

## Decision

1. **Every Firm Holiday has a Holiday Scope** (glossary), exactly one of:

   | Scope | Key | Applies to |
   |---|---|---|
   | whole firm | none | every Office, and the Tenant calendar (LegalDesk 12 `ID_ESCRITORIO` null) |
   | national | country (ISO, `BR`) | every Office in that country |
   | state | UF | Offices whose Municipality is in that UF |
   | municipal | IBGE Municipality code (foreign key, ADR-0032) | Offices in that Municipality |
   | one Office | Office (foreign key) | that Office only (LegalDesk 12 `ID_ESCRITORIO` set) |

   One holiday per scope key and day (dated or yearly). Two holidays of different scopes may fall on one day (a national Christmas and an Office's migrated copy of it): a calendar is a set of days, nothing counts twice. Existing holidays become whole-firm holidays, which is today's behaviour.

2. **Offices get a location:** a country (default `BR`) and, for Brazilian Offices, an IBGE Municipality, whose first two digits give the UF. An Office without a Municipality has the whole-firm and national days of its country only.

3. **An Office's calendar** is Monday to Friday minus the union of the whole-firm days, its country's national days, its UF's state days, its Municipality's municipal days and its own days. **The Tenant calendar** (no Office known) is the whole-firm days plus the national days of Brazil.

4. **Whose calendar.** A Professional's day is counted on the calendar of **the Office of the Professional Period of that day's month** (ADR-0033), as LegalDesk 12's managerial views do; a period with no Office uses the Tenant calendar, and the screens say so. LegalDesk 12's cut-off uses the Professional's *current* Office and refuses work from a Professional without one (`EscritorioProfCadastro`): both are Intentional Divergences (a transferred Professional's past months keep their Office's days; nobody is blocked for a missing reference). *Decided (owner, 2026-12-01):* every Professional Period must have an Office and a Practice Group (as SISJURI v11 requires an escritório and a grupo jurídico); the Tenant calendar remains only for legacy rows still missing an Office, which the Pre-load flags as Data Issues.

5. **Every rule that counts business days for a Professional uses that calendar:** every Cut-off kind and tolerance, the rolling close, the Grace Window, Cut-off Unlocks and Reclassification Windows, the Timesheet's cut-off status, the Hours Target and Missing Time. So the same period may close on different days in two Offices, as in LegalDesk 12. The time zone stays the Tenant's (Brasília) in this decision; an Office's own time zone is a later, data-only change, since `BusinessCalendar` already carries one.

6. **Holiday changes never reopen a closed period, per Office.** `IFirmHolidayGuard` receives the before and after calendar of every Office the change touches (a national day touches every Office in the country, a municipal one only the Offices there) and of the Tenant calendar; a refusal names the Office. Changing an Office's location changes its calendar, so it passes the same guard.

7. **Partial days.** A holiday may carry the **hours off** that day (LegalDesk 12 `QUANTIDADE_HORAS`). It is still not a Business Day for the Cut-off (LegalDesk 12 `DiaUtilHelper.IsDiaUtil` ignores the hours), but the Hours Target and Missing Time expect the Professional's hours per day minus those hours on that day (never below zero), as `sis_fn_horasuteis_advg` does; without hours, the whole day is off. *Decided (owner, 2026-12-01):* a partial-day holiday reduces the expected hours, as built.

8. **"Counts for legal deadlines"** (LegalDesk 12 `CONTA_PRAZO_JURIDICO`) is kept on each holiday for the Court Holiday Calendar, which will read it; nothing reads it until then.

9. **National holidays are computed in code from federal law**, with no network call (customer-installed instances may have no internet): 1 January, 21 April, 1 May, 7 September, 2 November, 15 November and 25 December (Lei 662/1949, art. 1, as worded by Lei 10.607/2002), 12 October (Lei 6.802/1980) and 20 November from 2024 (Lei 14.759/2023). Good Friday is a municipal religious holiday by law (Lei 9.093/1995, art. 2); Carnival Monday and Tuesday, Ash Wednesday and Corpus Christi are holidays only where a state or municipal law says so. These four, computed from Easter, are offered as **suggestions**, ticked by default (*decided, owner, 2026-12-01*: most firms close on them); the firm unticks the ones it doesn't observe. This replaces the BrasilAPI import of ADR-0042's consequences.

10. **State and municipal holidays** come from a curated list kept in the repository with the primary-law citation of every row (only rows whose law was read at its official source), from a CSV the firm imports, or typed on the screen. Every import shows what it would add and the User confirms; imported rows follow the same rules as typed ones. Third-party compiled datasets are not bundled.

11. **A yearly reminder.** On 1 November, a job notifies each Tenant's administrators when the next year has no national holidays yet, linking to the import for that year. A Tenant Setting `calendar.autoAddNationalHolidays` (off by default) lets the job add next year's national days by law (decision 9, never the suggestions) instead; each addition passes the guard and is audited.

12. **Calendar is registered after Legal** so Firm Holidays reference the Office with a foreign key (ADR-0031); Calendar reads Office locations through `Legal.Contracts`, and Legal's Office location change asks Calendar's guard through `Calendar.Contracts`. `ModuleOrderTests` checks the new order.

13. **Pre-load.** Every `CAD_FERIADO` row is migrated with its Office (null = whole firm), never merged across Offices and never promoted to national; `TIPO`, `QUANTIDADE_HORAS`, `CONTA_PRAZO_JURIDICO`, `CODIGO` and the whole `DESCRICAO` are kept; `RCR.CALENDARIO` is archived. The Office's legacy city is matched to an IBGE Municipality; no match leaves the location empty with a Data Issue.

## Considered options

- **Holiday sets assigned to Offices** ("Calendário SP"). More flexible, but it repeats what the location already says, needs a second screen, and neither legacy system has sets. A one-Office holiday covers the exceptions.
- **Import national holidays from BrasilAPI or Nager.Date.** Rejected: they list Carnival and Corpus Christi as national holidays, give no legal basis, and need the internet.
- **Bundle a compiled state/municipal dataset** (`joaopbini/feriados-brasil`). Rejected by the product owner: data of unclear provenance; a curated list with citations grows on demand.
- **Keep Calendar before Legal and store the Office without a foreign key.** Simpler, but a deleted or wrong Office id would silently drop holidays.
- **The Professional's current Office, as LegalDesk 12's cut-off.** Rejected: a transfer would move the closes of months already worked elsewhere.

## Consequences

- An Office without a location has fewer holidays than the firm expects; the Pre-load reports unmatched cities as Data Issues and the Office screen shows its calendar.
- LegalDesk 12 firms copied national days into every Office; those copies migrate as they are (one-Office rows). The screen can show them beside the national day, but never removes them by itself.
- Adding a state's or municipality's holidays to the curated list needs its law read at the official source; the list starts small (São Paulo's 9 July, Lei estadual 9.497/1997) and grows on demand.
- Intentional Divergences to declare: the Office of the month; the Tenant calendar for a Professional without an Office; yearly holidays and whole-firm holidays count in every business-day count (LegalDesk 12's `sis_fn_horasuteis` counted only dated rows, `fn_dias_uteis` only the Office's own).
