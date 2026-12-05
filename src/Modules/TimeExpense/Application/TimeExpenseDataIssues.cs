using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The TimeExpense module's Data Issue codes (ADR-0028; docs/specs/migration-professionals.md) and which save resolves them.
/// </summary>
internal static class TimeExpenseDataIssues
{
    public const string Professional = "professional";

    /// <summary>Time Entries migrated with imperfect legacy values (docs/specs/time-entries.md, "Pre-load").</summary>
    public const string TimeEntry = "time-entry";

    /// <summary>Shared Entries migrated from LegalDesk 12 (docs/specs/timesheet-productivity.md §6).</summary>
    public const string SharedEntry = "shared-entry";

    /// <summary>A legacy shared entry whose status is not P, A or R: migrated Pending, for the colleague to answer.</summary>
    public const string UnknownSharedStatus = "unknown-shared-status";

    /// <summary>A legacy shared entry offering the same entry to the same colleague again: both migrate; answering one settles it.</summary>
    public const string DuplicateSharedEntry = "duplicate-shared-entry";

    /// <summary>Narrative Shortcuts migrated from LegalDesk 12 (docs/specs/timesheet-productivity.md §6).</summary>
    public const string NarrativeShortcut = "narrative-shortcut";

    /// <summary>A second active legacy term with the same abbreviation ignoring case and accents: migrated inactive.</summary>
    public const string ShortcutDuplicateActive = "narrative-shortcut-duplicate-active";

    /// <summary>A legacy term with a space or another character the Narrative field can't expand: migrated as it is.</summary>
    public const string ShortcutUnexpandable = "narrative-shortcut-unexpandable";

    /// <summary>Work Groups migrated with memberships that need a look (docs/specs/work-groups.md, "Pre-load").</summary>
    public const string WorkGroup = "work-group";

    /// <summary>A legacy membership whose Professional wasn't migrated: the group keeps its other members.</summary>
    public const string WorkGroupUnknownProfessional = "work-group-unknown-professional";

    /// <summary>A legacy membership whose type is neither R (Leader) nor I (Member): the Professional is a Member.</summary>
    public const string WorkGroupUnknownRole = "work-group-unknown-role";

    /// <summary>A legacy time worked with a fraction of a minute: rounded up to the whole minute.</summary>
    public const string FractionalMinutes = "fractional-minutes";

    /// <summary>A legacy time worked of zero (or negative, kept as zero): the entry stays, and must get a time to be edited.</summary>
    public const string ZeroDuration = "zero-duration";

    /// <summary>A legacy time worked over 24 hours in one entry: limited to 24 hours.</summary>
    public const string DurationOver24h = "duration-over-24h";

    /// <summary>A legacy revised time (Billable Time) with a fraction of a minute: rounded up to the whole minute.</summary>
    public const string FractionalBillableMinutes = "fractional-billable-minutes";

    /// <summary>A legacy revised time (Billable Time) below zero or over 24 hours: kept within 0 to 24 hours.</summary>
    public const string BillableMinutesOutOfRange = "billable-minutes-out-of-range";

    /// <summary>A legacy productive time (<c>HORA_PRODUTIVA</c>) with a fraction of a minute: rounded up to the whole minute.</summary>
    public const string FractionalProductiveMinutes = "fractional-productive-minutes";

    /// <summary>A legacy productive time below zero or over 24 hours: kept within 0 to 24 hours.</summary>
    public const string ProductiveMinutesOutOfRange = "productive-minutes-out-of-range";

    /// <summary>
    /// A legacy productive time above the time worked (LegalDesk 12 allowed it with <c>VALIDA_TEMPO_PRODUTIVO</c> = N): kept as it was;
    /// here a reviewer can only set it within the Worked Time (docs/specs/prebill-review.md §3.11).
    /// </summary>
    public const string ProductiveAboveWorked = "productive-above-worked";

    /// <summary>A legacy narrative longer than 4,000 characters: cut to 4,000.</summary>
    public const string NarrativeTooLong = "narrative-too-long";

    /// <summary>A legacy entry without a narrative (required here): an empty narrative is kept until it is edited.</summary>
    public const string NarrativeMissing = "narrative-missing";

    /// <summary>A legacy billing status this platform does not know (not P, F or W): treated as billed, so the entry is locked.</summary>
    public const string UnknownBillingStatus = "unknown-billing-status";

    /// <summary>
    /// The entry was on a legacy pre-bill still open at the Cutover (LegalDesk 12 <c>FAT_PREFATURA</c> not canceled nor invoiced): it
    /// migrates Unbilled and not on a Pre-bill, so the first batch bills it again (docs/specs/prebill-emission.md §6.3, ADR-0055 §6).
    /// The value names the legacy pre-bill and its situation; the pre-bill itself stays readable in the Legacy Archive.
    /// </summary>
    public const string OnOpenLegacyPrebill = "on-open-legacy-prebill";

    /// <summary>
    /// The Unbilled entry was on a legacy pre-bill already invoiced (or of an unknown situation): it stays locked as on a Pre-bill, so
    /// it is never billed twice; the value names the pre-bill. The firm checks it in the previous system (prebill-emission §6.3).
    /// </summary>
    public const string OnClosedLegacyPrebill = "on-closed-legacy-prebill";

    /// <summary>A legacy approval state this platform does not know (not P, A or R): the entry is Pending, to be reviewed again.</summary>
    public const string UnknownApprovalStatus = "unknown-approval-status";

    /// <summary>
    /// The issues about what the timekeeper recorded, which a valid save of the entry settles. The Billable Time issues
    /// (<see cref="FractionalBillableMinutes"/>, <see cref="BillableMinutesOutOfRange"/>) stay open: only a billing action that
    /// sets the Billable Time settles them (docs/specs/time-review-by-matter.md §6).
    /// </summary>
    public static readonly IReadOnlyCollection<string> TimeEntryRecordCodes =
    [
        FractionalMinutes, ZeroDuration, DurationOver24h, NarrativeTooLong, NarrativeMissing, UnknownBillingStatus, UnknownApprovalStatus,
    ];

    /// <summary>The Billable Time issues, settled by the billing action that sets it (plan step 5).</summary>
    public static readonly IReadOnlyCollection<string> TimeEntryBillableCodes = [FractionalBillableMinutes, BillableMinutesOutOfRange];

    /// <summary>The Productive Time issues, settled by the review action that sets it (<c>set-productive-time</c>).</summary>
    public static readonly IReadOnlyCollection<string> TimeEntryProductiveCodes = [FractionalProductiveMinutes, ProductiveMinutesOutOfRange, ProductiveAboveWorked];

    /// <summary>Another Professional has the same Person (two legacy rows for one person, or a Person merge).</summary>
    public const string SharedPerson = "shared-person";

    /// <summary>The Person is a company or foreign entity, not an individual.</summary>
    public const string PersonNotIndividual = "person-not-individual";

    /// <summary>Months between two legacy history rows with no row: the earlier period was extended over them.</summary>
    public const string HistoryGap = "history-gap";

    /// <summary>Legacy history rows that overlap: the later start wins.</summary>
    public const string HistoryOverlap = "history-overlap";

    /// <summary>The legacy current record differs from its latest history row: the current values start a new period.</summary>
    public const string HistoryCurrentMismatch = "history-current-mismatch";

    /// <summary>A legacy history row whose start month can't be read (not <c>YYYY-MM</c>): the row was left out.</summary>
    public const string HistoryInvalidMonth = "history-invalid-month";

    /// <summary>A legacy history row without a Category: the Professional's current Category was used.</summary>
    public const string HistoryCategoryMissing = "history-category-missing";

    /// <summary>Expected hours per day outside 0–24: limited to that range.</summary>
    public const string InvalidDailyHours = "invalid-daily-hours";

    /// <summary>The legacy end date is before the start date: the start date was used.</summary>
    public const string EndDateBeforeStartDate = "end-date-before-start-date";

    /// <summary>A legacy end date in the future: the Professional is Inactive, as LegalDesk 12 treats any end date.</summary>
    public const string EndDateInFuture = "end-date-in-future";

    /// <summary>A legacy Office (<c>ID_ESCRITORIO</c>) with no migrated Office: the period has none (docs/specs/pilot-fields.md §5).</summary>
    public const string OfficeNotFound = "office-not-found";

    /// <summary>A legacy legal group (<c>ID_GRUPOJURIDICO</c>) with no migrated Practice Group: the period has none.</summary>
    public const string PracticeGroupNotFound = "practice-group-not-found";

    /// <summary>
    /// The legacy Professional has no Office now (<c>CAD_PROFISSIONAL.ID_ESCRITORIO</c>) or in some month of its history (<c>CAD_RESUMOHISTORICO.ID_ESCRITORIO</c>); the value lists them ("current; 2021-05": the start months of the history rows): every Professional Period needs one
    /// (owner, 2026-12-01; ADR-0054 §4); until it is set, those days count the whole-firm and national holidays.
    /// </summary>
    public const string OfficeMissing = "office-missing";

    /// <summary>The legacy Professional has no legal group now or in some month of its history (<c>ID_GRUPOJURIDICO</c>); the value lists them: every period needs one.</summary>
    public const string PracticeGroupMissing = "practice-group-missing";

    /// <summary>A legacy placeholder Professional (<c>VIRTUAL = 'S'</c>) used by managerial allocation.</summary>
    public const string VirtualProfessional = "virtual-professional";

    /// <summary>
    /// A missing Office or Practice Group is settled only when no period of the Professional lacks it any more: a save of other
    /// fields doesn't settle months still without one (owner, 2026-12-01). Past periods are filled with "Corrigir período".
    /// </summary>
    public static async Task ResolveMissingEntriesAsync(IDataIssues issues, Domain.Professional professional, string user, CancellationToken ct)
    {
        var settled = new List<string>();
        if (professional.Periods.All(p => p.OfficeId is not null))
        {
            settled.Add(OfficeMissing);
        }

        if (professional.Periods.All(p => p.PracticeGroupId is not null))
        {
            settled.Add(PracticeGroupMissing);
        }

        if (settled.Count > 0)
        {
            await issues.ResolveAsync(Professional, professional.Id, settled, user, ct);
        }
    }

    /// <summary>
    /// Saving a Professional validly settles the issues about its own fields and history (the User has seen and confirmed
    /// them). A shared Person is settled when at most one active Professional keeps it; a non-individual Person when the
    /// Person is an individual again.
    /// </summary>
    public static async Task ResolveAfterSaveAsync(
        IDataIssues issues, TimeExpenseDbContext db, Domain.Professional professional, PersonSummary? person, string user, CancellationToken ct)
    {
        await issues.ResolveAsync(Professional, professional.Id,
            [HistoryGap, HistoryOverlap, HistoryCurrentMismatch, HistoryInvalidMonth, HistoryCategoryMissing, InvalidDailyHours, VirtualProfessional,
             OfficeNotFound, PracticeGroupNotFound], user, ct);
        await ResolveMissingEntriesAsync(issues, professional, user, ct);
        if (person?.Kind == PersonKinds.Individual)
        {
            await issues.ResolveAsync(Professional, professional.Id, [PersonNotIndividual], user, ct);
        }

        await ResolveSharedPersonAsync(issues, db, professional.PersonId, user, ct);
    }

    /// <summary>A status change sets the end date explicitly, so the legacy end-date issues no longer stand.</summary>
    public static Task ResolveAfterStatusChangeAsync(IDataIssues issues, Guid professionalId, string user, CancellationToken ct) =>
        issues.ResolveAsync(Professional, professionalId, [EndDateBeforeStartDate, EndDateInFuture], user, ct);

    /// <summary>When at most one active Professional holds the Person, none of its Professionals is a duplicate any more.</summary>
    public static async Task ResolveSharedPersonAsync(IDataIssues issues, TimeExpenseDbContext db, Guid personId, string user, CancellationToken ct)
    {
        var holders = await db.Professionals.AsNoTracking().Where(p => p.PersonId == personId)
            .Select(p => new { p.Id, p.Status }).ToListAsync(ct);
        if (holders.Count(h => h.Status == Domain.ProfessionalStatus.Active) <= 1)
        {
            foreach (var holder in holders)
            {
                await issues.ResolveAsync(Professional, holder.Id, [SharedPerson], user, ct);
            }
        }
    }
}

/// <summary>Labels and screen links of Professionals in the Data Issues list (glossary: Data Issue).</summary>
internal sealed class TimeExpenseDataIssueRecords(TimeExpenseDbContext db, IPersonDirectory persons) : IDataIssueRecords
{
    public IReadOnlyCollection<string> Entities { get; } =
        [TimeExpenseDataIssues.Professional, TimeExpenseDataIssues.TimeEntry, TimeExpenseDataIssues.WorkGroup, Preload.ScheduledVacationsPreload.Entity,
            TimeExpenseDataIssues.SharedEntry, TimeExpenseDataIssues.NarrativeShortcut];

    public async Task<IReadOnlyDictionary<Guid, DataIssueRecord>> DescribeAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, DataIssueRecord>();
        if (entity == TimeExpenseDataIssues.NarrativeShortcut)
        {
            foreach (var chunk in recordIds.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
            {
                foreach (var s in await db.NarrativeShortcuts.AsNoTracking().Where(s => chunk.Contains(s.Id)).Select(s => new { s.Id, s.Abbreviation }).ToListAsync(ct))
                {
                    result[s.Id] = new(s.Abbreviation, "/time-entries/narrative-shortcuts");
                }
            }

            return result;
        }

        if (entity == TimeExpenseDataIssues.SharedEntry)
        {
            foreach (var chunk in recordIds.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
            {
                var offers = await (from o in db.SharedEntries.AsNoTracking()
                                    join e in db.TimeEntries.AsNoTracking() on o.SourceEntryId equals e.Id
                                    join p in db.Professionals.AsNoTracking() on o.ColleagueProfessionalId equals p.Id
                                    where chunk.Contains(o.Id)
                                    select new { o.Id, e.WorkedOn, p.Initials }).ToListAsync(ct);
                foreach (var o in offers)
                {
                    result[o.Id] = new($"{o.WorkedOn:yyyy-MM-dd} · {o.Initials}", "/time-entries/shared");
                }
            }

            return result;
        }

        if (entity == TimeExpenseDataIssues.WorkGroup)
        {
            foreach (var chunk in recordIds.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
            {
                foreach (var g in await db.WorkGroups.AsNoTracking().Where(g => chunk.Contains(g.Id)).Select(g => new { g.Id, g.Name }).ToListAsync(ct))
                {
                    result[g.Id] = new(g.Name, $"/work-groups/{g.Id}");
                }
            }

            return result;
        }

        if (entity == Preload.ScheduledVacationsPreload.Entity)
        {
            foreach (var chunk in recordIds.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
            {
                var rows = await db.ScheduledVacations.AsNoTracking().Where(v => chunk.Contains(v.Id))
                    .Select(v => new { v.Id, v.From, v.To, v.ProfessionalId }).ToListAsync(ct);
                var ids = rows.Select(v => v.ProfessionalId).Distinct().ToList();
                var initials = await db.Professionals.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Initials, ct);
                foreach (var v in rows)
                {
                    result[v.Id] = new($"{v.From:yyyy-MM-dd} – {v.To:yyyy-MM-dd} · {initials.GetValueOrDefault(v.ProfessionalId)}",
                        $"/time-entries/vacations?professionalId={v.ProfessionalId}");
                }
            }

            return result;
        }

        if (entity == TimeExpenseDataIssues.TimeEntry)
        {
            foreach (var chunk in recordIds.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
            {
                var entries = await db.TimeEntries.AsNoTracking().Where(e => chunk.Contains(e.Id))
                    .Select(e => new { e.Id, e.WorkedOn, e.ProfessionalId }).ToListAsync(ct);
                var professionalIds = entries.Select(e => e.ProfessionalId).Distinct().ToList();
                var initials = await db.Professionals.AsNoTracking().Where(p => professionalIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Initials, ct);
                foreach (var e in entries)
                {
                    result[e.Id] = new($"{e.WorkedOn:yyyy-MM-dd} · {initials.GetValueOrDefault(e.ProfessionalId)}", $"/time-entries?entry={e.Id}");
                }
            }

            return result;
        }

        if (entity != TimeExpenseDataIssues.Professional)
        {
            return result;
        }

        foreach (var chunk in recordIds.Chunk(500)) // Oracle allows at most 1,000 values in an IN list
        {
            var rows = await db.Professionals.AsNoTracking().Where(p => chunk.Contains(p.Id))
                .Select(p => new { p.Id, p.Initials, p.PersonId }).ToListAsync(ct);
            var names = await persons.GetAsync(rows.Select(r => r.PersonId).ToList(), ct);
            foreach (var p in rows)
            {
                var name = names.TryGetValue(p.PersonId, out var person) ? person.Name : "";
                result[p.Id] = new($"{p.Initials} · {name}", $"/professionals/{p.Id}");
            }
        }

        return result;
    }

    public async Task OpenIssuesChangedAsync(string entity, IReadOnlyDictionary<Guid, int> openIssues, CancellationToken ct)
    {
        if (entity == TimeExpenseDataIssues.TimeEntry)
        {
            foreach (var group in openIssues.GroupBy(r => r.Value))
            {
                foreach (var chunk in group.Select(r => r.Key).Chunk(500))
                {
                    var count = group.Key;
                    // Only the rows whose count differs: a Pre-load re-run syncs every migrated entry, and most keep their count.
                    await db.TimeEntries.Where(e => chunk.Contains(e.Id) && e.OpenDataIssues != count).ExecuteUpdateAsync(s => s.SetProperty(e => e.OpenDataIssues, count), ct);
                }
            }

            return;
        }

        if (entity != TimeExpenseDataIssues.Professional)
        {
            return;
        }

        foreach (var group in openIssues.GroupBy(r => r.Value))
        {
            foreach (var chunk in group.Select(r => r.Key).Chunk(500))
            {
                var count = group.Key;
                await db.Professionals.Where(p => chunk.Contains(p.Id) && p.OpenDataIssues != count).ExecuteUpdateAsync(s => s.SetProperty(p => p.OpenDataIssues, count), ct);
            }
        }
    }
}
