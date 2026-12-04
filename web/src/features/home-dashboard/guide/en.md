# Home

Home shows your **dashboard**: widgets for what you follow day to day, such as your hours, and the system's status. Each profile has its own dashboard: when you switch profile, at the top right, it changes too.

## Your dashboard

- Each **widget** shows a number, a chart or a short list, and says when its data was computed ("Updated at 2:05 PM").
- You only see data you would see on the screen it comes from. An hours widget shows your own hours, unless your profile sees everyone's.
- Until you arrange your dashboard, you see **your profile's default**. A profile without a default starts empty, with **Add widgets**.
- New widgets aren't added on their own to a dashboard you have already arranged: add them in **Customize** › **Add widgets**. Open data issues, for example, are shown by the **Data issues** widget.
- If your profile loses the permission a widget needs, the widget disappears from the screen. It stays saved and comes back in the same place when the permission returns.
- Each widget's **⋮** menu has **View all** (the full list, with the same filter), **View as table** and **Refresh**.

## Customize

1. Click **Customize**.
2. **Add widgets** opens the widget catalog. Search by name; only the widgets your profile allows are listed, and the ones already on your dashboard show "Added". A dashboard holds up to 24 widgets.
3. To change the order, drag a widget by its handle. With the keyboard, focus the handle, press **Space**, use the **arrow keys** and press **Space** again to drop it (**Esc** cancels). The ⋮ menu also has **Move up** and **Move down**.
4. Choose each widget's **size** (small, medium or large) and, where it has one, its **period**.
5. Click **Done** to save. **Reset to profile default** discards your arrangement and goes back to the profile's.

If you save in two tabs at once, the second one tells you the dashboard changed and loads the saved version.

## Charts and tables

- **View as table** swaps the chart for a table with the same values; the choice is saved with the widget.
- A chart shows at most 7 items; the rest are added up under **Other**, so the total doesn't change.
- Hours show as h:mm: 16:30 is sixteen hours and thirty minutes.
- **Refresh all** recomputes every widget right away. Otherwise the data can be up to a minute old. Each widget can be refreshed again after a few seconds.

## When a widget doesn't load

Each widget loads on its own: a slow or failing one never holds up the others. If you see "This took too long" or "This widget couldn't load", click **Try again**.

## My hours vs target

Shows the hours you recorded this week (Monday to Sunday) or this month against your **target hours**.

- Each working day's target is the **hours per day** on your professional record for that month. If your hours per day changed from one month to the next, each month uses its own. Nothing is expected before the day you started at the firm (the **Start date** on your record) or after the day you left.
- Working days are the business days of the timekeeper's office that month: Monday to Friday, without the **firm holidays** that apply to it (Administration › Firm holidays): whole-firm, national, those of the office's state and municipality, and the office's own. With no office that month, whole-firm and national holidays apply. On a partial-day holiday, the day's target is the daily hours minus the hours off (for example, 8 h − 4 h = 4 h).
- All recorded time counts, billable or not, weekends included.
- The mark on the bar is the **target to date**: the working days up to and including today. You are **On target** when your recorded time reaches it; otherwise you see **Behind** and by how much.
- Choose **This week** or **This month** in **Customize**.

## Missing time

Lists past working days that still have **missing time**: a day with fewer hours recorded than your hours per day, or with nothing recorded.

- It looks at the **open period** up to yesterday: from the first day of your earliest timesheet period that the **timesheet cut-off** hasn't closed yet. Days already closed are left out, because they can no longer be fixed. If a **period unlock** reopened some of your days, they count again while the unlock lasts.
- With no cut-off set, the open period is yesterday's month, from the 1st up to yesterday; on the 1st, the whole previous month.
- It never starts before your first professional period.
- Today never appears, and neither do weekends or firm holidays.
- It shows the 8 most recent days and how many more there are. Click a day to open your timesheet on it.

## My hours by matter

Your hours this month by matter, largest first. With more than 7 matters, the rest are added up under **Other**. **View as table** lists each matter with its total; click a matter to see its time entries.

## Unbilled time

For profiles that see everyone's time and how it is billed (such as the built-in Sócio revisor and Faturista). It shows every timekeeper's **billable** time that **hasn't been billed** and **isn't on a pre-bill**, from any date:

- the total in h:mm and on how many matters, counting each entry's **billable time** (what will be billed; see the Timesheet guide);
- the hours by client, largest first, with the rest added up in **Other**.

It's hours only: the amount depends on the rates, which come with billing. **View all** opens the Timesheet with all dates and the same filters (_Billable is Yes_, _Billing status is Unbilled_, _On a pre-bill is No_), with the same total.

## Data issues

For profiles that handle data issues (such as the built-in Administrador). It shows how many data issues are **open** and how many of each type (the record type and the problem, named as on the Data issues screen). Click a type to open the list filtered by it. Issues resolved or accepted as they are don't count.

## Billing issues

For profiles that handle billing (out of the box, Faturista, Sócio revisor and Administrador de faturamento). It shows how many [billing issues](/billing-issues) are **open** and how many of each type, such as entries with no billing arrangement. Click a type to open the list filtered by it. Resolved or dismissed issues don't count.

## Migration status

For profiles that follow the migration report (such as the built-in Administrador). It shows the latest **readiness scan** and the latest **pre-load** that finished: when, how many records were migrated, how many were left behind and how many warnings there were.

- **Accepted** (✓): the firm accepted that pre-load's report; the name typed and the date are shown.
- **Ready for acceptance** (⚠): no record was left behind and the report hasn't been accepted yet.
- **No problems** (✓): the scan found no records that would be left behind. A scan is never accepted.
- **Has problems** (✕): records were left behind. They block the cutover until they're fixed in the legacy system.

Click a run to open the migration report.

## Get around

- The **menu** on the left groups screens by area: Legal, Time and Administration. Click an area's name to show or hide its items.
- To find a screen, type part of its name in **Search the menu** and press **Enter**. From any page, **Ctrl+K** or **/** takes you straight to the search.
- The button in the top-left corner **collapses the menu** to icons only. LegalDesk remembers your choice in every browser. On small screens, the same button opens and closes the menu.
- **New**, at the top, adds a client, a matter or a time entry from any page.

## Help

The first time you open a page, a **guided tour** shows what's on it. Skip it whenever you like; it won't show again. The **Help** (?) button at the top replays the tour and shows the page's guide and each field's help. In a long guide, help opens at **About this page**; **Show the full guide** shows the rest. **Show the tours again** makes every page show its tour on your next visit.

A page your active role can't open shows **No access**, with the permission it needs and what to do: if you have other roles, a **Switch to** button for each one switches right there, and the page opens if the new role has the permission (if it doesn't, the page says so); switching is also at the top right. If none of your roles has the permission, ask an administrator to add it to one of them. A page about your own time (Timesheet, Vacations, Shared entries) says when you don't have a timekeeper record yet, and if your record couldn't be read at that moment, it says the page couldn't be loaded: try again in a moment. On those pages the tour is disabled under **Help**, with the reason: it points at what is on screen, and there is nothing there to show. While the page is still loading, the tour becomes available as soon as it finishes.

## Sign in

Sign in to LegalDesk with your **username** (or email) and **password**, then select **Sign in**. The sign-in page uses the language chosen in the top corner (globe icon) and follows your system's light or dark theme.

- **Remember me** keeps you signed in on this browser even after you close it. Don't select it on a shared computer.
- **Forgot password?** Select the link on the right, below the password, enter your username or email, and select **Submit**. You'll get an email with a link to create a new password; the link expires shortly.
- **Invalid username or password** doesn't say which one is wrong, for security. Check both and try again.
- When your account requires it, LegalDesk asks for a **new password** or for **two-step verification** when you sign in. For two-step verification, install one of the authenticator apps shown on your phone, scan the QR code, and enter the code the app shows.

## Your account

Your account icon, in the top-right corner, changes the language and the theme (light, dark or system) and signs you out.
