using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>Billing Arrangements as an Export (ADR-0048 §2): the query string of <c>GET /api/billing-arrangements</c>.</summary>
internal sealed class BillingArrangementExportSource(BillingArrangementService service) : IListExportSource
{
    public string Key => "billing-arrangements";

    public string FileStem => "regras-de-faturamento";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Regras de faturamento", ["en"] = "Billing arrangements", ["es"] = "Acuerdos de facturación" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var arrangements = new ArrangementQuery(q.Id("clientId"), q.Id("feeTypeId"), q.Id("matterId"), q.Text("search"), q.Enum<ArrangementStatus>("status"), 1, 1);
        if (!BillingArrangementService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(arrangements, criteria, cancellationToken), []);
    }
}

/// <summary>Fee Types as an Export: the query string of <c>GET /api/fee-types</c> (a short list, read whole).</summary>
internal sealed class FeeTypeExportSource(FeeTypeService service) : IListExportSource
{
    public string Key => "fee-types";

    public string FileStem => "tipos-de-honorario";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Tipos de honorário", ["en"] = "Fee types", ["es"] = "Tipos de honorarios" };

    public IReadOnlyList<string> Permissions => [];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        var active = q.Boolean("active");
        if (!FeeTypeService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        return new(await service.ExportAsync(active, criteria, cancellationToken), []);
    }
}
