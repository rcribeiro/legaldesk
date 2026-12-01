using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Billing.Preload;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// The Migration Report's "Valorização" section (spec, Valuation Parity Run): outcomes, Unbilled totals per currency and the flagged
/// entries of a run, and their CSV. Money: it needs <c>migration-report.manage</c> and <c>billing.view-amounts</c>.
/// </summary>
internal static class ValuationParityEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/migration/valuation-parity", async (Guid? runId, Guid? after, int? pageSize, ValuationParityQueries queries, HttpContext http, CancellationToken ct) =>
                !await http.HasPermissionAsync(Permissions.BillingViewAmounts)
                    ? Results.Forbid()
                    : await queries.SummaryAsync(runId, after, Math.Clamp(pageSize ?? 50, 1, 200), ct) is { } summary ? Results.Ok(summary) : Results.NotFound())
            .RequirePermission(Permissions.MigrationReportManage).WithTags("Migration");
    }
}

internal sealed class ValuationParityQueries(BillingDbContext db, IMatterDirectory matters, IProfessionalDirectory professionals)
{
    public async Task<Guid?> RunAsync(Guid? runId, CancellationToken ct) =>
        runId ?? await db.ValuationParity.AsNoTracking().OrderByDescending(p => p.RunAt).Select(p => (Guid?)p.RunId).FirstOrDefaultAsync(ct);

    public async Task<ParitySummary?> SummaryAsync(Guid? runId, Guid? after, int pageSize, CancellationToken ct)
    {
        if (await RunAsync(runId, ct) is not { } run)
        {
            return null;
        }

        var rows = db.ValuationParity.AsNoTracking().Where(p => p.RunId == run);
        var outcomes = await rows.GroupBy(p => p.Outcome).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var unbilled = rows.Where(p => p.BillingStatus == "Unbilled");
        var legacyTotals = await unbilled.GroupBy(p => p.LegacyCurrency).Select(g => new { g.Key, Sum = g.Sum(p => p.LegacyValue ?? 0m) }).ToListAsync(ct);
        var ourTotals = await unbilled.GroupBy(p => p.Currency).Select(g => new { g.Key, Sum = g.Sum(p => p.Value) }).ToListAsync(ct);
        var currencies = legacyTotals.Select(t => t.Key).Concat(ourTotals.Select(t => t.Key)).Distinct().OrderBy(c => c, StringComparer.Ordinal);
        var totals = currencies.Select(c => new ParityTotal(c, legacyTotals.FirstOrDefault(t => t.Key == c)?.Sum ?? 0m, ourTotals.FirstOrDefault(t => t.Key == c)?.Sum ?? 0m)).ToList();
        var flagged = ParityOutcome.Flagged.ToList();
        var query = rows.Where(p => flagged.Contains(p.Outcome));
        if (after is { } a)
        {
            query = query.Where(p => p.TimeEntryId.CompareTo(a) > 0);
        }

        var page = await query.OrderBy(p => p.TimeEntryId).Take(pageSize).ToListAsync(ct);
        var items = await DescribeAsync(page, ct);
        return new(run, outcomes, totals, items, page.Count == pageSize ? page[^1].TimeEntryId : null);
    }

    /// <summary>The flagged rows of a run in one ordered query, described a page at a time (ADR-0048 §5).</summary>
    public async Task<ListExport> ExportAsync(Guid run, CancellationToken ct)
    {
        var flagged = ParityOutcome.Flagged.ToList();
        var query = db.ValuationParity.AsNoTracking().Where(p => p.RunId == run && flagged.Contains(p.Outcome)).OrderBy(p => p.TimeEntryId);
        return ListExport.Of(await query.CountAsync(ct), () => ListPages.DescribeAsync<ValuationParityRow, ParityItem>(
            ListSnapshot.ReadAsync(db.Database, query.AsAsyncEnumerable, ct), DescribeAsync, cancellationToken: ct), [
            ("outcome", i => i.Outcome), ("legacy_id", i => i.LegacyId), ("matter", i => i.Matter), ("timekeeper", i => i.Professional),
            ("month", i => Months.Text(i.Month)), ("minutes", i => i.Minutes), ("billing_status", i => i.BillingStatus),
            ("legacy_rate", i => i.LegacyRate), ("legacy_value", i => i.LegacyValue), ("legacy_currency", i => i.LegacyCurrency),
            ("rate", i => i.Rate), ("value", i => i.Value), ("currency", i => i.Currency), ("problem", i => i.Problem)]);
    }

    private async Task<IReadOnlyList<ParityItem>> DescribeAsync(IReadOnlyList<ValuationParityRow> rows, CancellationToken ct)
    {
        var matterInfo = await matters.GetAsync([.. rows.Select(r => r.MatterId).Distinct()], ct);
        var people = await professionals.GetAsync([.. rows.Select(r => r.ProfessionalId).Distinct()], DateOnly.FromDateTime(DateTime.UtcNow), ct);
        return [.. rows.Select(r => new ParityItem(r.TimeEntryId, r.Outcome, r.LegacyId,
            matterInfo.GetValueOrDefault(r.MatterId) is { } m ? (string.IsNullOrEmpty(m.Code) ? $"{m.ClientCode}/{m.Number}" : m.Code) : null,
            people.GetValueOrDefault(r.ProfessionalId)?.Initials, r.Month, r.Minutes, r.BillingStatus, r.LegacyRate, r.LegacyValue, r.LegacyCurrency,
            r.Rate, r.Value, r.Currency, r.Problem))];
    }
}

/// <summary>Valuation parity as an Export: a run's flagged entries (<c>runId</c> in the query string, the latest run without it).</summary>
internal sealed class ValuationParityExportSource(ValuationParityQueries queries) : IListExportSource
{
    public string Key => "valuation-parity";

    public string FileStem => "conferencia-de-valores";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Conferência de valores das horas", ["en"] = "Time value check", ["es"] = "Control del valor de las horas" };

    public IReadOnlyList<string> Permissions => [LegalDesk.Platform.Identity.Contracts.Permissions.MigrationReportManage];

    public async Task<ListExportPlan> PrepareAsync(string query, ExportActor actor, CancellationToken cancellationToken)
    {
        if (!actor.Can(LegalDesk.Platform.Identity.Contracts.Permissions.BillingViewAmounts))
        {
            return ListExportPlan.Invalid([new("runId", "field-not-permitted", "Amounts need the permission to view billing amounts.")]);
        }

        var q = new ListQueryString(query);
        return await queries.RunAsync(q.Id("runId"), cancellationToken) is { } run
            ? new(await queries.ExportAsync(run, cancellationToken), [])
            : ListExportPlan.Invalid([new("runId", "not-found", "No valuation parity run yet.")]);
    }
}

public sealed record ParityTotal(string? Currency, decimal Legacy, decimal Ours);

public sealed record ParityItem(
    Guid TimeEntryId, string Outcome, string? LegacyId, string? Matter, string? Professional, DateOnly Month, int Minutes, string BillingStatus,
    decimal? LegacyRate, decimal? LegacyValue, string? LegacyCurrency, decimal Rate, decimal Value, string? Currency, string? Problem);

public sealed record ParitySummary(Guid RunId, IReadOnlyDictionary<string, int> Outcomes, IReadOnlyList<ParityTotal> Totals, IReadOnlyList<ParityItem> Flagged, Guid? Next);
