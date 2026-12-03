# Reference lists

Under **Administration › Reference lists** are the lists records use: **offices**, **practice areas** and their **sub-areas**, **practice groups** and **client groups**. Each list has its own tab.

- **Office:** a location of the firm (a branch), where matters are run and professionals are based.
- **Practice area:** a matter's area of law, such as labor or tax. Each area may have **sub-areas**.
- **Practice group:** the team a professional belongs to in a month.
- **Client group:** clients that belong to the same corporate group.

## Add an entry

1. Pick the list's tab and click **New entry**.
2. Enter the **name** in Portuguese and, optionally, the **code**. For a sub-area, first choose the **practice area** it belongs to; it can't change later.
3. If your firm uses LegalDesk in English or Spanish, also enter the **English name** and the **Spanish name**. Users reading LegalDesk in that language see that name; without it, they see the Portuguese one.
4. Click **Save**: the page confirms and shows the entry in the list.

Codes and names don't repeat within a list (case and accents don't count). Two different areas may have sub-areas with the same name.

## Office location

Each **office** has a **location**: its country and, in Brazil, its **municipality** (from IBGE's list; the state comes from the municipality). The location decides which holidays apply to the office: its country's national holidays, its state's, its municipality's, the whole firm's and the office's own; without a municipality, only national and whole-firm ones. Changing the location is refused when it would change days of a period the timesheet cut-off has already closed.

To set it, edit the office and choose the country, state and municipality under **Location**. The **Municipality** column shows where each office is; **Advanced filter** filters by country and by the municipality's IBGE code. Activating or deactivating an office doesn't change its location.

When migrating, the location comes from the office's city in LegalDesk 12. When that city matches no IBGE municipality, the office has none and appears under **Data issues** with the old city, until an administrator picks the municipality.

## Deactivate instead of delete

Entries are never deleted, because clients, matters and professionals point at them. In each row's **Actions** menu, **Deactivate** removes the entry from the choices: it can't be chosen again, and records that already have it keep it. **Reactivate** brings it back.

## Search and filter

Search by name or code, filter by status (active or inactive) and, for sub-areas, by area. **Advanced filter** combines conditions on the code, the names and the status. Click a column header to sort. **Export** downloads the list with the current filters as CSV. Move through a long list with **Previous** and **Next** at the bottom; the position ("26–50 of 80") shows where you are.

## Who can

Every user can see the lists. Adding and changing entries takes a role allowed to change settings (out of the box, **Administrador**).

When migrating from LegalDesk 12, entries come from its offices, practice areas and sub-areas, legal groups and company groups, with their code (or integration code, when there is none), name and status. Entries with the same name stay as they were until an administrator renames them; the migration report shows how many there are. An entry an administrator changed after the migration keeps those changes when the migration runs again.
