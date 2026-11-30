using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>
/// The Clients list as an Export (ADR-0048 §2): the query string of <c>GET /api/clients</c>, the same filters and order, CPFs masked
/// unless the Profile has <c>clients.export-tax-ids</c> (ADR-0036 §8).
/// </summary>
internal sealed class ClientExportSource(ClientService service) : IListExportSource
{
    public string Key => "clients";

    public string FileStem => "clientes";

    public IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string> { ["pt-BR"] = "Clientes", ["en"] = "Clients", ["es"] = "Clientes" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var search = q.Text("search");
        var status = q.Enum<OpenStatus>("status");
        var stage = q.Enum<ClientStage>("stage");
        var kind = q.Enum<PersonKind>("kind");
        var withIssues = q.Boolean("withIssues");
        if (!ClientService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        var full = actor.Can(Platform.Identity.Contracts.Permissions.ClientsExportTaxIds);
        return new(await service.ExportAsync(new ClientQuery(search, status, stage, kind, 1, 1, withIssues), criteria, full, cancellationToken), [], full);
    }
}

/// <summary>The Matters list as an Export: the query string of <c>GET /api/matters</c>.</summary>
internal sealed class MatterExportSource(MatterService service) : IListExportSource
{
    public string Key => "matters";

    public string FileStem => "casos";

    public IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string> { ["pt-BR"] = "Casos", ["en"] = "Matters", ["es"] = "Asuntos" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var matterQuery = new MatterQuery(q.Id("clientId"), q.Text("search"), q.Enum<OpenStatus>("status"), q.Boolean("active"), 1, 1,
            q.Boolean("blocked"), q.Boolean("confidential"), q.Boolean("withIssues"));
        if (!MatterService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(matterQuery, criteria, cancellationToken), []);
    }
}
