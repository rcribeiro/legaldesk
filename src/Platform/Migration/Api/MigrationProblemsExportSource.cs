using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Migration.Application;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Platform.Migration.Api;

/// <summary>
/// The rows a Pre-load left behind, as an Export (ADR-0048): <c>run=&lt;id&gt;</c>, codes and legacy IDs only (ADR-0025), for Users
/// with <c>migration-report.manage</c>. The list is the run's stored summary, so it is read whole.
/// </summary>
internal sealed class MigrationProblemsExportSource(MigrationReportService service) : IListExportSource
{
    public string Key => "migration-problems";

    public string FileStem => "registros-para-tras";

    public IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string>
    {
        ["pt-BR"] = "Registros que ficaram para trás",
        ["en"] = "Records left behind",
        ["es"] = "Registros que quedaron atrás",
    };

    public IReadOnlyList<string> Permissions { get; } = [Identity.Contracts.Permissions.MigrationReportManage];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        if (q.Id("run") is not { } run || await service.ProblemsAsync(run, cancellationToken) is not { } problems)
        {
            return ListExportPlan.Invalid([.. q.Problems, new ListProblem("run", "unknown-run", "There is no such Pre-load run.")]);
        }

        return new(ListExport.Of(problems.Count, () => ListCsv.From(problems), [("entity", p => p.Entity), ("problem", p => p.Problem), ("legacy_id", p => p.LegacyId)]), []);
    }
}
