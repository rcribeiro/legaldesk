using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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
    private TimeSpan LineFilterTimeout => filterOptions.Timeout;

    /// <summary>The field "Editada no campo" (ux-v2 §6): <c>changedFields:in|notIn:day,narrative…</c>, one condition over the line's bit mask.</summary>
    public const string ChangedFieldsName = "changedFields";

    /// <summary>The edited fields <see cref="ChangedFieldsName"/> names, each a bit of <c>changed_fields</c>.</summary>
    internal static readonly IReadOnlyDictionary<string, PrebillLineChanges> ChangedFieldNames = new Dictionary<string, PrebillLineChanges>(StringComparer.Ordinal)
    {
        ["billableMinutes"] = PrebillLineChanges.BillableMinutes,
        ["productiveMinutes"] = PrebillLineChanges.ProductiveMinutes,
        ["billable"] = PrebillLineChanges.Billable,
        ["billedAs"] = PrebillLineChanges.BilledAs,
        ["day"] = PrebillLineChanges.Day,
        ["activityType"] = PrebillLineChanges.ActivityType,
        ["narrative"] = PrebillLineChanges.Narrative,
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
            .Boolean("instruction", l => instructions.Any(i => i.LineId == l.Id), sortable: false)
            // The entry's facts mirrored on the line (step 8b2a): only on Pre-bills with LineFacts (FactFields).
            .Reference("workedBy", l => l.WorkedById)
            .Reference("activityType", l => l.ActivityTypeId)
            // A line that isn't time has no Productive Time and counts as 0, as it does for billableMinutes and workedMinutes.
            .Number("productiveMinutes", l => l.ProductiveMinutes ?? 0);
        // billingReviewed and approval are read apart (ParseReviewed, ParseApproval): only time lines have a review state.

        if (amounts)
        {
            fields.Number("value", l => l.Value * l.Factor);
        }

        return fields.ThenBy(l => l.LineOrdinal);
    }

    /// <summary>
    /// "Editada no campo" as one condition, whatever the join (ux-v2 §6: options on one field are OU'd): <c>in</c> keeps a line edited
    /// in any of the fields, <c>(changed_fields &amp; mask) &lt;&gt; 0</c>; <c>notIn</c> a line edited in none of them, <c>= 0</c>. A bit
    /// test, BITAND on Oracle.
    /// </summary>
    private static Expression<Func<PrebillLine, bool>> ChangedTest(PrebillLineChanges mask, bool any) =>
        any ? l => (l.ChangedFields & mask) != 0 : l => (l.ChangedFields & mask) == 0;

    /// <summary>The fields that read the entry's facts mirrored on the line (step 8b2a), refused on a Pre-bill without <see cref="Prebill.LineFacts"/>.</summary>
    private static readonly HashSet<string> FactFields = ["workedBy", "activityType", "productiveMinutes", ReviewedName, ApprovalName];

    /// <summary>The problem code of a filter on the entry's facts over a Pre-bill generated before its lines kept them.</summary>
    internal const string LineFactsMissing = "line-facts-missing";

    private const string LineFactsMissingMessage =
        "This Pre-bill was generated before its lines kept these fields; cancel it and generate it again to filter by them.";

    /// <summary>
    /// The query reads the entry's facts and this Pre-bill's lines don't carry them (<see cref="Prebill.LineFacts"/> false). Asked only
    /// after a filtered page on the facts came back empty (#331 review: the page's own query keeps only lines of a Pre-bill with
    /// <c>line_facts</c>, <see cref="WithFacts"/>), so a page with lines costs nothing more and an empty one one more query.
    /// </summary>
    private async Task<bool> FactsMissingAsync(Guid id, LineQuery view, CancellationToken ct) =>
        view.Facts && await db.Prebills.AsNoTracking().AnyAsync(p => p.Id == id && !p.LineFacts, ct);

    /// <summary>The lines, when the query reads the entry's facts, only on a Pre-bill whose lines keep them (an EXISTS in the same query).</summary>
    private IQueryable<PrebillLine> WithFacts(IQueryable<PrebillLine> lines, Guid id, LineQuery view) =>
        view.Facts ? lines.Where(_ => db.Prebills.Any(p => p.Id == id && p.LineFacts)) : lines;

    /// <summary>The Billing Review state a line's <see cref="PrebillLine.ReviewState"/> ends with (<c>approval/billingReview</c>).</summary>
    private const string ReviewedState = "Reviewed";

    /// <summary>The Billing Review condition: <c>billingReviewed:eq:true|false</c>, over the review state's second part.</summary>
    internal const string ReviewedName = "billingReviewed";

    /// <summary>
    /// Reads a <c>billingReviewed:eq:true|false</c> condition as one test over the time lines (#331 review): the review state ends with
    /// <c>/Reviewed</c>, or it doesn't. A line that isn't time (an instalment, a fixed fee, an adjustment) has no review state and
    /// matches neither, so "Não revisados" lists only what someone can still mark reviewed. Null with a problem when it is not one.
    /// </summary>
    private static (Expression<Func<PrebillLine, bool>> Test, string Key)? ParseReviewed(string raw, List<ListProblem> found)
    {
        var parts = raw.Split(':', 3);
        if (parts.Length != 3 || parts[1] != "eq" || parts[2] is not ("true" or "false"))
        {
            found.Add(new("f", "invalid-filter", $"'{raw}' is not a valid filter: use {ReviewedName}:eq:true or {ReviewedName}:eq:false."));
            return null;
        }

        Expression<Func<PrebillLine, bool>> test = parts[2] == "true"
            ? l => l.ReviewState != null && l.ReviewState.EndsWith("/" + ReviewedState)
            : l => l.ReviewState != null && !l.ReviewState.EndsWith("/" + ReviewedState);
        return (test, $"{ReviewedName}:eq:{parts[2]}");
    }

    /// <summary>The Time Approval condition: <c>approval:in|notIn:Pending,Approved,Rejected</c>, over the review state's first part.</summary>
    internal const string ApprovalName = "approval";

    private static readonly string[] ApprovalStates = ["Pending", "Approved", "Rejected"];

    /// <summary>
    /// Reads an <c>approval:in|notIn:states</c> condition as one test (options on one field are OU'd, as <c>changedFields</c>): the review
    /// state starts with any of the states and a slash (<c>LIKE 'Approved/%'</c>), or with none of them. A line that isn't time has none
    /// and matches neither. Null with a problem when it is not one.
    /// </summary>
    private static (Expression<Func<PrebillLine, bool>> Test, string Key)? ParseApproval(string raw, List<ListProblem> found)
    {
        var parts = raw.Split(':', 3);
        var states = parts.Length == 3 ? parts[2].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct().Order(StringComparer.Ordinal).ToArray() : [];
        if (parts.Length < 2 || parts[1] is not ("in" or "notIn") || states.Length == 0 || states.Any(s => !ApprovalStates.Contains(s)))
        {
            found.Add(new("f", "invalid-filter", $"'{raw}' is not a valid filter: use {ApprovalName}:in:<states> or notIn, the states among {string.Join(", ", ApprovalStates)}."));
            return null;
        }

        var line = Expression.Parameter(typeof(PrebillLine), "l");
        var state = Expression.Property(line, nameof(PrebillLine.ReviewState));
        var startsWith = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;
        var any = states.Select(s => (Expression)Expression.Call(state, startsWith, Expression.Constant(s + "/"))).Aggregate(Expression.OrElse);
        var body = Expression.AndAlso(Expression.NotEqual(state, Expression.Constant(null, typeof(string))), parts[1] == "in" ? any : Expression.Not(any));
        return (Expression.Lambda<Func<PrebillLine, bool>>(body, line), $"{ApprovalName}:{parts[1]}:{string.Join(',', states)}");
    }

    /// <summary>Reads a <c>changedFields:in|notIn:names</c> condition; null with a problem when it is not one.</summary>
    private static (Expression<Func<PrebillLine, bool>> Test, string Key)? ParseChanged(string raw, List<ListProblem> found)
    {
        var parts = raw.Split(':', 3);
        var names = parts.Length == 3 ? parts[2].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : [];
        var mask = PrebillLineChanges.None;
        foreach (var name in names)
        {
            if (!ChangedFieldNames.TryGetValue(name, out var flag))
            {
                mask = PrebillLineChanges.None;
                break;
            }

            mask |= flag;
        }

        if (parts.Length < 2 || parts[1] is not ("in" or "notIn") || mask == PrebillLineChanges.None)
        {
            found.Add(new("f", "invalid-filter",
                $"'{raw}' is not a valid filter: use {ChangedFieldsName}:in:<fields> or notIn, the fields among {string.Join(", ", ChangedFieldNames.Keys)}."));
            return null;
        }

        var any = parts[1] == "in";
        return (ChangedTest(mask, any), $"{ChangedFieldsName}:{parts[1]}:{(int)mask}");
    }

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

        var conditions = new List<string>();
        var also = new List<Expression<Func<PrebillLine, bool>>>();
        var alsoKeys = new List<string>();
        NarrativeTest? narrative = null;
        var places = new List<PeriodCondition>();
        foreach (var raw in (f ?? []).Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            if (raw.StartsWith(NarrativeName + ":", StringComparison.Ordinal))
            {
                if (ParseNarrative(raw, found) is { } test)
                {
                    if (narrative is not null)
                    {
                        found.Add(new("f", "invalid-filter", "Filter by Descrição once."));
                    }

                    narrative = test;
                    alsoKeys.Add($"{NarrativeName}:{test.Operator}:{ListText.SearchKey(test.Text)}");
                }
            }
            else if (raw.StartsWith(OfficeName + ":", StringComparison.Ordinal) || raw.StartsWith(PracticeGroupName + ":", StringComparison.Ordinal))
            {
                if (ParsePlace(raw, found) is { } place)
                {
                    places.Add(place.Condition);
                    alsoKeys.Add(place.Key);
                }
            }
            else if (raw.StartsWith(ReviewedName + ":", StringComparison.Ordinal))
            {
                if (ParseReviewed(raw, found) is { } reviewed)
                {
                    also.Add(reviewed.Test);
                    alsoKeys.Add(reviewed.Key);
                }
            }
            else if (raw.StartsWith(ApprovalName + ":", StringComparison.Ordinal))
            {
                if (ParseApproval(raw, found) is { } approval)
                {
                    also.Add(approval.Test);
                    alsoKeys.Add(approval.Key);
                }
            }
            else if (!raw.StartsWith(ChangedFieldsName + ":", StringComparison.Ordinal))
            {
                conditions.Add(raw);
            }
            else if (ParseChanged(raw, found) is { } changed)
            {
                also.Add(changed.Test);
                alsoKeys.Add(changed.Key);
            }
        }

        // Descrição walks the section's lines that pass every other condition (§11, 8b2b): with OU a line could match by its Narrative
        // alone, so every line would be walked; refused, and the builder says why.
        if (narrative is not null && or == true && (f ?? []).Count(x => !string.IsNullOrWhiteSpace(x)) > 1)
        {
            found.Add(new("join", NarrativeNeedsAnd, "Descrição combines with the other conditions only with 'and'."));
        }

        // "Editado no campo", Descrição, Escritório and Grupo jurídico count toward the platform's cap on conditions like any other.
        if (conditions.Count + also.Count + places.Count + (narrative is null ? 0 : 1) > ListFields<PrebillLine>.MaxConditions)
        {
            found.Add(new("f", "too-many-conditions", $"At most {ListFields<PrebillLine>.MaxConditions} conditions."));
        }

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

        return criteria.Sort.Count == 0 && criteria.Conditions.Count == 0 && also.Count == 0 && narrative is null && places.Count == 0
            ? LineQuery.None
            : new LineQuery(criteria, or == true && narrative is null, also, alsoKeys)
            {
                Source = new LineQuerySource(sort, [.. (f ?? [])], join),
                Facts = places.Count > 0
                    || alsoKeys.Any(k => k.StartsWith(ApprovalName + ":", StringComparison.Ordinal) || k.StartsWith(ReviewedName + ":", StringComparison.Ordinal))
                    || criteria.Conditions.Any(c => FactFields.Contains(c.Field.Name)) || criteria.Sort.Any(k => FactFields.Contains(k.Field.Name)),
                Narrative = narrative,
                Places = places,
            };
    }

    /// <summary>
    /// The section's lines that meet the query's conditions (every one, or any with OU). Descrição is not among them: it is asked of
    /// Time &amp; Expense chunk by chunk over these lines (<see cref="NarrativeLinesAsync"/>). Escritório and Grupo jurídico must be
    /// resolved first (<see cref="ResolvePlacesAsync"/>).
    /// </summary>
    private static IQueryable<PrebillLine> Filtered(IQueryable<PrebillLine> lines, LineQuery query)
    {
        if (query.Places.Count > 0 && query.PlaceTests is null)
        {
            throw new InvalidOperationException("Resolve the query's Escritório and Grupo jurídico (ResolvePlacesAsync) before reading it.");
        }

        IReadOnlyList<Expression<Func<PrebillLine, bool>>> tests = query.PlaceTests is { Count: > 0 } placeTests ? [.. query.Also, .. placeTests] : query.Also;
        if (query.Or)
        {
            return query.Criteria!.FilterAny(lines, tests);
        }

        var filtered = query.Criteria!.Filter(lines);
        foreach (var test in tests)
        {
            filtered = filtered.Where(test);
        }

        return filtered;
    }

    /// <summary>
    /// One filtered or sorted page of a section's lines (ux-v2 §11): in the invoice order, the next lines past the cursor that meet
    /// the conditions (one query over the section's range, so it reads at most the section, ≤ 100,000 lines); in a view sort, a keyset
    /// page in that order with the line's place as the tiebreak (one query; the database sorts the section's matching lines). Then
    /// the page's views, as an unfiltered page: within the lines' budget.
    /// </summary>
    private async Task<Outcome<PrebillLinePage>> FilteredLinesAsync(
        Guid id, int position, LineQuery query, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        var lines = WithFacts(Filtered(db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && l.MatterPosition == position), query), id, query);
        if (query.Criteria!.Sort.Count > 0)
        {
            if (query.Criteria.CursorProblems(after).Count > 0)
            {
                return InvalidCursor<PrebillLinePage>();
            }

            var sorted = await query.Criteria.PageAsync(lines, db.Database, LineColumns, after, pageSize, ct);
            if (sorted.Items.Count == 0 && await FactsMissingAsync(id, query, ct))
            {
                return Outcome<PrebillLinePage>.Invalid("f", LineFactsMissing, LineFactsMissingMessage);
            }

            return Outcome<PrebillLinePage>.Ok(new PrebillLinePage(await ViewsAsync(sorted.Items, actor, ct), sorted.Next, pageSize));
        }

        var cursor = LineCursor.Parse(after);
        if ((cursor is null && !string.IsNullOrEmpty(after)) || (cursor is { } c && c.Position != position))
        {
            return InvalidCursor<PrebillLinePage>();
        }

        var from = cursor?.Ordinal ?? 0;
        var rows = await lines.Where(l => l.LineOrdinal > from).OrderBy(l => l.LineOrdinal).Select(LineColumns).Take(pageSize + 1).ToListAsync(ct);
        if (rows.Count == 0 && await FactsMissingAsync(id, query, ct))
        {
            return Outcome<PrebillLinePage>.Invalid("f", LineFactsMissing, LineFactsMissingMessage);
        }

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

        // The versions read also says whether the lines keep the entry's facts (#331 review: no round trip of its own).
        var ordered = sections.OrderBy(s => s.Position);
        var versions = await (query.Facts
            ? ordered.Select(s => new { s.Position, s.ContentVersion, s.AmountsVersion, Facts = db.Prebills.Any(p => p.Id == id && p.LineFacts) })
            : ordered.Select(s => new { s.Position, s.ContentVersion, s.AmountsVersion, Facts = true })).ToListAsync(ct);
        if (versions.Count > 0 && !versions[0].Facts)
        {
            return Outcome<PrebillLinesSummary>.Invalid("f", LineFactsMissing, LineFactsMissingMessage);
        }

        if (versions.Count == 0)
        {
            return await db.Prebills.AnyAsync(p => p.Id == id, ct)
                ? Outcome<PrebillLinesSummary>.Ok(new PrebillLinesSummary(0, 0, 0, actor.Can(ViewAmounts) ? 0m : null, []))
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

        foreach (var k in query.AlsoKeys)
        {
            stamp.Append('|').Append(k);
        }

        stamp.Append('|').Append(query.PlaceStamp);

        var key = new SummaryKey(tenant.SchemaName, id, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp.ToString()))));
        var listed = versions.Select(v => v.Position).ToList();
        var slug = tenant.Slug ?? throw new InvalidOperationException("No Tenant is set.");
        // Two levels (#327 review): the attempt, kept 30 s, holds what the last load answered, "unavailable" included, so a filter that
        // times out is not run again at once by every remount; the totals, kept 10 min, only when they were found. The load runs on
        // its own scope and connection, so a caller that gives up (the grid remounts on every filter change) never disposes the
        // context another waiting caller shares; the caller's own cancellation ends only its wait.
        var size = (PrebillLinesSummary s) => 200L + (s.Sections.Count * 24L);
        return Outcome<PrebillLinesSummary>.Ok(await summaries.Cache.GetOrLoadAsync(new SummaryAttempt(key), async () =>
        {
            try
            {
                return await summaries.Cache.GetOrLoadAsync(key, () => AggregateAsync(slug, id, listed, query, amounts), SummaryExpiry, size, CancellationToken.None);
            }
            catch (SummaryTimeoutException)
            {
                return new PrebillLinesSummary(0, 0, 0, null, [], Unavailable: true);
            }
        }, AttemptExpiry, size, ct));
    }

    internal static readonly TimeSpan SummaryExpiry = TimeSpan.FromMinutes(10);

    /// <summary>How long a filter's last answer, "unavailable" included, is kept before the totals are asked again.</summary>
    internal static readonly TimeSpan AttemptExpiry = TimeSpan.FromSeconds(30);

    /// <summary>≈ 200 B an entry plus 24 B a section; 1 MB holds thousands of filters.</summary>
    public const long SummarySizeLimitBytes = 1024L * 1024;

    /// <summary>
    /// The aggregate on its own Tenant scope: the query is read again there, since its conditions (the instruction's EXISTS) are bound
    /// to the context that built them.
    /// </summary>
    private async Task<PrebillLinesSummary> AggregateAsync(string slug, Guid id, List<int> positions, LineQuery query, bool amounts)
    {
        await using var scope = scopes.CreateTenantScope(slug);
        var own = scope.ServiceProvider.GetRequiredService<PrebillService>();
        var source = query.Source ?? throw new InvalidOperationException("A filtered query keeps what it was read from.");
        var again = own.ParseLineQuery(id, source.Sort, source.F, source.Join, true, out _) ?? throw new InvalidOperationException("The query was read before.");
        // Escritório and Grupo jurídico were resolved by the caller; their tests are constants, so they run here as they are.
        again = again with { PlaceTests = query.PlaceTests, PlaceStamp = query.PlaceStamp };
        return await own.AggregateHereAsync(id, positions, again, amounts);
    }

    private async Task<PrebillLinesSummary> AggregateHereAsync(Guid id, List<int> positions, LineQuery query, bool amounts)
    {
        var lines = db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id);
        if (positions.Count < MaxSummaryPositions)
        {
            lines = lines.Where(l => positions.Contains(l.MatterPosition));
        }

        // The timeout is a cancellation of the statement (both providers send the database a cancel), with the command timeout, in
        // whole seconds, as a backstop; neither is the caller's, which only stops waiting.
        db.Database.SetCommandTimeout(TimeSpan.FromSeconds(Math.Max(1, Math.Ceiling(LineFilterTimeout.TotalSeconds))));
        using var timeout = new CancellationTokenSource(LineFilterTimeout);
        try
        {
            var groups = await Filtered(lines, query).GroupBy(l => l.MatterPosition).Select(g => new
            {
                Position = g.Key,
                Rows = g.Count(),
                Lines = g.Sum(l => l.State == PrebillLineState.Billable ? 1 : 0),
                Minutes = g.Sum(l => l.State == PrebillLineState.Billable ? l.Minutes ?? 0 : 0),
                Value = g.Sum(l => l.State == PrebillLineState.Billable ? l.Value * l.Factor : 0m),
            }).ToListAsync(timeout.Token);
            var listed = positions.Count < MaxSummaryPositions ? groups : groups.Where(g => positions.Contains(g.Position)).ToList();
            listed.Sort((a, b) => a.Position.CompareTo(b.Position));
            return new PrebillLinesSummary(
                listed.Sum(g => g.Rows), listed.Sum(g => g.Lines), listed.Sum(g => g.Minutes), amounts ? Money.Round(listed.Sum(g => g.Value)) : null,
                [.. listed.Select(g => new PrebillSectionRows(g.Position, g.Rows))]);
        }
        catch (Exception e) when (timeout.IsCancellationRequested || IsTimeout(e))
        {
            throw new SummaryTimeoutException(e);
        }
    }

    /// <summary>The totals took longer than <see cref="LineFilterTimeout"/>: never kept as totals, answered as unavailable.</summary>
    private sealed class SummaryTimeoutException(Exception inner) : Exception("The filtered totals timed out.", inner);

    /// <summary>A statement stopped by the command timeout (the backstop): Npgsql's timeout or Oracle's ORA-01013.</summary>
    private static bool IsTimeout(Exception e) =>
        e is TimeoutException
        || e.InnerException is TimeoutException
        || e.Message.Contains("ORA-01013", StringComparison.Ordinal)
        || (e.InnerException is { } inner && inner.Message.Contains("ORA-01013", StringComparison.Ordinal));

    private sealed record SummaryKey(string Schema, Guid Prebill, string Hash);

    private sealed record SummaryAttempt(SummaryKey Key);
}

/// <summary>A lines request's view: the conditions and sort (<see cref="Criteria"/>, null for none), joined by OU when <see cref="Or"/>.</summary>
public sealed record LineQuery(
    ListCriteria<PrebillLine>? Criteria, bool Or, IReadOnlyList<Expression<Func<PrebillLine, bool>>> Also, IReadOnlyList<string> AlsoKeys)
{
    public static readonly LineQuery None = new(null, false, [], []);

    /// <summary>What the query was read from, to read it again on another context (the shared totals' own scope).</summary>
    public LineQuerySource? Source { get; init; }

    public bool Active => Criteria is not null;

    /// <summary>Reads the entry's facts mirrored on the lines (step 8b2a): only on a Pre-bill with <see cref="Prebill.LineFacts"/>.</summary>
    public bool Facts { get; init; }

    /// <summary>Descrição (step 8b2b): asked of Time &amp; Expense over the lines the other conditions keep, inside one section.</summary>
    public NarrativeTest? Narrative { get; init; }

    /// <summary>Escritório and Grupo jurídico (step 8b2b): the Professional Period of the line's month, resolved to tests on the worker.</summary>
    public IReadOnlyList<PeriodCondition> Places { get; init; } = [];

    /// <summary><see cref="Places"/> as tests on the line, once resolved; constants only, so another context may run them.</summary>
    public IReadOnlyList<Expression<Func<PrebillLine, bool>>>? PlaceTests { get; init; }

    /// <summary>What the resolved <see cref="Places"/> came to, for the filtered totals' cache key (a Period change is a new key).</summary>
    public string? PlaceStamp { get; init; }
}

/// <summary>A lines request's sort, conditions and join as sent.</summary>
public sealed record LineQuerySource(string? Sort, string[] F, string? Join);

/// <summary>The entries filter's limits (ux-v2 §11), one per host; tests lower the timeout on their own host only.</summary>
public sealed class PrebillLineFilterOptions
{
    /// <summary>How long the filtered totals may take before they answer "unavailable".</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a Descrição request walks a section before it answers with what it found and where to go on (ux-v2 §11).</summary>
    public TimeSpan NarrativeBudget { get; init; } = TimeSpan.FromSeconds(5);
}
