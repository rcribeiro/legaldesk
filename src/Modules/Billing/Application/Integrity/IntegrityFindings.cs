using System.Globalization;
using System.Text.Json;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Integrity;

/// <summary>A finding as the admin page shows it: codes, ids, numbers and amounts only (docs/specs/billing-integrity-check.md §3).</summary>
public sealed record IntegrityFindingView(
    Guid Id, string CheckCode, string SubjectKind, Guid SubjectId, long? SubjectNumber, JsonElement Detail, DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt, int Occurrences, bool Confirmed, DateTimeOffset? ResolvedAt);

/// <summary>The last finished run, for the page's summary.</summary>
public sealed record IntegrityRunView(DateTimeOffset StartedAt, DateTimeOffset? EndedAt, int Checked, int Found, int Resolved, int Dropped, int Skipped);

public sealed record IntegrityCounts(int Open, int Pending, int Resolved);

public sealed record IntegrityFindingsPage(IReadOnlyList<IntegrityFindingView> Items, string? Next, IntegrityCounts Counts, IntegrityRunView? LastRun);

/// <summary>
/// Reads the Integrity Findings for Administração › Integridade do faturamento: keyset pages on <c>(resolved_at, last_seen_at, id)</c>,
/// newest first, 25 to 100 a page; the counts per tab over the whole table, bounded by the caps on open findings and the retention of
/// resolved ones (§4).
/// </summary>
internal sealed class IntegrityFindings(BillingDbContext db)
{
    public const int MaxPageSize = 100;

    public static readonly IReadOnlyList<string> Tabs = ["open", "pending", "resolved"];

    public async Task<IntegrityFindingsPage?> ListAsync(string? tab, string? after, int? pageSize, CancellationToken ct)
    {
        tab ??= "open";
        if (!Tabs.Contains(tab) || !TryCursor(after, out var cursor))
        {
            return null;
        }

        var size = Math.Clamp(pageSize ?? 50, 25, MaxPageSize);
        var query = db.IntegrityFindings.AsNoTracking();
        query = tab switch
        {
            "open" => query.Where(f => f.ResolvedAt == null && f.Occurrences >= 2),
            "pending" => query.Where(f => f.ResolvedAt == null && f.Occurrences < 2),
            _ => query.Where(f => f.ResolvedAt != null),
        };
        if (cursor is { } c)
        {
            query = query.Where(f => f.LastSeenAt < c.At || (f.LastSeenAt == c.At && f.Id.CompareTo(c.Id) < 0));
        }

        var rows = await query.OrderByDescending(f => f.LastSeenAt).ThenByDescending(f => f.Id).Take(size + 1).ToListAsync(ct);
        var more = rows.Count > size;
        if (more)
        {
            rows.RemoveAt(size);
        }

        var numbers = await NumbersAsync(rows, ct);
        var items = rows.Select(f => new IntegrityFindingView(f.Id, f.CheckCode, f.SubjectKind, f.SubjectId, numbers.GetValueOrDefault(f.SubjectId),
            ParseDetail(f.Detail), f.FirstSeenAt, f.LastSeenAt, f.Occurrences, f.Confirmed, f.ResolvedAt)).ToList();

        var counts = await db.IntegrityFindings.AsNoTracking()
            .GroupBy(f => f.ResolvedAt == null ? (f.Occurrences >= 2 ? 0 : 1) : 2)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var last = await db.IntegrityCheckRuns.AsNoTracking().Where(r => r.EndedAt != null).OrderByDescending(r => r.StartedAt)
            .Select(r => new IntegrityRunView(r.StartedAt, r.EndedAt, r.Checked, r.Found, r.Resolved, r.Dropped, r.Skipped)).FirstOrDefaultAsync(ct);
        return new IntegrityFindingsPage(
            items,
            more ? string.Create(CultureInfo.InvariantCulture, $"{rows[^1].LastSeenAt.UtcTicks}_{rows[^1].Id:N}") : null,
            new IntegrityCounts(Count(0), Count(1), Count(2)),
            last);

        int Count(int key) => counts.FirstOrDefault(c => c.Key == key)?.Count ?? 0;
    }

    /// <summary>A detail that does not parse (none should: details are capped before they are stored) shows as unreadable, never fails the page.</summary>
    private static JsonElement ParseDetail(string detail)
    {
        try
        {
            using var document = JsonDocument.Parse(detail);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return JsonSerializer.SerializeToElement(new { unreadable = true });
        }
    }

    private async Task<Dictionary<Guid, long>> NumbersAsync(IReadOnlyCollection<IntegrityFinding> rows, CancellationToken ct)
    {
        var numbers = new Dictionary<Guid, long>();
        var prebills = rows.Where(r => r.SubjectKind == "prebill").Select(r => r.SubjectId).Distinct().ToList();
        var invoices = rows.Where(r => r.SubjectKind == "invoice").Select(r => r.SubjectId).Distinct().ToList();
        var drafts = rows.Where(r => r.SubjectKind == "draft-invoice").Select(r => r.SubjectId).Distinct().ToList();
        foreach (var p in await db.Prebills.AsNoTracking().Where(p => prebills.Contains(p.Id)).Select(p => new { p.Id, p.Number }).ToListAsync(ct))
        {
            numbers[p.Id] = p.Number;
        }

        foreach (var i in await db.Invoices.AsNoTracking().Where(i => invoices.Contains(i.Id)).Select(i => new { i.Id, i.Number }).ToListAsync(ct))
        {
            numbers[i.Id] = i.Number;
        }

        foreach (var d in await db.DraftInvoices.AsNoTracking().Where(d => drafts.Contains(d.Id)).Select(d => new { d.Id, d.Number }).ToListAsync(ct))
        {
            numbers[d.Id] = d.Number;
        }

        return numbers;
    }

    private static bool TryCursor(string? text, out (DateTimeOffset At, Guid Id)? cursor)
    {
        cursor = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        var parts = text.Split('_');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks || !Guid.TryParseExact(parts[1], "N", out var id))
        {
            return false;
        }

        cursor = (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }
}
