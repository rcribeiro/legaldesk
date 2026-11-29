using System.Linq.Expressions;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Dashboard;

/// <summary>
/// The <c>time-entries</c> Dataset (docs/specs/home-dashboard.md §4): Time Entries grouped by one dimension and measured in
/// minutes or counted. Row scope is <see cref="TimeEntryScope"/>, the time entries list's own rule. The filter value
/// <see cref="Me"/> on <c>professional</c> means the session User's Professional, resolved inside the query from the session's
/// sign-in (never from the request). Two groupings arrive with Custom Widgets (slice 2).
/// </summary>
internal sealed class TimeEntriesDataset(TimeExpenseDbContext db, IMatterDirectory matters, TimeExpenseClock clock) : IDataset
{
    public const string DatasetKey = "time-entries";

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
        DatasetField.Measure("minutes", FieldType.Minutes, MeasureKind.Sum, MeasureKind.Average),
    ];

    public string ScopeKey(AccessSnapshot access) => TimeEntryScope.SeesAll(access.Permissions) ? "all" : "own:" + access.Login;

    public async Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken ct)
    {
        var asOf = clock.Now;
        if (query.GroupBy.Count > 1)
        {
            throw new DatasetQueryException("time-entries groups by one dimension until Custom Widgets (slice 2).");
        }

        var entries = await ScopedAsync(query, access, ct);
        var group = query.GroupBy.FirstOrDefault();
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
            rows = [.. rows.GroupBy(r => labels.ClientOf.GetValueOrDefault(r.Key, r.Key)).Select(g => new Aggregate(g.Key, g.Sum(r => r.Sum), g.Sum(r => r.Count)))];
        }

        var ordered = rows.OrderByDescending(r => r.Sum).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        var truncated = false;
        if (query.TopN is { } top && ordered.Count > top)
        {
            var rest = ordered.Skip(top).ToList();
            ordered = [.. ordered.Take(top), new Aggregate(DimensionValue.OthersKey, rest.Sum(r => r.Sum), rest.Sum(r => r.Count))];
            truncated = true;
        }

        return new DatasetResult(
            [.. ordered.Select(r => new DatasetRow(
                group is null ? [] : [r.Key == DimensionValue.OthersKey ? DimensionValue.Others : new DimensionValue(r.Key, labels.Label.GetValueOrDefault(r.Key))],
                [.. query.Measures.Select(m => Measure(m, r))]))],
            asOf,
            truncated);
    }

    /// <summary>The entries the User may see (the list's rule), with the query's filters and period.</summary>
    private async Task<IQueryable<TimeEntry>> ScopedAsync(DatasetQuery query, AccessSnapshot access, CancellationToken ct)
    {
        var entries = db.TimeEntries.AsNoTracking();
        var login = Professional.NormalizeLogin(access.Login) ?? "";
        var mine = db.Professionals.Where(p => p.Login == login).Select(p => p.Id);
        if (!TimeEntryScope.SeesAll(access.Permissions))
        {
            entries = entries.Where(e => mine.Contains(e.ProfessionalId));
        }

        foreach (var filter in query.AllFilters)
        {
            var ids = Ids(filter);
            var booleans = filter.AnyOf.Select(v => v == "true").ToList();
            var statuses = filter.AnyOf.Select(v => Enum.TryParse<BillingStatus>(v, out var s) ? s : (BillingStatus)(-1)).ToList();
            if (filter.Field == "client")
            {
                var clientMatters = new List<Guid>();
                foreach (var client in ids)
                {
                    clientMatters.AddRange(await matters.IdsOfClientAsync(client, ct));
                }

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
        [.. (await entries.GroupBy(key).Select(g => new { g.Key, Sum = g.Sum(e => (long)e.Minutes), Count = g.Count() }).ToListAsync(ct))
            .Select(g => new Aggregate(text(g.Key), g.Sum, g.Count))];

    /// <summary>Days folded into weeks (starting on Monday) or months.</summary>
    private static List<Aggregate> Regrain(List<Aggregate> days, DateGrain grain) =>
        grain == DateGrain.Day
            ? days
            : [.. days.GroupBy(d =>
                {
                    var day = DateOnly.ParseExact(d.Key, "yyyy-MM-dd");
                    var start = grain == DateGrain.Month ? Professional.Month(day) : day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
                    return start.ToString("yyyy-MM-dd", null);
                }).Select(g => new Aggregate(g.Key, g.Sum(d => d.Sum), g.Sum(d => d.Count)))];

    private static decimal Measure(DatasetMeasure measure, Aggregate row) => measure.Kind switch
    {
        MeasureKind.Count => row.Count,
        MeasureKind.Sum when measure.Field == "minutes" => row.Sum,
        MeasureKind.Average when measure.Field == "minutes" => row.Count == 0 ? 0 : (decimal)row.Sum / row.Count,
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

    private sealed record Aggregate(string Key, long Sum, int Count);
}
