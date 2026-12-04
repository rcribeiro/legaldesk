using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing.Application.Invoices;

/// <summary>
/// The Minutas list as an Export (docs/specs/invoices.md §3.14 "Exports", ADR-0048): the list's filters and tab, one ordered query read
/// forward-only on a context of its own (<see cref="ListSnapshot"/>), described 2,000 rows at a time. Every list field is a column; money
/// columns are empty without <c>billing.view-amounts</c>. The addressee JSON is not exported (structured, §3.14).
/// </summary>
internal sealed class DraftInvoiceExports(BillingDbContext db, IClientDirectory clients, ITenantScopeFactory scopes, ITenantContext tenant)
{
    public async Task<ListExport> DraftsAsync(DraftInvoiceQuery q, bool amounts, CancellationToken ct)
    {
        var count = await Query(db, q).CountAsync(ct);
        return ListExport.Of(count, () => StreamAsync(q, ct), [
            ("prefix", r => r.Prefix), ("number", r => r.Number), ("state", r => r.State), ("prebill_number", r => r.PrebillNumber),
            ("client_code", r => r.ClientCode), ("client_name", r => r.ClientName), ("arrangement_code", r => r.ArrangementCode),
            ("arrangement_name", r => r.ArrangementName), ("payor", r => r.PayorName), ("issue_date", r => r.IssueDate), ("due_date", r => r.DueDate),
            ("approval_due", r => r.ApprovalDue), ("currency", r => r.Currency), ("gross", r => amounts ? r.Gross : null),
            ("discounts", r => amounts ? r.Discounts : null), ("net", r => amounts ? r.Net : null), ("payor_currency", r => r.PayorCurrency),
            ("net_payor_currency", r => amounts ? r.NetPayorCurrency : null), ("approved_by", r => r.ApprovedBy), ("approved_at", r => r.ApprovedAt),
            ("approver_name", r => r.ApproverName), ("canceled_at", r => r.CanceledAt), ("cancel_reason", r => r.CancelReason),
            ("created_by", r => r.CreatedBy)]);
    }

    private static IQueryable<DraftInvoice> Query(BillingDbContext context, DraftInvoiceQuery q)
    {
        var query = DraftInvoiceService.Filter(context.DraftInvoices.AsNoTracking(), q);
        return DraftInvoiceService.TabState(q.Tab) is { } state ? query.Where(d => d.State == state) : query;
    }

    private async IAsyncEnumerable<DraftExportRow> StreamAsync(DraftInvoiceQuery q, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await using var scope = scopes.CreateTenantScope(tenant.Slug ?? throw new InvalidOperationException("No Tenant is set."));
        var reader = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var ordered = Query(reader, q).OrderByDescending(d => d.IssueDate).ThenByDescending(d => d.Id);
        var rows = ListSnapshot.ReadAsync(reader.Database, ordered.AsAsyncEnumerable, ct);
        await foreach (var row in ListPages.DescribeAsync<DraftInvoice, DraftExportRow>(rows, DescribeAsync, cancellationToken: ct))
        {
            yield return row;
        }
    }

    private async Task<IReadOnlyList<DraftExportRow>> DescribeAsync(IReadOnlyList<DraftInvoice> page, CancellationToken ct)
    {
        var names = await clients.GetAsync(page.Select(d => d.ClientId).Distinct().ToList(), ct);
        var arrangements = new Dictionary<Guid, (string Code, string Name)>();
        foreach (var chunk in page.Select(d => d.ArrangementId).Distinct().Chunk(500))
        {
            foreach (var a in await db.Arrangements.AsNoTracking().IgnoreAutoIncludes().Where(a => chunk.Contains(a.Id)).Select(a => new { a.Id, a.Code, a.Name }).ToListAsync(ct))
            {
                arrangements[a.Id] = (a.Code, a.Name);
            }
        }

        return page.Select(d =>
        {
            var client = names.GetValueOrDefault(d.ClientId);
            var arrangement = arrangements.GetValueOrDefault(d.ArrangementId);
            return new DraftExportRow(d.Prefix, d.Number, d.State, d.PrebillNumber, client?.Code, client?.Name, arrangement.Code, arrangement.Name, d.PayorName,
                d.IssueDate, d.DueDate, d.ApprovalDue, d.Currency, d.Gross, d.Discounts, d.Net, d.PayorCurrency, d.NetPayorCurrency, d.ApprovedBy, d.ApprovedAt,
                d.ApproverName, d.CanceledAt, d.CancelReason, d.CreatedBy);
        }).ToList();
    }
}

internal sealed record DraftExportRow(
    string? Prefix, long Number, DraftInvoiceState State, long PrebillNumber, string? ClientCode, string? ClientName, string? ArrangementCode, string? ArrangementName,
    string? PayorName, DateOnly IssueDate, DateOnly DueDate, DateOnly? ApprovalDue, string Currency, decimal Gross, decimal Discounts, decimal Net, string? PayorCurrency,
    decimal? NetPayorCurrency, string? ApprovedBy, DateTimeOffset? ApprovedAt, string? ApproverName, DateTimeOffset? CanceledAt, string? CancelReason, string CreatedBy);
