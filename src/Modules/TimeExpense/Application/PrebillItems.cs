using System.Data.Common;
using System.Linq.Expressions;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Time Entries for Pre-bill units (docs/specs/prebill-emission.md §3.7). Each call works on a context of its own enlisted in the
/// caller's connection and transaction, so Billing's unit commits the Pre-bill and the entries' flag together (ADR-0047 §3, §7).
/// Reads and writes are set-based: pages by keyset over <c>(matter_id, worked_on, id)</c>, served by the <c>(matter_id, worked_on)</c>
/// index, Matters OR-ed 100 at a time; links and unlinks in IN lists of 500 (Oracle's limit is 1,000).
/// </summary>
internal sealed class PrebillItems(TimeExpenseDbContext db, LegalDesk.Platform.Configuration.Contracts.ITenantSettings settings) : IPrebillItems
{
    public const int MattersPerQuery = 100;
    public const int MaxPageSize = 5_000;

    public async Task<IReadOnlyList<PrebillTimeItem>> PageTimeAsync(
        IReadOnlyList<MatterDays> ranges, PrebillTimeCursor? after, int pageSize, DbTransaction? transaction, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var page = new List<PrebillTimeItem>(Math.Min(pageSize, 500));
        if (ranges.Count == 0)
        {
            return page;
        }

        await using var context = await EnlistAsync(transaction, ct);
        // One entry per Matter (a Matter may have several ranges), in the caller's order, 100 Matters per query. Matters are compared
        // in the database's own order inside a query, so the keyset holds within the chunk the cursor is in.
        var matters = ranges.GroupBy(r => r.MatterId).Select(g => g.ToList()).ToList();
        var start = 0;
        if (after is not null)
        {
            var index = matters.FindIndex(g => g[0].MatterId == after.MatterId);
            start = index < 0 ? matters.Count : index / MattersPerQuery * MattersPerQuery;
        }

        for (var chunkStart = start; chunkStart < matters.Count && page.Count < pageSize; chunkStart += MattersPerQuery)
        {
            var chunk = matters.Skip(chunkStart).Take(MattersPerQuery).SelectMany(g => g).ToList();
            var query = Selectable(context).Where(InRanges(chunk));
            if (after is { } c && chunkStart == start)
            {
                query = query.Where(e => e.MatterId.CompareTo(c.MatterId) > 0
                    || (e.MatterId == c.MatterId && (e.WorkedOn > c.WorkedOn || (e.WorkedOn == c.WorkedOn && e.Id.CompareTo(c.Id) > 0))));
            }

            var rows = await query.OrderBy(e => e.MatterId).ThenBy(e => e.WorkedOn).ThenBy(e => e.Id)
                .Take(pageSize - page.Count)
                .Select(e => new { e.Id, e.MatterId, e.WorkedOn, e.WorkedMinutes, e.BillableMinutesSet, e.ProfessionalId, e.BilledAsProfessionalId, e.ApprovalStatus, e.Version, e.BillingReviewStatus })
                .ToListAsync(ct);
            page.AddRange(rows.Select(r => new PrebillTimeItem(
                r.Id, r.MatterId, r.WorkedOn, r.BillableMinutesSet ?? r.WorkedMinutes, r.ProfessionalId, r.BilledAsProfessionalId, r.ApprovalStatus.ToString(), r.Version, r.BillingReviewStatus.ToString())));
        }

        return page;
    }

    public async Task LinkAsync(IReadOnlyList<PrebillItemVersion> items, DbTransaction transaction, CancellationToken ct)
    {
        await using var context = await EnlistAsync(transaction, ct);
        foreach (var chunk in items.Chunk(QueryableIn.ChunkSize))
        {
            var ids = chunk.Select(i => i.Id).ToList();
            // The update takes each row's lock; only entries still free are taken. Then the versions show whether anything was
            // edited after the unit read it (the update itself added one).
            var linked = await context.TimeEntries
                .Where(e => ids.Contains(e.Id) && !e.OnPreBill && e.BillingStatus == BillingStatus.Unbilled && !e.FixedFeeReviewed)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.OnPreBill, true).SetProperty(e => e.Version, e => e.Version + 1), ct);
            if (linked != chunk.Length)
            {
                throw new PrebillItemsChangedException(chunk.Length, linked);
            }

            var versions = await context.TimeEntries.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => new { e.Id, e.Version }).ToDictionaryAsync(e => e.Id, e => e.Version, ct);
            var unchanged = chunk.Count(i => versions.TryGetValue(i.Id, out var v) && v == i.Version + 1);
            if (unchanged != chunk.Length)
            {
                throw new PrebillItemsChangedException(chunk.Length, unchanged);
            }
        }
    }

    public async Task<IReadOnlyDictionary<Guid, PrebillTimeText>> TextsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var texts = new Dictionary<Guid, PrebillTimeText>(ids.Count);
        foreach (var chunk in ids.Distinct().Chunk(500))
        {
            foreach (var r in await db.TimeEntries.AsNoTracking().Where(e => chunk.Contains(e.Id))
                .Join(db.ActivityTypes, e => e.ActivityTypeId, a => a.Id, (e, a) => new
                {
                    e.Id,
                    e.Narrative,
                    Activity = a.Name,
                    a.ZeroesBillableTime,
                    e.MatterId,
                    e.ProfessionalId,
                    e.BilledAsProfessionalId,
                    e.WorkedOn,
                    e.ActivityTypeId,
                    e.WorkedMinutes,
                    e.BillableMinutesSet,
                    e.ProductiveMinutesSet,
                    e.Billable,
                    e.ApprovalStatus,
                    e.BillingReviewStatus,
                    e.Version,
                })
                .ToListAsync(ct))
            {
                texts[r.Id] = new PrebillTimeText(r.Narrative, r.Activity, new PrebillEntryFacts(
                    r.MatterId, r.ProfessionalId, r.BilledAsProfessionalId, r.WorkedOn, r.ActivityTypeId, r.WorkedMinutes, r.BillableMinutesSet, r.ProductiveMinutesSet,
                    r.Billable, r.Narrative, r.ApprovalStatus.ToString(), r.BillingReviewStatus.ToString(), r.Version), r.ZeroesBillableTime);
            }
        }

        return texts;
    }

    public async Task UnlinkAsync(IReadOnlyCollection<Guid> ids, DbTransaction transaction, CancellationToken ct)
    {
        await using var context = await EnlistAsync(transaction, ct);
        foreach (var chunk in ids.Distinct().Chunk(QueryableIn.ChunkSize))
        {
            var list = chunk.ToList();
            await context.TimeEntries.Where(e => list.Contains(e.Id) && e.OnPreBill)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.OnPreBill, false).SetProperty(e => e.Version, e => e.Version + 1), ct);
        }
    }

    public async Task<int> MarkReviewedAsync(IReadOnlyCollection<Guid> ids, string source, string user, DateTimeOffset now, DbTransaction transaction, CancellationToken ct)
    {
        await using var context = await EnlistAsync(transaction, ct);
        var marked = 0;
        foreach (var chunk in ids.Distinct().Order().Chunk(QueryableIn.ChunkSize))
        {
            var list = chunk.ToList();
            var pending = context.TimeEntries.Where(e => list.Contains(e.Id) && e.OnPreBill && e.BillingReviewStatus == BillingReviewStatus.Pending
                && e.ApprovalStatus != ApprovalStatus.Rejected);
            // Which ones, then the update with the same filter: the caller holds the section's lock, and every path that changes an
            // entry on a Pre-bill takes that lock first (§3.8.8), so the two statements see the same rows.
            var rows = await pending.AsNoTracking().OrderBy(e => e.Id).Select(e => new { e.Id, e.ApprovalStatus }).ToListAsync(ct);
            if (rows.Count == 0)
            {
                continue;
            }

            await pending.ExecuteUpdateAsync(s => s
                .SetProperty(e => e.BillingReviewStatus, BillingReviewStatus.Reviewed)
                .SetProperty(e => e.BillingReviewedBy, user)
                .SetProperty(e => e.BillingReviewedAt, now)
                .SetProperty(e => e.UpdatedBy, user)
                .SetProperty(e => e.UpdatedAt, now)
                .SetProperty(e => e.Version, e => e.Version + 1), ct);
            var changes = new[] { new FieldChange("billingReviewStatus", nameof(BillingReviewStatus.Pending), nameof(BillingReviewStatus.Reviewed)), new FieldChange("source", null, source) };
            context.Context.TimeEntryApprovalChanges.AddRange(rows.Select(r => TimeEntryApprovalChange.OfBilling(r.Id, "mark-reviewed", r.ApprovalStatus, changes, null, user, now)));
            await context.Context.SaveChangesAsync(ct);
            context.Context.ChangeTracker.Clear();
            marked += rows.Count;
        }

        return marked;
    }

    public async Task<IReadOnlyList<PrebillEditResult>> ReviewEditAsync(PrebillEdit edit, DbTransaction transaction, CancellationToken ct)
    {
        var increment = (await TimeEntryPolicy.ReadAsync(settings, ct)).IncrementMinutes;
        var justifyCuts = (await settings.GetAsync(ct)).Boolean(TimeExpenseSettings.JustifyBillableCuts);
        await using var context = await EnlistAsync(transaction, ct);
        return await PrebillEntryEdits.ApplyAsync(context.Context, edit, increment, justifyCuts, ct);
    }

    /// <summary>Billable, Unbilled, not on a Pre-bill and not locked by the fixed-fee review (spec §3.4 step 3).</summary>
    private static IQueryable<TimeEntry> Selectable(TimeExpenseDbContext context) =>
        context.TimeEntries.AsNoTracking().Where(e => e.Billable && e.BillingStatus == BillingStatus.Unbilled && !e.OnPreBill && !e.FixedFeeReviewed);

    /// <summary>(matter = m1 AND worked_on BETWEEN f1 AND t1) OR (matter = m2 ...), one term per Matter.</summary>
    private static Expression<Func<TimeEntry, bool>> InRanges(IReadOnlyList<MatterDays> ranges)
    {
        var e = Expression.Parameter(typeof(TimeEntry), "e");
        var matter = Expression.Property(e, nameof(TimeEntry.MatterId));
        var day = Expression.Property(e, nameof(TimeEntry.WorkedOn));
        Expression? body = null;
        foreach (var range in ranges)
        {
            Expression test = Expression.AndAlso(
                Expression.Equal(matter, Parameter(range.MatterId)),
                Expression.LessThanOrEqual(day, Parameter(range.To)));
            if (range.From is { } from)
            {
                test = Expression.AndAlso(test, Expression.GreaterThanOrEqual(day, Parameter(from)));
            }

            body = body is null ? test : Expression.OrElse(body, test);
        }

        return Expression.Lambda<Func<TimeEntry, bool>>(body ?? Expression.Constant(false), e);
    }

    /// <summary>A value as a query parameter (a closure member), never inlined as a literal.</summary>
    private static MemberExpression Parameter<T>(T value) =>
        Expression.Property(Expression.Constant(new Holder<T>(value)), nameof(Holder<T>.Value));

    private sealed record Holder<T>(T Value);

    /// <summary>
    /// A context of this module on the caller's connection and transaction (a fresh one: the scoped context may already hold a
    /// connection of its own). Without a transaction, the scoped context itself.
    /// </summary>
    private async Task<Enlisted> EnlistAsync(DbTransaction? transaction, CancellationToken ct)
    {
        if (transaction?.Connection is not { } connection)
        {
            return new Enlisted(db, owned: false);
        }

        var options = db.GetService<IDbContextOptions>();
        var context = (TimeExpenseDbContext)Activator.CreateInstance(db.GetType(), options)!;
        context.Database.SetDbConnection(connection, contextOwnsConnection: false);
        await context.Database.UseTransactionAsync(transaction, ct);
        return new Enlisted(context, owned: true);
    }

    private sealed class Enlisted(TimeExpenseDbContext context, bool owned) : IAsyncDisposable
    {
        public DbSet<TimeEntry> TimeEntries => context.TimeEntries;

        public static implicit operator TimeExpenseDbContext(Enlisted enlisted) => enlisted.Context;

        public TimeExpenseDbContext Context => context;

        public async ValueTask DisposeAsync()
        {
            if (owned)
            {
                await context.Database.UseTransactionAsync(null);
                await context.DisposeAsync();
            }
        }
    }
}
