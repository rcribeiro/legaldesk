using System.Globalization;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// The Billing Issues list (spec §13, §13a): filters on the issue's own columns, status tabs and type chips with counts, keyset
/// pages newest first, the export, the history, and the Users' actions (dismiss with a reason, reopen, check again).
/// </summary>
internal sealed class BillingIssueService(
    BillingDbContext db, IMatterDirectory matters, CoverageCheck check, BillingClock clock, ITenantScopeFactory scopes, ITenantContext tenant)
{
    public const int MaxRecheck = 100;

    /// <summary>The advanced filter's fields. Read newest first only (keyset pages), so no other sort is offered.</summary>
    public static readonly ListFields<BillingIssue> Fields = new ListFields<BillingIssue>()
        .Code("code", i => i.Code, sortable: false)
        .Enum("state", i => i.State, sortable: false)
        .Enum("itemKind", i => i.ItemKind, sortable: false)
        .Date("month", i => i.Month, sortable: false)
        .Date("openedOn", i => i.OpenedOn, sortable: false)
        .Text("openedBy", i => i.OpenedBy, sortable: false)
        .Number("items", i => i.Items, sortable: false)
        .Reference("clientId", i => i.ClientId)
        .Reference("matterId", i => i.MatterId)
        .Reference("arrangementId", i => i.ArrangementId)
        .Reference("batchId", i => i.BatchId)
        .Instant("openedAt", i => i.OpenedAt)
        .ThenBy(i => i.Id)
        .SortByDefault("-openedAt");

    public async Task<BillingIssuePage> ListAsync(BillingIssueQuery q, ListCriteria<BillingIssue> criteria, CancellationToken ct)
    {
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var filtered = Filtered(db, q, criteria);
        var inState = q.State is { } state ? filtered.Where(i => i.State == state) : filtered;
        var query = q.Code is { } code ? inState.Where(i => i.Code == code) : inState;
        var after = BillingIssueCursor.Parse(q.After);

        // Counts only with the first page (the screen keeps them while paging): the tabs count every state with the other
        // filters, served by (state, …); the chips every code within the chosen state, served by (state, code).
        BillingIssueCounts? counts = null;
        List<BillingIssueCodeCount>? codes = null;
        int? total = null;
        if (after is null)
        {
            var byState = await filtered.GroupBy(i => i.State).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
            counts = new BillingIssueCounts(
                byState.Where(s => s.Key == BillingIssueState.Open).Sum(s => s.Count),
                byState.Where(s => s.Key == BillingIssueState.Resolved).Sum(s => s.Count),
                byState.Where(s => s.Key == BillingIssueState.Dismissed).Sum(s => s.Count),
                byState.Sum(s => s.Count));
            codes = (await inState.GroupBy(i => i.Code).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
                .OrderBy(c => CodeOrder(c.Key)).Select(c => new BillingIssueCodeCount(c.Key, c.Count)).ToList();
            total = q.Code is { } chosen ? codes.Where(c => c.Code == chosen).Sum(c => c.Count) : codes.Sum(c => c.Count);
        }

        // Keyset: newest first by (opened at, id); the next page starts strictly after the last row shown. The range bound on
        // opened_at lets the index seek instead of filtering (spec §13a).
        if (after is { } cursor)
        {
            query = query.Where(i => i.OpenedAt <= cursor.At && (i.OpenedAt < cursor.At || (i.OpenedAt == cursor.At && i.Id.CompareTo(cursor.Id) < 0)));
        }

        var rows = await query.OrderByDescending(i => i.OpenedAt).ThenByDescending(i => i.Id).Take(pageSize + 1).ToListAsync(ct);
        var items = rows.Take(pageSize).ToList();
        var next = rows.Count > pageSize ? new BillingIssueCursor(items[^1].OpenedAt, items[^1].Id).ToString() : null;
        return new BillingIssuePage(await DescribeAsync(items, ct), total, next, pageSize, counts, codes);
    }

    /// <summary>Every issue the list shows with these filters (state and code included), newest first, as a CSV export.</summary>
    public async Task<ListExport> ExportAsync(BillingIssueQuery q, ListCriteria<BillingIssue> criteria, CancellationToken ct)
    {
        var count = await Exported(db, q, criteria).CountAsync(ct);
        return ListExport.Of(count, () => StreamAsync(q, criteria, ct), [
            ("code", r => r.Code), ("state", r => r.State.ToString()), ("client_code", r => r.Client?.Code), ("client_name", r => r.Client?.Name),
            ("matter_code", r => r.Matter?.Code), ("matter_title", r => r.Matter?.Title),
            ("arrangement_code", r => r.Arrangement?.Code), ("arrangement_name", r => r.Arrangement?.Name),
            ("item_kind", r => r.ItemKind.ToString()), ("month", r => r.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture)), ("items", r => r.Items),
            ("opened_by", r => r.OpenedBy), ("opened_at", r => r.OpenedAt), ("closed_by", r => r.ClosedBy), ("closed_at", r => r.ClosedAt),
            ("dismiss_reason", r => r.DismissReason)]);
    }

    private static IQueryable<BillingIssue> Exported(BillingDbContext context, BillingIssueQuery q, ListCriteria<BillingIssue> criteria)
    {
        var query = Filtered(context, q, criteria);
        if (q.State is { } state)
        {
            query = query.Where(i => i.State == state);
        }

        return q.Code is { } code ? query.Where(i => i.Code == code) : query;
    }

    /// <summary>
    /// One ordered query read forward-only in pages (ADR-0048 §5), on a context of its own: describing a page reads arrangements
    /// through this service's context while the reader is still open, and a connection runs one command at a time.
    /// </summary>
    private async IAsyncEnumerable<BillingIssueView> StreamAsync(
        BillingIssueQuery q, ListCriteria<BillingIssue> criteria, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await using var scope = scopes.CreateTenantScope(tenant.Slug ?? throw new InvalidOperationException("No Tenant is set."));
        var reader = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var ordered = Exported(reader, q, criteria).OrderByDescending(i => i.OpenedAt).ThenByDescending(i => i.Id);
        var rows = ListSnapshot.ReadAsync(reader.Database, ordered.AsAsyncEnumerable, ct);
        await foreach (var view in ListPages.DescribeAsync<BillingIssue, BillingIssueView>(rows, DescribeAsync, cancellationToken: ct))
        {
            yield return view;
        }
    }

    /// <summary>The list's filters, except the state and the code (the tabs and chips count across them).</summary>
    private static IQueryable<BillingIssue> Filtered(BillingDbContext context, BillingIssueQuery q, ListCriteria<BillingIssue> criteria)
    {
        var query = context.Issues.AsNoTracking();
        if (q.ClientId is { } clientId)
        {
            query = query.Where(i => i.ClientId == clientId);
        }

        if (q.MatterId is { } matterId)
        {
            query = query.Where(i => i.MatterId == matterId);
        }

        if (q.ArrangementId is { } arrangementId)
        {
            query = query.Where(i => i.ArrangementId == arrangementId);
        }

        if (q.BatchId is { } batchId)
        {
            query = query.Where(i => i.BatchId == batchId);
        }

        return criteria.Filter(query);
    }

    /// <summary>The rows with their Matter, Client and arrangement: one call to Legal and one query here per page.</summary>
    private async Task<IReadOnlyList<BillingIssueView>> DescribeAsync(IReadOnlyList<BillingIssue> page, CancellationToken ct)
    {
        var info = await matters.GetAsync(page.Select(i => i.MatterId).Distinct().ToList(), ct);
        var arrangementIds = page.Where(i => i.ArrangementId is not null).Select(i => i.ArrangementId!.Value).Distinct().ToList();
        var arrangements = arrangementIds.Count == 0
            ? []
            : await db.Arrangements.AsNoTracking().Where(a => arrangementIds.Contains(a.Id))
                .Select(a => new ArrangementRef(a.Id, a.Code, a.Name, a.Active)).ToDictionaryAsync(a => a.Id, ct);
        return page.Select(i =>
        {
            var matter = info.GetValueOrDefault(i.MatterId);
            return new BillingIssueView(
                i.Id, i.Code, i.State, i.ItemKind, i.Month, i.Items,
                matter is null ? null : new IssueMatter(matter.Id, matter.Code, matter.Title),
                matter is null ? null : new IssueClient(matter.ClientId, matter.ClientCode, matter.ClientName),
                i.ArrangementId is { } a ? arrangements.GetValueOrDefault(a) ?? new ArrangementRef(a, "", "", false) : null,
                i.BatchId, i.OpenedBy, i.OpenedAt, i.ClosedBy, i.ClosedAt, i.DismissReason);
        }).ToList();
    }

    private static int CodeOrder(string code) => BillingIssue.Codes.ToList().IndexOf(code) is var i and >= 0 ? i : int.MaxValue;

    public async Task<IReadOnlyList<BillingIssueEventView>?> HistoryAsync(Guid id, CancellationToken ct) =>
        await db.Issues.AnyAsync(i => i.Id == id, ct)
            ? await db.IssueEvents.AsNoTracking().Where(e => e.IssueId == id).OrderByDescending(e => e.At).ThenByDescending(e => e.Id)
                .Select(e => new BillingIssueEventView(e.Kind, e.At, e.By, e.Reason, e.Items)).ToListAsync(ct)
            : null;

    /// <summary>Dismiss an open issue, with a reason (spec §13 "Dismissed by a User with a reason").</summary>
    public async Task<Outcome<BillingIssueView>> DismissAsync(Guid id, string? reason, string user, CancellationToken ct)
    {
        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            return Outcome<BillingIssueView>.Invalid("reason", "reason-required", "Say why the issue is dismissed.");
        }

        if (reason.Length > BillingIssue.ReasonMaxLength)
        {
            return Outcome<BillingIssueView>.Invalid("reason", "too-long", $"Use at most {BillingIssue.ReasonMaxLength} characters.");
        }

        return await ChangeAsync(id, BillingIssueState.Open, issue =>
        {
            issue.Dismiss(reason, user, clock.Now);
            return BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Dismissed, user, clock.Now, reason);
        }, ct);
    }

    /// <summary>Reopen a dismissed issue; the next check resolves it if its cause is gone.</summary>
    public async Task<Outcome<BillingIssueView>> ReopenAsync(Guid id, string? reason, string user, CancellationToken ct)
    {
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (reason?.Length > BillingIssue.ReasonMaxLength)
        {
            return Outcome<BillingIssueView>.Invalid("reason", "too-long", $"Use at most {BillingIssue.ReasonMaxLength} characters.");
        }

        // The Client is read again: the issue is about the Matter's billing as it is now.
        var matterId = await db.Issues.AsNoTracking().Where(i => i.Id == id).Select(i => (Guid?)i.MatterId).FirstOrDefaultAsync(ct);
        Guid? clientId = matterId is { } m && (await matters.GetAsync([m], ct)).GetValueOrDefault(m) is { } matter ? matter.ClientId : null;
        return await ChangeAsync(id, BillingIssueState.Dismissed, issue =>
        {
            issue.Reopen(clientId);
            return BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Reopened, user, clock.Now, reason);
        }, ct);
    }

    /// <summary>
    /// Changes the issue only if it is still in <paramref name="from"/>: one conditional update, so two Users (or a User and the
    /// Coverage Check) never both win; the loser gets a conflict and sees the current state.
    /// </summary>
    private async Task<Outcome<BillingIssueView>> ChangeAsync(Guid id, BillingIssueState from, Func<BillingIssue, BillingIssueEvent> change, CancellationToken ct)
    {
        var issue = await db.Issues.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (issue is null)
        {
            return Outcome<BillingIssueView>.Missing();
        }

        if (issue.State != from)
        {
            return Outcome<BillingIssueView>.Conflict();
        }

        db.IssueEvents.Add(change(issue));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var claimed = await db.Issues.Where(i => i.Id == id && i.State == from)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.CheckedAt, i => i.CheckedAt), ct);
        if (claimed == 0)
        {
            return Outcome<BillingIssueView>.Conflict();
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Outcome<BillingIssueView>.Ok((await DescribeAsync([issue], ct))[0]);
    }

    /// <summary>
    /// "Verificar de novo": runs the Coverage Check now for the Matters of these issues (at most <see cref="MaxRecheck"/>), and
    /// returns them as they stand afterwards. The <c>not-covered</c> equivalent of "Reprocessar", which comes with emission.
    /// </summary>
    public async Task<IReadOnlyList<BillingIssueView>> RecheckAsync(IReadOnlyCollection<Guid> ids, string user, CancellationToken ct)
    {
        var matterIds = await db.Issues.AsNoTracking().Where(i => ids.Contains(i.Id) && i.Code == BillingIssue.NotCovered)
            .Select(i => i.MatterId).Distinct().ToListAsync(ct);
        if (matterIds.Count > 0)
        {
            await check.CheckAsync(matterIds, user, ct);
        }

        var after = await db.Issues.AsNoTracking().Where(i => ids.Contains(i.Id)).OrderByDescending(i => i.OpenedAt).ThenByDescending(i => i.Id).ToListAsync(ct);
        return await DescribeAsync(after, ct);
    }
}

public sealed record BillingIssueQuery(
    BillingIssueState? State, string? Code, Guid? ClientId, Guid? MatterId, Guid? ArrangementId, Guid? BatchId, string? After, int PageSize);

public sealed record BillingIssueCounts(int Open, int Resolved, int Dismissed, int All);

public sealed record BillingIssueCodeCount(string Code, int Count);

public sealed record BillingIssuePage(
    IReadOnlyList<BillingIssueView> Items, int? Total, string? Next, int PageSize, BillingIssueCounts? Counts, IReadOnlyList<BillingIssueCodeCount>? Codes);

public sealed record IssueMatter(Guid Id, string Code, string Title);

public sealed record IssueClient(Guid Id, string Code, string Name);

public sealed record BillingIssueView(
    Guid Id, string Code, BillingIssueState State, ItemKind ItemKind, DateOnly Month, int Items, IssueMatter? Matter, IssueClient? Client,
    ArrangementRef? Arrangement, Guid? BatchId, string OpenedBy, DateTimeOffset OpenedAt, string? ClosedBy, DateTimeOffset? ClosedAt, string? DismissReason);

public sealed record BillingIssueEventView(BillingIssueEventKind Kind, DateTimeOffset At, string By, string? Reason, int? Items);

/// <summary>The keyset cursor of the Billing Issues list: the last row's moment and id, as one opaque text.</summary>
internal readonly record struct BillingIssueCursor(DateTimeOffset At, Guid Id)
{
    public override string ToString() => $"{At.UtcTicks.ToString(CultureInfo.InvariantCulture)}_{Id:N}";

    public static BillingIssueCursor? Parse(string? text)
    {
        var parts = text?.Split('_');
        return parts is [var ticks, var id]
            && long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out var t) && t >= 0 && t <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(id, "N", out var g)
            ? new BillingIssueCursor(new DateTimeOffset(t, TimeSpan.Zero), g)
            : null;
    }
}
