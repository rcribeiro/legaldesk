using System.Globalization;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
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
internal sealed partial class PrebillParityPreload(
    BillingDbContext db, BillingClock clock, IMatterDirectory matters, IValuationReader valuations, ICurrencies tenantCurrencies, IExchangeRates exchangeRates,
    ICorrectionIndexes correctionIndexes) : IPreloadStep
{
    /// <summary>SISJURI's currency codes as ISO codes (Indicators' Pre-load ran first): the invoices' frozen rates are matched on them.</summary>
    private LegacyCurrencies _currencies = null!;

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
        new(PrebillParityOutcome.CapPerCaso, "spec:billing-methods-m3"),
        new("prebill-rate-typed-on-invoice", "spec:billing-methods-m3b"), // an invoice's frozen rate isn't the migrated one: SISJURI lets the operator type it
        new(PrebillParityOutcome.CorrectionNotApplied, "spec:billing-methods-m3b"),
        new(PrebillParityOutcome.CorrectionMissingMonth, "spec:billing-methods-m3b"),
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

        _currencies = await LegacyCurrencies.LoadAsync(tenantCurrencies, CurrencyLegacySources.Sisjuri, context, ct);
        var units = await UnitsAsync(context, ct);
        var optional = new Optional(
            await ReadableAsync(context, "SELECT cod_endereco FROM ssjr.cad_multipayer_pasta WHERE 1 = 0", ct),
            await ReadableAsync(context, "SELECT descpadrao FROM rcr.pasta WHERE 1 = 0", ct),
            await ReadableAsync(context, "SELECT hora_revisada FROM ldesk.fat_prefatura_timesheet WHERE 1 = 0", ct),
            await ReadableAsync(context, "SELECT sequencia, valida FROM ssjr.condvencimentos_fatura WHERE 1 = 0", ct)
                && await ReadableAsync(context, "SELECT fixo FROM rcr.fatura WHERE 1 = 0", ct),
            await ReadableAsync(context, "SELECT parcela, valor_base FROM rcr.condicoescasosfatura WHERE 1 = 0", ct),
            await ReadableAsync(context, "SELECT saldofatproxfat, valorutilfat FROM rcr.pre_fatpasta WHERE 1 = 0", ct),
            await ReadableAsync(context, "SELECT multipayer, grupolimite FROM rcr.pre_fatura WHERE 1 = 0", ct))
        {
            Rates = await ReadableAsync(context, "SELECT f.valor FROM ssjr.fat_cambiofatura f JOIN rcr.tabconv t ON t.cod_conv = f.cod_conv WHERE 1 = 0", ct),
        };
        var codes = new LegacyCodes(context.Source); // one per run: each Client read once
        var caps = await CapTermsAsync(context, ct); // the capped Casos' terms, once (a few thousand at most)
        foreach (var page in units.Chunk(PageSize))
        {
            var legacy = await LegacyPageAsync(context, codes, page, optional, ct);
            await CompareAsync(context, report, page, legacy, runId, runAt, ct);
            await CapRuleAsync(context, report, page, legacy, caps, ct);
        }

        // SISJURI's fixed instalments emitted straight from the print queue, with no pre-bill (§7: units keyed by invoice).
        if (optional.Instalments)
        {
            await FixedGroupsAsync(context, codes, report, optional, runId, runAt, ct);
        }

        // Keep this run and the one before (spec: the last two runs), deleting older ones only now that this run is complete.
        await db.PrebillParityLines.Where(l => l.RunId != previous && l.RunId != runId).ExecuteDeleteAsync(ct);
        await db.PrebillParityAmounts.Where(a => a.RunId != previous && a.RunId != runId).ExecuteDeleteAsync(ct);
        await db.PrebillParityUnits.Where(u => u.RunId != previous && u.RunId != runId).ExecuteDeleteAsync(ct);
    }

    /// <summary>One page of units: our side read once, each unit recomputed, classified and stored in one transaction.</summary>
    private async Task CompareAsync(
        PreloadContext context, EntityReport report, IReadOnlyList<(long Number, ParityUnitKind Kind)> page, LegacyPage legacy, Guid runId, DateTimeOffset runAt,
        CancellationToken ct)
    {
        var ours = await OurPageAsync(context, legacy, ct);
        var rows = new List<PrebillParityUnitRow>(page.Count);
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
            var (replayed, mine) = (PrebillMath.Compute(Input(unit, legacy, ours, useLegacyValues: true)),
                PrebillMath.Compute(Input(unit, legacy, ours, useLegacyValues: false)));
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
                case PrebillParityOutcome.CapPerCaso:
                    report.Count("outcome:prebill-cap-per-caso");
                    report.Warning("prebill-cap-per-caso", key);
                    break;
                default:
                    report.Count($"outcome:{result.Outcome}");
                    report.Issue(result.Outcome, key);
                    break;
            }

            // Corrections SISJURI didn't apply or couldn't (billing-methods-m3b.md §6.3): explained, one warning per unit and kind.
            foreach (var code in result.Lines.Select(l => l.Outcome).Distinct().Order(StringComparer.Ordinal))
            {
                switch (code)
                {
                    case PrebillParityOutcome.CorrectionNotApplied:
                        report.Count("line:prebill-correction-not-applied");
                        report.Warning("prebill-correction-not-applied", key);
                        break;
                    case PrebillParityOutcome.CorrectionMissingMonth:
                        report.Count("line:prebill-correction-missing-month");
                        report.Warning("prebill-correction-missing-month", key);
                        break;
                }
            }

            // The invoices' frozen rates against the migrated rate of the day before the pre-bill's issue (billing-methods-m3b.md §6.3):
            // SISJURI lets the operator change the print queue's rate. One lookup per pair and day for the run.
            if (kind == ParityUnitKind.Invoiced && legacy.Rates.TryGetValue(number, out var frozen) && header.Issued is { } issued)
            {
                foreach (var (from, to, rate) in frozen)
                {
                    var found = await MigratedRateAsync(from, to, DateOnly.FromDateTime(issued), ct);
                    if (found is null)
                    {
                        report.Count("check:rate-not-migrated");
                    }
                    else if (PrebillConversion.Factor(found.Rate) != PrebillConversion.Factor(rate))
                    {
                        report.Count("check:rate-typed-on-invoice");
                        report.Warning("prebill-rate-typed-on-invoice", key);
                    }
                }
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

    /// <summary>
    /// SISJURI's fixed invoices with no pre-bill (<c>FIXO = 'S'</c>, emitted from the print queue, OBJ:340-470), invoiced in the run's months:
    /// one unit per emission, the Payor invoices that link the same first instalment (<c>CONDVENCIMENTOS_FATURA</c>), keyed
    /// <c>rcr.fatura:&lt;orgncodig&gt;/&lt;numero&gt;</c> of its first invoice. One stream ordered by that instalment, cut into pages of 500
    /// units (nothing kept across pages); each page read and compared like the pre-bills.
    /// </summary>
    private async Task FixedGroupsAsync(PreloadContext context, LegacyCodes codes, EntityReport report, Optional optional, Guid runId, DateTimeOffset runAt, CancellationToken ct)
    {
        var since = Months.Start(DateOnly.FromDateTime(clock.Now.UtcDateTime)).AddMonths(-12).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var page = new LegacyPage();
        var units = new List<(long Number, ParityUnitKind Kind)>();
        string? group = null;
        long unit = 0;
        var invoices = new List<(long Org, long Number, long Unit)>();
        async Task FlushAsync()
        {
            if (units.Count == 0)
            {
                return;
            }

            await LinksAsync(context, invoices, page, optional, ct);
            await PastasAsync(context, invoices, page, ct);
            await CasosAsync(context, codes, page, optional, ct);
            await CompareAsync(context, report, units, page, runId, runAt, ct);
            page = new LegacyPage();
            units = [];
            invoices = [];
        }

        await foreach (var r in context.Source.QueryAsync(
            $"""
            SELECT {Num("f.orgncodig", "orgncodig")}, {Num("f.numero", "numero")}, f.cod_cliente, {Num("f.valor_fat_h", "valor_fat_h")}, {Num("f.desconto", "desconto")},
                   f.vlfixoh, {Num("f.valor_fat_h_orig", "valor_fat_h_orig")}, {Num("f.multiplospagadoresperc", "multiplospagadoresperc")}, f.moeda, f.situacao, f.data_emi,
                   (SELECT MIN(TO_CHAR(c.cod_cliente) || '/' || TO_CHAR(c.pasta) || '/' || LPAD(TO_CHAR(c.sequencia), 9, '0'))
                      FROM ssjr.condvencimentos_fatura c WHERE c.fatura = f.numero AND c.orgncodig = f.orgncodig AND NVL(c.valida, 'S') = 'S') AS grupo
            FROM rcr.fatura f
            WHERE f.fixo = 'S' AND f.numprefat IS NULL AND f.situacao IN ('A', 'P', 'V') AND f.data_emi >= DATE '{since}'
              AND NVL(f.condicaoexito, 0) = 0 AND NVL(f.faturaadicional, 0) = 0
            ORDER BY grupo, f.orgncodig, f.numero
            """, ct))
        {
            var org = Long(r, "ORGNCODIG");
            var number = Long(r, "NUMERO");
            var key = Text(r, "GRUPO");

            // A new emission: the first instalment changes, or the invoice links none (each such invoice is its own unit).
            if (key is null || key != group || units.Count == 0)
            {
                if (units.Count >= PageSize)
                {
                    await FlushAsync();
                }

                group = key;
                unit = number;
                while (page.Headers.ContainsKey(unit))
                {
                    unit = -unit - 1; // two emissions under one invoice number in different offices: still one unit each
                }

                units.Add((unit, ParityUnitKind.Invoiced));
                page.Keys[unit] = $"rcr.fatura:{org.ToString(CultureInfo.InvariantCulture)}/{number.ToString(CultureInfo.InvariantCulture)}";
                var month = r.GetValueOrDefault("DATA_EMI") is DateTime d ? Months.Start(DateOnly.FromDateTime(d)) : (DateOnly?)null;
                page.Headers[unit] = new(Key(r, "COD_CLIENTE"), Text(r, "SITUACAO") ?? "", Text(r, "MOEDA")?.Trim() ?? "", month, 0m, 0m, Fixed: true);
            }

            var invoice = new Invoice(org, number, unit, $"{org.ToString(CultureInfo.InvariantCulture)}/{number.ToString(CultureInfo.InvariantCulture)}",
                Decimal(r, "MULTIPLOSPAGADORESPERC") ?? 100m, Decimal(r, "VALOR_FAT_H") ?? 0m, Decimal(r, "DESCONTO") ?? 0m, Text(r, "VLFIXOH") == "S",
                Decimal(r, "VALOR_FAT_H_ORIG"), Text(r, "MOEDA")?.Trim());
            Add(page.Invoices, unit, invoice);
            invoices.Add((org, number, unit));
            var header = page.Headers[unit];
            page.Headers[unit] = header with { FeesBilled = header.FeesBilled + invoice.Fees, StandardDiscount = header.StandardDiscount + invoice.Discount };
        }

        await FlushAsync();
    }

    /// <summary>A fixed group's Casos as its invoices hold them (<c>FATPASTA</c>, summed over the Payor invoices): spread discount and flat-fee services.</summary>
    private static async Task PastasAsync(PreloadContext context, List<(long Org, long Number, long Unit)> invoices, LegacyPage page, CancellationToken ct)
    {
        var unitOf = invoices.ToDictionary(i => (i.Org, i.Number), i => i.Unit);
        var sums = new Dictionary<(long Unit, string Client, string Caso), Pasta>();
        foreach (var chunk in invoices.Select(i => i.Number).Distinct().Chunk(PageSize))
        {
            await foreach (var r in context.Source.QueryAsync(
                $"SELECT {Num("orgncodig")}, {Num("fatura")}, cod_cliente, pasta, {Num("valor_h")}, {Num("desconto")}, {Num("desconto2")}, {Num("valorhtabelado")} FROM rcr.fatpasta WHERE fatura IN ({List(chunk)})", ct))
            {
                if (!unitOf.TryGetValue((Long(r, "ORGNCODIG"), Long(r, "FATURA")), out var unit))
                {
                    continue;
                }

                var key = (unit, Key(r, "COD_CLIENTE"), Key(r, "PASTA"));
                var now = sums.GetValueOrDefault(key) ?? new Pasta(key.Item2, key.Item3, 0m, 0m, 0m, 0m);
                sums[key] = now with
                {
                    Time = now.Time + (Decimal(r, "VALOR_H") ?? 0m),
                    FlatFee = now.FlatFee + (Decimal(r, "VALORHTABELADO") ?? 0m),
                    CapExcess = now.CapExcess + (Decimal(r, "DESCONTO") ?? 0m),
                    Spread = now.Spread + (Decimal(r, "DESCONTO2") ?? 0m),
                };
            }
        }

        foreach (var ((unit, _, _), pasta) in sums)
        {
            Add(page.Pastas, unit, pasta);
        }

        // The standard discount is what the invoices discounted beyond the spread part (as for an invoiced pre-bill).
        foreach (var unit in page.Headers.Keys.ToList())
        {
            var spread = page.Pastas.GetValueOrDefault(unit)?.Sum(p => p.Spread) ?? 0m;
            page.Headers[unit] = page.Headers[unit] with { StandardDiscount = page.Headers[unit].StandardDiscount - spread };
        }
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

    /// <param name="Instalments">SISJURI's instalment links to invoices (<c>SSJR.CONDVENCIMENTOS_FATURA</c>) and the invoices' <c>FIXO</c>
    /// are readable: fixed units are compared on their instalments (§7.1).</param>
    /// <param name="Billed">SISJURI's billed value of each instalment per invoice (<c>RCR.CONDICOESCASOSFATURA.VALOR_BASE</c>) is readable.</param>
    /// <param name="InvoiceCap">The pre-bill's Casos carry the per-invoice cap's cut and draw (<c>PRE_FATPASTA.SALDOFATPROXFAT</c>, <c>VALORUTILFAT</c>, OBJ:9409-9416).</param>
    /// <param name="CapGroup">The pre-bill says whether it is multi-payer and its cap group (<c>PRE_FATURA.MULTIPAYER</c>, <c>GRUPOLIMITE</c>, OBJ:9372-9379).</param>
    private sealed record Optional(bool Multipayer, bool Pasta, bool Mirror, bool Instalments, bool Billed, bool InvoiceCap = false, bool CapGroup = false)
    {
        /// <summary>The invoices' frozen rates are readable (<c>SSJR.FAT_CAMBIOFATURA</c> with <c>RCR.TABCONV</c>, OBJ:11507).</summary>
        public bool Rates { get; init; }
    }

    /// <param name="Fixed">The pre-bill bills a fixed fee (<c>TPCOBFIXO = 'S'</c>); with <paramref name="Hourly"/> too it is a Misto or Valor
    /// mínimo, which milestone 3 brings in scope.</param>
    private sealed record Header(string Client, string Situation, string Currency, DateOnly? Month, decimal FeesBilled, decimal StandardDiscount, bool Fixed, bool Hourly = false)
    {
        /// <summary>When SISJURI generated the pre-bill (<c>DATA_EMI</c>): the cap state is rebuilt as of then.</summary>
        public DateTime? Issued { get; init; }

        /// <summary>A multi-payer pre-bill (<c>MULTIPAYER = 'S'</c>) of a cap group (<c>GRUPOLIMITE</c> &lt; 0): SISJURI skips the draw (OBJ:12888).</summary>
        public bool Multipayer { get; init; }

        public decimal? CapGroup { get; init; }
    }

    /// <summary>
    /// An instalment a legacy unit billed: its key (client/pasta/sequence) and the value SISJURI billed for it, its corrected value when
    /// it had one (<c>RCR.CONDICOESCASOSFATURA.VALOR_BASE</c> = <c>decode(vl_atualizado, 0, base, nvl(vl_atualizado, base))</c>, OBJ:11370-11382;
    /// <c>NVL(VALORATUALIZADO, VALORBASE)</c>, OBJ:345). Null when that table is missing: the link's own value is only the base (OBJ:11165-11167).
    /// </summary>
    private sealed record Link(string Client, string Caso, string Sequence, decimal Value)
    {
        public string Key => $"{Client}/{Caso}/{Sequence}";
    }

    /// <param name="CapExcess">The overall cap's cut (<c>DESCONTO</c> = <c>descontoexcedido</c>, OBJ:12929, 9415).</param>
    /// <param name="InvoiceCut">The per-invoice cap's cut, carried to later invoices (<c>SALDOFATPROXFAT</c> = <c>saldofinalproxfat</c>, OBJ:12899).</param>
    /// <param name="Draw">What the Caso drew from its carried balance (<c>VALORUTILFAT</c>, OBJ:12903-12906).</param>
    private sealed record Pasta(string Client, string Caso, decimal Time, decimal FlatFee, decimal CapExcess, decimal Spread, decimal InvoiceCut = 0m, decimal Draw = 0m)
    {
        /// <summary>What the caps did to the Caso's fees (billing-methods-m3.md §6: the cut and draw lines of ours).</summary>
        public decimal Caps => Draw - InvoiceCut - CapExcess;
    }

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

        /// <summary>The instalments each fixed unit billed, one per instalment (its Payor invoices each link it).</summary>
        public Dictionary<long, List<Link>> Links { get; } = [];

        /// <summary>The unit keys that aren't a pre-bill's (fixed invoice groups, <c>rcr.fatura:&lt;orgncodig&gt;/&lt;numero&gt;</c>).</summary>
        public Dictionary<long, string> Keys { get; } = [];

        /// <summary>An invoiced unit's frozen rates: "1 <c>From</c> = <c>Rate</c> <c>To</c>" as ISO codes (<c>TABCONV.CODIGO2</c> → <c>CODIGO</c>).</summary>
        public Dictionary<long, List<(string From, string To, decimal Rate)>> Rates { get; } = [];

        /// <summary>Pre-bills whose Payor invoices froze different rates for one pair: a unit that converts is out of scope.</summary>
        public HashSet<long> RateConflicts { get; } = [];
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

    private async Task<LegacyPage> LegacyPageAsync(PreloadContext context, LegacyCodes codes, (long Number, ParityUnitKind Kind)[] page, Optional optional, CancellationToken ct)
    {
        var result = new LegacyPage();
        var numbers = List(page.Select(p => p.Number));
        await foreach (var r in context.Source.QueryAsync(
            $"SELECT {Num("numero")}, cod_cliente, {Num("situacao")}, moeda, datafim_h, data_emi, {Num("valor_fat_h")}, {Num("desconto")}, tpcobfixo, tpcobhora{(optional.CapGroup ? $", multipayer, {Num("grupolimite")}" : "")} FROM rcr.pre_fatura WHERE numero IN ({numbers})", ct))
        {
            var end = r.GetValueOrDefault("DATAFIM_H") is DateTime d ? Months.Start(DateOnly.FromDateTime(d)) : (DateOnly?)null;
            result.Headers[Long(r, "NUMERO")] = new(Key(r, "COD_CLIENTE"), Text(r, "SITUACAO") ?? "", Text(r, "MOEDA")?.Trim() ?? "", end,
                Decimal(r, "VALOR_FAT_H") ?? 0m, Decimal(r, "DESCONTO") ?? 0m, Text(r, "TPCOBFIXO") == "S", Text(r, "TPCOBHORA") == "S")
            {
                Issued = r.GetValueOrDefault("DATA_EMI") as DateTime?,
                Multipayer = Text(r, "MULTIPAYER")?.Trim() == "S",
                CapGroup = Decimal(r, "GRUPOLIMITE"),
            };
        }

        var capColumns = optional.InvoiceCap ? $", {Num("saldofatproxfat")}, {Num("valorutilfat")}" : "";
        await foreach (var r in context.Source.QueryAsync(
            $"SELECT {Num("num_pre_fat")}, cliente, pasta, {Num("valor_h")}, {Num("valor_tabelado")}, {Num("desconto")}, {Num("desconto2")}{capColumns} FROM rcr.pre_fatpasta WHERE num_pre_fat IN ({numbers})", ct))
        {
            Add(result.Pastas, Long(r, "NUM_PRE_FAT"), new Pasta(Key(r, "CLIENTE"), Key(r, "PASTA"), Decimal(r, "VALOR_H") ?? 0m,
                Decimal(r, "VALOR_TABELADO") ?? 0m, Decimal(r, "DESCONTO") ?? 0m, Decimal(r, "DESCONTO2") ?? 0m,
                Decimal(r, "SALDOFATPROXFAT") ?? 0m, Decimal(r, "VALORUTILFAT") ?? 0m));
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

            // The rates SISJURI froze on each Payor invoice (billing-methods-m3b.md §6.3): the unit is replayed with them.
            if (optional.Rates && invoices.Count > 0)
            {
                foreach (var chunk in invoices.Keys.Select(k => k.Item2).Distinct().Chunk(PageSize))
                {
                    await foreach (var r in context.Source.QueryAsync(
                        $"SELECT {Num("f.orgncodig", "orgncodig")}, {Num("f.fatura", "fatura")}, t.codigo, t.codigo2, f.valor FROM ssjr.fat_cambiofatura f JOIN rcr.tabconv t ON t.cod_conv = f.cod_conv WHERE f.fatura IN ({List(chunk)}) ORDER BY f.fatura, f.orgncodig, f.cod_conv", ct))
                    {
                        if (invoices.TryGetValue((Long(r, "ORGNCODIG"), Long(r, "FATURA")), out var invoice) && Decimal(r, "VALOR") is > 0m and var rate
                            && _currencies.IsoFor(Text(r, "CODIGO2")) is { } from && _currencies.IsoFor(Text(r, "CODIGO")) is { } to)
                        {
                            var list = result.Rates.TryGetValue(invoice.Prebill, out var l) ? l : result.Rates[invoice.Prebill] = [];
                            if (list.FirstOrDefault(x => x.From == from && x.To == to) is { From: not null } kept)
                            {
                                if (kept.Rate != rate)
                                {
                                    result.RateConflicts.Add(invoice.Prebill); // the Payor invoices froze different rates: not replayed
                                }
                            }
                            else
                            {
                                list.Add((from, to, rate));
                            }
                        }
                    }
                }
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

                // The instalments its invoices billed (a fixed pre-bill), each once per unit.
                if (optional.Instalments)
                {
                    await LinksAsync(context, invoices.Values.Select(i => (i.Org, i.Number, Unit: i.Prebill)), result, optional, ct);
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

        await CasosAsync(context, codes, result, optional, ct);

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

    /// <summary>The page's Casos: their standard discounts, Payor rows and LegalDesk 12 Matters (a code two Matters share is left unmapped).</summary>
    private static async Task CasosAsync(PreloadContext context, LegacyCodes codes, LegacyPage result, Optional optional, CancellationToken ct)
    {
        var clients = result.Pastas.Values.SelectMany(p => p).Select(p => p.Client)
            .Concat(result.Items.Values.SelectMany(i => i).Select(i => i.Client))
            .Concat(result.Links.Values.SelectMany(l => l).Select(l => l.Client)).Distinct(StringComparer.Ordinal).ToList();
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
                .Concat(result.Items.Values.SelectMany(i => i).Select(i => (i.Client, i.Caso)))
                .Concat(result.Links.Values.SelectMany(l => l).Select(l => (l.Client, l.Caso)));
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
    }

    /// <summary>
    /// The instalments the given invoices billed (<c>SSJR.CONDVENCIMENTOS_FATURA</c>, valid links), added to each invoice's unit once
    /// per instalment: every Payor invoice of an emission links it, each with the instalment's value (OBJ:11165-11180).
    /// </summary>
    private static async Task LinksAsync(
        PreloadContext context, IEnumerable<(long Org, long Number, long Unit)> invoices, LegacyPage result, Optional optional, CancellationToken ct)
    {
        var unitOf = invoices.ToDictionary(i => (i.Org, i.Number), i => i.Unit);

        // What SISJURI billed for each instalment on each invoice (its corrected value), by (unit, instalment).
        var billed = new Dictionary<(long Unit, string Key), decimal>();
        if (optional.Billed)
        {
            foreach (var chunk in unitOf.Keys.Select(k => k.Number).Distinct().Chunk(PageSize))
            {
                await foreach (var r in context.Source.QueryAsync(
                    $"SELECT {Num("orgncodig")}, {Num("fatura")}, cod_cliente, pasta, parcela, {Num("valor_base")} FROM rcr.condicoescasosfatura WHERE fatura IN ({List(chunk)})", ct))
                {
                    if (unitOf.TryGetValue((Long(r, "ORGNCODIG"), Long(r, "FATURA")), out var unit))
                    {
                        var key = (unit, $"{Key(r, "COD_CLIENTE")}/{Key(r, "PASTA")}/{Key(r, "PARCELA")}");
                        billed[key] = Math.Max(billed.GetValueOrDefault(key), Decimal(r, "VALOR_BASE") ?? 0m);
                    }
                }
            }
        }

        foreach (var chunk in unitOf.Keys.Select(k => k.Number).Distinct().Chunk(PageSize))
        {
            await foreach (var r in context.Source.QueryAsync(
                $"""
                SELECT {Num("orgncodig")}, {Num("fatura")}, cod_cliente, pasta, sequencia, {Num("valor")} FROM ssjr.condvencimentos_fatura
                WHERE fatura IN ({List(chunk)}) AND NVL(valida, 'S') = 'S' ORDER BY cod_cliente, pasta, sequencia
                """, ct))
            {
                if (!unitOf.TryGetValue((Long(r, "ORGNCODIG"), Long(r, "FATURA")), out var unit))
                {
                    continue;
                }

                var link = new Link(Key(r, "COD_CLIENTE"), Key(r, "PASTA"), Key(r, "SEQUENCIA"), 0m);
                link = link with { Value = billed.TryGetValue((unit, link.Key), out var value) ? value : Decimal(r, "VALOR") ?? 0m };
                var list = result.Links.TryGetValue(unit, out var l) ? l : result.Links[unit] = [];
                var at = list.FindIndex(x => x.Key == link.Key);
                if (at < 0)
                {
                    list.Add(link);
                }
                else if (link.Value > list[at].Value)
                {
                    list[at] = link;
                }
            }
        }
    }

    /// <param name="Entries">This Pre-load's valuation Parity Run rows (billed-as Professional, legacy rate, outcome) by LegalDesk 12 id.</param>
    /// <param name="Valuations">The stored valuations, as emission reads them (<see cref="IValuationReader"/>).</param>
    private sealed record OurPage(
        IReadOnlyDictionary<string, ValuationParityRow> Entries, IReadOnlyDictionary<Guid, ValuedEntry> Valuations, IReadOnlyDictionary<string, Guid> Matters,
        IReadOnlyList<BillingCoverage> Coverage, IReadOnlyDictionary<Guid, BillingArrangement> Arrangements,
        IReadOnlyDictionary<string, OurInstalment> Instalments)
    {
        /// <summary>The same rows by Time Entry, built once per page (the first row when two legacy ids name one entry).</summary>
        public IReadOnlyDictionary<Guid, ValuationParityRow> ByEntry { get; } =
            Entries.Values.GroupBy(e => e.TimeEntryId).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>A migrated instalment as emission bills it: its amount, its base, and whether a correction computed it or lacked a month.</summary>
    internal sealed record OurInstalment(Guid Id, Guid MatterId, decimal Amount, decimal Base, decimal Stored, bool Corrected = false, bool MissingMonth = false);

    /// <summary>
    /// The explained outcome of an instalment SISJURI billed at <paramref name="legacyValue"/> (billing-methods-m3b.md §6.3): only when it
    /// billed the base or the stored corrected value, the amounts nobody corrected. A correction lacking an index month is reported even when
    /// the stored value matches, since emission won't bill that instalment until the month is entered. Equal, any other amount, or an
    /// instalment without a correction: null (equal, or prebill-differs).
    /// </summary>
    internal static string? InstalmentOutcome(decimal legacyValue, OurInstalment mine)
    {
        var billedUncorrected = legacyValue == mine.Base || legacyValue == mine.Stored;
        if (mine.MissingMonth)
        {
            return billedUncorrected ? PrebillParityOutcome.CorrectionMissingMonth : null;
        }

        return mine.Corrected && mine.Amount != legacyValue && billedUncorrected ? PrebillParityOutcome.CorrectionNotApplied : null;
    }

    private readonly Dictionary<(string From, string To, DateOnly Day), ExchangeRateFound?> _migratedRates = [];

    /// <summary>
    /// The migrated rate SISJURI's frozen one is compared with: the rule's day and look-back over the rates the legacy systems held (and
    /// any the Tenant typed), never PTAX, whatever the Tenant's source order; once per pair and day for the run.
    /// </summary>
    private async Task<ExchangeRateFound?> MigratedRateAsync(string from, string to, DateOnly day, CancellationToken ct)
    {
        if (!_migratedRates.TryGetValue((from, to, day), out var found))
        {
            found = (await exchangeRates.RateForAsync(from, to, day, [ExchangeRateSource.Legacy, ExchangeRateSource.Tenant], ct)).Found;
            _migratedRates[(from, to, day)] = found;
        }

        return found;
    }

    private readonly Dictionary<string, IndexSeries?> _series = new(StringComparer.Ordinal);

    /// <summary>An index's values, read once per run (tens of indexes, hundreds of months).</summary>
    private async Task<IndexSeries?> SeriesAsync(string code, CancellationToken ct)
    {
        if (!_series.TryGetValue(code, out var series))
        {
            _series[code] = series = await correctionIndexes.SeriesAsync(code, new DateOnly(1980, 1, 1), clock.Today, ct);
        }

        return series;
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

        // The migrated instalments the fixed units billed, by legacy key, with the amount emission bills: on an arrangement that corrects
        // by an index, the instalment corrected to its reference end (billing-methods-m3b.md §3.3, §6.3); else corrected above zero, else base.
        var instalments = new Dictionary<string, OurInstalment>(StringComparer.Ordinal);
        foreach (var chunk in legacy.Links.Values.SelectMany(l => l).Select(l => l.Key).Distinct(StringComparer.Ordinal).Chunk(PageSize))
        {
            var keys = chunk.ToList();
            var rows = await db.Instalments.AsNoTracking()
                .Where(i => i.LegacySource == BillingArrangementsPreload.SisjuriInstalmentSource && keys.Contains(i.LegacyId!))
                .Select(i => new { i.Id, i.MatterId, i.ArrangementId, i.LegacyId, i.BaseValue, i.CorrectedValue, i.ReferenceEnd }).ToListAsync(ct);
            var ids = rows.Select(r => r.ArrangementId).Distinct().ToList();
            var terms = await db.Arrangements.AsNoTracking().IgnoreAutoIncludes().Where(a => ids.Contains(a.Id) && a.FixedCorrection == FixedFeeCorrection.Index)
                .Select(a => new { a.Id, a.FixedCorrectionIndex, a.FixedCorrectionPeriodicityMonths, a.FixedBaseDate }).ToDictionaryAsync(a => a.Id, ct);
            foreach (var i in rows)
            {
                var stored = Money.Round(i.CorrectedValue is > 0m ? i.CorrectedValue.Value : i.BaseValue);
                var mine = new OurInstalment(i.Id, i.MatterId, stored, Money.Round(i.BaseValue), stored);
                if (terms.TryGetValue(i.ArrangementId, out var t) && t.FixedBaseDate is { } baseDate && t.FixedCorrectionIndex is { } code
                    && await SeriesAsync(code, ct) is { } series)
                {
                    var result = Correction.Apply(i.BaseValue, baseDate, i.ReferenceEnd, t.FixedCorrectionPeriodicityMonths, series);
                    mine = result.Trace is { } trace ? mine with { Amount = trace.Corrected, Corrected = true } : mine with { MissingMonth = true };
                }

                instalments[i.LegacyId!] = mine;
            }
        }

        var valued = await valuations.ReadAsync([.. entries.Values.Select(e => e.TimeEntryId)], ct);
        return new(entries, valued, matterIds, coverage, arrangements, instalments);
    }

    /// <param name="Factors">Conversion (billing-methods-m3b.md §6.3): each item currency's (ISO) rate to the unit's, from its invoices' frozen
    /// rates; empty in one currency. <paramref name="LineCurrencies"/> is each time line's legacy currency (ISO), by legacy id.</param>
    private sealed record UnitParts(
        ParityUnit Unit, IReadOnlyList<(Guid MatterId, string Code, string Client, string Caso)> Matters, bool? TermsDiffer, bool? GroupingDiffers,
        IReadOnlyList<(Guid MatterId, decimal Legacy, decimal? Ours)> Instalments, MathCap? Cap = null)
    {
        public IReadOnlyDictionary<string, decimal> Factors { get; init; } = new Dictionary<string, decimal>();
        public IReadOnlyDictionary<string, string> LineCurrencies { get; init; } = new Dictionary<string, string>();
        public string Currency { get; init; } = "";
    }

    /// <summary>
    /// The caps a capped hourly unit is replayed with (billing-methods-m3.md §6, Parity Run): the state SISJURI's amounts imply, since the
    /// run replays the legacy window and not the balances of the day. Per-invoice: the billed fees after it (<i>B</i> = Σ VALOR_H − Σ cut +
    /// Σ draw) as the cap, with the net draw as the carried balance, so the function cuts or draws exactly SISJURI's total; overall: what
    /// is left = <i>B</i> − Σ DESCONTO, billed at 0,00 when it is nothing. The arithmetic (the spread over Matters and months, the discounts
    /// on the billed fees, the Payor split) is then compared; SISJURI's own cut per Caso shows as <see cref="PrebillParityOutcome.CapPerCaso"/>.
    /// Null without cap amounts.
    /// </summary>
    private static MathCap? CapFor(IReadOnlyList<Pasta> pastas)
    {
        var (cut, draw, excess) = (pastas.Sum(p => p.InvoiceCut), pastas.Sum(p => p.Draw), pastas.Sum(p => p.CapExcess));
        if (cut == 0m && draw == 0m && excess == 0m)
        {
            return null;
        }

        var fees = pastas.Sum(p => p.Time);
        var afterInvoiceCap = fees - cut + draw;
        decimal? invoiceCap = cut != 0m || draw != 0m ? afterInvoiceCap : null;
        return new MathCap(invoiceCap, Math.Max(draw - cut, 0m), excess != 0m ? afterInvoiceCap - excess : null, BillWhenExhausted: true);
    }

    private Guid? MatterOf(LegacyPage legacy, OurPage ours, string client, string caso) =>
        legacy.CasoIds.TryGetValue((client, caso), out var id) && ours.Matters.TryGetValue(id, out var matter) ? matter : null;

    private UnitParts Unit(long number, ParityUnitKind kind, Header header, LegacyPage legacy, OurPage ours)
    {
        var pastas = legacy.Pastas.GetValueOrDefault(number) ?? [];
        var items = legacy.Items.GetValueOrDefault(number) ?? [];
        var invoices = legacy.Invoices.GetValueOrDefault(number) ?? [];
        var key = legacy.Keys.GetValueOrDefault(number) ?? $"rcr.pre_fatura:{number.ToString(CultureInfo.InvariantCulture)}";
        var links = legacy.Links.GetValueOrDefault(number) ?? [];

        // A fixed unit is compared on the instalments it billed (§7.1), not on its time: time linked to a fixed invoice is billed at
        // 0,00 with it (VINCTSFATFIXO). An open fixed pre-bill links no instalment yet (SISJURI links them when it emits the invoices,
        // OBJ:11165), so it is counted only. Misto and Valor mínimo (hourly and fixed) wait for milestone 3.
        var fixedUnit = header.Fixed && !header.Hourly;
        if (fixedUnit)
        {
            items = [];
        }

        // Conversion (billing-methods-m3b.md §6.3): an invoiced unit whose time is in another currency is replayed at the rates its invoices
        // froze (each item currency's to the unit's, the direct pair or 1 / the reverse); an open one, or a rate the invoices don't hold,
        // stays out of scope ("conversion"). Codes compared as ISO codes (SISJURI's R is BRL).
        var unitCurrency = _currencies.IsoFor(header.Currency) ?? header.Currency;
        var factors = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var lineCurrencies = new Dictionary<string, string>(StringComparer.Ordinal);
        var convertible = true;
        foreach (var item in items)
        {
            var currency = item.Currency is { } c ? _currencies.IsoFor(c) ?? c : unitCurrency;
            lineCurrencies[item.Number.ToString(CultureInfo.InvariantCulture)] = currency;
            if (currency == unitCurrency || factors.ContainsKey(currency))
            {
                continue;
            }

            var rates = legacy.RateConflicts.Contains(number) ? [] : legacy.Rates.GetValueOrDefault(number) ?? [];
            var direct = rates.FirstOrDefault(r => r.From == currency && r.To == unitCurrency);
            var reverse = rates.FirstOrDefault(r => r.From == unitCurrency && r.To == currency);
            if (kind == ParityUnitKind.Invoiced && direct.Rate > 0m)
            {
                factors[currency] = PrebillConversion.Factor(direct.Rate);
            }
            else if (kind == ParityUnitKind.Invoiced && reverse.Rate > 0m)
            {
                factors[currency] = PrebillConversion.Factor(1m / reverse.Rate);
            }
            else
            {
                convertible = false;
            }
        }

        // The methods and parts the run doesn't compute (§7): counted, never compared.
        string? outOfScope = header.Fixed && header.Hourly ? "mixed"
            : fixedUnit && kind == ParityUnitKind.Open ? "fixed-open-prebill"
            : fixedUnit && links.Any(l => !legacy.AmbiguousCasos.Contains((l.Client, l.Caso)) && MatterOf(legacy, ours, l.Client, l.Caso) is null) ? "matter-not-migrated"
            : pastas.Any(p => p.FlatFee != 0m) ? "flat-fee-services"
            : fixedUnit && pastas.Any(p => p.CapExcess != 0m) ? "cap"
            : !convertible || invoices.Any(i => i.Currency is { } c && c != header.Currency) ? "conversion"
            : items.Count == 0 && links.Count == 0 && !(fixedUnit && invoices.Count > 0) ? "no-fees"
            : pastas.Select(p => (p.Client, p.Caso)).Concat(items.Select(i => (i.Client, i.Caso))).Concat(links.Select(l => (l.Client, l.Caso)))
                .Any(legacy.AmbiguousCasos.Contains) ? "caso-ambiguous"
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

        foreach (var pasta in fixedUnit ? [] : pastas)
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

        // The instalments a fixed unit billed: each against the migrated one by legacy key (missing: item-missing). A fixed invoice
        // linking none is itself a missing item: the run can't tell what it billed.
        var instalments = new List<(Guid MatterId, decimal Legacy, decimal? Ours)>();
        if (fixedUnit)
        {
            foreach (var link in links)
            {
                var legacyId = $"{BillingArrangementsPreload.SisjuriInstalmentSource}:{link.Key}";
                if (ours.Instalments.TryGetValue(link.Key, out var mine))
                {
                    // A correction SISJURI didn't apply (it billed the base, or a stale value nobody updated) or couldn't (a month without a
                    // value counted as 0 %): explained, listed with both amounts (billing-methods-m3b.md §6.3); any other amount differs.
                    var outcome = InstalmentOutcome(link.Value, mine);
                    lines.Add(new(legacyId, mine.Id, mine.MatterId, link.Value, mine.Amount, outcome));
                    instalments.Add((mine.MatterId, link.Value, mine.Amount));
                    MatterFor(link.Client, link.Caso);
                }
                else
                {
                    lines.Add(new(legacyId, null, MatterFor(link.Client, link.Caso), link.Value, null, null));
                }
            }

            if (links.Count == 0 && kind == ParityUnitKind.Invoiced)
            {
                lines.Add(new(key, null, Guid.Empty, invoices.Sum(i => i.Fees), null, null));
            }
        }

        var parityMatters = unitMatters.Select(m =>
        {
            var own = pastas.Where(p => p.Client == m.Client && p.Caso == m.Caso).ToList();
            var billed = instalments.Where(i => i.MatterId == m.MatterId).Sum(i => i.Legacy);
            return new ParityMatter(m.MatterId, m.Code, fixedUnit ? 0m : own.Sum(p => p.Time), billed, own.Sum(p => p.Spread), fixedUnit ? 0m : own.Sum(p => p.Caps));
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
        return new(unit, unitMatters, termsDiffer, groupingDiffers, instalments, fixedUnit ? null : CapFor(pastas))
        {
            Factors = factors,
            LineCurrencies = lineCurrencies,
            Currency = unitCurrency,
        };
    }

    /// <summary>
    /// The money function's input for a unit on the legacy terms (§7.1), through the builder emission uses: its Matters with their
    /// replayed lines (the stored valuations, or the same lines at the legacy values), each Caso's standard discount as its Matter
    /// discount, the legacy Payor shares, and the spread invoice discount replayed in replace mode.
    /// </summary>
    private static PrebillMathInput Input(UnitParts parts, LegacyPage legacy, OurPage ours, bool useLegacyValues)
    {
        var entries = ours.ByEntry;
        var time = new Dictionary<Guid, List<MathTimeLine>>();
        foreach (var line in parts.Unit.Lines.Where(l => l.EntryId is not null))
        {
            if (!entries.TryGetValue(line.EntryId!.Value, out var entry))
            {
                continue; // an instalment line: its amount goes in through parts.Instalments
            }

            var ourLine = ours.Valuations.TryGetValue(entry.TimeEntryId, out var valued)
                ? valued.ToMathLine(entry.ProfessionalId, parts.Currency)
                : new MathTimeLine(entry.ProfessionalId, entry.Rate, null, parts.Currency, 1m, line.OurValue ?? 0m);
            // Each side in its own currency at the invoices' frozen rate (billing-methods-m3b.md §6.3): ours as valued, the legacy as SISJURI's item.
            ourLine = ourLine with { Factor = parts.Factors.GetValueOrDefault(ourLine.RateCurrency, 1m) };
            var legacyCurrency = parts.LineCurrencies.GetValueOrDefault(line.LegacyId, parts.Currency);
            var mathLine = useLegacyValues
                ? ourLine with { Rate = entry.LegacyRate ?? ourLine.Rate, Value = line.LegacyValue, RateCurrency = legacyCurrency, Factor = parts.Factors.GetValueOrDefault(legacyCurrency, 1m) }
                : ourLine;
            (time.TryGetValue(line.MatterId, out var list) ? list : time[line.MatterId] = []).Add(mathLine);
        }

        var matterDiscounts = parts.Matters.ToDictionary(m => m.MatterId,
            m => legacy.StandardPercent.GetValueOrDefault((m.Client, m.Caso)) is var p && p != 0m ? p : (decimal?)null);
        var spread = parts.Unit.Matters.Sum(m => m.SpreadDiscount);
        return PrebillInputBuilder.Build(
            [.. parts.Unit.Payors.Select((p, i) => new MathPayor(PrebillParity.PayorId(i), p.Share))], [], matterDiscounts,
            parts.Matters.ToDictionary(m => m.MatterId, m => m.Code), time,
            [.. parts.Instalments.Select(i => new InstalmentAmount(i.MatterId, useLegacyValues ? i.Legacy : i.Ours ?? i.Legacy))], parts.Matters.Select(m => m.MatterId),
            spread != 0m ? new MathInvoiceDiscount(DiscountKind.FixedAmount, spread) : null) with
        { Cap = parts.Cap };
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
