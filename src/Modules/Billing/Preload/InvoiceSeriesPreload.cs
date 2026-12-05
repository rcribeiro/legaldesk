using System.Globalization;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// Pre-load of SISJURI's invoice numbering into Invoice Numbering Series (docs/specs/invoices.md §6.2 last rows, §6.3), so the first
/// platform Invoice of each billing office follows the last legacy one (D3, decided 2026-12-03: per billing office, continuous):
/// <list type="bullet">
/// <item>per office (<c>ORGNCODIG</c>, found as the LegalDesk 12 office its sync coded with that number, <c>CAD_ESCRITORIO.CODIGO =
/// ORGNCODIG</c>, "Instalação LegalDesk 05 - Sync com Sisjuri.sql":4480), the bands of <c>SSJR.FAT_FN_NUMERACAOFATURA</c>
/// (ATU:10539-10841): the preferences <c>DIFNUMFATINTER</c> / <c>DIFNUMFATDESP</c> / <c>DIFNUMFATHON</c> with their first numbers
/// <c>NUMINIFAT*</c>, read as <c>CAD_FN_PREFERENCIA(name, ORGNCODIG)</c> does (the office's exception, else the general value);
/// each band runs from its first number up to the next band's first number − 1, the standard series below the lowest band;</item>
/// <item>next = the band's <c>MAX(RCR.FATURA.NUMERO) + 1</c> over the numbers outside the office's reserved ranges (as SISJURI computes
/// it), or the band's first number when it has none; cancelled invoices count (their numbers are never reused);</item>
/// <item><c>SSJR.FAT_EXCESSAO_NUMFAT</c> → reserved ranges of each series they touch;</item>
/// <item>the draft series: <c>MAX(RCR.FATURAMINUTA.NUMERO) + 1</c> over the drafts sent to the Client (<c>CONFERENCIA = 'N'</c>;
/// proof copies are not a document here, §3.3).</item>
/// </list>
/// A re-run (and the Cutover's delta, §6.6) never lowers a next number, and leaves alone what a User changed (prefix, active, and a
/// ceiling a Tenant Admin set). A legacy reserved range that is invalid (first number below 1 or after the last) is reported, not
/// loaded; one that overlaps another range of the series is loaded and reported. Reports carry office codes and numbers only (ADR-0025).
/// </summary>
internal sealed class InvoiceSeriesPreload(BillingDbContext db, BillingClock clock, IReferenceLists referenceLists) : IPreloadStep
{
    /// <summary>Where Legal's Pre-load keeps migrated Offices (ReferenceListsPreload.OfficeSource).</summary>
    private const string OfficeSource = "ldesk.cad_escritorio";

    private const string User = "migration";

    private static readonly string[] Preferences =
        ["DIFNUMFATINTER", "DIFNUMFATDESP", "DIFNUMFATHON", "NUMINIFATINTER", "NUMINIFATDESP", "NUMINIFATHON", MonthClosing];

    /// <summary>
    /// SISJURI's firm-wide month closing (<c>SSJR.FAT_FN_DATAEMICANCFATURA</c>, read without an office): <c>S</c> dates invoices on the
    /// last day of the oldest open closing month. The platform dates Invoices today (invoices.md §7 Q1), so <c>S</c> is warned.
    /// </summary>
    private const string MonthClosing = "UTILFECHAMENTOFAT";

    public string Name => "billing.invoice-series";

    /// <summary>After Legal's Reference Lists (90), whose Offices it numbers; with the other Billing settings.</summary>
    public int Order => 216;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "RCR.FATURA.ORGNCODIG", "RCR.FATURA.NUMERO", "RCR.FATURA.MOEDA", "RCR.FATURA.DATA_EMI",
        "RCR.FATURAMINUTA.ORGNCODIG", "RCR.FATURAMINUTA.NUMERO", "RCR.FATURAMINUTA.CONFERENCIA",
        "SSJR.FAT_EXCESSAO_NUMFAT.ORGNCODIG", "SSJR.FAT_EXCESSAO_NUMFAT.NUMERO_INICIAL", "SSJR.FAT_EXCESSAO_NUMFAT.NUMERO_FINAL",
    ];

    public IReadOnlyCollection<string> ArchivedTables { get; } = ["SSJR.FAT_EXCESSAO_NUMFAT"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        // Invoices numbered inside a reserved range (issued by hand in SISJURI): kept, and the series skips the whole range.
        new("legacy-number-in-reserved-range", "spec:invoices"),
        // DIFNUMFATINTER and DIFNUMFATDESP together: SISJURI's band of foreign-currency expense-only invoices (from NUMINIFATDESP +
        // NUMINIFATINTER, ATU:10700-10712) has no Series Kind; the platform bills no expenses yet (invoices.md §1, Out).
        new("foreign-expenses-band-not-mapped", "spec:invoices"),
        // A FAT_EXCESSAO_NUMFAT row whose first number is below 1 or after its last: not a range, so not loaded; the firm checks it.
        new("reserved-range-invalid", "spec:invoices"),
        // A FAT_EXCESSAO_NUMFAT row overlapping another range of the same series (or one a Tenant Admin added): loaded, numbers skipped once.
        new("reserved-range-overlap", "spec:invoices"),
        // An office's RCR.FATURA rows dated after the day of the Pre-load: kept as they are, but never the series' last issue date, so the
        // platform's first Invoices are not held to a future day (invoices.md §3.4.4).
        new("legacy-invoice-future-dated", "spec:invoices"),
        // Two Invoice series of one office whose ranges overlap after the run (SISJURI bands against a series a Tenant Admin added or
        // changed): loaded as they are; the firm moves one range in Séries de faturas before issuing (invoices.md §3.3, §6.6).
        new("series-overlap", "spec:invoices"),
        // UTILFECHAMENTOFAT = 'S': SISJURI dated invoices on the last day of the oldest open closing month; the platform dates them
        // today until the month-closing back-dating Tenant setting exists (invoices.md §6.3, §7 Q1).
        new("legacy-month-closing-dates", "spec:invoices"),
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        if (!await TableExistsAsync(context, "RCR", "FATURA", ct))
        {
            return; // LegalDesk 12 without SISJURI: the Protheus mirror's numbering is a later step (invoices.md §6.2).
        }

        var report = context.Report.For("invoice-series");
        report.RowForRow = false; // a few series per office

        var reservedTable = await TableExistsAsync(context, "SSJR", "FAT_EXCESSAO_NUMFAT", ct);
        var draftTable = await TableExistsAsync(context, "RCR", "FATURAMINUTA", ct);

        // The offices that numbered anything.
        var codes = new SortedSet<long>();
        await foreach (var r in context.Source.QueryAsync(
            $"SELECT DISTINCT {Num("orgncodig")} FROM rcr.fatura" +
            (draftTable ? $" UNION SELECT DISTINCT {Num("orgncodig")} FROM rcr.faturaminuta WHERE conferencia = 'N'" : ""), ct))
        {
            codes.Add(Long(r, "ORGNCODIG"));
        }

        var offices = await OfficesAsync(context, codes, ct);
        var preferences = await PreferencesAsync(context, ct);
        if (UsesMonthClosing(preferences.TryGetValue(MonthClosing, out var closing) ? closing : null))
        {
            report.Warning("legacy-month-closing-dates", MonthClosing);
        }
        var reserved = new Dictionary<long, List<NumberRange>>();
        if (reservedTable)
        {
            await foreach (var r in context.Source.QueryAsync(
                $"SELECT {Num("orgncodig")}, {Num("numero_inicial")}, {Num("numero_final")} FROM ssjr.fat_excessao_numfat ORDER BY orgncodig, numero_inicial", ct))
            {
                var (office, from, to) = (Long(r, "ORGNCODIG"), LongOrNull(r, "NUMERO_INICIAL"), LongOrNull(r, "NUMERO_FINAL"));
                if (from is >= 1 && to is { } t && t >= from && t <= InvoiceNumberingSeries.MaxNumber)
                {
                    (reserved.TryGetValue(office, out var list) ? list : reserved[office] = []).Add(new(from.Value, t));
                }
                else
                {
                    // SISJURI still keeps its MAX out of such a row (BETWEEN of an empty or negative span): the firm decides what it meant.
                    report.Warning("reserved-range-invalid", $"{Show(office)}/{ShowOrNull(from)}/{ShowOrNull(to)}");
                }
            }
        }

        foreach (var (office, list) in reserved)
        {
            // Ranges were read ordered by first number: one overlaps an earlier one when it starts at or before the furthest end so far.
            var end = long.MinValue;
            foreach (var range in list)
            {
                if (range.From <= end)
                {
                    report.Warning("reserved-range-overlap", string.Create(CultureInfo.InvariantCulture, $"{office}/{range.From}/{range.To}"));
                }

                end = Math.Max(end, range.To);
            }
        }

        var drafts = new Dictionary<long, long>();
        if (draftTable)
        {
            await foreach (var r in context.Source.QueryAsync(
                $"SELECT {Num("orgncodig")}, {Num("MAX(numero)", "maximo")} FROM rcr.faturaminuta WHERE conferencia = 'N' GROUP BY orgncodig", ct))
            {
                drafts[Long(r, "ORGNCODIG")] = Long(r, "MAXIMO");
            }
        }

        var today = clock.Today;
        var wanted = new List<(Guid Office, long Code, SeriesDocument Document, SeriesKind Kind, long First, long? Last, long? Highest, IReadOnlyList<NumberRange> Reserved, DateOnly? LastDate)>();
        foreach (var code in codes)
        {
            report.CountRead();
            if (!offices.TryGetValue(code, out var officeId))
            {
                // The numbering would start from 1 in an office the platform doesn't know: blocks the Cutover until the office is brought over.
                report.Problem("invoice-office-not-migrated", Show(code));
                continue;
            }

            var bands = Bands(code, preferences, report);
            var ranges = reserved.GetValueOrDefault(code) ?? [];
            foreach (var band in bands)
            {
                var highest = await MaxAsync(context, code, band.First, band.Last, reservedTable, ct);
                var touching = ranges.Where(x => x.To >= band.First && (band.Last is not { } l || x.From <= l)).ToList();
                var lastDate = await LatestDateAsync(context, code, band.First, band.Last, today, ct);
                wanted.Add((officeId, code, SeriesDocument.Invoice, band.Kind, band.First, band.Last, highest, touching, lastDate));
            }

            if (await CountFutureAsync(context, code, today, ct) > 0)
            {
                report.Warning("legacy-invoice-future-dated", Show(code));
            }

            if (reservedTable && await CountInReservedAsync(context, code, ct) > 0)
            {
                report.Warning("legacy-number-in-reserved-range", Show(code));
            }

            if (drafts.TryGetValue(code, out var draftMax))
            {
                wanted.Add((officeId, code, SeriesDocument.Draft, SeriesKind.Standard, 1, null, draftMax, [], null)); // RCR.FATURAMINUTA keeps no issue date the step reads
            }
        }

        foreach (var w in wanted)
        {
            report.Totals[$"{Show(w.Code)}/{w.Document}/{w.Kind}:next"] = Next(w.First, w.Highest, w.Reserved);
        }

        if (context.DryRun)
        {
            return;
        }

        var now = clock.Now;
        var legacyKeys = reserved.SelectMany(p => p.Value.Select(x => RangeKey(p.Key, x))).ToHashSet(StringComparer.Ordinal);
        var existing = await db.InvoiceSeries.Include(s => s.Reserved).ToListAsync(ct); // ≤ 200 series
        foreach (var w in wanted)
        {
            var legacyKey = $"sisjuri:{Show(w.Code)}/{w.Document}/{w.Kind}";
            var series = existing.FirstOrDefault(s => s.OfficeId == w.Office && s.Document == w.Document && s.Kind == w.Kind);
            var next = Next(w.First, w.Highest, w.Reserved);
            var updated = false;
            var created = series is null;
            if (series is null)
            {
                series = InvoiceNumberingSeries.Create(w.Office, w.Document, w.Kind, w.First, w.Last, prefix: null, User, now, legacyKey);
                series.ApplyLegacy(w.First, w.Last, w.Highest, next, User, now);
                db.InvoiceSeries.Add(series);
                existing.Add(series);
                db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(series.Id, "preloaded", Detail(w.Highest, series.NextNumber), User, now));
                report.CountCreated();
            }
            // A ceiling a Tenant Admin set stays.
            else if (series.ApplyLegacy(w.First, series.LastNumberSetByUser ? series.LastNumber : w.Last, w.Highest, next, User, now))
            {
                db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(series.Id, "preloaded", Detail(w.Highest, series.NextNumber), User, now));
                report.CountUpdated();
                updated = true;
            }

            // The latest day the band issued on (§3.4.3 item ii): the platform's first Invoice of the series is never dated before it. Raised
            // only (Dated never lowers it), so a run after the platform issued keeps the platform's day. A raise on an existing series is
            // recorded in its history and counted, like any other change of the run.
            if (w.LastDate is { } lastDate)
            {
                var before = series.LastIssueDate;
                series.Dated(lastDate);
                if (!created && series.LastIssueDate != before)
                {
                    db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(series.Id, "preloaded",
                        string.Create(CultureInfo.InvariantCulture, $"last issue date {before:yyyy-MM-dd} → {lastDate:yyyy-MM-dd}"), User, now));
                    if (!updated)
                    {
                        report.CountUpdated();
                    }
                }
            }

            foreach (var range in w.Reserved)
            {
                var rangeKey = RangeKey(w.Code, range);
                // Against a range a Tenant Admin added, or one left by a legacy row since edited (legacy pairs are reported above).
                if (series.Reserved.Any(r => !legacyKeys.Contains(r.LegacyKey ?? "") && r.From <= range.To && range.From <= r.To))
                {
                    report.Warning("reserved-range-overlap", string.Create(CultureInfo.InvariantCulture, $"{w.Code}/{range.From}/{range.To}"));
                }

                if (series.Reserved.All(r => r.LegacyKey != rangeKey))
                {
                    series.Reserve(range.From, range.To, "SISJURI", User, now, rangeKey);
                    db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(series.Id, "reserved", string.Create(CultureInfo.InvariantCulture, $"{range.From}–{range.To}"), User, now));
                }
            }
        }

        // An office's Invoice series never overlap (§3.3): the admin screen refuses it, but a band loaded here can meet a series a Tenant
        // Admin added; reported per pair, by office code and kinds, and flagged in the series list.
        var officeCodes = wanted.GroupBy(w => w.Office).ToDictionary(g => g.Key, g => g.First().Code);
        foreach (var (a, b) in InvoiceNumberingSeries.Overlapping(existing))
        {
            var office = officeCodes.TryGetValue(a.OfficeId, out var c) ? Show(c) : a.OfficeId.ToString();
            report.Warning("series-overlap", $"{office}/{a.Kind}/{b.Kind}");
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    internal sealed record Band(SeriesKind Kind, long First, long? Last);

    /// <summary>
    /// Whether SISJURI dated the firm's invoices by its month closing: <c>UTILFECHAMENTOFAT</c> is <c>'S'</c> (any case, padded). SISJURI
    /// reads it firm-wide (<c>cad_fn_pref</c> without an office); an office exception <c>'S'</c> also warns, harmlessly. Absent, <c>'N'</c>
    /// or anything else: dated the day they were issued, as here.
    /// </summary>
    internal static bool UsesMonthClosing((string? General, Dictionary<long, string> ByOffice)? preference)
    {
        static bool Yes(string? value) => string.Equals(value?.Trim(), "S", StringComparison.OrdinalIgnoreCase);
        return preference is { } p && (Yes(p.General) || p.ByOffice.Values.Any(Yes));
    }

    /// <summary>
    /// The office's bands from its preferences (ATU:10562-10790): standard always, each other band from its first number up to the next
    /// band's first number − 1. All three together is refused by SISJURI (-20051, ATU:10788-10789): a Problem here.
    /// </summary>
    internal static List<Band> Bands(long code, Dictionary<string, (string? General, Dictionary<long, string> ByOffice)> preferences, EntityReport report)
    {
        string? Pref(string name) =>
            preferences.TryGetValue(name, out var p) ? (p.ByOffice.TryGetValue(code, out var own) ? own : p.General)?.Trim() : null;
        bool On(string name) => string.Equals(Pref(name), "S", StringComparison.OrdinalIgnoreCase);
        long Start(string name) => long.TryParse(Pref(name), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

        var separate = new List<(SeriesKind Kind, long First)>();
        if (On("DIFNUMFATINTER"))
        {
            separate.Add((SeriesKind.ForeignCurrency, Start("NUMINIFATINTER")));
        }

        if (On("DIFNUMFATDESP"))
        {
            separate.Add((SeriesKind.ExpensesOnly, Start("NUMINIFATDESP")));
        }

        if (On("DIFNUMFATHON"))
        {
            separate.Add((SeriesKind.FeesOnly, Start("NUMINIFATHON")));
        }

        if (separate.Count == 3)
        {
            report.Problem("numbering-bands-invalid", Show(code));
            return [new(SeriesKind.Standard, 1, null)];
        }

        if (separate.Any(s => s.First <= 1) || separate.Select(s => s.First).Distinct().Count() < separate.Count)
        {
            // A band without a first number above 1 (or two bands starting together) can't be told from the standard one.
            report.Problem("numbering-band-start-invalid", Show(code));
            return [new(SeriesKind.Standard, 1, null)];
        }

        if (On("DIFNUMFATINTER") && On("DIFNUMFATDESP"))
        {
            report.Warning("foreign-expenses-band-not-mapped", Show(code));
        }

        // With foreign currency and expenses both apart, SISJURI numbers foreign-currency expense-only invoices from NUMINIFATDESP +
        // NUMINIFATINTER up (ATU:10729-10738): the highest band stops below it, so its next number never jumps into those numbers.
        // A start of 0 (SISJURI's NVL default) means that band isn't used: no ceiling from it (the checks above already refuse a band
        // that is on with no start above 1).
        var (desp, inter) = (Start("NUMINIFATDESP"), Start("NUMINIFATINTER"));
        long? top = On("DIFNUMFATINTER") && On("DIFNUMFATDESP") && desp > 0 && inter > 0 ? desp + inter - 1 : null;
        var ordered = separate.OrderBy(s => s.First).ToList();
        var bands = new List<Band> { new(SeriesKind.Standard, 1, ordered.Count > 0 ? ordered[0].First - 1 : top) };
        for (var i = 0; i < ordered.Count; i++)
        {
            bands.Add(new(ordered[i].Kind, ordered[i].First, i + 1 < ordered.Count ? ordered[i + 1].First - 1 : top));
        }

        return bands;
    }

    /// <summary>The next number of a band: one above its highest issued, or its first number; past any reserved range it lands in.</summary>
    private static long Next(long first, long? highest, IReadOnlyList<NumberRange> reserved) =>
        InvoiceSeries.Skip(highest is { } h ? h + 1 : first, [.. reserved.OrderBy(r => r.From)]);

    /// <summary>The band's highest invoice number outside the office's reserved ranges (SISJURI's MAX, ATU:10577-10583), null when none.</summary>
    private static async Task<long?> MaxAsync(PreloadContext context, long code, long first, long? last, bool reservedTable, CancellationToken ct)
    {
        var sql = FormattableString.Invariant($"SELECT {Num("MAX(a.numero)", "maximo")} FROM rcr.fatura a WHERE a.orgncodig = {code} AND a.numero >= {first}") +
            (last is { } l ? FormattableString.Invariant($" AND a.numero <= {l}") : "") +
            (reservedTable ? " AND NOT EXISTS (SELECT 1 FROM ssjr.fat_excessao_numfat b WHERE b.orgncodig = a.orgncodig AND a.numero BETWEEN b.numero_inicial AND b.numero_final)" : "");
        await foreach (var r in context.Source.QueryAsync(sql, ct))
        {
            return r.GetValueOrDefault("MAXIMO") is { } v and not DBNull ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : null;
        }

        return null;
    }

    /// <summary>
    /// The latest issue day of the band's invoices (any situation, reserved ranges included: they were issued on that day too), never after
    /// <paramref name="today"/>; null when none.
    /// </summary>
    private static async Task<DateOnly?> LatestDateAsync(PreloadContext context, long code, long first, long? last, DateOnly today, CancellationToken ct)
    {
        var sql = FormattableString.Invariant(
                $"SELECT TO_CHAR(MAX(TRUNC(a.data_emi)), 'YYYY-MM-DD') AS ultima FROM rcr.fatura a WHERE a.orgncodig = {code} AND a.numero >= {first}") +
            (last is { } l ? FormattableString.Invariant($" AND a.numero <= {l}") : "") +
            $" AND TRUNC(a.data_emi) <= DATE '{today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}'";
        await foreach (var r in context.Source.QueryAsync(sql, ct))
        {
            return Text(r, "ULTIMA") is { Length: > 0 } text ? DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
        }

        return null;
    }

    private static async Task<long> CountFutureAsync(PreloadContext context, long code, DateOnly today, CancellationToken ct)
    {
        await foreach (var r in context.Source.QueryAsync(string.Create(CultureInfo.InvariantCulture,
            $"SELECT {Num("COUNT(*)", "quantos")} FROM rcr.fatura a WHERE a.orgncodig = {code} AND TRUNC(a.data_emi) > DATE '{today:yyyy-MM-dd}'"), ct))
        {
            return Long(r, "QUANTOS");
        }

        return 0;
    }

    private static async Task<long> CountInReservedAsync(PreloadContext context, long code, CancellationToken ct)
    {
        await foreach (var r in context.Source.QueryAsync(string.Create(CultureInfo.InvariantCulture,
            $"SELECT {Num("COUNT(*)", "quantos")} FROM rcr.fatura a WHERE a.orgncodig = {code} AND EXISTS (SELECT 1 FROM ssjr.fat_excessao_numfat b WHERE b.orgncodig = a.orgncodig AND a.numero BETWEEN b.numero_inicial AND b.numero_final)"), ct))
        {
            return Long(r, "QUANTOS");
        }

        return 0;
    }

    /// <summary>SISJURI office code → the platform Office, through the LegalDesk 12 office whose CODIGO is that number.</summary>
    private async Task<Dictionary<long, Guid>> OfficesAsync(PreloadContext context, IReadOnlyCollection<long> codes, CancellationToken ct)
    {
        var legacyByCode = new Dictionary<long, string>();
        await foreach (var r in context.Source.QueryAsync($"SELECT id_escritorio, codigo FROM {context.Source.Schema}.cad_escritorio WHERE codigo IS NOT NULL ORDER BY id_escritorio", ct))
        {
            if (long.TryParse(Convert.ToString(r["CODIGO"], CultureInfo.InvariantCulture)?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && codes.Contains(n))
            {
                legacyByCode.TryAdd(n, Convert.ToString(r["ID_ESCRITORIO"], CultureInfo.InvariantCulture)!);
            }
        }

        var ids = legacyByCode.Count == 0
            ? new Dictionary<string, Guid>()
            : await referenceLists.FindByLegacyIdsAsync(ReferenceList.Office, OfficeSource, [.. legacyByCode.Values], ct);
        return legacyByCode.Where(p => ids.ContainsKey(p.Value)).ToDictionary(p => p.Key, p => ids[p.Value]);
    }

    /// <summary>The numbering preferences: general value and per-office exceptions (<c>CAD_PREFEXCECAO.CODIGO1</c> = <c>ORGNCODIG</c>).</summary>
    private static async Task<Dictionary<string, (string? General, Dictionary<long, string> ByOffice)>> PreferencesAsync(PreloadContext context, CancellationToken ct)
    {
        var result = new Dictionary<string, (string? General, Dictionary<long, string> ByOffice)>(StringComparer.Ordinal);
        if (!await TableExistsAsync(context, "SSJR", "CAD_PREFERENCIA", ct))
        {
            return result;
        }

        var names = string.Join(", ", Preferences.Select(p => $"'{p}'"));
        await foreach (var r in context.Source.QueryAsync($"SELECT nome, valor FROM ssjr.cad_preferencia WHERE nome IN ({names}) ORDER BY nome, id_preferencia", ct))
        {
            result.TryAdd(Convert.ToString(r["NOME"], CultureInfo.InvariantCulture)!.Trim(), (Text(r, "VALOR"), new()));
        }

        if (await TableExistsAsync(context, "SSJR", "CAD_PREFEXCECAO", ct))
        {
            await foreach (var r in context.Source.QueryAsync($"""
                SELECT p.nome, e.codigo1, e.valor FROM ssjr.cad_prefexcecao e JOIN ssjr.cad_preferencia p ON p.id_preferencia = e.id_preferencia
                WHERE p.nome IN ({names}) AND e.codigo2 IS NULL ORDER BY p.nome, e.codigo1
                """, ct))
            {
                if (result.TryGetValue(Convert.ToString(r["NOME"], CultureInfo.InvariantCulture)!.Trim(), out var pref)
                    && long.TryParse(Text(r, "CODIGO1"), NumberStyles.None, CultureInfo.InvariantCulture, out var office) && Text(r, "VALOR") is { } value)
                {
                    pref.ByOffice.TryAdd(office, value);
                }
            }
        }

        return result;
    }

    private static async Task<bool> TableExistsAsync(PreloadContext context, string owner, string table, CancellationToken ct)
    {
        await foreach (var _ in context.Source.QueryAsync($"SELECT table_name FROM all_tables WHERE owner = '{owner}' AND table_name = '{table}'", ct))
        {
            return true;
        }

        return false;
    }

    private static string Detail(long? highest, long next) =>
        string.Create(CultureInfo.InvariantCulture, $"legacy last {(highest is { } h ? h.ToString(CultureInfo.InvariantCulture) : "—")}, next {next}");

    /// <summary>A number column read as text, so the Oracle driver never hands a NUMBER over as a decimal with a scale.</summary>
    private static string Num(string column, string? alias = null) => $"TO_CHAR({column}) AS {alias ?? column}";

    private static long Long(IReadOnlyDictionary<string, object?> r, string column) =>
        long.Parse(Convert.ToString(r[column], CultureInfo.InvariantCulture)!, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private static string? Text(IReadOnlyDictionary<string, object?> r, string column) =>
        r.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() : null;

    private static string RangeKey(long office, NumberRange range) =>
        string.Create(CultureInfo.InvariantCulture, $"ssjr.fat_excessao_numfat:{office}/{range.From}/{range.To}");

    private static long? LongOrNull(IReadOnlyDictionary<string, object?> r, string column) =>
        Text(r, column) is { Length: > 0 } t && long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static string Show(long code) => code.ToString(CultureInfo.InvariantCulture);

    private static string ShowOrNull(long? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "null";
}
