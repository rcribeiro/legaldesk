using System.Linq.Expressions;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.TimeExpense.Dashboard;

/// <summary>
/// The <c>time-entries</c> Dataset (docs/specs/home-dashboard.md §4): Time Entries grouped by one dimension and measured in
/// minutes or counted. Row scope is <see cref="TimeEntryScope"/>, the time entries list's own rule. The filter value
/// <see cref="Me"/> on <c>professional</c> means the session User's Professional, resolved inside the query from the session's
/// sign-in (never from the request). Two groupings arrive with Custom Widgets (slice 2). The measure <c>matters</c> counts the
/// distinct Matters of a row; it needs a grouping by <c>matter</c> or <c>client</c>, which already reads one row per Matter.
/// </summary>
internal sealed class TimeEntriesDataset(
    TimeExpenseDbContext db, IMatterDirectory matters, TimeExpenseClock clock, WorkGroupDirectory directory,
    ILogger<TimeEntriesDataset> logger) : IDataset, IDatasetKey
{
    public static string DatasetKey => "time-entries";

    /// <summary>The <c>professional</c> filter value that means "the Professional linked to the session's sign-in".</summary>
    public const string Me = "me";

    public string Key => DatasetKey;

    public IReadOnlyList<string> PermissionsAnyOf => [Permissions.TimeEntriesRecord, Permissions.TimeEntriesViewAll];

    public DatasetFreshness Freshness => DatasetFreshness.Live;

    public IReadOnlyList<DatasetField> Fields { get; } =
    [
        DatasetField.Dimension("workedOn", FieldType.Date),
        DatasetField.Dimension("professional", FieldType.Reference),
        DatasetField.Dimension("matter", FieldType.Reference),
        DatasetField.Dimension("client", FieldType.Reference),
        DatasetField.Dimension("activityType", FieldType.Reference),
        DatasetField.Dimension("billable", FieldType.Boolean),
        DatasetField.Dimension("billingStatus", FieldType.Enum),
        DatasetField.Dimension("onPreBill", FieldType.Boolean),
        DatasetField.Measure("minutes", FieldType.Minutes, MeasureKind.Sum, MeasureKind.Average), // Worked Time
        // Billable Time (ADR-0053 §1): a reviewer's where set, the Worked Time otherwise; what billing reads.
        DatasetField.Measure("billableMinutes", FieldType.Minutes, MeasureKind.Sum, MeasureKind.Average),
        DatasetField.Measure("matters", FieldType.Count, MeasureKind.Count),
    ];

    public string ScopeKey(AccessSnapshot access) => TimeEntryScope.SeesAll(access.Permissions) ? "all" : "own:" + access.Login;

    public async Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken ct)
    {
        var asOf = clock.Now;
        if (query.GroupBy.Count > 1)
        {
            throw new DatasetQueryException("time-entries groups by one dimension until Custom Widgets (slice 2).");
        }

        // How time is billed only for those who see it, the list's own rule (time-entries.view-billing; access-by-permission §3.3).
        string[] billing = ["billableMinutes", "billingStatus", "onPreBill"];
        var asked = query.Measures.Select(m => m.Field).Concat(query.GroupBy.Select(g => g.Field)).Concat(query.AllFilters.Select(f => f.Field));
        if (!BillingVisibility.SeesAll(access.Permissions) && asked.FirstOrDefault(billing.Contains) is { } field)
        {
            throw new DatasetQueryException($"The '{field}' field is shown only to Profiles that see how time is billed.");
        }

        var entries = await ScopedAsync(query, access, ct);
        var group = query.GroupBy.FirstOrDefault();
        if (query.Measures.Any(m => m.Field == "matters") && group?.Field is not ("matter" or "client"))
        {
            throw new DatasetQueryException("The 'matters' measure needs a grouping by matter or client.");
        }

        List<Aggregate> rows = group?.Field switch
        {
            null => await GroupAsync(entries, e => 1, k => "all", ct),
            "workedOn" => Regrain(await GroupAsync(entries, e => e.WorkedOn, k => k.ToString("yyyy-MM-dd", null), ct), group.Grain ?? DateGrain.Day),
            "professional" => await GroupAsync(entries, e => e.ProfessionalId, k => k.ToString(), ct),
            "matter" or "client" => await GroupAsync(entries, e => e.MatterId, k => k.ToString(), ct),
            "activityType" => await GroupAsync(entries, e => e.ActivityTypeId, k => k.ToString(), ct),
            "billable" => await GroupAsync(entries, e => e.Billable, k => k ? "true" : "false", ct),
            "billingStatus" => await GroupAsync(entries, e => e.BillingStatus, k => k.ToString(), ct),
            "onPreBill" => await GroupAsync(entries, e => e.OnPreBill, k => k ? "true" : "false", ct),
            _ => throw new DatasetQueryException($"Unknown field '{group.Field}'."),
        };

        var labels = await LabelsAsync(group?.Field, rows, ct);
        if (group?.Field == "client")
        {
            rows = [.. rows.GroupBy(r => labels.ClientOf.GetValueOrDefault(r.Key, r.Key)).Select(g => new Aggregate(g.Key, g.Sum(r => r.Sum), g.Sum(r => r.Count), g.Sum(r => r.Matters), g.Sum(r => r.Billable)))];
        }

        // Largest first by the measure asked for (Billable Time for the billing Widgets, Worked Time otherwise).
        Func<Aggregate, long> size = query.Measures.FirstOrDefault()?.Field == "billableMinutes" ? r => r.Billable : r => r.Sum;
        var ordered = rows.OrderByDescending(size).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        var truncated = false;
        if (query.TopN is { } top && ordered.Count > top)
        {
            var rest = ordered.Skip(top).ToList();
            ordered = [.. ordered.Take(top), new Aggregate(DimensionValue.OthersKey, rest.Sum(r => r.Sum), rest.Sum(r => r.Count), rest.Sum(r => r.Matters), rest.Sum(r => r.Billable))];
            truncated = true;
        }

        return new DatasetResult(
            [.. ordered.Select(r => new DatasetRow(
                group is null ? [] : [r.Key == DimensionValue.OthersKey ? DimensionValue.Others : new DimensionValue(r.Key, labels.Label.GetValueOrDefault(r.Key))],
                [.. query.Measures.Select(m => Measure(m, r))]))],
            asOf,
            truncated);
    }

    /// <summary>True when a filter keeps only the session User's own Professional.</summary>
    internal static bool OwnOnly(DatasetQuery query) => query.AllFilters.Any(f => f.Field == "professional" && f.AnyOf.SequenceEqual([Me]));

    /// <summary>The entries the User may see (the list's rule), with the query's filters and period.</summary>
    private async Task<IQueryable<TimeEntry>> ScopedAsync(DatasetQuery query, AccessSnapshot access, CancellationToken ct)
    {
        var entries = db.TimeEntries.AsNoTracking();
        var login = Professional.NormalizeLogin(access.Login) ?? "";
        var mine = db.Professionals.Where(p => p.Login == login).Select(p => p.Id);
        if (!TimeEntryScope.SeesAll(access.Permissions))
        {
            // The list's rule: the User's own time and their Work Groups' (ADR-0043). A query for the User's own time only (the
            // "My …" Widgets) needs no team: it reads none, which keeps those Widgets at their query budget.
            entries = OwnOnly(query)
                ? entries.Where(e => mine.Contains(e.ProfessionalId))
                : await TimeEntryScope.VisibleAsync(db, directory, access.Login, ct, logger, recorded: TimeEntryScope.SeesRecorded(access.Permissions)) is { } visible
                    ? entries.Where(visible)
                    : entries.Where(_ => false);
        }

        foreach (var filter in query.AllFilters)
        {
            var ids = Ids(filter);
            var booleans = filter.AnyOf.Select(v => v == "true").ToList();
            var statuses = filter.AnyOf.Select(v => Enum.TryParse<BillingStatus>(v, out var s) ? s : (BillingStatus)(-1)).ToList();
            if (filter.Field == "client")
            {
                var clientMatters = await matters.IdsOfClientsAsync(ids, ct);

                entries = entries.Where(e => clientMatters.Contains(e.MatterId));
                continue;
            }

            entries = filter.Field switch
            {
                "professional" when filter.AnyOf.SequenceEqual([Me]) => entries.Where(e => mine.Contains(e.ProfessionalId)),
                "professional" => entries.Where(e => ids.Contains(e.ProfessionalId)),
                "matter" => entries.Where(e => ids.Contains(e.MatterId)),
                "activityType" => entries.Where(e => ids.Contains(e.ActivityTypeId)),
                "billable" => entries.Where(e => booleans.Contains(e.Billable)),
                "onPreBill" => entries.Where(e => booleans.Contains(e.OnPreBill)),
                "billingStatus" => entries.Where(e => statuses.Contains(e.BillingStatus)),
                _ => throw new DatasetQueryException($"Field '{filter.Field}' can't filter."),
            };
        }

        if (query.Period is { } period)
        {
            entries = entries.Where(e => e.WorkedOn >= period.From && e.WorkedOn <= period.To);
        }

        return entries;
    }

    private static List<Guid> Ids(DatasetFilter filter) => [.. filter.AnyOf.Select(v => Guid.TryParse(v, out var id) ? id : Guid.Empty)];

    private static async Task<List<Aggregate>> GroupAsync<TKey>(
        IQueryable<TimeEntry> entries, Expression<Func<TimeEntry, TKey>> key, Func<TKey, string> text, CancellationToken ct) =>
        [.. (await entries.GroupBy(key).Select(g => new
            {
                g.Key,
                Sum = g.Sum(e => (long)e.WorkedMinutes),
                Count = g.Count(),
                Billable = g.Sum(e => (long)(e.BillableMinutesSet ?? e.WorkedMinutes)),
            }).ToListAsync(ct))
            .Select(g => new Aggregate(text(g.Key), g.Sum, g.Count, 1, g.Billable))];

    /// <summary>Days folded into weeks (starting on Monday) or months.</summary>
    private static List<Aggregate> Regrain(List<Aggregate> days, DateGrain grain) =>
        grain == DateGrain.Day
            ? days
            : [.. days.GroupBy(d =>
                {
                    var day = DateOnly.ParseExact(d.Key, "yyyy-MM-dd");
                    var start = grain == DateGrain.Month ? Professional.Month(day) : day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
                    return start.ToString("yyyy-MM-dd", null);
                }).Select(g => new Aggregate(g.Key, g.Sum(d => d.Sum), g.Sum(d => d.Count), 1, g.Sum(d => d.Billable)))];

    private static decimal Measure(DatasetMeasure measure, Aggregate row) => measure.Kind switch
    {
        MeasureKind.Count when measure.Field == "matters" => row.Matters,
        MeasureKind.Count when measure.Field is null => row.Count,
        MeasureKind.Sum when measure.Field == "minutes" => row.Sum,
        MeasureKind.Average when measure.Field == "minutes" => row.Count == 0 ? 0 : (decimal)row.Sum / row.Count,
        MeasureKind.Sum when measure.Field == "billableMinutes" => row.Billable,
        MeasureKind.Average when measure.Field == "billableMinutes" => row.Count == 0 ? 0 : (decimal)row.Billable / row.Count,
        _ => throw new DatasetQueryException($"Measure {measure.Kind} of '{measure.Field}' isn't available."),
    };

    /// <summary>Labels for the grouped keys, one query per grouping (no N+1).</summary>
    private async Task<(Dictionary<string, string> Label, Dictionary<string, string> ClientOf)> LabelsAsync(string? field, List<Aggregate> rows, CancellationToken ct)
    {
        var label = new Dictionary<string, string>(StringComparer.Ordinal);
        var clientOf = new Dictionary<string, string>(StringComparer.Ordinal);
        var ids = rows.Select(r => Guid.TryParse(r.Key, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).ToList();
        switch (field)
        {
            case "matter" or "client":
                if (ids.Count > MatterLookupBatch)
                {
                    // Legal reads Matters in IN lists of 500: past that, this query breaks the 2-queries-per-Widget budget (spec §7).
                    // The Home Dashboard's performance test (spec PR 6) watches for it; the remedy is a worker summary (spec §7.5).
                    logger.LogWarning("time-entries grouped by {Field} spans {Matters} Matters: {Lookups} Matter lookups, over the Widget query budget.",
                        field, ids.Count, (ids.Count + MatterLookupBatch - 1) / MatterLookupBatch);
                }

                foreach (var (id, m) in await matters.GetAsync(ids, ct))
                {
                    label[id.ToString()] = m.Title;
                    clientOf[id.ToString()] = m.ClientId.ToString();
                    label[m.ClientId.ToString()] = m.ClientName;
                }

                break;
            case "professional":
                foreach (var p in await db.Professionals.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Initials, p.DisplayName }).ToListAsync(ct))
                {
                    label[p.Id.ToString()] = p.DisplayName ?? p.Initials;
                }

                break;
            case "activityType":
                foreach (var a in await db.ActivityTypes.AsNoTracking().Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, a.Name }).ToListAsync(ct))
                {
                    label[a.Id.ToString()] = a.Name;
                }

                break;
        }

        return (label, clientOf);
    }

    /// <summary>The Matters Legal's directory reads per query (its IN lists).</summary>
    private const int MatterLookupBatch = 500;

    /// <summary>
    /// A row's Worked Time (<see cref="Sum"/>), entries, distinct Matters (1 per row until rows are folded into Clients or
    /// "others") and Billable Time.
    /// </summary>
    private sealed record Aggregate(string Key, long Sum, int Count, int Matters, long Billable);
}
