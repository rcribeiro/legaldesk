using LegalDesk.Platform.Dashboard.Contracts;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Platform.Migration.Dashboard;

/// <summary>
/// <c>admin.migration-status</c>, "Situação da migração" (docs/specs/home-dashboard.md §4): the latest finished Readiness Scan and
/// the latest finished Pre-load (and Delta, once it runs), each with when it ran, records migrated, rows left behind (which block
/// the Cutover), warnings, and a status:
/// <list type="bullet">
/// <item><c>accepted</c> ("Aceita"): the Tenant signed its report, with the name typed and when;</item>
/// <item><c>ready-for-acceptance</c> ("Pronta para aceite"): a Pre-load or Delta the Migration Report would let the Tenant sign
/// now (its own rule: nothing left behind, not signed, no newer Pre-load or Delta);</item>
/// <item><c>newer-run</c> ("Substituída por uma execução mais recente") and <c>run-in-progress</c> ("Execução mais recente em
/// andamento"): clean, but a newer Pre-load or Delta finished or is still running, so this report can't be signed;</item>
/// <item><c>ready</c> ("Sem problemas"): a Readiness Scan with no row left behind (scans are never signed);</item>
/// <item><c>problems</c> ("Com problemas"): rows were left behind.</item>
/// </list>
/// Two queries: the runs and sign-offs, then the summaries of at most three runs. Links to the Migration Report.
/// </summary>
internal sealed class MigrationStatusWidget : IWidgetDefinition
{
    public const string WidgetKey = "admin.migration-status";

    public const string Link = "/migration-report";

    private static readonly string[] Order = [MigrationRunKind.ReadinessScan, MigrationRunKind.PreLoad, MigrationRunKind.Delta];

    public string Key => WidgetKey;
    public WidgetArea Area => WidgetArea.Administration;
    public WidgetVisual Visual => WidgetVisual.List;
    public IReadOnlyList<WidgetSize> Sizes => [WidgetSize.M, WidgetSize.L];
    public WidgetSize DefaultSize => WidgetSize.M;
    public IReadOnlyList<WidgetSetting> Settings => [];
    public IReadOnlyList<string> Datasets => [MigrationRunsDataset.DatasetKey];
    public IReadOnlyList<string> ExtraPermissions => [];

    public async Task<WidgetResult> RunAsync(WidgetRun run, CancellationToken cancellationToken)
    {
        var result = await run.Data.QueryAsync(MigrationRunsDataset.DatasetKey, new DatasetQuery(
            [new("run"), new("kind"), new("startedAt"), new("finishedAt"), new("ready"), new("acceptedBy"), new("acceptBlockedBy")],
            [DatasetMeasure.Sum("migrated"), DatasetMeasure.Sum("leftBehind"), DatasetMeasure.Sum("warnings")],
            [new DatasetFilter("latest", ["true"])]), cancellationToken);
        var runs = result.Rows
            .Select(r =>
            {
                var kind = r.Dimensions[1].Key;
                var accepted = r.Dimensions[5] is { Key.Length: > 0 } a ? a : null;
                var leftBehind = (long)r.Measures[1];
                var blockedBy = r.Dimensions[6].Key;
                var status = accepted is not null ? "accepted"
                    : leftBehind > 0 || r.Dimensions[4].Key != "true" ? "problems"
                    : kind == MigrationRunKind.ReadinessScan ? "ready"
                    : blockedBy is "newer-run" or "run-in-progress" ? blockedBy
                    : blockedBy.Length == 0 ? "ready-for-acceptance"
                    : "problems";
                return new MigrationRunStatus(
                    kind, r.Dimensions[2].Key, r.Dimensions[3].Key, status, (long)r.Measures[0], leftBehind, (long)r.Measures[2],
                    accepted?.Label, accepted?.Key);
            })
            .OrderBy(r => Array.IndexOf(Order, r.Kind))
            .ToList();
        return new WidgetResult(new MigrationStatusData(runs), result.AsOf, Link);
    }
}

/// <summary>One run as the Widget lists it (web <c>features/home-dashboard/admin-widgets.tsx</c>). Instants are ISO 8601 UTC.</summary>
internal sealed record MigrationRunStatus(
    string Kind, string StartedAt, string FinishedAt, string Status, long Migrated, long LeftBehind, long Warnings, string? AcceptedBy, string? AcceptedAt);

internal sealed record MigrationStatusData(IReadOnlyList<MigrationRunStatus> Runs);
