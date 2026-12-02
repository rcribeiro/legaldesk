using System.Globalization;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;
using static LegalDesk.Modules.Billing.Preload.RatesPreload;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// The Pre-bill Parity Run (docs/specs/prebill-emission.md §7, §7.1): every SISJURI pre-bill open at the run, and every one invoiced
/// in the last 12 closed months, recomputed by the one money function on its own items and the legacy terms, and compared per
/// Matter, Payor and unit. Lines take their values from this Pre-load's valuation Parity Run (order 410), whose outcome explains
/// each line that differs. Streams the units 500 at a time; stores codes, legacy keys and amounts only (ADR-0025).
/// </summary>
internal sealed class PrebillParityPreload(BillingDbContext db, BillingClock clock, IMatterDirectory matters, IValuationReader valuations) : IPreloadStep
{
    private const int PageSize = 500;
    private const string CasoSource = "ldesk.cad_caso";

    /// <summary>SISJURI's open pre-bill situations (§6.3).</summary>
    private const string OpenSituations = "1, 2, 3, 4, 7, 8, 9, 10";

    public string Name => "billing.prebill-parity";

    /// <summary>After the valuation Parity Run (410): every line's value and outcome are this Pre-load's.</summary>
    public int Order => 420;

    public IReadOnlyCollection<string> MappedColumns { get; } = [];

    // prebill-discount-remainder is not declared: v1 classifies that case `differs` (TODO v1.1, Spec §7.1: read DESCONTOH).
    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new(PrebillParityOutcome.PayorCent, "adr-0055"),
        new(PrebillParityOutcome.LegacyValueTyped, "adr-0055"),
        new(PrebillParityOutcome.TermsChanged, "adr-0055"),
        new(PrebillParityOutcome.ValuationExplained, "adr-0041"),
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("prebill-parity");
        report.RowForRow = false;
        if (!await ReadableAsync(context, "SELECT numero FROM rcr.pre_fatura WHERE 1 = 0", ct))
        {
            report.Count("not-applicable"); // a LegalDesk 12-only Tenant: no legacy pre-bills computed by SISJURI
            return;
        }

        if (context.DryRun)
        {
            // The lines' values come from the valuation Parity Run's rows, which a Readiness Scan doesn't write.
            report.Count("skipped-readiness-scan");
            return;
        }

        var runId = context.RunId;
        var runAt = clock.Now;
        var previous = await db.PrebillParityUnits.AsNoTracking().Where(u => u.RunId != runId).OrderByDescending(u => u.RunAt)
            .Select(u => (Guid?)u.RunId).FirstOrDefaultAsync(ct);
        await db.PrebillParityLines.Where(l => l.RunId == runId).ExecuteDeleteAsync(ct);
        await db.PrebillParityAmounts.Where(a => a.RunId == runId).ExecuteDeleteAsync(ct);
        await db.PrebillParityUnits.Where(u => u.RunId == runId).ExecuteDeleteAsync(ct);

        var units = await UnitsAsync(context, ct);
        var optional = new Optional(
            await ReadableAsync(context, "SELECT cod_endereco FROM ssjr.cad_multipayer_pasta WHERE 1 = 0", ct),
            await ReadableAsync(context, "SELECT descpadrao FROM rcr.pasta WHERE 1 = 0", ct),
            await ReadableAsync(context, "SELECT hora_revisada FROM ldesk.fat_prefatura_timesheet WHERE 1 = 0", ct));
        var codes = new LegacyCodes(context.Source); // one per run: each Client read once
        foreach (var page in units.Chunk(PageSize))
        {
            var legacy = await LegacyPageAsync(context, codes, page, optional, ct);
            var ours = await OurPageAsync(context, legacy, ct);
            var rows = new List<PrebillParityUnitRow>(page.Length);
            var amounts = new List<PrebillParityAmountRow>();
            var lines = new List<PrebillParityLineRow>();
            foreach (var (number, kind) in page)
            {
                if (!legacy.Headers.TryGetValue(number, out var header))
                {
                    // Invoiced under a pre-bill number SISJURI no longer has: counted and named, never silently skipped.
                    report.Count("missing-header");
                    report.Issue("prebill-missing-header", $"rcr.pre_fatura:{number.ToString(CultureInfo.InvariantCulture)}");
                    continue;
                }

                report.CountRead();
                var unit = Unit(number, kind, header, legacy, ours);
                var (replayed, mine) = (PrebillMath.Compute(Input(unit, legacy, ours, header, useLegacyValues: true)),
                    PrebillMath.Compute(Input(unit, legacy, ours, header, useLegacyValues: false)));
                var result = PrebillParity.Classify(unit.Unit, replayed, mine);
                var key = unit.Unit.Key;

                // Literal codes for the catalogue test (IntentionalDivergenceCatalogueTests).
                switch (result.Outcome)
                {
                    case PrebillParityOutcome.Equal:
                        report.Count("outcome:equal");
                        break;
                    case PrebillParityOutcome.OutOfScope:
                        report.Count($"out-of-scope:{result.Reason}");
                        break;
                    case PrebillParityOutcome.PayorCent:
                        report.Count("outcome:prebill-payor-cent");
                        report.Warning("prebill-payor-cent", key);
                        break;
                    case PrebillParityOutcome.LegacyValueTyped:
                        report.Count("outcome:prebill-legacy-value-typed");
                        report.Warning("prebill-legacy-value-typed", key);
                        break;
                    case PrebillParityOutcome.TermsChanged:
                        report.Count("outcome:prebill-terms-changed");
                        report.Warning("prebill-terms-changed", key);
                        break;
                    case PrebillParityOutcome.ValuationExplained:
                        report.Count("outcome:prebill-valuation-explained");
                        report.Warning("prebill-valuation-explained", key);
                        break;
                    default:
                        report.Count($"outcome:{result.Outcome}");
                        report.Issue(result.Outcome, key);
                        break;
                }

                if (unit.TermsDiffer == true)
                {
                    report.Count("check:terms-differ");
                }

                if (unit.GroupingDiffers == true)
                {
                    report.Count("check:grouping-differs");
                }

                var row = new PrebillParityUnitRow
                {
                    Id = Guid.CreateVersion7(runAt),
                    RunId = runId,
                    RunAt = runAt,
                    UnitKey = key,
                    Number = number,
                    Kind = kind,
                    Situation = header.Situation,
                    Month = header.Month,
                    ClientCode = header.Client,
                    Currency = header.Currency,
                    Outcome = result.Outcome,
                    Reason = result.Reason,
                    LegacyTotal = result.LegacyTotal,
                    OurTotal = result.OurTotal,
                    Lines = unit.Unit.Lines.Count,
                    DifferingLines = result.DifferingLines,
                    TermsDiffer = unit.TermsDiffer,
                    GroupingDiffers = unit.GroupingDiffers,
                };
                rows.Add(row);
                amounts.AddRange(result.Amounts.Select(a => new PrebillParityAmountRow
                {
                    Id = Guid.CreateVersion7(runAt),
                    RunId = runId,
                    UnitId = row.Id,
                    Level = a.Level,
                    LegacyKey = a.LegacyKey,
                    MatterId = a.MatterId,
                    LegacyGross = a.LegacyGross,
                    OurGross = a.OurGross,
                    LegacyDiscounts = a.LegacyDiscounts,
                    OurDiscounts = a.OurDiscounts,
                    Predicted = a.Predicted,
                }));
                lines.AddRange(result.Lines.Select(l => new PrebillParityLineRow
                {
                    Id = Guid.CreateVersion7(runAt),
                    RunId = runId,
                    UnitId = row.Id,
                    LegacyId = l.LegacyId,
                    TimeEntryId = l.EntryId,
                    MatterId = l.MatterId,
                    LegacyValue = l.LegacyValue,
                    OurValue = l.OurValue,
                    Outcome = l.Outcome,
                }));
            }

            await using (var transaction = await db.Database.BeginTransactionAsync(ct))
            {
                db.PrebillParityUnits.AddRange(rows);
                db.PrebillParityAmounts.AddRange(amounts);
                db.PrebillParityLines.AddRange(lines);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }

            db.ChangeTracker.Clear();
        }

        // Keep this run and the one before (spec: the last two runs), deleting older ones only now that this run is complete.
        await db.PrebillParityLines.Where(l => l.RunId != previous && l.RunId != runId).ExecuteDeleteAsync(ct);
        await db.PrebillParityAmounts.Where(a => a.RunId != previous && a.RunId != runId).ExecuteDeleteAsync(ct);
        await db.PrebillParityUnits.Where(u => u.RunId != previous && u.RunId != runId).ExecuteDeleteAsync(ct);
    }

    /// <summary>The units in scope, by pre-bill number: every open one, and those invoiced (not canceled) in the last 12 closed months.</summary>
    private async Task<List<(long Number, ParityUnitKind Kind)>> UnitsAsync(PreloadContext context, CancellationToken ct)
    {
        var since = Months.Start(DateOnly.FromDateTime(clock.Now.UtcDateTime)).AddMonths(-12).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var units = new Dictionary<long, ParityUnitKind>();
        await foreach (var r in context.Source.QueryAsync($"SELECT {Num("numero")} FROM rcr.pre_fatura WHERE situacao IN ({OpenSituations})", ct))
        {
            units[(long)Decimal(r, "NUMERO")!.Value] = ParityUnitKind.Open;
        }

        await foreach (var r in context.Source.QueryAsync(
            $"""
            SELECT DISTINCT {Num("numprefat")} FROM rcr.fatura
            WHERE situacao IN ('A', 'P', 'V') AND numprefat IS NOT NULL AND data_emi >= DATE '{since}'
              AND NVL(condicaoexito, 0) = 0 AND NVL(faturaadicional, 0) = 0
            """, ct))
        {
            units[(long)Decimal(r, "NUMPREFAT")!.Value] = ParityUnitKind.Invoiced;
        }

        return [.. units.OrderBy(u => u.Key).Select(u => (u.Key, u.Value))];
    }

    private sealed record Optional(bool Multipayer, bool Pasta, bool Mirror);

    private sealed record Header(string Client, string Situation, string Currency, DateOnly? Month, decimal FeesBilled, decimal StandardDiscount, bool Fixed);

    private sealed record Pasta(string Client, string Caso, decimal Time, decimal FlatFee, decimal CapExcess, decimal Spread);

    private sealed record Invoice(long Org, long Number, long Prebill, string Payor, decimal Share, decimal Fees, decimal Discount, bool Typed, decimal? Original, string? Currency);

    private sealed record Item(long Number, long Prebill, string Client, string Caso, decimal Value, string? Currency, decimal Minutes);

    private sealed class LegacyPage
    {
        public Dictionary<long, Header> Headers { get; } = [];
        public Dictionary<long, List<Pasta>> Pastas { get; } = [];
        public Dictionary<long, List<Invoice>> Invoices { get; } = [];
        public Dictionary<long, List<Item>> Items { get; } = [];
        public Dictionary<long, List<(string Payor, decimal Share)>> PrebillPayors { get; } = [];
        public Dictionary<(string Client, string Caso), List<(string Payor, decimal Share)>> CasoPayors { get; } = [];
        public Dictionary<(string Client, string Caso), decimal> StandardPercent { get; } = [];

        /// <summary>SISJURI number → LegalDesk 12 entry id.</summary>
        public Dictionary<long, string> EntryIds { get; } = [];

        /// <summary>(pre-bill, LegalDesk 12 entry) → the minutes its LegalDesk 12 review left.</summary>
        public Dictionary<(long, string), decimal> MirrorMinutes { get; } = [];

        public Dictionary<(string Client, string Caso), string> CasoIds { get; } = [];

        /// <summary>SISJURI Casos two LegalDesk 12 Casos share: their units can't be placed.</summary>
        public HashSet<(string Client, string Caso)> AmbiguousCasos { get; } = [];
    }

    private static string List(IEnumerable<long> numbers) => string.Join(", ", numbers.Select(n => n.ToString(CultureInfo.InvariantCulture)));

    private static string Quoted(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"'{v.Replace("'", "''", StringComparison.Ordinal)}'"));

    private static long Long(IReadOnlyDictionary<string, object?> r, string column) => (long)(Decimal(r, column) ?? 0m);

    /// <summary>A legacy code, trimmed; empty when null (a key column the legacy left empty never stops the run).</summary>
    /// <summary>
    /// A legacy code as a key: trimmed, and without leading zeros when numeric, so SISJURI's numeric <c>PASTA</c> (1) matches LegalDesk
    /// 12's padded Caso code ('0001') and text copies of either; the same rule as the arrangements' Pre-load (<c>Code</c>).
    /// </summary>
    private static string Key(IReadOnlyDictionary<string, object?> r, string column) => LegacyCodes.Code(Text(r, column));

    private static async Task<LegacyPage> LegacyPageAsync(PreloadContext context, LegacyCodes codes, (long Number, ParityUnitKind Kind)[] page, Optional optional, CancellationToken ct)
    {
        var result = new LegacyPage();
        var numbers = List(page.Select(p => p.Number));
        await foreach (var r in context.Source.QueryAsync(
            $"SELECT {Num("numero")}, cod_cliente, {Num("situacao")}, moeda, datafim_h, {Num("valor_fat_h")}, {Num("desconto")}, tpcobfixo FROM rcr.pre_fatura WHERE numero IN ({numbers})", ct))
        {
            var end = r.GetValueOrDefault("DATAFIM_H") is DateTime d ? Months.Start(DateOnly.FromDateTime(d)) : (DateOnly?)null;
            result.Headers[Long(r, "NUMERO")] = new(Key(r, "COD_CLIENTE"), Text(r, "SITUACAO") ?? "", Text(r, "MOEDA")?.Trim() ?? "", end,
                Decimal(r, "VALOR_FAT_H") ?? 0m, Decimal(r, "DESCONTO") ?? 0m, Text(r, "TPCOBFIXO") == "S");
        }

        await foreach (var r in context.Source.QueryAsync(
            $"SELECT {Num("num_pre_fat")}, cliente, pasta, {Num("valor_h")}, {Num("valor_tabelado")}, {Num("desconto")}, {Num("desconto2")} FROM rcr.pre_fatpasta WHERE num_pre_fat IN ({numbers})", ct))
        {
            Add(result.Pastas, Long(r, "NUM_PRE_FAT"), new Pasta(Key(r, "CLIENTE"), Key(r, "PASTA"), Decimal(r, "VALOR_H") ?? 0m,
                Decimal(r, "VALOR_TABELADO") ?? 0m, Decimal(r, "DESCONTO") ?? 0m, Decimal(r, "DESCONTO2") ?? 0m));
        }

        var open = page.Where(p => p.Kind == ParityUnitKind.Open).Select(p => p.Number).ToList();
        if (open.Count > 0)
        {
            await foreach (var r in context.Source.QueryAsync(
                $"SELECT {Num("numero")}, {Num("numeroprefat")}, cod_cliente, pasta, {Num("valor")}, moeda_tabh, {Num("tempo_fatu")} FROM rcr.time_sheet WHERE numeroprefat IN ({List(open)})", ct))
            {
                var item = new Item(Long(r, "NUMERO"), Long(r, "NUMEROPREFAT"), Key(r, "COD_CLIENTE"), Key(r, "PASTA"),
                    Decimal(r, "VALOR") ?? 0m, Text(r, "MOEDA_TABH")?.Trim(), (Decimal(r, "TEMPO_FATU") ?? 0m) * 10m);
                Add(result.Items, item.Prebill, item);
            }

            await foreach (var r in context.Source.QueryAsync(
                $"SELECT {Num("numprefat")}, {Num("cod_endereco")}, {Num("percentual")} FROM ssjr.fat_prefatura_pagadores WHERE numprefat IN ({List(open)}) ORDER BY numprefat, cod_endereco", ct))
            {
                Add(result.PrebillPayors, Long(r, "NUMPREFAT"), (Key(r, "COD_ENDERECO"), Decimal(r, "PERCENTUAL") ?? 0m));
            }
        }

        var invoiced = page.Where(p => p.Kind == ParityUnitKind.Invoiced).Select(p => p.Number).ToList();
        if (invoiced.Count > 0)
        {
            var invoices = new Dictionary<(long, long), Invoice>();
            await foreach (var r in context.Source.QueryAsync(
                $"""
                SELECT {Num("orgncodig")}, {Num("numero")}, {Num("numprefat")}, {Num("cod_endereco")}, {Num("valor_fat_h")}, {Num("desconto")}, vlfixoh,
                       {Num("valor_fat_h_orig")}, {Num("multiplospagadoresperc")}, moeda
                FROM rcr.fatura WHERE numprefat IN ({List(invoiced)}) AND situacao IN ('A', 'P', 'V') ORDER BY numprefat, orgncodig, numero
                """, ct))
            {
                var invoice = new Invoice(Long(r, "ORGNCODIG"), Long(r, "NUMERO"), Long(r, "NUMPREFAT"), $"{Text(r, "ORGNCODIG")}/{Text(r, "NUMERO")}",
                    Decimal(r, "MULTIPLOSPAGADORESPERC") ?? 100m, Decimal(r, "VALOR_FAT_H") ?? 0m, Decimal(r, "DESCONTO") ?? 0m, Text(r, "VLFIXOH") == "S",
                    Decimal(r, "VALOR_FAT_H_ORIG"), Text(r, "MOEDA")?.Trim());
                invoices[(invoice.Org, invoice.Number)] = invoice;
                Add(result.Invoices, invoice.Prebill, invoice);
            }

            if (invoices.Count > 0)
            {
                var invoiceChunks = invoices.Keys.Select(k => k.Item2).Distinct().Chunk(PageSize).Select(List).ToList();

                // The Matters' amounts stay the pre-bill's (PRE_FATPASTA): each Payor invoice's FATPASTA holds its own rounded share, so
                // their sum already carries SISJURI's Payor cent. Flat-fee services billed on the invoices still take the unit out of scope.
                foreach (var numbersOfInvoices in invoiceChunks)
                {
                    await foreach (var r in context.Source.QueryAsync(
                        $"SELECT {Num("orgncodig")}, {Num("fatura")}, {Num("valorhtabelado")} FROM rcr.fatpasta WHERE fatura IN ({numbersOfInvoices}) AND NVL(valorhtabelado, 0) <> 0", ct))
                    {
                        if (invoices.TryGetValue((Long(r, "ORGNCODIG"), Long(r, "FATURA")), out var invoice) && result.Pastas.TryGetValue(invoice.Prebill, out var own) && own.Count > 0)
                        {
                            own[0] = own[0] with { FlatFee = own[0].FlatFee + (Decimal(r, "VALORHTABELADO") ?? 0m) };
                        }
                    }
                }

                // The items billed: each entry once per unit (it is on every Payor invoice of the emission).
                var billed = new Dictionary<long, HashSet<long>>();
                foreach (var numbersOfInvoices in invoiceChunks)
                {
                    await foreach (var r in context.Source.QueryAsync(
                        $"SELECT {Num("cod_timesheet")}, {Num("orgncodig")}, {Num("fatura")} FROM ssjr.time_sheet_fatura WHERE fatura IN ({numbersOfInvoices}) AND situacao = 'F' AND valida = 'S'", ct))
                    {
                        if (invoices.TryGetValue((Long(r, "ORGNCODIG"), Long(r, "FATURA")), out var invoice))
                        {
                            (billed.TryGetValue(invoice.Prebill, out var set) ? set : billed[invoice.Prebill] = []).Add(Long(r, "COD_TIMESHEET"));
                        }
                    }
                }

                var owner = billed.SelectMany(b => b.Value.Select(n => (Entry: n, Prebill: b.Key))).ToList();
                foreach (var chunk in owner.Chunk(PageSize))
                {
                    var units = chunk.ToLookup(c => c.Entry, c => c.Prebill);
                    await foreach (var r in context.Source.QueryAsync(
                        $"SELECT {Num("numero")}, cod_cliente, pasta, {Num("valor")}, moeda_tabh, {Num("tempo_fatu")} FROM rcr.time_sheet WHERE numero IN ({List(chunk.Select(c => c.Entry).Distinct())})", ct))
                    {
                        foreach (var prebill in units[Long(r, "NUMERO")])
                        {
                            Add(result.Items, prebill, new Item(Long(r, "NUMERO"), prebill, Key(r, "COD_CLIENTE"), Key(r, "PASTA"),
                                Decimal(r, "VALOR") ?? 0m, Text(r, "MOEDA_TABH")?.Trim(), (Decimal(r, "TEMPO_FATU") ?? 0m) * 10m));
                        }
                    }
                }
            }
        }

        var clients = result.Pastas.Values.SelectMany(p => p).Select(p => p.Client)
            .Concat(result.Items.Values.SelectMany(i => i).Select(i => i.Client)).Distinct(StringComparer.Ordinal).ToList();
        if (clients.Count > 0)
        {
            if (optional.Pasta)
            {
                foreach (var chunk in clients.Chunk(PageSize))
                {
                    await foreach (var r in context.Source.QueryAsync($"SELECT cod_cliente, pasta, {Num("descpadrao")} FROM rcr.pasta WHERE cod_cliente IN ({Quoted(chunk)})", ct))
                    {
                        result.StandardPercent[(Key(r, "COD_CLIENTE"), Key(r, "PASTA"))] = Decimal(r, "DESCPADRAO") ?? 0m;
                    }
                }
            }

            if (optional.Multipayer)
            {
                foreach (var chunk in clients.Chunk(PageSize))
                {
                    await foreach (var r in context.Source.QueryAsync(
                        $"SELECT cod_cliente, pasta, {Num("cod_endereco")}, {Num("percentual")} FROM ssjr.cad_multipayer_pasta WHERE cod_cliente IN ({Quoted(chunk)}) ORDER BY cod_cliente, pasta, cod_endereco", ct))
                    {
                        Add(result.CasoPayors, (Key(r, "COD_CLIENTE"), Key(r, "PASTA")), (Key(r, "COD_ENDERECO"), Decimal(r, "PERCENTUAL") ?? 0m));
                    }
                }
            }

            // LegalDesk 12's Casos by SISJURI code; a code two LegalDesk 12 Casos share can't be placed (left unmapped).
            // Codes compared normalised on both sides, LegalDesk 12's numeric columns first (LegacyCodes).
            var wanted = result.Pastas.Values.SelectMany(p => p).Select(p => (p.Client, p.Caso))
                .Concat(result.Items.Values.SelectMany(i => i).Select(i => (i.Client, i.Caso)));
            foreach (var (key, ids) in await codes.CasosAsync(wanted, ct))
            {
                if (key.Split('/', 2) is [var client, var caso])
                {
                    if (ids.Count == 1)
                    {
                        result.CasoIds[(client, caso)] = ids[0];
                    }
                    else
                    {
                        result.AmbiguousCasos.Add((client, caso)); // the unit is counted, not compared (§7.1, out-of-scope "caso-ambiguous")
                    }
                }
            }
        }

        var entryNumbers = result.Items.Values.SelectMany(i => i).Select(i => i.Number).Distinct().ToList();
        foreach (var chunk in entryNumbers.Chunk(PageSize))
        {
            await foreach (var r in context.Source.QueryAsync(
                $"SELECT id_timesheet, codigo FROM ldesk.fat_timesheet WHERE codigo IN ({Quoted(chunk.Select(n => n.ToString(CultureInfo.InvariantCulture)))})", ct))
            {
                if (long.TryParse(Text(r, "CODIGO"), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                {
                    if (Text(r, "ID_TIMESHEET") is { } entry)
                    {
                        result.EntryIds[n] = entry;
                    }
                }
            }
        }

        if (optional.Mirror && open.Count > 0)
        {
            await foreach (var r in context.Source.QueryAsync(
                $"""
                SELECT f.codigo, t.id_timesheet, {Num("t.hora_revisada", "hora_revisada")}
                FROM ldesk.fat_prefatura f JOIN ldesk.fat_prefatura_timesheet t ON t.id_prefatura = f.id_prefatura
                WHERE f.codigo IN ({Quoted(open.Select(n => n.ToString(CultureInfo.InvariantCulture)))})
                """, ct))
            {
                if (long.TryParse(Text(r, "CODIGO"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && Text(r, "ID_TIMESHEET") is { } id)
                {
                    result.MirrorMinutes[(n, id)] = Decimal(r, "HORA_REVISADA") ?? 0m;
                }
            }
        }

        return result;
    }

    /// <param name="Entries">This Pre-load's valuation Parity Run rows (billed-as Professional, legacy rate, outcome) by LegalDesk 12 id.</param>
    /// <param name="Valuations">The stored valuations, as emission reads them (<see cref="IValuationReader"/>).</param>
    private sealed record OurPage(
        IReadOnlyDictionary<string, ValuationParityRow> Entries, IReadOnlyDictionary<Guid, ValuedEntry> Valuations, IReadOnlyDictionary<string, Guid> Matters,
        IReadOnlyList<BillingCoverage> Coverage, IReadOnlyDictionary<Guid, BillingArrangement> Arrangements)
    {
        /// <summary>The same rows by Time Entry, built once per page (the first row when two legacy ids name one entry).</summary>
        public IReadOnlyDictionary<Guid, ValuationParityRow> ByEntry { get; } =
            Entries.Values.GroupBy(e => e.TimeEntryId).ToDictionary(g => g.Key, g => g.First());
    }

    private async Task<OurPage> OurPageAsync(PreloadContext context, LegacyPage legacy, CancellationToken ct)
    {
        var entries = new Dictionary<string, ValuationParityRow>(StringComparer.Ordinal);
        foreach (var chunk in legacy.EntryIds.Values.Distinct(StringComparer.Ordinal).Chunk(PageSize))
        {
            var ids = chunk.ToList();
            foreach (var row in await db.ValuationParity.AsNoTracking().Where(p => p.RunId == context.RunId && ids.Contains(p.LegacyId!)).ToListAsync(ct))
            {
                entries[row.LegacyId!] = row;
            }
        }

        var matterIds = await matters.FindByLegacyIdsAsync(CasoSource, [.. legacy.CasoIds.Values.Distinct(StringComparer.Ordinal)], ct);
        var ourMatters = matterIds.Values.Distinct().ToList();
        var coverage = new List<BillingCoverage>();
        foreach (var chunk in ourMatters.Chunk(PageSize))
        {
            var ids = chunk.ToList();
            coverage.AddRange(await db.Coverage.AsNoTracking().Where(c => ids.Contains(c.MatterId) && c.ItemKind == ItemKind.Fees).ToListAsync(ct));
        }

        var arrangementIds = coverage.Select(c => c.ArrangementId).Distinct().ToList();
        var arrangements = new Dictionary<Guid, BillingArrangement>();
        foreach (var chunk in arrangementIds.Chunk(PageSize))
        {
            var ids = chunk.ToList();
            foreach (var a in await db.Arrangements.AsNoTracking().Include(a => a.Discounts).Where(a => ids.Contains(a.Id)).ToListAsync(ct))
            {
                arrangements[a.Id] = a;
            }
        }

        var valued = await valuations.ReadAsync([.. entries.Values.Select(e => e.TimeEntryId)], ct);
        return new(entries, valued, matterIds, coverage, arrangements);
    }

    private sealed record UnitParts(ParityUnit Unit, IReadOnlyList<(Guid MatterId, string Code, string Client, string Caso)> Matters, bool? TermsDiffer, bool? GroupingDiffers);

    private Guid? MatterOf(LegacyPage legacy, OurPage ours, string client, string caso) =>
        legacy.CasoIds.TryGetValue((client, caso), out var id) && ours.Matters.TryGetValue(id, out var matter) ? matter : null;

    private UnitParts Unit(long number, ParityUnitKind kind, Header header, LegacyPage legacy, OurPage ours)
    {
        var pastas = legacy.Pastas.GetValueOrDefault(number) ?? [];
        var items = legacy.Items.GetValueOrDefault(number) ?? [];
        var invoices = legacy.Invoices.GetValueOrDefault(number) ?? [];
        var key = $"rcr.pre_fatura:{number.ToString(CultureInfo.InvariantCulture)}";

        // The methods and parts the run doesn't compute (§7): counted, never compared.
        string? outOfScope = header.Fixed ? "instalments-not-migrated"
            : pastas.Any(p => p.FlatFee != 0m) ? "flat-fee-services"
            : pastas.Any(p => p.CapExcess != 0m) ? "cap"
            : items.Any(i => i.Currency is { } c && c != header.Currency) || invoices.Any(i => i.Currency is { } c && c != header.Currency) ? "conversion"
            : items.Count == 0 ? "no-fees"
            : pastas.Select(p => (p.Client, p.Caso)).Concat(items.Select(i => (i.Client, i.Caso))).Any(legacy.AmbiguousCasos.Contains) ? "caso-ambiguous"
            : null;

        var lines = new List<ParityLine>();
        var unitMatters = new List<(Guid MatterId, string Code, string Client, string Caso)>();
        Guid MatterFor(string client, string caso)
        {
            if (MatterOf(legacy, ours, client, caso) is { } id)
            {
                if (!unitMatters.Any(m => m.MatterId == id))
                {
                    unitMatters.Add((id, $"{client}/{caso}", client, caso));
                }

                return id;
            }

            return Guid.Empty;
        }

        foreach (var pasta in pastas)
        {
            if (MatterFor(pasta.Client, pasta.Caso) == Guid.Empty)
            {
                lines.Add(new($"rcr.pasta:{pasta.Client}/{pasta.Caso}", null, Guid.Empty, pasta.Time, null, null));
            }
        }

        var reviewEdit = false;
        foreach (var item in items)
        {
            var legacyId = item.Number.ToString(CultureInfo.InvariantCulture);
            if (legacy.EntryIds.TryGetValue(item.Number, out var ld) && ours.Entries.TryGetValue(ld, out var entry))
            {
                var ourValue = ours.Valuations.TryGetValue(entry.TimeEntryId, out var valued) ? valued.Value : entry.Value;
                lines.Add(new(legacyId, entry.TimeEntryId, entry.MatterId, item.Value, ourValue, ourValue == item.Value ? null : entry.Outcome));
                MatterFor(item.Client, item.Caso);
                reviewEdit |= legacy.MirrorMinutes.TryGetValue((number, ld), out var minutes) && minutes != item.Minutes;
            }
            else
            {
                lines.Add(new(legacyId, null, MatterOf(legacy, ours, item.Client, item.Caso) ?? Guid.Empty, item.Value, null, null));
            }
        }

        var parityMatters = unitMatters.Select(m =>
        {
            var own = pastas.Where(p => p.Client == m.Client && p.Caso == m.Caso).ToList();
            return new ParityMatter(m.MatterId, m.Code, own.Sum(p => p.Time), 0m, own.Sum(p => p.Spread));
        }).ToList();

        // Payors: the invoices' own (invoiced), else the pre-bill's override, else the mother Caso's multipayer rows, else the Client.
        List<ParityPayor> payors;
        if (kind == ParityUnitKind.Invoiced && invoices.Count > 0)
        {
            payors = [.. invoices.Select(i => new ParityPayor(i.Payor, i.Share, i.Fees, i.Discount))];
        }
        else
        {
            var shares = legacy.PrebillPayors.GetValueOrDefault(number)
                ?? (pastas.Count > 0 ? legacy.CasoPayors.GetValueOrDefault((pastas[0].Client, pastas[0].Caso)) : null)
                ?? [(header.Client, 100m)];
            payors = [.. shares.Select(s => new ParityPayor(s.Payor, s.Share))];
        }

        var spread = parityMatters.Sum(m => m.SpreadDiscount);
        var standard = kind == ParityUnitKind.Invoiced ? invoices.Sum(i => i.Discount) - spread : header.StandardDiscount;
        var fees = kind == ParityUnitKind.Invoiced ? invoices.Sum(i => i.Fees) : header.FeesBilled;
        // Terms changed (§7.1): the legacy standard discount over the fees is a clean percentage (PrebillParity.CleanPercent) and the
        // Casos' current percentage (one for the unit) is another.
        var current = unitMatters.Select(m => legacy.StandardPercent.GetValueOrDefault((m.Client, m.Caso))).Distinct().ToList();
        var termsChanged = PrebillParity.CleanPercent(fees, standard) is { } pct && current.Count == 1 && current[0] != pct;
        var typed = invoices.Any(i => i.Typed) ? invoices.Sum(i => i.Original ?? i.Fees) : (decimal?)null;

        // The two counted checks (§7.1): the migrated arrangement's discount against the Caso's, and one arrangement for the unit.
        bool? termsDiffer = null;
        bool? groupingDiffers = null;
        if (header.Month is { } month && unitMatters.Count > 0)
        {
            var covering = unitMatters.Select(m => ours.Coverage.FirstOrDefault(c => c.MatterId == m.MatterId && c.Covers(month))).ToList();
            groupingDiffers = covering.Any(c => c is null) || covering.Select(c => c!.ArrangementId).Distinct().Count() > 1;
            termsDiffer = unitMatters.Zip(covering).Any(pair =>
            {
                var legacyPercent = legacy.StandardPercent.GetValueOrDefault((pair.First.Client, pair.First.Caso));
                if (pair.Second is not { } c || !ours.Arrangements.TryGetValue(c.ArrangementId, out var arrangement))
                {
                    return legacyPercent != 0m;
                }

                var percent = c.MatterDiscountPercent ?? arrangement.StandardDiscountIn(month)?.Value ?? 0m;
                return percent != legacyPercent;
            });
        }

        var unit = new ParityUnit(key, kind, parityMatters, lines, payors, standard, header.FeesBilled - header.StandardDiscount - spread, typed,
            ImpliedStandardPercentDiffers: termsChanged, ReviewEditNotSynced: reviewEdit, OutOfScope: outOfScope);
        return new(unit, unitMatters, termsDiffer, groupingDiffers);
    }

    /// <summary>
    /// The money function's input for a unit on the legacy terms (§7.1), through the builder emission uses: its Matters with their
    /// replayed lines (the stored valuations, or the same lines at the legacy values), each Caso's standard discount as its Matter
    /// discount, the legacy Payor shares, and the spread invoice discount replayed in replace mode.
    /// </summary>
    private static PrebillMathInput Input(UnitParts parts, LegacyPage legacy, OurPage ours, Header header, bool useLegacyValues)
    {
        var entries = ours.ByEntry;
        var time = new Dictionary<Guid, List<MathTimeLine>>();
        foreach (var line in parts.Unit.Lines.Where(l => l.EntryId is not null))
        {
            var entry = entries[line.EntryId!.Value];
            var ourLine = ours.Valuations.TryGetValue(entry.TimeEntryId, out var valued)
                ? valued.ToMathLine(entry.ProfessionalId, header.Currency)
                : new MathTimeLine(entry.ProfessionalId, entry.Rate, null, header.Currency, 1m, line.OurValue ?? 0m);
            var mathLine = useLegacyValues ? ourLine with { Rate = entry.LegacyRate ?? ourLine.Rate, Value = line.LegacyValue } : ourLine;
            (time.TryGetValue(line.MatterId, out var list) ? list : time[line.MatterId] = []).Add(mathLine);
        }

        var matterDiscounts = parts.Matters.ToDictionary(m => m.MatterId,
            m => legacy.StandardPercent.GetValueOrDefault((m.Client, m.Caso)) is var p && p != 0m ? p : (decimal?)null);
        var spread = parts.Unit.Matters.Sum(m => m.SpreadDiscount);
        return PrebillInputBuilder.Build(
            [.. parts.Unit.Payors.Select((p, i) => new MathPayor(PrebillParity.PayorId(i), p.Share))], [], matterDiscounts,
            parts.Matters.ToDictionary(m => m.MatterId, m => m.Code), time, [], parts.Matters.Select(m => m.MatterId),
            spread != 0m ? new MathInvoiceDiscount(DiscountKind.FixedAmount, spread) : null);
    }

    private static void Add<TKey, TValue>(Dictionary<TKey, List<TValue>> map, TKey key, TValue value)
        where TKey : notnull => (map.TryGetValue(key, out var list) ? list : map[key] = []).Add(value);

    private static async Task<bool> ReadableAsync(PreloadContext context, string sql, CancellationToken ct)
    {
        try
        {
            await foreach (var _ in context.Source.QueryAsync(sql, ct))
            {
            }

            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return false;
        }
    }
}
