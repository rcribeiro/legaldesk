using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The Timesheet's Matter picker (docs/specs/matter-search.md): Recent, Favourites and My Matters of the Professional whose
/// time is recorded (as in LegalDesk 12, a secretary recording for a lawyer sees the lawyer's), Legal's search with those
/// boosted, and whether each Matter can take an entry on the day.
/// </summary>
internal sealed class MatterLookupService(TimeExpenseDbContext db, IMatterSearch search, TimeExpenseClock clock, IWorkGroupDirectory workGroups)
{
    /// <summary>Recent covers this many days (product owner, 2026-11-30; LegalDesk 12: 30).</summary>
    public const int RecentDays = 60;

    /// <summary>Each group of the empty box shows at most this many Matters.</summary>
    public const int GroupSize = 10;

    /// <summary>How many Recent Matters boost a search (more than the group shows, still a bounded list).</summary>
    private const int RecentBoost = 100;

    public async Task<LookupOutcome> LookupAsync(MatterLookupQuery query, Actor actor, CancellationToken ct)
    {
        var own = await TimeEntryScope.OwnProfessionalIdAsync(db, actor.Login, ct);
        var professionalId = query.ProfessionalId ?? own;
        var workedOn = query.WorkedOn ?? clock.Today;
        if (professionalId is { } pid && pid != own && !TimeEntryScope.SeesAll(actor.Permissions) && !await MayRecordForAsync(actor, pid, workedOn, ct))
        {
            return LookupOutcome.Forbidden;
        }

        var closedExempt = actor.Can(Permissions.TimeEntriesClosedMatter);
        IReadOnlyList<Guid> recent = [], favorites = [], mine = [];
        if (professionalId is { } p)
        {
            recent = await RecentAsync(p, RecentBoost, ct);
            favorites = await db.FavoriteMatters.AsNoTracking().Where(f => f.ProfessionalId == p).Select(f => f.MatterId).ToListAsync(ct);
            mine = await search.OfProfessionalAsync(p, RecentBoost, ct);
        }

        var favoriteSet = favorites.ToHashSet();
        LookupItem Item(MatterSearchHit h) => LookupItem.From(h, favoriteSet.Contains(h.Matter.Id), workedOn, closedExempt);
        var text = query.Text?.Trim() ?? "";
        if (text.Length == 0 && query.ClientId is null)
        {
            // The empty box: three groups of at most 10; inactive Matters are never listed.
            var hits = (await search.HitsAsync(recent.Take(GroupSize).Concat(favorites).Concat(mine.Take(GroupSize)).Distinct().ToList(), ct))
                .Where(h => h.Matter.Active).ToDictionary(h => h.Matter.Id);
            List<LookupItem> Group(IEnumerable<Guid> ids) => ids.Where(hits.ContainsKey).Select(id => Item(hits[id])).Take(GroupSize).ToList();
            return new(new LookupResponse(
                Group(recent.Take(GroupSize)),
                Group(favorites.Where(hits.ContainsKey).OrderBy(id => hits[id].Matter.Title, StringComparer.CurrentCulture)),
                Group(mine.Take(GroupSize)),
                [], false, null, [], 0, professionalId is not null));
        }

        var result = await search.SearchAsync(new MatterSearch(text, query.ClientId, query.Limit ?? 20, [recent, favorites, mine], actor.Can(Permissions.PersonsViewTaxIds)), ct);
        return new(new LookupResponse([], [], [], result.Items.Select(Item).ToList(), result.More, result.Client, result.Clients, result.ClientCount,
            professionalId is not null));
    }

    /// <summary>
    /// The Matters a Professional recorded time on in the last 60 days, latest first: one grouped read of that Professional's
    /// entries in the window, through time_entry(professional_id, worked_on).
    /// </summary>
    public async Task<IReadOnlyList<Guid>> RecentAsync(Guid professionalId, int limit, CancellationToken ct)
    {
        var from = clock.Today.AddDays(-RecentDays);
        return await db.TimeEntries.AsNoTracking().Where(e => e.ProfessionalId == professionalId && e.WorkedOn >= from)
            .GroupBy(e => e.MatterId)
            .Select(g => new { MatterId = g.Key, Day = g.Max(e => e.WorkedOn), At = g.Max(e => e.CreatedAt) })
            .OrderByDescending(g => g.Day).ThenByDescending(g => g.At).Take(limit)
            .Select(g => g.MatterId).ToListAsync(ct);
    }

    private Task LockProfessionalAsync(Guid professionalId, CancellationToken ct) =>
        db.IsOracle()
            ? db.Database.ExecuteSqlAsync($"SELECT ID FROM PROFESSIONAL WHERE ID = {professionalId} FOR UPDATE", ct)
            : db.Database.ExecuteSqlAsync($"SELECT id FROM professional WHERE id = {professionalId} FOR UPDATE", ct);

    /// <summary>
    /// Whether the actor may record time for <paramref name="professionalId"/> on <paramref name="day"/>, as the Timesheet form
    /// would: <c>record-for-others</c> for anyone; or <c>record</c> and <c>edit-team</c> with the Work Group's record right
    /// (ADR-0036 §11, ADR-0043). The Matter picker then searches for them.
    /// </summary>
    private async Task<bool> MayRecordForAsync(Actor actor, Guid professionalId, DateOnly day, CancellationToken ct) =>
        actor.Can(Permissions.TimeEntriesRecordForOthers)
        || (actor.Can(Permissions.TimeEntriesRecord) && actor.Can(Permissions.TimeEntriesEditTeam)
            && await workGroups.CanAsync(actor.Login, WorkGroupRight.Record, professionalId, WorkGroupPurpose.TimeEntries, day, ct));

    /// <summary>Stars or un-stars a Matter for a Professional; whoever may record time for the Professional may do it.</summary>
    public async Task<FavoriteOutcome> SetFavoriteAsync(Guid professionalId, Guid matterId, bool favorite, Actor actor, CancellationToken ct)
    {
        var mayRecord = (actor.Can(Permissions.TimeEntriesRecord) && await TimeEntryScope.OwnProfessionalIdAsync(db, actor.Login, ct) == professionalId)
            || await MayRecordForAsync(actor, professionalId, clock.Today, ct);
        if (!mayRecord)
        {
            return FavoriteOutcome.Forbidden;
        }

        if (!await db.Professionals.AnyAsync(p => p.Id == professionalId, ct) || (await search.HitsAsync([matterId], ct)).Count == 0)
        {
            return FavoriteOutcome.NotFound;
        }

        // Under the Professional's row lock, so two stars at once can't pass the limit of 100 together.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProfessionalAsync(professionalId, ct);
        var existing = await db.FavoriteMatters.FirstOrDefaultAsync(f => f.ProfessionalId == professionalId && f.MatterId == matterId, ct);
        if (favorite && existing is null)
        {
            if (await db.FavoriteMatters.CountAsync(f => f.ProfessionalId == professionalId, ct) >= FavoriteMatter.MaxPerProfessional)
            {
                return FavoriteOutcome.TooMany;
            }

            db.FavoriteMatters.Add(new FavoriteMatter(professionalId, matterId, clock.Now));
            await db.SaveChangesAsync(ct);
        }
        else if (!favorite && existing is not null)
        {
            db.FavoriteMatters.Remove(existing);
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return FavoriteOutcome.Done;
    }
}

internal sealed record MatterLookupQuery(Guid? ProfessionalId, DateOnly? WorkedOn, string? Text, Guid? ClientId, int? Limit);

internal sealed record LookupOutcome(LookupResponse? Response, bool IsForbidden = false)
{
    public static readonly LookupOutcome Forbidden = new(null, true);
}

internal enum FavoriteOutcome
{
    Done,
    Forbidden,
    NotFound,
    TooMany,
}

/// <summary>
/// The picker's answer. Empty box: <see cref="Recent"/>, <see cref="Favorites"/> and <see cref="Mine"/>. Typed text or a
/// Client: <see cref="Items"/>, best first. <see cref="FavoritesAllowed"/>: there is a Professional to star Matters for.
/// </summary>
internal sealed record LookupResponse(
    IReadOnlyList<LookupItem> Recent, IReadOnlyList<LookupItem> Favorites, IReadOnlyList<LookupItem> Mine,
    IReadOnlyList<LookupItem> Items, bool More, ClientSummary? Client, IReadOnlyList<ClientSummary> Clients, int ClientCount, bool FavoritesAllowed);

/// <summary>
/// A Matter in the picker. <see cref="Unavailable"/>: why it can't take an entry on the day (<c>time-entries-blocked</c>, or
/// <c>closed</c> when the day is after its close date and the User's Profile has no exemption), listed but disabled.
/// </summary>
internal sealed record LookupItem(
    Guid Id, string Code, string Number, string Title, Guid ClientId, string ClientCode, string ClientName, bool Closed, DateOnly? ClosedOn,
    bool TimeEntriesBlocked, bool ExactCode, bool Favorite, string? Unavailable)
{
    public static LookupItem From(MatterSearchHit hit, bool favorite, DateOnly workedOn, bool closedExempt)
    {
        var m = hit.Matter;
        var unavailable = m.TimeEntriesBlocked ? "time-entries-blocked"
            : m.Closed && m.ClosedOn is { } closedOn && workedOn > closedOn && !closedExempt ? "closed"
            : null;
        return new(m.Id, m.Code, m.Number, m.Title, m.ClientId, m.ClientCode, m.ClientName, m.Closed, m.ClosedOn, m.TimeEntriesBlocked, hit.ExactCode, favorite, unavailable);
    }
}
