using System.Globalization;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Notifications.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Shared Entries (glossary; docs/specs/timesheet-productivity.md §3.10; LegalDesk 12 <c>FAT_TIMESHEETVINCULADO</c>,
/// TimesheetViewsController.cs:173-376, TimesheetVinculadoViewsController.cs:46-130). Whoever may change an entry offers it to
/// colleagues with a sign-in; each is notified, and accepts (their own entry is created, under every rule), edits and accepts
/// (their entry never follows the source), or rejects. A pending offer shows the source as it is now.
/// </summary>
internal sealed class SharedEntryService(
    TimeExpenseDbContext db, TimeEntryService entries, INotifications notifications, LegalDesk.Platform.DataIssues.Contracts.IDataIssues dataIssues, TimeExpenseClock clock)
{
    public const string SharedKind = "time-entries.shared";

    /// <summary>The offerer's notice that a source change could not reach a colleague's accepted entry (spec §3.10, "Sync after acceptance").</summary>
    public const string SyncRefusedKind = "time-entries.shared-sync-refused";

    /// <summary>Each offer's notice links to the inbox with its own id, so it can be taken back when the offer leaves Pending.</summary>
    public static string Link(Guid offerId) => $"/time-entries/shared?offer={offerId:N}";
    public const int MaxBulk = 50;

    public async Task<Outcome<IReadOnlyList<SharedEntryView>>> OfferAsync(Guid entryId, IReadOnlyList<ShareInput> colleagues, Actor actor, CancellationToken ct)
    {
        if (await entries.SourceAsync(entryId, actor, ct) is not { } source)
        {
            return Outcome<IReadOnlyList<SharedEntryView>>.Missing();
        }

        if (!await entries.MayRecordForAsync(actor, source.ProfessionalId, source.WorkedOn, ct))
        {
            return new(default, [new("professionalId", "not-your-professional", "Only who may change this entry shares it.")], Forbidden: true);
        }

        var ids = colleagues.Select(c => c.ProfessionalId).OfType<Guid>().Distinct().ToList();
        // Under the entry's Professional's lock: two offers of the same entry at once can't both add the same colleague.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await entries.LockForReviewAsync([source.ProfessionalId], ct);
        var existing = await db.SharedEntries.Where(s => s.SourceEntryId == entryId).ToListAsync(ct);
        var problems = new List<FieldProblem>();
        if (colleagues.Count == 0 || colleagues.Any(c => c.ProfessionalId is null))
        {
            problems.Add(new("colleagues", "required", "Choose the colleagues."));
        }

        if (existing.Count(s => s.Status is SharedEntryStatus.Pending or SharedEntryStatus.Accepted) + ids.Count(id => existing.All(s => s.ColleagueProfessionalId != id)) > SharedEntry.MaxPerEntry)
        {
            problems.Add(new("colleagues", "too-many", $"Share an entry with at most {SharedEntry.MaxPerEntry} colleagues.",
                new Dictionary<string, string> { ["max"] = SharedEntry.MaxPerEntry.ToString(CultureInfo.InvariantCulture) }));
        }

        var people = await db.Professionals.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        foreach (var id in ids)
        {
            if (id == source.ProfessionalId)
            {
                problems.Add(new("colleagues", "share-with-self", "The entry is already this Professional's."));
            }
            else if (!people.TryGetValue(id, out var p) || p.Status != ProfessionalStatus.Active)
            {
                problems.Add(new("colleagues", "professional-inactive", "Only active Professionals get shared entries."));
            }
            else if (p.Login is null)
            {
                // LegalDesk 12: "O profissional {sigla} ainda não é usuário do sistema" (manual-advogado, Timesheet Lançamento).
                problems.Add(new("colleagues", "professional-has-no-user", $"{p.Initials} has no sign-in yet.", new Dictionary<string, string> { ["initials"] = p.Initials }));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<IReadOnlyList<SharedEntryView>>.Invalid(problems);
        }

        var now = clock.Now;
        var added = new List<SharedEntry>();
        foreach (var c in colleagues.DistinctBy(c => c.ProfessionalId))
        {
            var id = c.ProfessionalId!.Value;
            if (existing.Any(s => s.ColleagueProfessionalId == id && s.Status is SharedEntryStatus.Pending or SharedEntryStatus.Accepted))
            {
                continue; // already offered: nothing new
            }

            var offer = SharedEntry.Offer(entryId, id, c.SyncTime ?? true, c.SyncNarrative ?? true, actor.Login, now);
            db.SharedEntries.Add(offer);
            added.Add(offer);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        var offeredBy = await db.Professionals.AsNoTracking().Where(p => p.Id == source.ProfessionalId).Select(p => p.Initials).FirstAsync(ct);
        foreach (var offer in added)
        {
            // Only who offered and the day: never the Matter or the narrative in a notification (ADR-0048 §7).
            await notifications.NotifyAsync(new Notice(people[offer.ColleagueProfessionalId].Login!, SharedKind, new Dictionary<string, string>
            {
                ["offeredBy"] = offeredBy,
                ["day"] = source.WorkedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            }, Link(offer.Id)), ct);
        }

        return Outcome<IReadOnlyList<SharedEntryView>>.Ok(await ViewsAsync([.. existing, .. added], actor, ct));
    }

    public async Task<Outcome<IReadOnlyList<SharedEntryView>>> OfferedAsync(Guid entryId, Actor actor, CancellationToken ct)
    {
        if (await entries.SourceAsync(entryId, actor, ct) is null)
        {
            return Outcome<IReadOnlyList<SharedEntryView>>.Missing();
        }

        var offers = await db.SharedEntries.AsNoTracking().Where(s => s.SourceEntryId == entryId).OrderBy(s => s.OfferedAt).ToListAsync(ct);
        return Outcome<IReadOnlyList<SharedEntryView>>.Ok(await ViewsAsync(offers, actor, ct));
    }

    /// <summary>Withdraws a pending offer (the colleague was removed from the entry); an accepted one stays (TimesheetViewsController.cs:347-376).</summary>
    public async Task<Outcome<SharedEntryView>> WithdrawAsync(Guid entryId, Guid colleagueId, Actor actor, CancellationToken ct)
    {
        if (await entries.SourceAsync(entryId, actor, ct) is not { } source
            || await db.SharedEntries.FirstOrDefaultAsync(s => s.SourceEntryId == entryId && s.ColleagueProfessionalId == colleagueId && s.Status == SharedEntryStatus.Pending, ct) is not { } offer)
        {
            return Outcome<SharedEntryView>.Missing();
        }

        if (!await entries.MayRecordForAsync(actor, source.ProfessionalId, source.WorkedOn, ct))
        {
            return new(default, [new("professionalId", "not-your-professional", "Only who may change this entry shares it.")], Forbidden: true);
        }

        offer.Withdraw(clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<SharedEntryView>.Conflict(); // the colleague answered at the same moment
        }

        await NoticeGoneAsync(notifications, db, [offer], ct);
        return Outcome<SharedEntryView>.Ok((await ViewsAsync([offer], actor, ct))[0]);
    }

    /// <summary>The colleague's inbox: the offers to the User's own Professional (or <paramref name="professionalId"/>, for whoever records for them).</summary>
    public async Task<Outcome<SharedInbox>> InboxAsync(Guid? professionalId, SharedEntryStatus? status, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        if ((professionalId ?? await entries.OwnProfessionalAsync(actor, ct)) is not { } pid || !await entries.MayRecordForAsync(actor, pid, clock.Today, ct))
        {
            return Outcome<SharedInbox>.Missing();
        }

        var size = Math.Clamp(pageSize, 1, 200);
        var query = db.SharedEntries.AsNoTracking().Where(s => s.ColleagueProfessionalId == pid);
        var counts = await query.GroupBy(s => s.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var page = query.Where(s => s.Status == (status ?? SharedEntryStatus.Pending));
        if (Cursor(after) is { } cursor)
        {
            page = page.Where(s => s.OfferedAt < cursor.At || (s.OfferedAt == cursor.At && s.Id.CompareTo(cursor.Id) < 0));
        }

        var rows = await page.OrderByDescending(s => s.OfferedAt).ThenByDescending(s => s.Id).Take(size + 1).ToListAsync(ct);
        var next = rows.Count > size ? $"{rows[size - 1].OfferedAt.UtcTicks}_{rows[size - 1].Id:N}" : null;
        return Outcome<SharedInbox>.Ok(new SharedInbox(await ViewsAsync(rows.Take(size).ToList(), actor, ct),
            counts.ToDictionary(c => c.Key.ToString(), c => c.Count), next));
    }

    /// <summary>
    /// Accepts an offer: the colleague's own entry, from the source as it is now (same Matter, Activity Type, day, time, narrative
    /// and note; LegalDesk 12 AcceptSharedTS, TimesheetVinculadoViewsController.cs:75-91), or with the colleague's <paramref name="edits"/>.
    /// </summary>
    public async Task<Outcome<SharedEntryView>> AcceptAsync(Guid id, int version, AcceptInput? edits, Actor actor, CancellationToken ct)
    {
        var accepted = await AcceptOneAsync(id, version, edits, actor, quiet: false, ct);
        if (accepted.Value is not { } offer)
        {
            return new(default, accepted.Problems, accepted.NotFound, accepted.Stale, accepted.Forbidden);
        }

        await NoticeGoneAsync(notifications, db, [offer], ct);
        return Outcome<SharedEntryView>.Ok((await ViewsAsync([offer], actor, ct))[0]);
    }

    /// <summary>
    /// The colleague's entry and the answer, in one transaction. <paramref name="quiet"/> (bulk accept): the entry is created
    /// without building its view, and the batch's reference data is read once (<see cref="TimeEntryService.Batch"/>).
    /// </summary>
    private async Task<Outcome<SharedEntry>> AcceptOneAsync(Guid id, int version, AcceptInput? edits, Actor actor, bool quiet, CancellationToken ct)
    {
        if (await AnswerableAsync(id, version, actor, ct) is not { } found)
        {
            var refused = await RefusalAsync(id, version, actor, ct);
            return new(default, refused.Problems, refused.NotFound, refused.Stale, refused.Forbidden);
        }

        var (offer, source) = found;
        var input = new TimeEntryInput(offer.ColleagueProfessionalId, source.MatterId, edits?.ActivityTypeId ?? source.ActivityTypeId, source.WorkedOn,
            edits?.Minutes ?? source.WorkedMinutes, edits?.Narrative ?? source.Narrative, source.Note, null,
            Ebilling: edits?.Ebilling ?? EbillingInput.Of(source.Ebilling));
        // One transaction for the colleague's entry and the answer (TimeEntryService joins it): a concurrent answer to the same
        // offer fails on its version and rolls the new entry back, so an offer never yields two entries.
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var created = quiet ? await entries.CreateQuietAsync(input, actor, ct) : await entries.CreateAsync(input, actor, ct);
            if (created.Value is not { } entry)
            {
                return new(default, created.Problems, Forbidden: created.Forbidden);
            }

            offer.Accept(entry.Id, entry.Version, edited: edits is not null, actor.Login, clock.Now);
            try
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear();
                return Outcome<SharedEntry>.Conflict();
            }
        }

        if (offer.LegacyId is not null)
        {
            await dataIssues.ResolveAsync(TimeExpenseDataIssues.SharedEntry, offer.Id, null, actor.Login, ct); // answered: a migrated status is settled
        }

        return Outcome<SharedEntry>.Ok(offer);
    }

    public async Task<Outcome<SharedEntryView>> RejectAsync(Guid id, int version, string? note, Actor actor, CancellationToken ct)
    {
        if (await AnswerableAsync(id, version, actor, ct) is not { } found)
        {
            return await RefusalAsync(id, version, actor, ct);
        }

        if (note?.Length > SharedEntry.NoteMaxLength)
        {
            return Outcome<SharedEntryView>.Invalid("note", "too-long", "The note is too long.");
        }

        found.Offer.Reject(note, actor.Login, clock.Now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<SharedEntryView>.Conflict(); // answered at the same moment by someone else
        }

        if (found.Offer.LegacyId is not null)
        {
            await dataIssues.ResolveAsync(TimeExpenseDataIssues.SharedEntry, found.Offer.Id, null, actor.Login, ct);
        }
        await NoticeGoneAsync(notifications, db, [found.Offer], ct);
        return Outcome<SharedEntryView>.Ok((await ViewsAsync([found.Offer], actor, ct))[0]);
    }

    /// <summary>Accepts up to <see cref="MaxBulk"/> offers as they are, each on its own.</summary>
    public async Task<Outcome<IReadOnlyList<BulkAnswer>>> AcceptManyAsync(IReadOnlyList<VersionedId> items, Actor actor, CancellationToken ct)
    {
        if (items.Count > MaxBulk)
        {
            return Outcome<IReadOnlyList<BulkAnswer>>.Invalid([new("items", "too-many", $"At most {MaxBulk} at a time.",
                new Dictionary<string, string> { ["max"] = MaxBulk.ToString(CultureInfo.InvariantCulture) })]);
        }

        var answers = new List<BulkAnswer>();
        var accepted = new List<SharedEntry>();
        using var batch = entries.Batch(); // the Professional, Matters, Activity Types and Cut-off read once for all
        foreach (var item in items)
        {
            try
            {
                var outcome = await AcceptOneAsync(item.Id, item.Version, null, actor, quiet: true, ct);
                if (outcome.Value is { } offer)
                {
                    accepted.Add(offer);
                }

                answers.Add(new BulkAnswer(item.Id, outcome.Value is not null, outcome.Stale ? "conflict" : outcome.NotFound ? "not-found" : outcome.Problems.FirstOrDefault()?.Code));
            }
            catch (Exception e) when (e is DbUpdateException or System.Data.Common.DbException)
            {
                // A constraint, a lock timeout or a deadlock: this offer only (its transaction rolled back); the others go on.
                db.ChangeTracker.Clear();
                answers.Add(new BulkAnswer(item.Id, false, "conflict"));
            }
        }

        await NoticeGoneAsync(notifications, db, accepted, ct); // the answered offers' notices, at once
        return Outcome<IReadOnlyList<BulkAnswer>>.Ok(answers);
    }

    /// <summary>A Pending offer at <paramref name="version"/>, with its source, that the actor may answer (the colleague or whoever records for them).</summary>
    private async Task<(SharedEntry Offer, TimeEntry Source)?> AnswerableAsync(Guid id, int version, Actor actor, CancellationToken ct)
    {
        var offer = await db.SharedEntries.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (offer is null || offer.Version != version || offer.Status != SharedEntryStatus.Pending
            || !await entries.MayRecordForAsync(actor, offer.ColleagueProfessionalId, clock.Today, ct))
        {
            return null;
        }

        var source = await db.TimeEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == offer.SourceEntryId, ct);
        return source is null ? null : (offer, source);
    }

    private async Task<Outcome<SharedEntryView>> RefusalAsync(Guid id, int version, Actor actor, CancellationToken ct)
    {
        var offer = await db.SharedEntries.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (offer is null || !await entries.MayRecordForAsync(actor, offer.ColleagueProfessionalId, clock.Today, ct))
        {
            return Outcome<SharedEntryView>.Missing();
        }

        if (offer.Version != version)
        {
            return Outcome<SharedEntryView>.Conflict();
        }

        return offer.Status == SharedEntryStatus.Pending
            ? Outcome<SharedEntryView>.Invalid("id", "source-deleted", "The shared entry was deleted.") // LegalDesk 12: "O timesheet de origem foi excluído"
            : Outcome<SharedEntryView>.Invalid("id", "already-answered", "This shared entry was already answered.");
    }

    /// <summary>Each offer with the source as it is now (a pending offer shows the current values, as LegalDesk 12 did).</summary>
    private async Task<IReadOnlyList<SharedEntryView>> ViewsAsync(IReadOnlyList<SharedEntry> offers, Actor actor, CancellationToken ct)
    {
        var sourceIds = offers.Select(o => o.SourceEntryId).Distinct().ToList();
        var sources = await db.TimeEntries.AsNoTracking().Where(e => sourceIds.Contains(e.Id)).ToListAsync(ct);
        var views = (await entries.ViewsOfAsync(sources, actor, ct)).ToDictionary(v => v.Id);
        var colleagueIds = offers.Select(o => o.ColleagueProfessionalId).Distinct().ToList();
        var initials = await db.Professionals.AsNoTracking().Where(p => colleagueIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Initials, ct);
        return offers.Select(o => new SharedEntryView(o.Id, o.Version, o.Status, o.ColleagueProfessionalId, initials.GetValueOrDefault(o.ColleagueProfessionalId) ?? "",
            o.SyncTime, o.SyncNarrative, o.ColleagueEntryId, o.OfferedBy, o.OfferedAt, o.AnsweredBy, o.AnsweredAt, o.RejectionNote,
            views.GetValueOrDefault(o.SourceEntryId))).ToList();
    }

    /// <summary>Takes back the bell notices of offers that left Pending (LegalDesk 12 removed its "shared-ts", TsVinculadosNotificacao.cs:109-128).</summary>
    internal static async Task NoticeGoneAsync(INotifications notifications, TimeExpenseDbContext db, IReadOnlyCollection<SharedEntry> offers, CancellationToken ct)
    {
        if (offers.Count == 0)
        {
            return;
        }

        var ids = offers.Select(o => o.ColleagueProfessionalId).Distinct().ToList();
        var logins = await db.Professionals.AsNoTracking().Where(p => ids.Contains(p.Id) && p.Login != null).ToDictionaryAsync(p => p.Id, p => p.Login!, ct);
        foreach (var offer in offers)
        {
            if (logins.TryGetValue(offer.ColleagueProfessionalId, out var login))
            {
                await notifications.WithdrawAsync(login, SharedKind, Link(offer.Id), ct);
            }
        }
    }

    private static (DateTimeOffset At, Guid Id)? Cursor(string? after)
    {
        var parts = after?.Split('_');
        return parts is [var ticks, var id] && long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out var t) && Guid.TryParse(id, out var g)
            ? (new DateTimeOffset(t, TimeSpan.Zero), g)
            : null;
    }
}

/// <summary>
/// Keeps accepted Shared Entries in step with their source (docs/specs/timesheet-productivity.md §3.10; TSVinculadosSync.cs:118-181):
/// while the colleague's entry is unchanged since the offer last wrote it and still Pending approval, the source's new time and
/// narrative (per flag) are saved into it through the entry's own rules; once the colleague changes it, or it is approved or
/// rejected, or the source moves to another day, it follows no more. Deleting the source withdraws its pending offers; deleting
/// the colleague's entry withdraws its offer. Never loops back.
/// </summary>
internal sealed class SharedEntrySync(TimeExpenseDbContext db, IServiceProvider services, INotifications notifications, TimeExpenseClock clock) : IEntryChangeHandler
{

    private bool _syncing;

    public async Task UpdatedAsync(TimeEntry entry, DateOnly dayBefore, CancellationToken ct)
    {
        if (_syncing)
        {
            return;
        }

        // The colleague changed their own entry: it stops following the source.
        foreach (var mine in await db.SharedEntries.Where(s => s.ColleagueEntryId == entry.Id && (s.SyncTime || s.SyncNarrative)).ToListAsync(ct))
        {
            mine.StopSync();
        }

        var offers = await db.SharedEntries.Where(s => s.SourceEntryId == entry.Id && s.Status == SharedEntryStatus.Accepted && (s.SyncTime || s.SyncNarrative)).ToListAsync(ct);
        var service = services.GetRequiredService<TimeEntryService>();
        var refused = new List<(SharedEntry Offer, TimeEntry Colleague)>();
        foreach (var offer in offers)
        {
            var colleague = offer.ColleagueEntryId is { } cid ? await db.TimeEntries.AsNoTracking().FirstOrDefaultAsync(e => e.Id == cid, ct) : null;
            if (colleague is null || entry.WorkedOn != dayBefore || colleague.Version != offer.ColleagueEntryVersion || colleague.ApprovalStatus != ApprovalStatus.Pending)
            {
                offer.StopSync(); // moved, changed by its owner, approved or rejected (LegalDesk 12 also stops on a move, TimesheetViewsController.cs:660-682)
                continue;
            }

            var input = new TimeEntryInput(colleague.ProfessionalId, colleague.MatterId, colleague.ActivityTypeId, colleague.WorkedOn,
                offer.SyncTime ? entry.WorkedMinutes : colleague.WorkedMinutes, offer.SyncNarrative ? entry.Narrative : colleague.Narrative, colleague.Note, null,
                Ebilling: EbillingInput.Of(colleague.Ebilling));
            _syncing = true;
            try
            {
                var saved = await service.UpdateForSharedSyncAsync(offer.Id, colleague.Version, input, ct);
                if (saved.Value is { } view)
                {
                    offer.Synced(view.Version);
                }
                else
                {
                    refused.Add((offer, colleague)); // left as it was (a closed period, a blocked Matter, a daily limit): the offerer is told
                }
            }
            catch (Exception e) when (e is DbUpdateException or System.Data.Common.DbException)
            {
                // A lock timeout or a concurrent change of the colleague's entry: this offer only. Its half-made changes are dropped
                // (the offers' own changes stay tracked), and the offerer is told as for a refusal.
                foreach (var stale in db.ChangeTracker.Entries().Where(x => x.Entity is not SharedEntry && x.State != EntityState.Unchanged).ToList())
                {
                    stale.State = EntityState.Detached;
                }

                refused.Add((offer, colleague));
            }
            finally
            {
                _syncing = false;
            }
        }

        await db.SaveChangesAsync(ct);
        if (refused.Count == 0)
        {
            return;
        }

        // Who offered hears which colleague's entry kept its old values, and the day: never the Matter or the narrative (ADR-0048 §7).
        var ids = refused.Select(r => r.Colleague.ProfessionalId).Distinct().ToList();
        var initials = await db.Professionals.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Initials, ct);
        foreach (var (offer, colleague) in refused)
        {
            await notifications.NotifyAsync(new Notice(offer.OfferedBy, SharedEntryService.SyncRefusedKind, new Dictionary<string, string>
            {
                ["colleague"] = initials.GetValueOrDefault(colleague.ProfessionalId) ?? "",
                ["day"] = colleague.WorkedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            }, $"/time-entries?entry={entry.Id}"), ct);
        }
    }

    public async Task DeletedAsync(Guid entryId, CancellationToken ct)
    {
        var now = clock.Now;
        var gone = await db.SharedEntries.Where(s => (s.SourceEntryId == entryId && s.Status == SharedEntryStatus.Pending)
            || (s.ColleagueEntryId == entryId && s.Status == SharedEntryStatus.Accepted)).ToListAsync(ct);
        foreach (var offer in gone)
        {
            offer.Withdraw(now);
        }

        await db.SaveChangesAsync(ct);
        await SharedEntryService.NoticeGoneAsync(notifications, db, gone.Where(o => o.AnsweredBy is null).ToList(), ct); // the pending ones' notices
    }
}

/// <summary>Told after a Time Entry is saved or deleted (Shared Entries keep in step).</summary>
internal interface IEntryChangeHandler
{
    Task UpdatedAsync(TimeEntry entry, DateOnly dayBefore, CancellationToken ct);

    Task DeletedAsync(Guid entryId, CancellationToken ct);
}

public sealed record ShareInput(Guid? ProfessionalId, bool? SyncTime, bool? SyncNarrative);

public sealed record AcceptInput(Guid? ActivityTypeId, int? Minutes, string? Narrative, EbillingInput? Ebilling);

public sealed record VersionedId(Guid Id, int Version);

public sealed record BulkAnswer(Guid Id, bool Ok, string? Code);

public sealed record SharedEntryView(
    Guid Id, int Version, SharedEntryStatus Status, Guid ColleagueProfessionalId, string ColleagueInitials, bool SyncTime, bool SyncNarrative,
    Guid? ColleagueEntryId, string OfferedBy, DateTimeOffset OfferedAt, string? AnsweredBy, DateTimeOffset? AnsweredAt, string? RejectionNote,
    TimeEntryView? Source);

public sealed record SharedInbox(IReadOnlyList<SharedEntryView> Items, IReadOnlyDictionary<string, int> Counts, string? Next);
