# Exports

**Export**, on every list that has the button (Clients, Matters, the Timesheet, Timekeepers, Billing arrangements, Pre-bills or Data issues, for example), creates a CSV file with the rows the list shows, with the same filters and the same sort. The file opens directly in Excel.

## Small and large lists

- **Up to 10,000 rows**, the file downloads at once, like any browser download.
- **Above 10,000 rows**, LegalDesk tells you how many rows the list has and asks whether to export in the background. If you confirm, the file is prepared while you keep working, even on other pages or with the browser closed. A notice in the corner of the screen shows the progress and, when it's done, the bell tells you the file is ready.
- **Above 1,000,000 rows**, the export is refused: that's the most Excel and LibreOffice can open. Use the filters to narrow the list.

The file has the rows as they were when the export started: what someone changes while it's being created never goes in halfway. The file name says the date and time of that moment, for example `casos-2026-11-29-1432.csv`.

Each person can have up to 3 exports in progress at a time.

## What language the file is in

The file is in the language you use LegalDesk in: column headings ("Code", "Name", "Status"), yes and no, and statuses ("Open", "Unbilled", "Pending review") come out in Portuguese, English or Spanish, following the language chosen in your account menu. Dates (`2026-11-30`), numbers (with a decimal point) and codes always come out the same way, and the columns are always in the same order, in every language, so a spreadsheet or program that reads the file works for everyone.

## My exports

**My exports** (in your account menu) holds every list you exported:

- **In progress**: the ones queued or being created, with their progress and an estimate of the time left.
- **Ready**: the ones you can download.
- **All**: including those that failed, were canceled or expired.

Under **Actions** you can **Download** the file, **Cancel** an export that hasn't finished (no file is created), **Delete file** before it expires (the record stays) or **Export again** the same list with the same filters, with today's data.

The **Filters** column shows the filters the list had when you exported it, as the screen showed them: the tab, the search and each filter ("Status: Active", "Name contains “silva”"), in the language you exported in. **No filters** means the whole list. Older exports show their filters by the field's name in the list.

## How long the file is available

The file is available for **7 days** after it's ready; an administrator can change this from 1 to 30 days in Settings. After that the file is deleted and the export shows as **Expired**. To get the file again, use **Export again**.

## Who can download

Only the person who asked for the export can download the file, and only while they can still see that list. If the export had full CPFs, they also need to still have the permission to export full CPFs. If you lost the permission, LegalDesk tells you: "You're no longer allowed to download this file."

LegalDesk applies exactly the same rules to the export as to the screen: someone who sees only their own time exports only their own time, and the CPF is masked for anyone without the full CPF permission. The bell notification and the email (if you chose to get it) say only the list's name and the number of rows and take you to My exports; they never carry the file.

## The record of exports

Every export is recorded: who exported, with which role, which list, with which filters, when, how many rows and whether it had full CPFs, plus each time the file was downloaded. It's the record Brazil's data protection law (LGPD, Law 13,709/2018, art. 37) asks of whoever processes personal data. Records are kept for 5 years.

Anyone with the permission "See every user's exports" (the Administrator has it) sees this record under **Administration › Exports**, can filter and export it, and can cancel an export in progress; the person who asked is notified. Even so, they can't download other people's files.
