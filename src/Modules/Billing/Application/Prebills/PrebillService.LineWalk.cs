using System.Diagnostics;
using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// The entries' filter, step 8b2b (docs/specs/prebill-review-ux-v2.md §11): Descrição, asked of Time &amp; Expense chunk by chunk
/// inside one section; Escritório and Grupo jurídico, the Professional Period of the line's month resolved through
/// <see cref="IProfessionalDirectory"/> into tests on the line's worker; and the filtered list read backwards from its end
/// ("Última página" and the pages before it).
/// </summary>
internal sealed partial class PrebillService
{
    /// <summary>Descrição: <c>narrative:contains|notContains|empty|notEmpty[:text]</c>, the Time Entry's Narrative.</summary>
    internal const string NarrativeName = "narrative";

    /// <summary>Escritório: <c>office:in|notIn:ids</c>, the Office of the worker's Professional Period that month.</summary>
    internal const string OfficeName = "office";

    /// <summary>Grupo jurídico: <c>practiceGroup:in|notIn:ids</c>, the Practice Group of the worker's Professional Period that month.</summary>
    internal const string PracticeGroupName = "practiceGroup";

    /// <summary>Descrição with OU: refused (400), since a line could then match by its Narrative alone and every line would be walked.</summary>
    internal const string NarrativeNeedsAnd = "narrative-needs-and";

    /// <summary>Descrição over more than one section (422): it is read only inside one.</summary>
    internal const string NarrativeNeedsSection = "narrative-needs-section";

    /// <summary>How many lines Descrição reads at a time: the ids one <see cref="IPrebillItems.NarrativeMatchesAsync"/> call takes.</summary>
    internal const int NarrativeChunk = NarrativeTest.MaxIds;

    /// <summary>The most values an Escritório or Grupo jurídico condition takes.</summary>
    private const int MaxPlaceValues = 100;

    /// <summary>Reads a <c>narrative:op[:text]</c> condition; null with a problem when it is not one.</summary>
    private static NarrativeTest? ParseNarrative(string raw, List<ListProblem> found)
    {
        var parts = raw.Split(':', 3);
        var op = parts.Length >= 2 ? parts[1] : "";
        var text = parts.Length == 3 ? parts[2] : null;
        var needsText = op is "contains" or "notContains";
        if (!NarrativeTest.Operators.Contains(op) || (needsText && ListText.SearchKey(text) is null) || (!needsText && !string.IsNullOrEmpty(text))
            || (text?.Length ?? 0) > 200)
        {
            found.Add(new("f", "invalid-filter",
                $"'{raw}' is not a valid filter: use {NarrativeName}:contains:<text> (≤ 200 characters), notContains, empty or notEmpty."));
            return null;
        }

        return new NarrativeTest(op, needsText ? text : null);
    }

    /// <summary>Reads an <c>office|practiceGroup:in|notIn:ids</c> condition; null with a problem when it is not one.</summary>
    private static (PeriodCondition Condition, string Key)? ParsePlace(string raw, List<ListProblem> found)
    {
        var parts = raw.Split(':', 3);
        var name = parts[0];
        var values = new List<Guid>();
        var valid = parts.Length == 3 && parts[1] is ("in" or "notIn");
        foreach (var text in valid ? parts[2].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : [])
        {
            if (!Guid.TryParse(text, out var value))
            {
                valid = false;
                break;
            }

            values.Add(value);
        }

        if (!valid || values.Count == 0 || values.Count > MaxPlaceValues)
        {
            found.Add(new("f", "invalid-filter", $"'{raw}' is not a valid filter: use {name}:in:<ids> or notIn, at most {MaxPlaceValues} ids."));
            return null;
        }

        var sorted = values.Distinct().Order().ToList();
        var place = name == OfficeName ? PeriodPlace.Office : PeriodPlace.PracticeGroup;
        return (new PeriodCondition(place, sorted, parts[1] == "notIn"), $"{name}:{parts[1]}:{string.Join(',', sorted)}");
    }

    /// <summary>
    /// Escritório and Grupo jurídico as tests on the line (ux-v2 §11): one <see cref="IProfessionalDirectory.PeriodSpansAsync"/> query for
    /// every such condition, then, per condition, the workers whose Periods meet it, grouped by the months they meet it in: a worker
    /// who always meets it is in one <c>worked_by_id IN</c> (OR-ed by 500); the others are tested with the days of their spans. Only when
    /// the query has such conditions; constants only, so the totals' own scope runs them as they are.
    /// </summary>
    private async Task<LineQuery> ResolvePlacesAsync(LineQuery query, CancellationToken ct)
    {
        if (query.Places.Count == 0 || query.PlaceTests is not null)
        {
            return query;
        }

        var spans = await professionals.PeriodSpansAsync(query.Places, ct);
        var tests = new List<Expression<Func<PrebillLine, bool>>>(spans.Count);
        var stamp = new StringBuilder();
        foreach (var condition in spans)
        {
            tests.Add(SpanTest(condition));
            foreach (var s in condition.OrderBy(s => s.ProfessionalId).ThenBy(s => s.From))
            {
                stamp.Append(s.ProfessionalId.ToString("N")).Append(s.From?.ToString("yyyyMM", CultureInfo.InvariantCulture))
                    .Append('-').Append(s.Until?.ToString("yyyyMM", CultureInfo.InvariantCulture)).Append(',');
            }

            stamp.Append('|');
        }

        return query with
        {
            PlaceTests = tests,
            PlaceStamp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp.ToString()))),
        };
    }

    private static readonly System.Reflection.MethodInfo ContainsWorker =
        typeof(Enumerable).GetMethods().Single(m => m.Name == nameof(Enumerable.Contains) && m.GetParameters().Length == 2).MakeGenericMethod(typeof(Guid?));

    /// <summary>One condition's spans as one test: per span of months, the workers in it (IN lists of 500) and the line's day inside it.</summary>
    private static Expression<Func<PrebillLine, bool>> SpanTest(IReadOnlyList<ProfessionalSpan> spans)
    {
        var line = Expression.Parameter(typeof(PrebillLine), "l");
        var worker = Expression.Property(line, nameof(PrebillLine.WorkedById));
        var day = Expression.Property(line, nameof(PrebillLine.Day));
        var tests = new List<Expression>();
        foreach (var group in spans.GroupBy(s => (s.From, s.Until)).OrderBy(g => g.Key.From).ThenBy(g => g.Key.Until))
        {
            var test2 = AnyOf([.. group.Select(s => (Guid?)s.ProfessionalId).Distinct().Chunk(500)
                .Select(chunk => (Expression)Expression.Call(ContainsWorker, Expression.Constant(chunk.ToList()), worker))])!;
            if (group.Key.From is { } from)
            {
                test2 = Expression.AndAlso(test2, Expression.GreaterThanOrEqual(day, Expression.Constant(from)));
            }

            if (group.Key.Until is { } until)
            {
                test2 = Expression.AndAlso(test2, Expression.LessThan(day, Expression.Constant(until)));
            }

            tests.Add(test2);
        }

        return Expression.Lambda<Func<PrebillLine, bool>>(AnyOf(tests) ?? Expression.Constant(false), line);
    }

    /// <summary>The tests OR-ed as a balanced tree, so many spans never make a deep chain for the visitors that translate it.</summary>
    private static Expression? AnyOf(IReadOnlyList<Expression> tests) => tests.Count switch
    {
        0 => null,
        1 => tests[0],
        _ => Expression.OrElse(AnyOf([.. tests.Take(tests.Count / 2)])!, AnyOf([.. tests.Skip(tests.Count / 2)])!),
    };

    /// <summary>
    /// A page of Descrição (ux-v2 §11): the section's time lines that pass the other conditions, read in the view's order in keyset
    /// chunks of <see cref="NarrativeChunk"/>; Time &amp; Expense says which of each chunk's entries' Narratives meet the test, and the
    /// matches are kept until the page is full. 2 queries a chunk, at most 200 for a 100,000-line section. The request stops at its
    /// budget (<see cref="PrebillLineFilterOptions.NarrativeBudget"/>, 5 s) with the matches found so far, <c>partial</c>, and the
    /// cursor to go on from.
    /// </summary>
    private async Task<Outcome<PrebillLinePage>> NarrativeLinesAsync(
        Guid id, int position, LineQuery query, string? after, int pageSize, Actor actor, CancellationToken ct)
    {
        var lines = WithFacts(Filtered(db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && l.MatterPosition == position && l.Kind == PrebillLineKind.Time), query), id, query);
        var criteria = query.Criteria!;
        var sorted = criteria.Sort.Count > 0;
        var from = sorted ? null : LineCursor.Parse(after);
        var invalid = sorted
            ? criteria.CursorProblems(after).Count > 0
            : (from is null && !string.IsNullOrEmpty(after)) || (from is { } c && c.Position != position);
        if (invalid)
        {
            return InvalidCursor<PrebillLinePage>();
        }

        var clock = Stopwatch.StartNew();
        var kept = new List<Guid>(pageSize);
        var cursor = after;
        string? next = null;
        var partial = false;
        while (true)
        {
            // A chunk: the lines' ids, their entries and each one's cursor, one more row saying whether the section goes on.
            List<(Guid Id, Guid Source, Func<string> After)> chunk;
            bool more;
            if (sorted)
            {
                var rows = await criteria.PageQuery(lines, db.Database, l => new { l.Id, l.SourceId }, cursor, NarrativeChunk).ToListAsync(ct);
                more = rows.Count > NarrativeChunk;
                chunk = [.. rows.Take(NarrativeChunk).Select(r => (r.Item.Id, r.Item.SourceId, (Func<string>)(() => criteria.CursorAfter(r))))];
            }
            else
            {
                var ordinal = LineCursor.Parse(cursor)?.Ordinal ?? 0;
                var rows = await lines.Where(l => l.LineOrdinal > ordinal).OrderBy(l => l.LineOrdinal).Select(l => new { l.Id, l.SourceId, l.LineOrdinal })
                    .Take(NarrativeChunk + 1).ToListAsync(ct);
                more = rows.Count > NarrativeChunk;
                chunk = [.. rows.Take(NarrativeChunk).Select(r => (r.Id, r.SourceId, (Func<string>)(() => new LineCursor(position, r.LineOrdinal).ToString())))];
            }

            if (chunk.Count == 0)
            {
                break;
            }

            var matches = await items.NarrativeMatchesAsync([.. chunk.Select(r => r.Source)], query.Narrative!, ct);
            var full = false;
            for (var i = 0; i < chunk.Count; i++)
            {
                if (!matches.Contains(chunk[i].Source))
                {
                    continue;
                }

                kept.Add(chunk[i].Id);
                if (kept.Count == pageSize)
                {
                    full = true;
                    next = i < chunk.Count - 1 || more ? chunk[i].After() : null;
                    break;
                }
            }

            if (full || !more)
            {
                break;
            }

            cursor = chunk[^1].After();
            if (clock.Elapsed >= filterOptions.NarrativeBudget)
            {
                // The budget is spent: the matches so far and where to go on from.
                next = cursor;
                partial = true;
                break;
            }
        }

        if (kept.Count == 0 && next is null && await FactsMissingAsync(id, query, ct))
        {
            return Outcome<PrebillLinePage>.Invalid("f", LineFactsMissing, LineFactsMissingMessage);
        }

        var place = kept.Select((lineId, n) => (lineId, n)).ToDictionary(x => x.lineId, x => x.n);
        var page = kept.Count == 0
            ? []
            : (await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && kept.Contains(l.Id)).Select(LineColumns).ToListAsync(ct)).OrderBy(r => place[r.Id]).ToList();
        return Outcome<PrebillLinePage>.Ok(new PrebillLinePage(await ViewsAsync(page, actor, ct), next, pageSize) { Partial = partial });
    }

    /// <summary>
    /// Descrição's totals in one section (ux-v2 §11): the same walk in the invoice order, summing the matches, never kept in the cache
    /// (an edit of a Narrative bumps no version Billing holds). It answers by its budget with what it counted, and <c>walk.after</c>
    /// to go on from (the screen asks again and adds the counts, showing "x+ encontrados" until <c>walk.after</c> is null); the
    /// value is the whole walk's so far, its exact sum carried in the cursor and rounded once by the server.
    /// </summary>
    private async Task<Outcome<PrebillLinesSummary>> NarrativeSummaryAsync(Guid id, int position, LineQuery query, string? after, Actor actor, CancellationToken ct)
    {
        var from = SummaryCursor.Parse(after);
        if ((from is null && !string.IsNullOrEmpty(after)) || (from is { } c && c.Position != position))
        {
            return InvalidCursor<PrebillLinesSummary>();
        }

        if (query.Facts && !await db.Prebills.AsNoTracking().AnyAsync(p => p.Id == id && p.LineFacts, ct))
        {
            return await db.Prebills.AnyAsync(p => p.Id == id, ct)
                ? Outcome<PrebillLinesSummary>.Invalid("f", LineFactsMissing, LineFactsMissingMessage)
                : Outcome<PrebillLinesSummary>.Missing();
        }

        var amounts = actor.Can(ViewAmounts);
        var lines = Filtered(db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && l.MatterPosition == position && l.Kind == PrebillLineKind.Time), query);
        var clock = Stopwatch.StartNew();
        var ordinal = from?.Ordinal ?? 0;
        int rowsFound = 0, billable = 0, minutes = 0;
        var value = amounts ? from?.Value ?? 0m : 0m; // the exact sum of the parts before, carried by the cursor
        string? next = null;
        while (true)
        {
            var rows = await lines.Where(l => l.LineOrdinal > ordinal).OrderBy(l => l.LineOrdinal)
                .Select(l => new { l.SourceId, l.LineOrdinal, l.State, l.Minutes, Value = l.Value * l.Factor }).Take(NarrativeChunk + 1).ToListAsync(ct);
            var chunk = rows.Take(NarrativeChunk).ToList();
            if (chunk.Count == 0)
            {
                break;
            }

            var matches = await items.NarrativeMatchesAsync([.. chunk.Select(r => r.SourceId)], query.Narrative!, ct);
            foreach (var r in chunk.Where(r => matches.Contains(r.SourceId)))
            {
                rowsFound++;
                if (r.State == PrebillLineState.Billable)
                {
                    billable++;
                    minutes += r.Minutes ?? 0;
                    value += r.Value;
                }
            }

            ordinal = chunk[^1].LineOrdinal;
            if (rows.Count <= NarrativeChunk)
            {
                break;
            }

            if (clock.Elapsed >= filterOptions.NarrativeBudget)
            {
                next = new SummaryCursor(position, ordinal, amounts ? value : null).ToString();
                break;
            }
        }

        // Counts are this part's (the screen adds whole numbers); the value is the whole walk's so far, rounded once here, so the screen
        // never adds money.
        return Outcome<PrebillLinesSummary>.Ok(new PrebillLinesSummary(
            rowsFound, billable, minutes, amounts ? Money.Round(value) : null, [new PrebillSectionRows(position, rowsFound)],
            Walk: new PrebillSummaryWalk(next)));
    }

    /// <summary>
    /// Where a Descrição summary walk goes on: the section, the last line read and, with amounts, the exact unrounded sum of the parts
    /// before (opaque, like every cursor). A cursor written by hand changes only the totals its own sender sees.
    /// </summary>
    private readonly record struct SummaryCursor(int Position, int Ordinal, decimal? Value)
    {
        public override string ToString() => OpaqueCursor.Encode(string.Join('_',
            Position.ToString(CultureInfo.InvariantCulture), Ordinal.ToString(CultureInfo.InvariantCulture), Value?.ToString(CultureInfo.InvariantCulture) ?? ""));

        public static SummaryCursor? Parse(string? text) =>
            string.IsNullOrEmpty(text) ? null
            : OpaqueCursor.Decode(text)?.Split('_') is [var p, var o, var v] && int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var position)
                && int.TryParse(o, NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal)
                && (v.Length == 0 || decimal.TryParse(v, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _))
                ? new SummaryCursor(position, ordinal, v.Length == 0 ? null : decimal.Parse(v, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture))
                : null;
    }

    /// <summary>
    /// The filtered list read from its end (ux-v2 §11 "Última página"): <paramref name="last"/> lines, the list's last ones, or the
    /// <paramref name="pageSize"/> lines before <paramref name="before"/> (a cursor a backward page gave). One query in the opposite
    /// order (keyset, never OFFSET), the lines then put back in the view's order. <c>previous</c> reads the page before; <c>next</c>
    /// is the forward cursor after the page (null on the list's last page), so the pages after a backward one read forward again.
    /// </summary>
    private async Task<Outcome<PrebillLinePage>> BackwardLinesAsync(
        Guid id, int position, LineQuery query, string? before, int take, Actor actor, CancellationToken ct)
    {
        var lines = WithFacts(Filtered(db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && l.MatterPosition == position), query), id, query);
        List<LineRow> page;
        string? previous;
        string? next;
        if (query.Criteria!.Sort.Count > 0)
        {
            var reversed = query.Criteria.Reversed();
            if (reversed.CursorProblems(before).Count > 0)
            {
                return InvalidCursor<PrebillLinePage>();
            }

            var rows = await reversed.PageQuery(lines, db.Database, LineColumns, before, take).ToListAsync(ct);
            var got = rows.Take(take).ToList();
            previous = rows.Count > take ? reversed.CursorAfter(got[^1]) : null;
            next = before is not null && got.Count > 0 ? query.Criteria.CursorAfter(got[0]) : null;
            got.Reverse();
            page = [.. got.Select(r => r.Item)];
        }
        else
        {
            var cursor = LineCursor.Parse(before);
            if ((cursor is null && !string.IsNullOrEmpty(before)) || (cursor is { } c && c.Position != position))
            {
                return InvalidCursor<PrebillLinePage>();
            }

            var bound = cursor?.Ordinal ?? int.MaxValue;
            var rows = await lines.Where(l => l.LineOrdinal < bound).OrderByDescending(l => l.LineOrdinal).Select(LineColumns).Take(take + 1).ToListAsync(ct);
            var got = rows.Take(take).ToList();
            previous = rows.Count > take ? new LineCursor(position, got[^1].LineOrdinal).ToString() : null;
            next = before is not null && got.Count > 0 ? new LineCursor(position, got[0].LineOrdinal).ToString() : null;
            got.Reverse();
            page = got;
        }

        if (page.Count == 0 && await FactsMissingAsync(id, query, ct))
        {
            return Outcome<PrebillLinePage>.Invalid("f", LineFactsMissing, LineFactsMissingMessage);
        }

        return Outcome<PrebillLinePage>.Ok(new PrebillLinePage(await ViewsAsync(page, actor, ct), next, take) { Previous = previous });
    }
}

/// <summary>
/// Descrição's totals walk (ux-v2 §11): where it stopped (null when it read the whole section) and the exact, unrounded value of the
/// matches it counted (null without amounts), for the screen to add to the next part's.
/// </summary>
public sealed record PrebillSummaryWalk(string? After);
