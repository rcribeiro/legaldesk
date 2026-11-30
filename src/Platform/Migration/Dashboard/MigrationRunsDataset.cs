using System.Globalization;
using System.Text.Json;
using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Migration.Application;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Migration.Domain;
using LegalDesk.Platform.Migration.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Migration.Dashboard;

/// <summary>
/// The <c>migration-runs</c> Dataset (docs/specs/home-dashboard.md §4): one row per Readiness Scan, Pre-load or Delta run, as the
/// Migration Report lists them (runs recorded before the report, archive counts only, are left out). Counts and codes only, never
/// legacy names or values (ADR-0025). Row scope: the report's, every run of the Tenant for <c>migration-report.manage</c>.
/// <para>
/// <b>Dimensions:</b> <c>run</c> (its id), <c>kind</c>, <c>startedAt</c> and <c>finishedAt</c> (instants, or days with a grain),
/// <c>ready</c> (no row left behind; empty while unfinished), <c>accepted</c>, <c>acceptedBy</c> (the name typed to sign, keyed by
/// the instant signed), <c>latest</c> (the latest finished run of its kind) and <c>acceptBlockedBy</c> (why the report can't be
/// signed, by the Migration Report's own rule, <see cref="MigrationReportService.BlockedBy"/>; empty when it can). A run's dimensions depend on the run, so any
/// number of them may group. <b>Measures</b> (sums): <c>migrated</c> (records created, updated or merged), <c>leftBehind</c>
/// (rows not migrated, which block the Cutover), <c>warnings</c> (Intentional Divergences applied) and <c>dataIssues</c> raised.
/// </para>
/// <para>
/// <b>Volumes:</b> a Tenant has tens of runs (a few hundred at most). Two queries: the runs and their sign-offs without the
/// summaries, then, only when a measure needs them, the summaries of the runs that passed the filters (with <c>latest</c>, at
/// most three).
/// </para>
/// </summary>
internal sealed class MigrationRunsDataset(MigrationDbContext db, TimeProvider clock) : IDataset, IDatasetKey
{
    public static string DatasetKey => "migration-runs";

    private static readonly string[] Measured = ["migrated", "leftBehind", "warnings", "dataIssues"];

    public string Key => DatasetKey;

    public IReadOnlyList<string> PermissionsAnyOf => [Permissions.MigrationReportManage];

    public DatasetFreshness Freshness => DatasetFreshness.Live;

    public IReadOnlyList<DatasetField> Fields { get; } =
    [
        DatasetField.Dimension("run", FieldType.Reference),
        DatasetField.Dimension("kind", FieldType.Enum),
        DatasetField.Dimension("startedAt", FieldType.Date),
        DatasetField.Dimension("finishedAt", FieldType.Date),
        DatasetField.Dimension("ready", FieldType.Boolean),
        DatasetField.Dimension("accepted", FieldType.Boolean),
        DatasetField.Dimension("acceptedBy", FieldType.Text),
        DatasetField.Dimension("latest", FieldType.Boolean),
        DatasetField.Dimension("acceptBlockedBy", FieldType.Enum),
        .. Measured.Select(m => DatasetField.Measure(m, FieldType.Count, MeasureKind.Sum)),
    ];

    public string ScopeKey(AccessSnapshot access) => "all";

    public async Task<DatasetResult> QueryAsync(DatasetQuery query, AccessSnapshot access, CancellationToken ct)
    {
        var asOf = clock.GetUtcNow();
        if (!access.Has(Permissions.MigrationReportManage))
        {
            return new DatasetResult([], asOf);
        }

        foreach (var g in query.GroupBy.Select(g => g.Field).Concat(query.AllFilters.Select(f => f.Field)))
        {
            if (!Fields.Any(f => f.Name == g && f.CanGroup))
            {
                throw new DatasetQueryException($"Unknown field '{g}'.");
            }
        }

        foreach (var m in query.Measures)
        {
            if (!(m.Kind == MeasureKind.Count && m.Field is null) && !(m.Kind == MeasureKind.Sum && Measured.Contains(m.Field)))
            {
                throw new DatasetQueryException($"Measure {m.Kind} of '{m.Field}' isn't available.");
            }
        }

        // 1. The runs and their sign-offs, without the summaries (the report's list).
        var runs = await (
            from r in db.Runs.AsNoTracking().Where(r => r.Kind != MigrationRunKind.ArchiveOnly)
            join a in db.Acceptances.AsNoTracking() on r.Id equals a.RunId into signed
            from a in signed.DefaultIfEmpty()
            select new Run(r.Id, r.Kind, r.StartedAt, r.FinishedAt, r.Ready, a == null ? null : a.SignerName, a == null ? null : (DateTimeOffset?)a.AcceptedAt))
            .ToListAsync(ct);
        var latest = runs.Where(r => r.FinishedAt is not null).GroupBy(r => r.Kind)
            .Select(g => g.OrderByDescending(r => r.StartedAt).First().Id).ToHashSet();

        // The report's rule for signing, over the rows already loaded: a newer Pre-load or Delta blocks it, finished or not.
        var asRuns = runs.Select(r => new MigrationRun { Id = r.Id, Kind = r.Kind, StartedAt = r.StartedAt, FinishedAt = r.FinishedAt, Ready = r.Ready }).ToList();
        runs = [.. runs.Zip(asRuns, (r, m) => r with
        {
            BlockedBy = MigrationReportService.BlockedBy(m, asRuns, r.AcceptedAt is null ? null : new MigrationReportAcceptance { AcceptedBy = "", SignerName = r.SignerName ?? "" }),
        })];

        var kept = runs.Where(r => query.AllFilters.All(f => f.AnyOf.Contains(Value(r, f.Field, null, latest), StringComparer.Ordinal))).ToList();
        if (query.Period is { } period)
        {
            kept = [.. kept.Where(r => period.Contains(Day(r.StartedAt)))];
        }

        // 2. Only when measured: the summaries of the runs kept.
        var summaries = new Dictionary<Guid, RunSummary>();
        if (query.Measures.Any(m => m.Field is not null) && kept.Count > 0)
        {
            foreach (var chunk in kept.Select(r => r.Id).Chunk(500)) // Oracle allows at most 1,000 values in an IN list
            {
                foreach (var s in await db.Runs.AsNoTracking().Where(r => chunk.Contains(r.Id)).Select(r => new { r.Id, r.Summary }).ToListAsync(ct))
                {
                    summaries[s.Id] = Read(s.Summary);
                }
            }
        }

        var rows = kept
            .GroupBy(r => string.Join('\u001f', query.GroupBy.Select(g => Value(r, g.Field, g.Grain, latest))), StringComparer.Ordinal)
            .Select(g =>
            {
                var first = g.First();
                return new DatasetRow(
                    [.. query.GroupBy.Select(d => new DimensionValue(Value(first, d.Field, d.Grain, latest), d.Field == "acceptedBy" ? first.SignerName : null))],
                    [.. query.Measures.Select(m => m.Field is null ? g.Count() : g.Sum(r => Measure(summaries.GetValueOrDefault(r.Id), m.Field)))]);
            })
            .ToList();
        return new DatasetResult(rows, asOf);
    }

    private static decimal Measure(RunSummary? summary, string field)
    {
        if (summary is null)
        {
            return 0;
        }

        var entities = summary.Entities.Where(e => e.Key != "archive").Select(e => e.Value).ToList();
        return field switch
        {
            "migrated" => entities.Sum(e => e.Created + e.Updated + e.Merged),
            "leftBehind" => entities.Sum(e => e.Problems.Values.Sum()),
            "warnings" => entities.Sum(e => e.Warnings.Values.Sum()),
            _ => entities.Sum(e => e.Issues.Values.Sum()),
        };
    }

    private static string Value(Run r, string field, DateGrain? grain, HashSet<Guid> latest) => field switch
    {
        "run" => r.Id.ToString(),
        "kind" => r.Kind,
        "startedAt" => At(r.StartedAt, grain),
        "finishedAt" => r.FinishedAt is { } f ? At(f, grain) : "",
        "ready" => r.Ready is { } ready ? Bool(ready) : "",
        "accepted" => Bool(r.AcceptedAt is not null),
        "acceptedBy" => r.AcceptedAt is { } at ? At(at, null) : "",
        "latest" => Bool(latest.Contains(r.Id)),
        "acceptBlockedBy" => r.BlockedBy ?? "",
        _ => throw new DatasetQueryException($"Unknown field '{field}'."),
    };

    private static string Bool(bool value) => value ? "true" : "false";

    /// <summary>An instant as ISO 8601 (UTC), or its day, week (from Monday) or month in the Tenant's time zone.</summary>
    private static string At(DateTimeOffset at, DateGrain? grain)
    {
        if (grain is null)
        {
            return at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        var day = Day(at);
        var start = grain switch
        {
            DateGrain.Month => new DateOnly(day.Year, day.Month, 1),
            DateGrain.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
            _ => day,
        };
        return start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static DateOnly Day(DateTimeOffset at) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Calendar.Contracts.BusinessCalendar.DefaultTimeZone).DateTime);

    private static RunSummary Read(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<RunSummary>(json, MigrationRunLog.Json) ?? new RunSummary();
        }
        catch (JsonException)
        {
            return new RunSummary();
        }
    }

    private sealed record Run(Guid Id, string Kind, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, bool? Ready, string? SignerName, DateTimeOffset? AcceptedAt)
    {
        public string? BlockedBy { get; init; }
    }
}
