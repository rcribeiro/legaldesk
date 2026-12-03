using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Exports.Domain;
using LegalDesk.Platform.Exports.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Platform.Exports.Application;

/// <summary>
/// Administração › Exportações exported as a list (Spec §4.2): the audit of every User's Exports, for Users with
/// <c>exports.view-all</c>. The rows are read on a context of their own: the writer records progress on this module's context.
/// </summary>
internal sealed class ExportsListSource(ExportsDbContext db, ITenantScopeFactory scopes, ITenantContext tenant) : IListExportSource
{
    public string Key => "exports";

    public string FileStem => "exportacoes";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Exportações", ["en"] = "Exports", ["es"] = "Exportaciones" };

    public IReadOnlyList<string> Permissions { get; } = [Identity.Contracts.Permissions.ExportsViewAll];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        var q = new ListQueryString(query);
        if (!ExportService.Fields.TryParse(q.Text("sort"), q.All("f"), out var criteria, out var problems) || q.Problems.Count > 0)
        {
            return ListExportPlan.Invalid([.. problems, .. q.Problems]);
        }

        var rows = await Filter(db, criteria, q.Text("tab")).CountAsync(cancellationToken);
        return new ListExportPlan(ListExport.Of(rows, () => StreamAsync(criteria, q.Text("tab"), cancellationToken), Columns), []);
    }

    private async IAsyncEnumerable<Export> StreamAsync(ListCriteria<Export> criteria, string? tab, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await using var scope = scopes.CreateTenantScope(tenant.Slug!);
        var reader = scope.ServiceProvider.GetRequiredService<ExportsDbContext>();
        await foreach (var export in ListSnapshot.ReadAsync(reader.Database, () => criteria.Order(Filter(reader, criteria, tab), reader.Database).AsAsyncEnumerable(), ct))
        {
            yield return export;
        }
    }

    private static IQueryable<Export> Filter(ExportsDbContext context, ListCriteria<Export> criteria, string? tab)
    {
        var query = criteria.Filter(context.Exports.AsNoTracking());
        return tab switch
        {
            "running" => query.Where(e => e.State == ExportState.Queued || e.State == ExportState.Running),
            "ready" => query.Where(e => e.State == ExportState.Ready),
            _ => query,
        };
    }

    private static readonly IReadOnlyList<(string, Func<Export, object?>)> Columns =
    [
        ("requested_at", e => e.RequestedAt), ("requested_by", e => e.RequestedBy), ("list", e => e.ListKey), ("filters", e => e.Query),
        ("filter_labels", e => e.FilterLabels?.Replace("\n", "; ", StringComparison.Ordinal)),
        ("full_tax_ids", e => e.FullTaxIds), ("contacts", e => e.Contacts), ("state", e => e.State), ("rows", e => e.RowsWritten > 0 ? e.RowsWritten : e.RowsExpected),
        ("started_at", e => e.StartedAt), ("finished_at", e => e.FinishedAt), ("error", e => e.ErrorCode), ("canceled_by", e => e.CanceledBy),
    ];
}
