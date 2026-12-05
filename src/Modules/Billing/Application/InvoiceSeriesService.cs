using System.Globalization;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>A reserved range as the API shows it.</summary>
public sealed record ReservedRangeView(Guid Id, long From, long To, string? Reason, bool Migrated, bool Removable);

/// <summary>An Invoice Numbering Series as the API shows it, with its office's name and its reserved ranges (≤ 100 per series).</summary>
public sealed record InvoiceSeriesView(
    Guid Id, int Version, Guid OfficeId, string OfficeName, bool OfficeActive, SeriesDocument Document, SeriesKind Kind, long FirstNumber,
    long NextNumber, long? LastNumber, long? HighestIssued, long MinimumNext, string? Prefix, bool Active, bool Migrated, IReadOnlyList<ReservedRangeView> Reserved)
{
    /// <summary>Its range overlaps another Invoice series of its office (a Pre-load against an admin's series, §3.3): the list flags it.</summary>
    public bool Overlaps { get; init; }
}

/// <summary>A change of a series, newest first.</summary>
public sealed record InvoiceSeriesChangeView(Guid Id, DateTimeOffset OccurredAt, string ChangedBy, string Action, string? Detail);

/// <summary>A new series as sent.</summary>
public sealed record InvoiceSeriesNew(Guid? OfficeId, SeriesDocument? Document, SeriesKind? Kind, long? FirstNumber, long? LastNumber, string? Prefix);

/// <summary>A series' change as sent: next number (upward only), ceiling, prefix, active.</summary>
public sealed record InvoiceSeriesEdit(int Version, long? NextNumber, long? LastNumber, string? Prefix, bool? Active);

/// <summary>
/// Invoice Numbering Series (docs/specs/invoices.md §3.3): Administração › Séries de faturas, <c>invoice-series.manage</c>. A Tenant
/// has at most a few per office (≤ 200 in all, §4), so the list is read whole, ordered by office name, document and kind.
/// Every change writes a history row in the same transaction.
/// </summary>
internal sealed class InvoiceSeriesService(BillingDbContext db, BillingClock clock, IReferenceLists referenceLists)
{
    /// <summary>A series has at most this many reserved ranges (§4: ≤ 100 rows read on every allocation).</summary>
    public const int MaxReservedRanges = 100;

    public const int HistoryPageSize = 50;

    public async Task<IReadOnlyList<InvoiceSeriesView>> ListAsync(CancellationToken ct)
    {
        var rows = await db.InvoiceSeries.AsNoTracking().Include(s => s.Reserved).ToListAsync(ct);
        var offices = await referenceLists.GetAsync(ReferenceList.Office, rows.Select(r => r.OfficeId).Distinct().ToList(), ct);
        var overlapping = Overlaps(rows);
        return rows.Select(r => View(r, offices.GetValueOrDefault(r.OfficeId)) with { Overlaps = overlapping.Contains(r.Id) })
            .OrderBy(v => v.OfficeName, StringComparer.Create(CultureInfo.GetCultureInfo("pt-BR"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace))
            .ThenBy(v => v.Document).ThenBy(v => v.Kind).ToList();
    }

    public async Task<InvoiceSeriesView?> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await db.InvoiceSeries.AsNoTracking().Include(s => s.Reserved).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        var offices = await referenceLists.GetAsync(ReferenceList.Office, [row.OfficeId], ct);
        var overlaps = row.Document == SeriesDocument.Invoice
            && Overlaps(await db.InvoiceSeries.AsNoTracking().Where(s => s.OfficeId == row.OfficeId && s.Document == SeriesDocument.Invoice).ToListAsync(ct)).Contains(row.Id);
        return View(row, offices.GetValueOrDefault(row.OfficeId)) with { Overlaps = overlaps };
    }

    /// <summary>A page of a series' history, newest first; <paramref name="before"/> is the last row of the previous page (keyset, ADR-0048).</summary>
    public async Task<(IReadOnlyList<InvoiceSeriesChangeView> Rows, bool More)?> HistoryAsync(Guid id, Guid? before, CancellationToken ct)
    {
        if (!await db.InvoiceSeries.AnyAsync(s => s.Id == id, ct))
        {
            return null;
        }

        var query = db.InvoiceSeriesChanges.AsNoTracking().Where(c => c.SeriesId == id);
        if (before is { } b && await db.InvoiceSeriesChanges.AsNoTracking().Where(c => c.Id == b && c.SeriesId == id).Select(c => new { c.OccurredAt, c.Id }).FirstOrDefaultAsync(ct) is { } last)
        {
            query = query.Where(c => c.OccurredAt < last.OccurredAt || (c.OccurredAt == last.OccurredAt && c.Id.CompareTo(last.Id) < 0));
        }

        var rows = await query.OrderByDescending(c => c.OccurredAt).ThenByDescending(c => c.Id).Take(HistoryPageSize + 1)
            .Select(c => new InvoiceSeriesChangeView(c.Id, c.OccurredAt, c.ChangedBy, c.Action, c.Detail)).ToListAsync(ct);
        return (rows.Take(HistoryPageSize).ToList(), rows.Count > HistoryPageSize);
    }

    /// <summary>
    /// An office's Invoice numbers are continuous per office (invoices.md §3.3, D3; SISJURI -20051, ATU:10817-10834): the ranges
    /// <c>[first, last]</c> of its Invoice series (active or not; no last = up to the maximum) never overlap, so two series never give
    /// one number twice and the unique <c>invoice (office_id, invoice_number)</c> never fires. A handful of rows by the office.
    /// </summary>
    private async Task<FieldProblem?> OverlapAsync(Guid officeId, Guid? self, long first, long? last, CancellationToken ct)
    {
        var top = last ?? InvoiceNumberingSeries.MaxNumber;
        var other = await db.InvoiceSeries.AsNoTracking()
            .Where(s => s.OfficeId == officeId && s.Document == SeriesDocument.Invoice && s.Id != self
                && s.FirstNumber <= top && first <= (s.LastNumber ?? InvoiceNumberingSeries.MaxNumber))
            .OrderBy(s => s.FirstNumber).Select(s => new { s.Kind, s.FirstNumber, s.LastNumber }).FirstOrDefaultAsync(ct);
        return other is null
            ? null
            : new FieldProblem("lastNumber", "series-overlaps", "This range overlaps another invoice series of the office: give each series its own range.",
                new Dictionary<string, string>
                {
                    ["kind"] = other.Kind.ToString(),
                    ["from"] = other.FirstNumber.ToString(CultureInfo.InvariantCulture),
                    ["to"] = (other.LastNumber ?? InvoiceNumberingSeries.MaxNumber).ToString(CultureInfo.InvariantCulture),
                });
    }

    /// <summary>
    /// Locks the office's series rows in id order (≤ a handful), waiting at most 5 s, so two saves that check its Invoice ranges for
    /// overlaps run one after the other (§3.3, review of 4b-1); false when the wait timed out. The first series of an office has no row
    /// to lock: two created at the same instant are kept apart by the unique <c>invoice (office_id, invoice_number)</c> (an issue that would
    /// repeat a number fails, never writes it) and reported by the Cutover check (§6.6).
    /// </summary>
    private async Task<bool> LockOfficeAsync(Guid officeId, CancellationToken ct)
    {
        try
        {
            if (db.IsOracle())
            {
                await db.Database.ExecuteSqlAsync($"SELECT ID FROM INVOICE_SERIES WHERE OFFICE_ID = {officeId} ORDER BY ID FOR UPDATE WAIT 5", ct);
            }
            else
            {
                await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s'", ct);
                await db.Database.ExecuteSqlAsync($"SELECT id FROM invoice_series WHERE office_id = {officeId} ORDER BY id FOR UPDATE", ct);
            }

            return true;
        }
        catch (Exception e) when (Prebills.PrebillLocks.IsLockTimeout(e))
        {
            return false;
        }
    }

    private static Outcome<InvoiceSeriesView> Busy() =>
        new(default, [new FieldProblem("", "busy", "Someone else is saving this office's series; try again.")], Stale: true);

    public async Task<Outcome<InvoiceSeriesView>> CreateAsync(InvoiceSeriesNew data, Actor actor, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        if (data.OfficeId is not { } officeId)
        {
            problems.Add(new("officeId", "required", "Choose the billing office."));
        }
        else if (!(await referenceLists.GetAsync(ReferenceList.Office, [officeId], ct)).TryGetValue(officeId, out var office) || !office.Active)
        {
            problems.Add(new("officeId", "office-unknown", "This office doesn't exist or is inactive."));
        }

        if (data.Document is null)
        {
            problems.Add(new("document", "required", "Choose what the series numbers."));
        }

        if (data.Document == SeriesDocument.Invoice && data.Kind is null)
        {
            problems.Add(new("kind", "required", "Choose the kind of series."));
        }

        if (data.FirstNumber is not { } first)
        {
            problems.Add(new("firstNumber", "required", "Type the first number."));
        }
        else if (first is < 1 or > InvoiceNumberingSeries.MaxNumber)
        {
            problems.Add(new("firstNumber", "out-of-range", $"Between 1 and {InvoiceNumberingSeries.MaxNumber}."));
        }

        CheckCeiling(data.LastNumber, data.FirstNumber, problems);
        CheckPrefix(data.Prefix, problems);
        if (problems.Count > 0)
        {
            return Outcome<InvoiceSeriesView>.Invalid(problems);
        }

        var document = data.Document!.Value;
        var kind = document == SeriesDocument.Draft ? SeriesKind.Standard : data.Kind!.Value;
        if (await db.InvoiceSeries.AnyAsync(s => s.OfficeId == data.OfficeId && s.Document == document && s.Kind == kind, ct))
        {
            return Outcome<InvoiceSeriesView>.Invalid("kind", "duplicate-series", "This office already has this series.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (document == SeriesDocument.Invoice)
        {
            if (!await LockOfficeAsync(data.OfficeId!.Value, ct))
            {
                return Busy();
            }

            if (await OverlapAsync(data.OfficeId!.Value, null, data.FirstNumber!.Value, data.LastNumber, ct) is { } overlap)
            {
                return Outcome<InvoiceSeriesView>.Invalid([overlap with { Path = data.LastNumber is null ? "lastNumber" : "firstNumber" }]);
            }
        }

        var now = clock.Now;
        var series = InvoiceNumberingSeries.Create(data.OfficeId!.Value, document, kind, data.FirstNumber!.Value, data.LastNumber, data.Prefix, actor.Login, now);
        db.InvoiceSeries.Add(series);
        db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(series.Id, "created",
            string.Create(CultureInfo.InvariantCulture, $"{document} {kind}, first {series.FirstNumber}{(series.LastNumber is { } l ? $", last {l}" : "")}"), actor.Login, now));
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException e) when (Prebills.PrebillLocks.IsLockTimeout(e))
        {
            // The insert waited on another save's lock past the 5 s timeout: busy, not a duplicate.
            return Busy();
        }
        catch (DbUpdateException)
        {
            return Outcome<InvoiceSeriesView>.Invalid("kind", "duplicate-series", "This office already has this series.");
        }

        return Outcome<InvoiceSeriesView>.Ok((await GetAsync(series.Id, ct))!);
    }

    public async Task<Outcome<InvoiceSeriesView>> UpdateAsync(Guid id, InvoiceSeriesEdit data, Actor actor, CancellationToken ct)
    {
        var series = await db.InvoiceSeries.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (series is null)
        {
            return Outcome<InvoiceSeriesView>.Missing();
        }

        if (series.Version != data.Version)
        {
            return Outcome<InvoiceSeriesView>.Conflict();
        }

        var next = data.NextNumber ?? series.NextNumber;
        var problems = new List<FieldProblem>();
        if (next < series.NextNumber || next < series.MinimumNext)
        {
            // Upward only: a lower next number could take a number already used (§3.3).
            problems.Add(new("nextNumber", "series-would-reuse", "The next number can only go up.",
                new Dictionary<string, string> { ["minimum"] = Math.Max(series.NextNumber, series.MinimumNext).ToString(CultureInfo.InvariantCulture) }));
        }
        else if (next > InvoiceNumberingSeries.MaxNumber)
        {
            problems.Add(new("nextNumber", "out-of-range", $"At most {InvoiceNumberingSeries.MaxNumber}."));
        }

        CheckCeiling(data.LastNumber, next, problems);
        CheckPrefix(data.Prefix, problems);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (problems.Count == 0 && series.Document == SeriesDocument.Invoice && data.LastNumber != series.LastNumber)
        {
            if (!await LockOfficeAsync(series.OfficeId, ct))
            {
                return Busy();
            }

            if (await OverlapAsync(series.OfficeId, series.Id, series.FirstNumber, data.LastNumber, ct) is { } overlap)
            {
                problems.Add(overlap);
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<InvoiceSeriesView>.Invalid(problems);
        }

        var now = clock.Now;
        var changes = series.Change(next, data.LastNumber, data.Prefix, data.Active ?? series.Active, actor.Login, now);
        if (changes.Count > 0)
        {
            db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(series.Id, "changed", string.Join("; ", changes), actor.Login, now));
            try
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Outcome<InvoiceSeriesView>.Conflict();
            }
        }

        return Outcome<InvoiceSeriesView>.Ok((await GetAsync(id, ct))!);
    }

    public async Task<Outcome<InvoiceSeriesView>> ReserveAsync(Guid id, int version, long? from, long? to, string? reason, Actor actor, CancellationToken ct)
    {
        var series = await db.InvoiceSeries.Include(s => s.Reserved).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (series is null)
        {
            return Outcome<InvoiceSeriesView>.Missing();
        }

        if (series.Version != version)
        {
            return Outcome<InvoiceSeriesView>.Conflict();
        }

        var problems = new List<FieldProblem>();
        if (from is not { } f)
        {
            problems.Add(new("from", "required", "Type the first reserved number."));
        }
        else if (f is < 1 or > InvoiceNumberingSeries.MaxNumber)
        {
            problems.Add(new("from", "out-of-range", $"Between 1 and {InvoiceNumberingSeries.MaxNumber}."));
        }

        if (to is not { } t)
        {
            problems.Add(new("to", "required", "Type the last reserved number."));
        }
        else if (from is { } ff && t < ff)
        {
            problems.Add(new("to", "range-invalid", "The last number can't be below the first."));
        }
        else if (t > InvoiceNumberingSeries.MaxNumber)
        {
            problems.Add(new("to", "out-of-range", $"At most {InvoiceNumberingSeries.MaxNumber}."));
        }

        if (reason?.Trim().Length > InvoiceSeriesReservedRange.ReasonMaxLength)
        {
            problems.Add(new("reason", "too-long", $"At most {InvoiceSeriesReservedRange.ReasonMaxLength} characters."));
        }

        if (problems.Count == 0 && series.Reserved.FirstOrDefault(r => r.From <= to && from <= r.To) is { } overlap)
        {
            problems.Add(new("from", "range-overlaps", "This range overlaps another reserved range of the series.",
                new Dictionary<string, string> { ["from"] = overlap.From.ToString(CultureInfo.InvariantCulture), ["to"] = overlap.To.ToString(CultureInfo.InvariantCulture) }));
        }

        if (problems.Count == 0 && series.Reserved.Count >= MaxReservedRanges)
        {
            problems.Add(new("from", "too-many-ranges", $"A series has at most {MaxReservedRanges} reserved ranges."));
        }

        if (problems.Count > 0)
        {
            return Outcome<InvoiceSeriesView>.Invalid(problems);
        }

        var now = clock.Now;
        var range = series.Reserve(from!.Value, to!.Value, reason, actor.Login, now);
        db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(series.Id, "reserved",
            string.Create(CultureInfo.InvariantCulture, $"{range.From}–{range.To}"), actor.Login, now));
        // Reserve() changed the series row too, so its version moves: two Admins adding ranges at once can't both pass the overlap check.
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<InvoiceSeriesView>.Conflict();
        }

        return Outcome<InvoiceSeriesView>.Ok((await GetAsync(id, ct))!);
    }

    /// <summary>
    /// Removes a reserved range the counter hasn't reached yet (<c>range-passed</c> otherwise): once the series skipped it, removing it
    /// would let the history look as if those numbers were missing.
    /// </summary>
    public async Task<Outcome<InvoiceSeriesView>> UnreserveAsync(Guid id, Guid rangeId, int version, Actor actor, CancellationToken ct)
    {
        var series = await db.InvoiceSeries.Include(s => s.Reserved).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (series?.Reserved.FirstOrDefault(r => r.Id == rangeId) is not { } range)
        {
            return Outcome<InvoiceSeriesView>.Missing();
        }

        if (series.Version != version)
        {
            return Outcome<InvoiceSeriesView>.Conflict();
        }

        if (!Removable(series, range))
        {
            return Outcome<InvoiceSeriesView>.Invalid("range", "range-passed", "The series already passed this range; it stays.");
        }

        var now = clock.Now;
        series.Unreserve(range, actor.Login, now);
        db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(series.Id, "unreserved", string.Create(CultureInfo.InvariantCulture, $"{range.From}–{range.To}"), actor.Login, now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<InvoiceSeriesView>.Conflict();
        }

        return Outcome<InvoiceSeriesView>.Ok((await GetAsync(id, ct))!);
    }

    private static bool Removable(InvoiceNumberingSeries series, InvoiceSeriesReservedRange range) =>
        range.LegacyKey is null && range.From >= series.NextNumber && (series.HighestIssued is not { } h || range.From > h);

    private static void CheckCeiling(long? last, long? floor, List<FieldProblem> problems)
    {
        if (last is { } l && (l > InvoiceNumberingSeries.MaxNumber || (floor is { } f && l < f)))
        {
            problems.Add(new("lastNumber", "last-below-next", "The last number must be at least the next number."));
        }
    }

    private static void CheckPrefix(string? prefix, List<FieldProblem> problems)
    {
        if (prefix?.Trim().Length > InvoiceNumberingSeries.PrefixMaxLength)
        {
            problems.Add(new("prefix", "too-long", $"At most {InvoiceNumberingSeries.PrefixMaxLength} characters."));
        }
    }

    /// <summary>The ids of the Invoice series whose range overlaps another of their office's.</summary>
    private static HashSet<Guid> Overlaps(IReadOnlyCollection<InvoiceNumberingSeries> rows) =>
        InvoiceNumberingSeries.Overlapping(rows).SelectMany(p => new[] { p.A.Id, p.B.Id }).ToHashSet();

    private static InvoiceSeriesView View(InvoiceNumberingSeries s, ReferenceEntrySummary? office) => new(
        s.Id, s.Version, s.OfficeId, office?.Name ?? "", office?.Active ?? false, s.Document, s.Kind, s.FirstNumber, s.NextNumber, s.LastNumber,
        s.HighestIssued, s.MinimumNext, s.Prefix, s.Active, s.LegacyKey is not null,
        s.Reserved.OrderBy(r => r.From).Select(r => new ReservedRangeView(r.Id, r.From, r.To, r.Reason, r.LegacyKey is not null, Removable(s, r))).ToList());
}
