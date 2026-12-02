using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A child Matter (one with a Parent Matter) is billed by its parent's arrangements, never one of its own (billing-arrangements §2
/// rule 16, decided by the product owner 2026-12-01): each Item Kind of the child, in a month, is covered by the arrangement that
/// covers the parent's same kind that month. A kind the parent has no coverage for is not constrained (the Coverage Check reports it).
/// </summary>
internal sealed class ChildCoverage(BillingDbContext db, BillingClock clock, IMatterDirectory matters)
{
    public const string Code = "child-matter-rides-parent";
    public const string FollowReason = "Caso filho acompanha o caso principal";

    /// <summary>The arrangement covering each kind of the parent in <paramref name="month"/> (one query over the parent's rows).</summary>
    public static async Task<Dictionary<ItemKind, (Guid Id, string Code, string Name)>> ParentArrangementsAsync(BillingDbContext db, Guid parentId, DateOnly month, CancellationToken ct)
    {
        var start = Months.Start(month);
        return (await db.Coverage.AsNoTracking()
                .Where(c => c.MatterId == parentId && c.FromMonth <= start && (c.ToMonth == null || c.ToMonth >= start))
                .Join(db.Arrangements, c => c.ArrangementId, a => a.Id, (c, a) => new { c.ItemKind, a.Id, a.Code, a.Name })
                .ToListAsync(ct))
            .GroupBy(r => r.ItemKind).ToDictionary(g => g.Key, g => (g.First().Id, g.First().Code, g.First().Name));
    }

    /// <summary>A coverage row as the month-by-month comparison reads it.</summary>
    public sealed record Row(Guid MatterId, ItemKind Kind, DateOnly From, DateOnly? To, Guid ArrangementId);

    /// <summary>
    /// The kinds whose arrangement differs between child and parent in some month from <paramref name="current"/> on, compared month
    /// by month (not by row boundaries: two rows on the same arrangement equal one row). Coverage only changes at a row's first month or
    /// the month after its last, so those months are enough to compare. A month the parent has no coverage for doesn't constrain.
    /// </summary>
    public static List<ItemKind> Differences(IReadOnlyCollection<Row> child, IReadOnlyCollection<Row> parent, DateOnly current)
    {
        var result = new List<ItemKind>();
        foreach (var kind in Enum.GetValues<ItemKind>())
        {
            var mine = child.Where(r => r.Kind == kind).ToList();
            var theirs = parent.Where(r => r.Kind == kind).ToList();
            var months = mine.Concat(theirs).SelectMany(r => new[] { r.From, r.To is { } t ? t.AddMonths(1) : DateOnly.MinValue })
                .Where(m => m > current).Append(current).Distinct();
            static Guid? At(List<Row> rows, DateOnly month) => rows.FirstOrDefault(r => r.From <= month && (r.To is null || r.To >= month))?.ArrangementId;
            if (months.Any(m => At(theirs, m) is { } p && At(mine, m) != p))
            {
                result.Add(kind);
            }
        }

        return result;
    }

    public static string Message(string parentCode, string arrangementCode, string arrangementName) =>
        $"This Matter is a child of {parentCode}: it is billed by its parent's arrangement {arrangementCode} · {arrangementName}.";

    /// <summary>
    /// The descendants of <paramref name="roots"/> as a tree (parent → children), read once per save: one query per level of 500
    /// parents and one Matter-directory call. Empty when no root has children.
    /// </summary>
    public async Task<Dictionary<Guid, List<Guid>>> TreeAsync(IReadOnlyCollection<Guid> roots, CancellationToken ct)
    {
        var all = await matters.DescendantsAsync(roots, ct);
        if (all.Count == 0)
        {
            return [];
        }

        var summaries = await matters.GetAsync(all, ct);
        return summaries.Values.Where(m => m.ParentMatterId is not null).GroupBy(m => m.ParentMatterId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(m => m.Id).ToList());
    }

    /// <summary>Every descendant of <paramref name="root"/> in the tree, parents before their children.</summary>
    public static List<Guid> Below(Dictionary<Guid, List<Guid>> tree, Guid root)
    {
        var result = new List<Guid>();
        var queue = new Queue<Guid>([root]);
        var seen = new HashSet<Guid> { root };
        while (queue.Count > 0)
        {
            foreach (var child in tree.GetValueOrDefault(queue.Dequeue()) ?? [])
            {
                if (seen.Add(child))
                {
                    result.Add(child);
                    queue.Enqueue(child);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Moves <paramref name="children"/>'s <paramref name="kind"/> onto <paramref name="targetId"/> over [from, to], as "Change
    /// arrangement…" does: their rows of that kind overlapping the range end the month before, resume the month after, or go. Never
    /// before the current month, nor into a month a Pre-bill (not canceled) of the arrangement holding the child's row reached: billed
    /// and locked months keep their arrangement. History on every arrangement touched (moved out, moved in) with the reason; each is
    /// touched, so its version changes. In the caller's transaction, under the locks the caller took (every child's).
    /// </summary>
    public async Task FollowAsync(
        IReadOnlyList<Guid> children, ItemKind kind, DateOnly from, DateOnly? to, Guid targetId, string reason, string user, DateTimeOffset now, CancellationToken ct)
    {
        if (children.Count == 0)
        {
            return;
        }

        var current = Months.Start(clock.Today);
        var start = Months.Start(from) < current ? current : Months.Start(from);
        var end = to is { } t ? Months.Start(t) : (DateOnly?)null;
        if (end is { } last && last < start)
        {
            return; // only past months: they keep their arrangement
        }

        var moved = new Dictionary<Guid, List<JsonObject>>();
        foreach (var chunk in children.Chunk(500))
        {
            var ids = chunk.ToList();
            var rows = (await db.Coverage.Where(c => ids.Contains(c.MatterId) && c.ItemKind == kind).ToListAsync(ct))
                .Where(r => db.Entry(r).State != EntityState.Deleted).ToList();
            var holders = rows.Select(r => r.ArrangementId).Distinct().ToList();
            var locked = await db.Prebills.AsNoTracking().Where(p => holders.Contains(p.ArrangementId) && p.State != PrebillState.Canceled)
                .GroupBy(p => p.ArrangementId).Select(g => new { g.Key, Until = g.Max(p => p.FeesTo) }).ToDictionaryAsync(g => g.Key, g => Months.Start(g.Until), ct);
            var codes = await matters.GetAsync(ids, ct);
            foreach (var child in ids)
            {
                var mine = rows.Where(r => r.MatterId == child).ToList();
                var childStart = mine.Where(r => r.Overlaps(start, end) && locked.TryGetValue(r.ArrangementId, out var until) && until >= start)
                    .Select(r => locked[r.ArrangementId].AddMonths(1)).Append(start).Max();
                if (end is { } e && e < childStart)
                {
                    continue; // every month of the range is billed or locked where it is
                }

                if (mine.Any(r => r.ArrangementId == targetId && r.FromMonth <= childStart && (r.ToMonth is null ? end is null : end is { } x && r.ToMonth >= x)))
                {
                    continue; // already there
                }

                var code = codes.GetValueOrDefault(child)?.Code ?? child.ToString();
                foreach (var r in mine.Where(r => r.Overlaps(childStart, end)))
                {
                    var (rFrom, rTo) = (r.FromMonth, r.ToMonth);
                    var was = new CoverageSpan(rFrom, rTo, r.MatterDiscountPercent);
                    if (rFrom < childStart)
                    {
                        r.EndAt(Months.Previous(childStart));
                        if (end is { } after && (rTo is null || rTo > after))
                        {
                            db.Coverage.Add(BillingCoverage.Create(r.ArrangementId, child, kind, after.AddMonths(1), rTo, user, now)); // what was after the range
                        }
                    }
                    else if (end is { } resume && (rTo is null || rTo > resume))
                    {
                        r.Set(resume.AddMonths(1), rTo);
                    }
                    else
                    {
                        db.Coverage.Remove(r);
                    }

                    Note(moved, r.ArrangementId, HistoryDetail.Coverage(code, kind, was,
                        db.Entry(r).State == EntityState.Deleted ? null : new CoverageSpan(r.FromMonth, r.ToMonth, r.MatterDiscountPercent)));
                }

                db.Coverage.Add(BillingCoverage.Create(targetId, child, kind, childStart, end, user, now));
                Note(moved, targetId, HistoryDetail.Coverage(code, kind, null, new CoverageSpan(childStart, end)));
            }
        }

        foreach (var (arrangementId, lines) in moved)
        {
            db.ArrangementChanges.Add(ArrangementChange.Record(arrangementId,
                arrangementId == targetId ? ArrangementChangeKind.CoverageMovedIn : ArrangementChangeKind.CoverageMovedOut, reason,
                HistoryDetail.Serialize(lines, BillingArrangement.TextMaxLength), user, now));
            if (await db.Arrangements.FindAsync([arrangementId], ct) is { } arrangement)
            {
                arrangement.Touch(user, now);
            }
        }
    }

    private static void Note(Dictionary<Guid, List<JsonObject>> moved, Guid arrangementId, JsonObject line) =>
        (moved.TryGetValue(arrangementId, out var list) ? list : moved[arrangementId] = []).Add(line);
}
