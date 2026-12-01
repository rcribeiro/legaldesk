using LegalDesk.Platform.DataIssues.Application;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Platform.DataIssues.Api;

/// <summary>
/// Data Issues as an Export (ADR-0048 §2), for Users with <c>data-issues.manage</c>: the query string of <c>GET /api/data-issues</c>,
/// every status unless one is asked for (a Cutover's clean-up needs them all).
/// </summary>
internal sealed class DataIssueExportSource(DataIssueService service) : IListExportSource
{
    public string Key => "data-issues";

    public string FileStem => "pendencias";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Pendências de cadastro", ["en"] = "Data issues", ["es"] = "Pendientes de registro" };

    public IReadOnlyList<string> Permissions { get; } = [Identity.Contracts.Permissions.DataIssuesManage];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        if (!DataIssueService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems))
        {
            return ListExportPlan.Invalid(problems);
        }

        if (service.LegacyValueProblems(criteria, actor.Can) is { Count: > 0 } refused)
        {
            return ListExportPlan.Invalid(refused);
        }

        DataIssueStatus? status = null;
        if (q.Text("status") is { Length: > 0 } s && !s.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            status = q.Enum<DataIssueStatus>("status");
            if (status is null)
            {
                return ListExportPlan.Invalid(q.Problems); // as the list would: an unknown status is a bad request, not "Open"
            }
        }
        return new(await service.ExportAsync(new DataIssueQuery(q.Text("entity"), q.Text("code"), status, Criteria: criteria, Hidden: service.HiddenFor(actor.Can), Has: actor.Can), cancellationToken), []);
    }
}
