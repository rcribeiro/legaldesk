using System.Globalization;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.DataIssues.Dashboard;

/// <summary>
/// The <c>data-issues</c> Dataset (docs/specs/home-dashboard.md §4): Data Issues counted by <c>entity</c>, <c>code</c>,
/// <c>status</c> and the day they were raised (<c>createdOn</c>, in the Tenant's time zone). Row scope is the Data Issues list's:
/// every issue of the Tenant, for a Profile with <c>data-issues.manage</c>.
/// <para>
/// <b>Volumes:</b> up to about 20,000 issues per Tenant after a Pre-load (spec §7). One query, grouped in the database by
/// entity, code and status (a few dozen rows); with <c>createdOn</c> also by the instant raised, which a Pre-load batch shares,
/// so it still returns few rows. Served by the <c>(status, code)</c> and <c>(status, entity, code)</c> indexes.
/// </para>
/// </summary>
internal sealed class DataIssuesDataset(DataIssuesDbContext db, TimeProvider clock) : IDataset, IDatasetKey
{
    public static string DatasetKey => "data-issues";

    private static readonly TimeZoneInfo Zone = BusinessCalendar.DefaultTimeZone;

    public string Key => DatasetKey;

    public IReadOnlyList<string> PermissionsAnyOf => [Permissions.DataIssuesManage];

    public DatasetFreshness Freshness => DatasetFreshness.Live;

    public IReadOnlyList<DatasetField> Fields { get; } =
    [
        DatasetField.Dimension("entity", FieldType.Text),
        DatasetField.Dimension("code", FieldType.Text),
        DatasetField.Dimension("status", FieldType.Enum),
        DatasetField.Dimension("createdOn", FieldType.Date),
    ];

    /// <summary>Everyone with the Permission sees every issue: one scope.</summary>
    public string ScopeKey(AccessSnapshot access) => "all";

    public async Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken ct)
    {
        var asOf = clock.GetUtcNow();
        if (!access.Has(Permissions.DataIssuesManage))
        {
            return new DatasetResult([], asOf); // the list's rule: no Permission, no rows
        }

        if (query.Measures.Any(m => m.Kind != MeasureKind.Count || m.Field is not null))
        {
            throw new DatasetQueryException("data-issues is measured by count only.");
        }

        var groups = query.GroupBy.Select(g => g.Field).ToList();
        if (groups.Except(Fields.Select(f => f.Name)).FirstOrDefault() is { } unknown)
        {
            throw new DatasetQueryException($"Unknown field '{unknown}'.");
        }

        var issues = db.Issues.AsNoTracking();
        foreach (var filter in query.AllFilters)
        {
            var values = filter.AnyOf.ToList();
            var statuses = values.Select(Status).ToList();
            issues = filter.Field switch
            {
                "entity" => issues.Where(i => values.Contains(i.Entity)),
                "code" => issues.Where(i => values.Contains(i.Code)),
                "status" => issues.Where(i => statuses.Contains(i.Status)),
                _ => throw new DatasetQueryException($"Field '{filter.Field}' can't filter."),
            };
        }

        if (query.Period is { } period)
        {
            var (from, to) = (Instant(period.From), Instant(period.To.AddDays(1)));
            issues = issues.Where(i => i.RaisedAt >= from && i.RaisedAt < to);
        }

        List<(string Entity, string Code, DataIssueStatus Status, DateTimeOffset? RaisedAt, int Count)> counted = groups.Contains("createdOn")
            ? [.. (await issues.GroupBy(i => new { i.Entity, i.Code, i.Status, i.RaisedAt }).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
                .Select(g => (g.Key.Entity, g.Key.Code, g.Key.Status, (DateTimeOffset?)g.Key.RaisedAt, g.Count))]
            : [.. (await issues.GroupBy(i => new { i.Entity, i.Code, i.Status }).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
                .Select(g => (g.Key.Entity, g.Key.Code, g.Key.Status, (DateTimeOffset?)null, g.Count))];

        var grain = query.GroupBy.FirstOrDefault(g => g.Field == "createdOn")?.Grain ?? DateGrain.Day;
        var rows = counted
            .GroupBy(c => string.Join('\u001f', groups.Select(field => field switch
            {
                "entity" => c.Entity,
                "code" => c.Code,
                "status" => c.Status.ToString(),
                _ => Day(c.RaisedAt!.Value, grain),
            })), StringComparer.Ordinal)
            .Select(g => (Keys: groups.Count == 0 ? [] : g.Key.Split('\u001f'), Count: g.Sum(c => c.Count)))
            .OrderByDescending(r => r.Count)
            .ThenBy(r => string.Join('\u001f', r.Keys), StringComparer.Ordinal)
            .ToList();

        var truncated = false;
        if (query.TopN is { } top && rows.Count > top)
        {
            var rest = rows.Skip(top).Sum(r => r.Count);
            rows = [.. rows.Take(top), (Keys: groups.Select(_ => DimensionValue.OthersKey).ToArray(), Count: rest)];
            truncated = true;
        }

        return new DatasetResult(
            [.. rows.Select(r => new DatasetRow(
                [.. r.Keys.Select(k => k == DimensionValue.OthersKey ? DimensionValue.Others : new DimensionValue(k))],
                [.. query.Measures.Select(_ => (decimal)r.Count)]))],
            asOf,
            truncated);
    }

    private static DataIssueStatus Status(string value) =>
        Enum.TryParse<DataIssueStatus>(value, ignoreCase: true, out var status) ? status : (DataIssueStatus)(-1);

    /// <summary>The start of a day in the Tenant's time zone, as an instant.</summary>
    private static DateTimeOffset Instant(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    private static string Day(DateTimeOffset at, DateGrain grain)
    {
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Zone).DateTime);
        var start = grain switch
        {
            DateGrain.Month => new DateOnly(day.Year, day.Month, 1),
            DateGrain.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
            _ => day,
        };
        return start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
