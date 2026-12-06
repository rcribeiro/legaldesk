using System.Text.Json;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Pre-bills and their lines as Exports (docs/specs/prebill-emission.md §3.11; ADR-0048): each one ordered query read forward-only
/// on a context of its own (<see cref="ListSnapshot"/>), described 2,000 rows at a time (names through other modules, one query per
/// page each). Without <c>billing.view-amounts</c> every money column is empty, as on the screens.
/// </summary>
internal sealed class PrebillExports(
    BillingDbContext db, IClientDirectory clients, IMatterDirectory matters, IPrebillItems items, IProfessionalDirectory professionals,
    BillingClock clock, ITenantScopeFactory scopes, ITenantContext tenant)
{
    public async Task<ListExport> PrebillsAsync(PrebillQuery q, bool amounts, CancellationToken ct)
    {
        var count = await Filtered(db, q).CountAsync(ct);
        return ListExport.Of(count, () => StreamPrebillsAsync(q, ct), [
            ("number", r => r.Number), ("state", r => r.State), ("client_code", r => r.ClientCode), ("client_name", r => r.ClientName),
            ("arrangement_code", r => r.ArrangementCode), ("arrangement_name", r => r.ArrangementName), ("fees_from", r => r.FeesFrom), ("fees_to", r => r.FeesTo),
            ("currency", r => r.Currency), ("matters", r => r.Matters), ("lines", r => r.Lines), ("hours", r => Durations.ToDecimalHours(r.Minutes)),
            ("fees_gross", r => amounts ? r.FeesGross : null), ("discounts", r => amounts ? r.Discounts : null), ("fees_net", r => amounts ? r.FeesNet : null),
            ("total", r => amounts ? r.Total : null), ("values_changed", r => r.ValuesChanged), ("values_changed_by", r => amounts ? r.ValuesChangedBy : null),
            ("generated_by", r => r.GeneratedBy), ("generated_at", r => r.GeneratedAt), ("canceled_by", r => r.CanceledBy), ("canceled_at", r => r.CanceledAt),
            ("cancel_reason", r => r.CancelReason)]);
    }

    /// <summary>The lines of one Pre-bill, or of every Pre-bill of a batch, in the order of the Pre-bill page.</summary>
    public async Task<ListExport> LinesAsync(Guid? prebillId, Guid? batchId, bool amounts, CancellationToken ct)
    {
        var count = await Lines(db, prebillId, batchId).CountAsync(ct);
        return ListExport.Of(count, () => StreamLinesAsync(prebillId, batchId, ct), [
            ("prebill_number", r => r.PrebillNumber), ("matter_code", r => r.MatterCode), ("matter_title", r => r.MatterTitle), ("day", r => r.Day),
            ("kind", r => r.Kind), ("billed_as", r => r.BilledAs), ("activity_type", r => r.ActivityType), ("narrative", r => r.Narrative),
            ("hours", r => r.Minutes is { } m ? Durations.ToDecimalHours(m) : null), ("rate", r => amounts ? r.Rate : null), ("rate_currency", r => r.RateCurrency),
            ("value", r => amounts ? r.Value : null), ("approval", r => r.Approval), ("billing_review", r => r.BillingReview),
            ("instalment_number", r => r.InstalmentNumber), ("instalment_reference", r => r.InstalmentReference), ("line_state", r => r.State),
            ("edited", r => r.Edited)]);
    }

    internal static IQueryable<Prebill> Filtered(BillingDbContext context, PrebillQuery q)
    {
        var query = context.Prebills.AsNoTracking();
        if (q.State is { } state)
        {
            query = query.Where(p => p.State == state);
        }

        query = PrebillService.InTab(query, q.Tab);

        if (q.ClientId is { } clientId)
        {
            query = query.Where(p => p.ClientId == clientId);
        }

        if (q.ArrangementId is { } arrangementId)
        {
            query = query.Where(p => p.ArrangementId == arrangementId);
        }

        if (q.BatchId is { } batchId)
        {
            query = query.Where(p => p.BatchId == batchId);
        }

        if (q.BillingAttorneyId is { } attorneyId)
        {
            query = query.Where(p => p.BillingAttorneyId == attorneyId);
        }

        if (q.FeesTo is { } feesTo)
        {
            query = query.Where(p => p.FeesTo == feesTo);
        }

        return query;
    }

    private static IQueryable<PrebillLine> Lines(BillingDbContext context, Guid? prebillId, Guid? batchId) =>
        prebillId is { } id
            ? context.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id)
            : context.PrebillLines.AsNoTracking().Where(l => context.Prebills.Any(p => p.Id == l.PrebillId && p.BatchId == batchId));

    private async IAsyncEnumerable<PrebillExportRow> StreamPrebillsAsync(PrebillQuery q, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await using var scope = scopes.CreateTenantScope(tenant.Slug ?? throw new InvalidOperationException("No Tenant is set."));
        var reader = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        // Each Pre-bill with its live totals row, by key (PrebillLiveTotals, prebill-review §3.1): the header has no amounts, lines or minutes.
        var ordered = PrebillLiveTotals.Join(reader, Filtered(reader, q)).OrderByDescending(x => x.Prebill.GeneratedAt).ThenByDescending(x => x.Prebill.Id);
        var rows = ListSnapshot.ReadAsync(reader.Database, ordered.AsAsyncEnumerable, ct);
        await foreach (var row in ListPages.DescribeAsync<PrebillWithTotals, PrebillExportRow>(rows, DescribePrebillsAsync, cancellationToken: ct))
        {
            yield return row;
        }
    }

    private async Task<IReadOnlyList<PrebillExportRow>> DescribePrebillsAsync(IReadOnlyList<PrebillWithTotals> rows, CancellationToken ct)
    {
        var page = rows.Select(r => r.Prebill).ToList();
        var names = await clients.GetAsync(page.Select(p => p.ClientId).Distinct().ToList(), ct);
        var arrangementIds = page.Select(p => p.ArrangementId).Distinct().ToList();
        var arrangements = new Dictionary<Guid, (string Code, string Name)>();
        foreach (var chunk in arrangementIds.Chunk(500))
        {
            foreach (var a in await db.Arrangements.AsNoTracking().Where(a => chunk.Contains(a.Id)).Select(a => new { a.Id, a.Code, a.Name }).ToListAsync(ct))
            {
                arrangements[a.Id] = (a.Code, a.Name);
            }
        }

        return rows.Select(r =>
        {
            var (p, t) = (r.Prebill, r.Totals);
            var a = PrebillLiveTotals.Amounts(t);
            var client = names.GetValueOrDefault(p.ClientId);
            var arrangement = arrangements.GetValueOrDefault(p.ArrangementId);
            return new PrebillExportRow(
                p.Number, p.State, client?.Code, client?.Name, arrangement.Code, arrangement.Name, p.FeesFrom, p.FeesTo, p.Currency, p.MatterCount,
                t?.LineCount ?? 0, t?.Minutes ?? 0, a.FeesGross, a.Discounts, a.FeesNet, a.Total, p.ValuesChanged, p.ValuesChangedBy,
                p.GeneratedBy, p.GeneratedAt, p.CanceledBy, p.CanceledAt, p.CancelReason);
        }).ToList();
    }

    private async IAsyncEnumerable<PrebillLineExportRow> StreamLinesAsync(
        Guid? prebillId, Guid? batchId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await using var scope = scopes.CreateTenantScope(tenant.Slug ?? throw new InvalidOperationException("No Tenant is set."));
        var reader = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var ordered = Lines(reader, prebillId, batchId)
            .Join(reader.Prebills, l => l.PrebillId, p => p.Id, (l, p) => new { Line = l, p.Number })
            .OrderBy(x => x.Number).ThenBy(x => x.Line.MatterPosition).ThenBy(x => x.Line.LineOrdinal)
            .Select(x => new LineAndNumber(x.Line, x.Number));
        var rows = ListSnapshot.ReadAsync(reader.Database, ordered.AsAsyncEnumerable, ct);
        await foreach (var row in ListPages.DescribeAsync<LineAndNumber, PrebillLineExportRow>(rows, DescribeLinesAsync, cancellationToken: ct))
        {
            yield return row;
        }
    }

    private async Task<IReadOnlyList<PrebillLineExportRow>> DescribeLinesAsync(IReadOnlyList<LineAndNumber> page, CancellationToken ct)
    {
        var info = await matters.GetAsync(page.Select(x => x.Line.MatterId).Distinct().ToList(), ct);
        var texts = await items.TextsAsync(page.Where(x => x.Line.Kind != PrebillLineKind.Instalment).Select(x => x.Line.SourceId).ToList(), ct);
        var billedAs = page.Where(x => x.Line.BilledAsId is not null).Select(x => x.Line.BilledAsId!.Value).Distinct().ToList();
        var names = billedAs.Count == 0 ? new Dictionary<Guid, ProfessionalSummary>() : await professionals.GetAsync(billedAs, clock.Today, ct);
        return page.Select(x =>
        {
            var l = x.Line;
            var matter = info.GetValueOrDefault(l.MatterId);
            var text = texts.GetValueOrDefault(l.SourceId);
            var who = l.BilledAsId is { } id ? names.GetValueOrDefault(id) : null;
            var review = l.ReviewState?.Split('/');
            var (number, reference) = Instalment(l.Instalment);
            return new PrebillLineExportRow(
                x.Number, matter?.Code, matter?.Title, l.Day, l.Kind, who is null ? null : $"{who.Initials} · {who.Name}", text?.ActivityType, text?.Narrative,
                l.Minutes, l.Rate, l.RateCurrency, l.Value, review is [var a, ..] && a.Length > 0 ? a : null, review is [_, var b] && b.Length > 0 ? b : null,
                number, reference, l.State, l.Edited);
        }).ToList();
    }

    /// <summary>The instalment's number and reference period from its line JSON; its values are amounts and never exported here.</summary>
    private static (int? Number, string? Reference) Instalment(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return (null, null);
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return (root.TryGetProperty("number", out var n) && n.TryGetInt32(out var i) ? i : null,
                root.TryGetProperty("reference", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private sealed record LineAndNumber(PrebillLine Line, long Number);
}

internal sealed record PrebillExportRow(
    long Number, PrebillState State, string? ClientCode, string? ClientName, string? ArrangementCode, string? ArrangementName, DateOnly? FeesFrom,
    DateOnly FeesTo, string Currency, int Matters, int Lines, int Minutes, decimal FeesGross, decimal Discounts, decimal FeesNet, decimal Total,
    bool ValuesChanged, decimal? ValuesChangedBy, string GeneratedBy, DateTimeOffset GeneratedAt, string? CanceledBy, DateTimeOffset? CanceledAt,
    string? CancelReason);

internal sealed record PrebillLineExportRow(
    long PrebillNumber, string? MatterCode, string? MatterTitle, DateOnly Day, PrebillLineKind Kind, string? BilledAs, string? ActivityType,
    string? Narrative, int? Minutes, decimal? Rate, string? RateCurrency, decimal? Value, string? Approval, string? BillingReview, int? InstalmentNumber,
    string? InstalmentReference, PrebillLineState State = PrebillLineState.Billable, bool Edited = false);
