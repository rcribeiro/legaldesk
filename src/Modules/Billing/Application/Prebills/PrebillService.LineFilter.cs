using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The advanced filter of the review grid's lines (docs/specs/prebill-review-ux-v2.md §6, §11 "Advanced filter of entries", step 8b1):
/// the platform's list grammar (<c>f=field:op:value</c>, <c>sort=</c>) over the fields <c>prebill_line</c> holds, joined by E (every
/// condition) or OU (any, one level), never SQL from the client. Every query stays inside one section's
/// <c>(prebill_id, matter_position, line_ordinal)</c> range, read in index order and filtered row by row: no index per field, since
/// each would add a write to every generated line and to every review edit. A page reads at most its section (≤ 100,000 lines); Todos
/// os casos reads section by section, skipping those the filtered totals show without matches. The Time Entry's own fields (who
/// worked, Activity Type, Narrative…) come in step 8b2.
/// </summary>
internal sealed partial class PrebillService
{
    /// <summary>The statement timeout of a filtered totals row (ux-v2 §11): a slower filter answers "unavailable; refine it".</summary>
    public static TimeSpan LineFilterTimeout { get; internal set; } = TimeSpan.FromSeconds(5);

    /// <summary>Which edited field each <c>changed…</c> condition tests (ux-v2 §6 "Editada no campo").</summary>
    internal static readonly IReadOnlyDictionary<string, PrebillLineChanges> ChangedFieldNames = new Dictionary<string, PrebillLineChanges>(StringComparer.Ordinal)
    {
        ["changedBillableMinutes"] = PrebillLineChanges.BillableMinutes,
        ["changedProductiveMinutes"] = PrebillLineChanges.ProductiveMinutes,
        ["changedBillable"] = PrebillLineChanges.Billable,
        ["changedBilledAs"] = PrebillLineChanges.BilledAs,
        ["changedDay"] = PrebillLineChanges.Day,
        ["changedActivityType"] = PrebillLineChanges.ActivityType,
        ["changedNarrative"] = PrebillLineChanges.Narrative,
    };

    /// <summary>
    /// The lines' fields for this Pre-bill's request. Built per request (≈ 20 fields, microseconds) because <c>instruction</c> is an
    /// <c>EXISTS</c> over this Pre-bill's instructions (indexed by line). Times are whole minutes; <c>value</c> (in the Pre-bill's
    /// currency) only with <c>billing.view-amounts</c>. Sortable: day, the times, value, state, edited; the line's place last.
    /// </summary>
    internal ListFields<PrebillLine> LineFields(Guid prebillId, bool amounts)
    {
        var instructions = db.PrebillInstructions.AsNoTracking().Where(i => i.PrebillId == prebillId);
        var fields = new ListFields<PrebillLine>()
            .Date("day", l => l.Day)
            .Reference("billedAs", l => l.BilledAsId)
            .Reference("category", l => l.CategoryId)
            .Reference("matter", l => l.MatterId)
            .Number("billableMinutes", l => l.Minutes ?? 0)
            .Number("workedMinutes", l => l.WorkedMinutes ?? 0)
            .Enum("state", l => l.State)
            .Boolean("edited", l => l.Edited)
            .Boolean("aboveWorked", l => (l.Minutes ?? 0) > (l.WorkedMinutes ?? 0), sortable: false)
            .Boolean("instruction", l => instructions.Any(i => i.LineId == l.Id), sortable: false);
        foreach (var (name, flag) in ChangedFieldNames)
        {
            fields.Boolean(name, ChangedTest(flag), sortable: false);
        }

        if (amounts)
        {
            fields.Number("value", l => l.Value * l.Factor);
        }

        return fields.ThenBy(l => l.LineOrdinal);
    }

    /// <summary><c>(changed_fields &amp; flag) &lt;&gt; 0</c>: a bit test, BITAND on Oracle.</summary>
    private static Expression<Func<PrebillLine, bool>> ChangedTest(PrebillLineChanges flag) => l => (l.ChangedFields & flag) != 0;

    /// <summary>
    /// Reads a lines request's <paramref name="sort"/>, conditions <paramref name="f"/> and <paramref name="join"/> (<c>and</c>, the
    /// default, or <c>or</c>). Null with the problems (400) when a field, operator or value is not on the list, a value field is used
    /// without amounts, or the join is neither. Without sort and conditions the answer is <see cref="LineQuery.None"/>.
    /// </summary>
    public LineQuery? ParseLineQuery(Guid prebillId, string? sort, string[]? f, string? join, bool amounts, out IReadOnlyList<ListProblem> problems)
    {
        var found = new List<ListProblem>();
        var or = join switch
        {
            null or "" or "and" => false,
            "or" => true,
            _ => (bool?)null,
        };
        if (or is null)
        {
            found.Add(new("join", "invalid-join", "Join the conditions with 'and' or 'or'."));
        }

        var conditions = (f ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        if (!LineFields(prebillId, true).TryParse(sort, conditions, out var criteria, out var listProblems))
        {
            found.AddRange(listProblems);
        }
        else if (!amounts && (criteria.Sort.Any(k => k.Field.Name == "value") || criteria.Conditions.Any(c => c.Field.Name == "value")))
        {
            found.Add(new("f", "needs-amounts", "Sorting or filtering by value needs the permission to see amounts."));
        }

        problems = found;
        if (found.Count > 0)
        {
            return null;
        }

        return criteria.Sort.Count == 0 && criteria.Conditions.Count == 0 ? LineQuery.None : new LineQuery(criteria, or == true);
    }

    /// <summary>The section's lines that meet the query's conditions (every one, or any with OU).</summary>
    private static IQueryable<PrebillLine> Filtered(IQueryable<PrebillLine> lines, LineQuery query) =>
        query.Or ? query.Criteria!.FilterAny(lines) : query.Criteria!.Filter(lines);

    /// <summary>
    /// One filtered or sorted page of a section's lines (ux-v2 §11): in the invoice order, the next lines past the cursor that meet
    /// the conditions (one query over the section's range, so it reads at most the section, ≤ 100,000 lines); in a view sort, a keyset
    /// page in that order with the line's place as the tiebreak (one query; the database sorts the section's matching lines). Then
    /// the page's views, as an unfiltered page: within the lines' budget.
    /// </summary>
    private async Task<Outcome<PrebillLinePage>> FilteredLinesAsync(
        Guid id, int position, LineQuery query, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        var lines = Filtered(db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && l.MatterPosition == position), query);
        if (query.Criteria!.Sort.Count > 0)
        {
            if (query.Criteria.CursorProblems(after).Count > 0)
            {
                return InvalidCursor<PrebillLinePage>();
            }

            var sorted = await query.Criteria.PageAsync(lines, db.Database, LineColumns, after, pageSize, ct);
            return Outcome<PrebillLinePage>.Ok(new PrebillLinePage(await ViewsAsync(sorted.Items, actor, ct), sorted.Next, pageSize));
        }

        var cursor = LineCursor.Parse(after);
        if ((cursor is null && !string.IsNullOrEmpty(after)) || (cursor is { } c && c.Position != position))
        {
            return InvalidCursor<PrebillLinePage>();
        }

        var from = cursor?.Ordinal ?? 0;
        var rows = await lines.Where(l => l.LineOrdinal > from).OrderBy(l => l.LineOrdinal).Select(LineColumns).Take(pageSize + 1).ToListAsync(ct);
        var page = rows.Take(pageSize).ToList();
        var next = rows.Count > pageSize ? new LineCursor(position, page[^1].LineOrdinal).ToString() : null;
        return Outcome<PrebillLinePage>.Ok(new PrebillLinePage(await ViewsAsync(page, actor, ct), next, pageSize));
    }

    /// <summary>
    /// The totals row over a filter (ux-v2 §11): the matching lines' count and sums, and each section's matching rows (the grouped
    /// view's layout), in one aggregate over the sections' ranges with a <see cref="LineFilterTimeout"/> statement timeout. Kept in a
    /// <c>BoundedCache</c> (<c>billing.prebill-lines-summary</c>) keyed by Tenant, Pre-bill, the sections' content and amounts versions (which every
    /// act that changes a line bumps in its own transaction, so an edit takes effect at once) and the filter; concurrent misses share
    /// one load. A timeout answers <c>unavailable</c> and is not kept.
    /// </summary>
    private async Task<Outcome<PrebillLinesSummary>> FilteredSummaryAsync(Guid id, List<int>? positions, LineQuery query, Actor actor, CancellationToken ct)
    {
        var sections = db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id);
        if (positions is not null)
        {
            sections = sections.Where(s => positions.Contains(s.Position));
        }

        var versions = await sections.OrderBy(s => s.Position).Select(s => new { s.Position, s.ContentVersion, s.AmountsVersion }).ToListAsync(ct);
        if (versions.Count == 0)
        {
            return await db.Prebills.AnyAsync(p => p.Id == id, ct)
                ? Outcome<PrebillLinesSummary>.Ok(new PrebillLinesSummary(0, 0, 0, actor.Can(ViewAmounts) ? 0m : null, [], WorkedMinutes: 0))
                : Outcome<PrebillLinesSummary>.Missing();
        }

        var amounts = actor.Can(ViewAmounts);
        var stamp = new StringBuilder();
        foreach (var v in versions)
        {
            stamp.Append(v.Position).Append(':').Append(v.ContentVersion).Append(':').Append(v.AmountsVersion).Append(',');
        }

        stamp.Append('|').Append(query.Or ? "or" : "and").Append('|').Append(amounts ? 'v' : '-');
        foreach (var c in query.Criteria!.Conditions)
        {
            stamp.Append('|').Append(c.Field.Name).Append(':').Append(c.Operator).Append(':').Append(string.Join(',', c.Values.Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture))));
        }

        var key = new SummaryKey(tenant.SchemaName, id, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp.ToString()))));
        var listed = versions.Select(v => v.Position).ToList();
        try
        {
            return Outcome<PrebillLinesSummary>.Ok(await summaries.Cache.GetOrLoadAsync(
                key, () => AggregateAsync(id, listed, query, amounts), SummaryExpiry, s => 200L + (s.Sections.Count * 24L), ct));
        }
        catch (Exception e) when (IsTimeout(e))
        {
            return Outcome<PrebillLinesSummary>.Ok(new PrebillLinesSummary(0, 0, 0, null, [], Unavailable: true));
        }
    }

    internal static readonly TimeSpan SummaryExpiry = TimeSpan.FromMinutes(10);

    /// <summary>≈ 200 B an entry plus 24 B a section; 1 MB holds thousands of filters.</summary>
    public const long SummarySizeLimitBytes = 1024L * 1024;

    private async Task<PrebillLinesSummary> AggregateAsync(Guid id, List<int> positions, LineQuery query, bool amounts)
    {
        var lines = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id);
        if (positions.Count < MaxSummaryPositions)
        {
            lines = lines.Where(l => positions.Contains(l.MatterPosition));
        }

        var previous = db.Database.GetCommandTimeout();
        db.Database.SetCommandTimeout(LineFilterTimeout);
        try
        {
            var groups = await Filtered(lines, query).GroupBy(l => l.MatterPosition).Select(g => new
            {
                Position = g.Key,
                Rows = g.Count(),
                Lines = g.Sum(l => l.State == PrebillLineState.Billable ? 1 : 0),
                Minutes = g.Sum(l => l.State == PrebillLineState.Billable ? l.Minutes ?? 0 : 0),
                Worked = g.Sum(l => l.WorkedMinutes ?? 0),
                Value = g.Sum(l => l.State == PrebillLineState.Billable ? l.Value * l.Factor : 0m),
            }).ToListAsync(CancellationToken.None);
            var listed = positions.Count < MaxSummaryPositions ? groups : groups.Where(g => positions.Contains(g.Position)).ToList();
            listed.Sort((a, b) => a.Position.CompareTo(b.Position));
            return new PrebillLinesSummary(
                listed.Sum(g => g.Rows), listed.Sum(g => g.Lines), listed.Sum(g => g.Minutes), amounts ? Money.Round(listed.Sum(g => g.Value)) : null,
                [.. listed.Select(g => new PrebillSectionRows(g.Position, g.Rows))], WorkedMinutes: listed.Sum(g => g.Worked));
        }
        finally
        {
            db.Database.SetCommandTimeout(previous);
        }
    }

    /// <summary>A statement cancelled by its timeout: Npgsql's timeout, Oracle's ORA-01013, or the provider's own cancellation.</summary>
    private static bool IsTimeout(Exception e) =>
        e is TimeoutException or OperationCanceledException
        || e.InnerException is TimeoutException
        || e.Message.Contains("ORA-01013", StringComparison.Ordinal)
        || (e.InnerException is { } inner && inner.Message.Contains("ORA-01013", StringComparison.Ordinal));

    private sealed record SummaryKey(string Schema, Guid Prebill, string Hash);
}

/// <summary>A lines request's view: the conditions and sort (<see cref="Criteria"/>, null for none), joined by OU when <see cref="Or"/>.</summary>
public sealed record LineQuery(ListCriteria<PrebillLine>? Criteria, bool Or)
{
    public static readonly LineQuery None = new(null, false);

    public bool Active => Criteria is not null;
}
