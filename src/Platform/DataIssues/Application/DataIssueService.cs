using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.DataIssues.Domain;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.DataIssues.Application;

/// <summary>Raises, resolves, lists and accepts Data Issues (ADR-0028).</summary>
internal sealed class DataIssueService(DataIssuesDbContext db, IEnumerable<IDataIssueRecords> records, TimeProvider clock) : IDataIssues
{
    public const string MigrationOrigin = "migration";

    public async Task SyncMigrationIssuesAsync(
        string entity, IReadOnlyCollection<Guid> recordIds, IReadOnlyCollection<DataIssueInput> issues, CancellationToken ct,
        Func<string, bool>? owns = null)
    {
        var now = clock.GetUtcNow();
        // Matched whatever raised them (one issue per record and code), but only the Pre-load's own are resolved when gone.
        // Read for the given records only, in IN lists of 500 (Oracle allows 1,000): a step with millions of rows (time entries)
        // calls this once per batch, so it must never read the entity's whole issue table.
        var existing = new Dictionary<(Guid RecordId, string Code), DataIssue>();
        foreach (var chunk in recordIds.Distinct().Chunk(500))
        {
            foreach (var issue in await db.Issues.Where(i => i.Entity == entity && chunk.Contains(i.RecordId)).ToListAsync(ct))
            {
                existing[(issue.RecordId, issue.Code)] = issue;
            }
        }

        // One issue per record and code: several findings of the same kind (e.g. two addresses without a street) are joined.
        var raised = issues.Where(i => i.Entity == entity)
            .GroupBy(i => (i.RecordId, i.Code))
            .Select(g => g.Count() == 1 ? g.First() : g.First() with
            {
                LegacyId = Join(g.Select(i => i.LegacyId)),
                LegacyValue = Join(g.Select(i => i.LegacyValue)),
            })
            .ToList();
        foreach (var input in raised)
        {
            if (existing.Remove((input.RecordId, input.Code), out var issue))
            {
                issue.Refresh(input, now);
            }
            else
            {
                db.Issues.Add(DataIssue.Raise(input, MigrationOrigin, now));
            }
        }

        foreach (var gone in existing.Values.Where(i => i.Origin == MigrationOrigin && (owns is null || owns(i.Code))))
        {
            gone.Resolve(MigrationOrigin, "Fixed in the legacy system.", now);
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear(); // a long Pre-load calls this per batch: keep the tracker from growing
        await NotifyAsync(entity, recordIds, ct);
    }

    public async Task RaiseMigrationIssueAsync(DataIssueInput input, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (await db.Issues.FirstOrDefaultAsync(i => i.Entity == input.Entity && i.RecordId == input.RecordId && i.Code == input.Code, ct) is { } issue)
        {
            issue.Refresh(input, now);
        }
        else
        {
            db.Issues.Add(DataIssue.Raise(input, MigrationOrigin, now));
        }

        await db.SaveChangesAsync(ct);
        await NotifyAsync(input.Entity, [input.RecordId], ct);
    }

    public async Task ResolveAsync(string entity, Guid recordId, IReadOnlyCollection<string>? codes, string resolvedBy, CancellationToken ct)
    {
        var open = await db.Issues.Where(i => i.Entity == entity && i.RecordId == recordId && i.Status == DataIssueStatus.Open).ToListAsync(ct);
        var now = clock.GetUtcNow();
        var resolved = open.Where(i => codes is null || codes.Contains(i.Code)).ToList();
        foreach (var issue in resolved)
        {
            issue.Resolve(resolvedBy, "Fixed in LegalDesk.", now);
        }

        if (resolved.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            await NotifyAsync(entity, [recordId], ct);
        }
    }

    public async Task ResolveAsync(string entity, IReadOnlyCollection<Guid> recordIds, IReadOnlyCollection<string> codes, string resolvedBy, CancellationToken ct)
    {
        if (recordIds.Count == 0 || codes.Count == 0)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var codeList = codes.ToList();
        var touched = new HashSet<Guid>();
        foreach (var chunk in recordIds.Distinct().Chunk(500))
        {
            var ids = chunk.ToList();
            foreach (var issue in await db.Issues.Where(i => i.Entity == entity && ids.Contains(i.RecordId) && i.Status == DataIssueStatus.Open
                && codeList.Contains(i.Code)).ToListAsync(ct))
            {
                issue.Resolve(resolvedBy, "Fixed in LegalDesk.", now);
                touched.Add(issue.RecordId);
            }
        }

        if (touched.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            await NotifyAsync(entity, touched, ct);
        }
    }

    /// <summary>The entities whose issues need a Permission the User lacks (<see cref="IDataIssueRecords.ReadPermission"/>).</summary>
    public IReadOnlyCollection<string> HiddenFor(Func<string, bool> has) =>
        [.. records.SelectMany(r => r.Entities.Select(e => (Entity: e, Permission: r.ReadPermission(e))))
            .Where(x => x.Permission is not null && !has(x.Permission)).Select(x => x.Entity)];

    public async Task<IReadOnlyList<DataIssueView>> ForRecordAsync(string entity, Guid recordId, CancellationToken ct) =>
        (await db.Issues.AsNoTracking().Where(i => i.Entity == entity && i.RecordId == recordId).ToListAsync(ct))
            .OrderBy(i => i.Status).ThenBy(i => i.Code, StringComparer.Ordinal).Select(i => i.ToView()).ToList();

    /// <summary>The record's issues as this User may see them: a legacy value they may not read is masked (e.g. a CPF, ADR-0036 §11).</summary>
    public async Task<IReadOnlyList<DataIssueView>> ForRecordAsync(string entity, Guid recordId, Func<string, bool> has, CancellationToken ct) =>
        [.. (await ForRecordAsync(entity, recordId, ct)).Select(v => Masked(v, has))];

    /// <summary>Filtering or sorting by legacy value needs every Permission that unmasks one (422 <c>field-not-permitted</c>).</summary>
    public IReadOnlyList<ListProblem> LegacyValueProblems(ListCriteria<DataIssue> criteria, Func<string, bool> has) =>
        records.SelectMany(r => r.LegacyValuePermissions).All(has)
            || !criteria.Sort.Any(k => k.Field.Name == "legacyValue") && !criteria.Conditions.Any(c => c.Field.Name == "legacyValue")
            ? []
            : [new("legacyValue", "field-not-permitted", "Your profile doesn't show some legacy values (such as CPFs), so the list can't be filtered or sorted by them.")];

    private DataIssueView Masked(DataIssueView view, Func<string, bool>? has) =>
        view.LegacyValue is not null && records.FirstOrDefault(r => r.Entities.Contains(view.Entity)) is { } provider
            && provider.LegacyValuePermission(view.Entity, view.Code) is { } permission && !(has?.Invoke(permission) ?? false)
            ? view with { LegacyValue = provider.MaskLegacyValue(view.Entity, view.Code, view.LegacyValue) }
            : view;

    public async Task<DataIssuePage> ListAsync(DataIssueQuery q, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var query = Filtered(q);
        // Keyset pages in the order asked for, never OFFSET (ADR-0048): a Pre-load can leave about a million issues.
        var keyset = await (q.Criteria ?? Fields.Default).PageAsync(query, db.Database, i => i, q.After, pageSize, ct);
        var items = await DescribeAsync(keyset.Items, q.Has, ct);
        if (!q.Count)
        {
            // A later page: the counts are the first page's, which the client keeps (two grouped scans saved per page).
            return new DataIssuePage(items, null, keyset.Next, pageSize, null, null);
        }

        var counts = await query.GroupBy(i => new { i.Entity, i.Code }).Select(g => new { g.Key.Entity, g.Key.Code, Count = g.Count() }).ToListAsync(ct);
        var statusCounts = await Filtered(q with { Status = null }).GroupBy(i => i.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return new DataIssuePage(
            items, counts.Sum(c => c.Count), keyset.Next, pageSize,
            counts.OrderBy(c => c.Entity, StringComparer.Ordinal).ThenBy(c => c.Code, StringComparer.Ordinal).Select(c => new DataIssueCount(c.Entity, c.Code, c.Count)).ToList(),
            Enum.GetValues<DataIssueStatus>().ToDictionary(s => s, s => statusCounts.GetValueOrDefault(s)));
    }

    /// <summary>
    /// Every issue matching the filter, as CSV (an Export, ADR-0048; a Cutover's clean-up needs all of them), streamed through ListCsv, which neutralises formula-like cells. One
    /// ordered query, read forward-only and described a page at a time (ADR-0048 §5): never OFFSET. The descriptions come from the
    /// owning modules' own contexts, so this context's reader can stay open meanwhile.
    /// </summary>
    public async Task<ListExport> ExportAsync(DataIssueQuery q, CancellationToken ct)
    {
        var query = Ordered(q, Filtered(q));
        return ListExport.Of(await query.CountAsync(ct), () => ListPages.DescribeAsync<DataIssue, DataIssueItem>(ListSnapshot.ReadAsync(db.Database, query.AsAsyncEnumerable, ct), (page, t) => DescribeAsync(page, q.Has, t), cancellationToken: ct), [
            ("entity", i => i.Issue.Entity), ("code", i => i.Issue.Code), ("status", i => i.Issue.Status), ("record", i => i.Record?.Label),
            ("link", i => i.Record?.Link), ("legacy_id", i => i.Issue.LegacyId), ("legacy_value", i => i.Issue.LegacyValue), ("raised_at", i => i.Issue.RaisedAt),
            ("closed_at", i => i.Issue.ClosedAt), ("closed_by", i => i.Issue.ClosedBy), ("note", i => i.Issue.Note)]);
    }

    public async Task<AcceptResult> AcceptAsync(Guid id, string? reason, string user, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return AcceptResult.ReasonRequired;
        }

        var issue = await db.Issues.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (issue is null)
        {
            return AcceptResult.NotFound;
        }

        if (!issue.Accept(user, reason.Trim(), clock.GetUtcNow()))
        {
            return AcceptResult.NotOpen;
        }

        await db.SaveChangesAsync(ct);
        await NotifyAsync(issue.Entity, [issue.RecordId], ct);
        return AcceptResult.Accepted;
    }

    /// <summary>Tells the owning module how many issues each record still has open.</summary>
    private async Task NotifyAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        if (records.FirstOrDefault(r => r.Entities.Contains(entity)) is not { } provider || recordIds.Count == 0)
        {
            return;
        }

        var counts = recordIds.Distinct().ToDictionary(id => id, _ => 0);
        foreach (var chunk in counts.Keys.Chunk(500)) // the given records only (Oracle IN lists hold at most 1,000 values)
        {
            foreach (var g in await db.Issues.AsNoTracking()
                .Where(i => i.Entity == entity && i.Status == DataIssueStatus.Open && chunk.Contains(i.RecordId))
                .GroupBy(i => i.RecordId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
            {
                counts[g.Key] = g.Count;
            }
        }

        await provider.OpenIssuesChangedAsync(entity, counts, ct);
    }

    /// <summary>The fields the Data Issues list may be sorted and filtered by (docs/ux/list-parity.md).</summary>
    public static readonly ListFields<DataIssue> Fields = new ListFields<DataIssue>()
        .Text("entity", i => i.Entity)
        .Text("code", i => i.Code)
        .Enum("status", i => i.Status)
        .Text("legacyId", i => i.LegacyId)
        .Text("legacyValue", i => i.LegacyValue)
        .Text("closedBy", i => i.ClosedBy)
        .Instant("raisedAt", i => i.RaisedAt)
        .ThenBy(i => i.Id)
        .SortByDefault("entity,code,raisedAt");

    private IOrderedQueryable<DataIssue> Ordered(DataIssueQuery q, IQueryable<DataIssue> query) =>
        (q.Criteria ?? Fields.Default).Order(query, db.Database);

    private IQueryable<DataIssue> Filtered(DataIssueQuery q)
    {
        var query = db.Issues.AsNoTracking();
        if (q.Hidden is { Count: > 0 } hidden)
        {
            var gated = hidden.ToList();
            query = query.Where(i => !gated.Contains(i.Entity));
        }

        if (q.Entity is { Length: > 0 } entity)
        {
            query = query.Where(i => i.Entity == entity);
        }
        if (q.Code is { Length: > 0 } code)
        {
            query = query.Where(i => i.Code == code);
        }
        if (q.Status is { } status)
        {
            query = query.Where(i => i.Status == status);
        }
        return q.Criteria?.Filter(query) ?? query;
    }

    private async Task<IReadOnlyList<DataIssueItem>> DescribeAsync(IReadOnlyList<DataIssue> issues, Func<string, bool>? has, CancellationToken ct)
    {
        var described = new Dictionary<(string, Guid), DataIssueRecord>();
        foreach (var group in issues.GroupBy(i => i.Entity))
        {
            if (records.FirstOrDefault(r => r.Entities.Contains(group.Key)) is { } provider)
            {
                foreach (var (id, record) in await provider.DescribeAsync(group.Key, group.Select(i => i.RecordId).Distinct().ToList(), ct))
                {
                    described[(group.Key, id)] = record;
                }
            }
        }

        return issues.Select(i => new DataIssueItem(Masked(i.ToView(), has), described.GetValueOrDefault((i.Entity, i.RecordId)))).ToList();
    }

    private static string? Join(IEnumerable<string?> values) =>
        string.Join("; ", values.OfType<string>().Distinct(StringComparer.Ordinal)) is { Length: > 0 } joined ? joined[..Math.Min(joined.Length, 2000)] : null;

}

/// <summary>
/// The list's filters; <paramref name="Hidden"/> are entities the User may not read (their issues are left out); <paramref name="Has"/>
/// answers the User's Permissions, for legacy values they may not read (masked; none are shown in full without it).
/// </summary>
public sealed record DataIssueQuery(
    string? Entity, string? Code, DataIssueStatus? Status, string? After = null, int PageSize = 50, ListCriteria<DataIssue>? Criteria = null,
    IReadOnlyCollection<string>? Hidden = null, Func<string, bool>? Has = null, bool Count = true);

public sealed record DataIssueItem(DataIssueView Issue, DataIssueRecord? Record);

public sealed record DataIssueCount(string Entity, string Code, int Count);

/// <summary>
/// A page of Data Issues: <paramref name="Next"/> is the cursor of the next page (<c>after=</c>), null on the last one. The total and
/// counts come with the first page only (null on later ones: the client keeps the first page's).
/// </summary>
public sealed record DataIssuePage(
    IReadOnlyList<DataIssueItem> Items, int? Total, string? Next, int PageSize, IReadOnlyList<DataIssueCount>? Counts, IReadOnlyDictionary<DataIssueStatus, int>? StatusCounts);

public enum AcceptResult
{
    Accepted,
    NotFound,
    NotOpen,
    ReasonRequired,
}
