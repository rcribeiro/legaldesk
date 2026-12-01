using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Billing.Preload;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// The Pre-bill Parity Run in the Migration Report ("Pré-faturas", docs/specs/prebill-emission.md §7.1): counts per outcome,
/// reason and check, totals per currency, the flagged units a page at a time and a unit's Matters, Payors and lines. Amounts need
/// <c>billing.view-amounts</c>.
/// </summary>
internal static class PrebillParityEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/migration/prebill-parity", async (Guid? runId, long? after, int? pageSize, PrebillParityQueries queries, HttpContext http, CancellationToken ct) =>
                !await http.HasPermissionAsync(Permissions.BillingViewAmounts)
                    ? Results.Forbid()
                    : await queries.SummaryAsync(runId, after, Math.Clamp(pageSize ?? 50, 1, 200), ct) is { } summary ? Results.Ok(summary) : Results.NotFound())
            .RequirePermission(Permissions.MigrationReportManage).WithTags("Migration");

        endpoints.MapGet("/api/migration/prebill-parity/units/{unitId:guid}", async (Guid unitId, PrebillParityQueries queries, HttpContext http, CancellationToken ct) =>
                !await http.HasPermissionAsync(Permissions.BillingViewAmounts)
                    ? Results.Forbid()
                    : await queries.DetailAsync(unitId, ct) is { } detail ? Results.Ok(detail) : Results.NotFound())
            .RequirePermission(Permissions.MigrationReportManage).WithTags("Migration");
    }
}

internal sealed class PrebillParityQueries(BillingDbContext db)
{
    public async Task<Guid?> RunAsync(Guid? runId, CancellationToken ct) =>
        runId ?? await db.PrebillParityUnits.AsNoTracking().OrderByDescending(u => u.RunAt).Select(u => (Guid?)u.RunId).FirstOrDefaultAsync(ct);

    public async Task<PrebillParitySummary?> SummaryAsync(Guid? runId, long? after, int pageSize, CancellationToken ct)
    {
        if (await RunAsync(runId, ct) is not { } run)
        {
            return null;
        }

        var units = db.PrebillParityUnits.AsNoTracking().Where(u => u.RunId == run);
        var outcomes = await units.GroupBy(u => new { u.Kind, u.Outcome, u.Reason }).Select(g => new { g.Key.Kind, g.Key.Outcome, g.Key.Reason, Count = g.Count() }).ToListAsync(ct);
        var checks = new PrebillParityChecks(
            await units.CountAsync(u => u.TermsDiffer == true, ct), await units.CountAsync(u => u.GroupingDiffers == true, ct));
        var inScope = units.Where(u => u.Outcome != PrebillParityOutcome.OutOfScope);
        var totals = await inScope.GroupBy(u => new { u.Kind, u.Currency })
            .Select(g => new PrebillParityTotal(g.Key.Kind.ToString(), g.Key.Currency, g.Sum(u => u.LegacyTotal), g.Sum(u => u.OurTotal))).ToListAsync(ct);
        var flagged = PrebillParityOutcome.Flagged.ToList();
        var query = units.Where(u => flagged.Contains(u.Outcome));
        if (after is { } a)
        {
            query = query.Where(u => u.Number > a);
        }

        var page = await query.OrderBy(u => u.Number).Take(pageSize).ToListAsync(ct);
        return new(run, [.. outcomes.Select(o => new PrebillParityCount(o.Kind.ToString(), o.Outcome, o.Reason, o.Count))], checks, totals,
            [.. page.Select(Item)], page.Count == pageSize ? page[^1].Number : null);
    }

    public async Task<PrebillParityDetail?> DetailAsync(Guid unitId, CancellationToken ct)
    {
        if (await db.PrebillParityUnits.AsNoTracking().FirstOrDefaultAsync(u => u.Id == unitId, ct) is not { } unit)
        {
            return null;
        }

        var amounts = await db.PrebillParityAmounts.AsNoTracking().Where(a => a.UnitId == unitId).OrderBy(a => a.Level).ThenBy(a => a.LegacyKey).ToListAsync(ct);
        var lines = await db.PrebillParityLines.AsNoTracking().Where(l => l.UnitId == unitId).OrderBy(l => l.LegacyId).ToListAsync(ct);
        return new(Item(unit),
            [.. amounts.Select(a => new PrebillParityAmount(a.Level.ToString(), a.LegacyKey, a.LegacyGross, a.OurGross, a.LegacyDiscounts, a.OurDiscounts, a.Predicted))],
            [.. lines.Select(l => new PrebillParityLine(l.LegacyId, l.TimeEntryId, l.LegacyValue, l.OurValue, l.Outcome))]);
    }

    /// <summary>The flagged units of a run in one ordered query (ADR-0048 §5).</summary>
    public async Task<ListExport> ExportAsync(Guid run, CancellationToken ct)
    {
        var flagged = PrebillParityOutcome.Flagged.ToList();
        var query = db.PrebillParityUnits.AsNoTracking().Where(u => u.RunId == run && flagged.Contains(u.Outcome)).OrderBy(u => u.Number);
        return ListExport.Of(await query.CountAsync(ct), () => ListPages.DescribeAsync<PrebillParityUnitRow, PrebillParityItem>(
            ListSnapshot.ReadAsync(db.Database, query.AsAsyncEnumerable, ct), (rows, _) => Task.FromResult<IReadOnlyList<PrebillParityItem>>([.. rows.Select(Item)]),
            cancellationToken: ct), [
            ("outcome", i => i.Outcome), ("legacy_key", i => i.UnitKey), ("kind", i => i.Kind), ("situation", i => i.Situation),
            ("client", i => i.ClientCode), ("month", i => i.Month is { } m ? Months.Text(m) : null), ("currency", i => i.Currency),
            ("legacy_total", i => i.LegacyTotal), ("total", i => i.OurTotal), ("lines", i => i.Lines), ("differing_lines", i => i.DifferingLines),
            ("terms_differ", i => i.TermsDiffer), ("grouping_differs", i => i.GroupingDiffers)]);
    }

    private static PrebillParityItem Item(PrebillParityUnitRow u) => new(
        u.Id, u.UnitKey, u.Number, u.Kind.ToString(), u.Situation, u.Month, u.ClientCode, u.Currency, u.Outcome, u.Reason, u.LegacyTotal, u.OurTotal,
        u.Lines, u.DifferingLines, u.TermsDiffer, u.GroupingDiffers);
}

/// <summary>Pre-bill parity as an Export: a run's flagged units (<c>runId</c> in the query string, the latest run without it).</summary>
internal sealed class PrebillParityExportSource(PrebillParityQueries queries) : IListExportSource
{
    public string Key => "prebill-parity";

    public string FileStem => "conferencia-de-pre-faturas";

    public IReadOnlyDictionary<string, string> Names { get; } =
        new Dictionary<string, string> { ["pt-BR"] = "Conferência das pré-faturas", ["en"] = "Prebill check", ["es"] = "Control de las prefacturas" };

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
            : ListExportPlan.Invalid([new("runId", "not-found", "No prebill parity run yet.")]);
    }
}

public sealed record PrebillParityCount(string Kind, string Outcome, string? Reason, int Count);

public sealed record PrebillParityChecks(int TermsDiffer, int GroupingDiffers);

public sealed record PrebillParityTotal(string Kind, string? Currency, decimal Legacy, decimal Ours);

public sealed record PrebillParityItem(
    Guid Id, string UnitKey, long Number, string Kind, string? Situation, DateOnly? Month, string? ClientCode, string? Currency, string Outcome, string? Reason,
    decimal LegacyTotal, decimal OurTotal, int Lines, int DifferingLines, bool? TermsDiffer, bool? GroupingDiffers);

public sealed record PrebillParitySummary(
    Guid RunId, IReadOnlyList<PrebillParityCount> Outcomes, PrebillParityChecks Checks, IReadOnlyList<PrebillParityTotal> Totals,
    IReadOnlyList<PrebillParityItem> Flagged, long? Next);

public sealed record PrebillParityAmount(string Level, string LegacyKey, decimal LegacyGross, decimal OurGross, decimal LegacyDiscounts, decimal OurDiscounts, bool Predicted);

public sealed record PrebillParityLine(string LegacyId, Guid? TimeEntryId, decimal LegacyValue, decimal? OurValue, string Outcome);

public sealed record PrebillParityDetail(PrebillParityItem Unit, IReadOnlyList<PrebillParityAmount> Amounts, IReadOnlyList<PrebillParityLine> Lines);
