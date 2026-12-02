using System.Globalization;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// The cap Pre-load (docs/specs/billing-methods-m3.md §6, step 6b+c), after the SISJURI groups set each arrangement's caps:
/// <list type="bullet">
/// <item><b>Consumed.</b> What SISJURI had invoiced against each capped Caso's overall cap, as its <c>RCR.FN_RETORNAVALFATURADO</c> computes
/// it for the cap (<c>vpcBruto = 'N'</c>, OBJ:12553, 8652; OBJ:2812-3060): Σ over the Caso's <c>RCR.FATPASTA</c> rows of invoices with
/// <c>CALCULARVLDISP = 'S'</c>, not cancelled, of <c>round(VALORH_FATURADO, 2) − round(DESCONTO2, 2) − VALOR_GROSSUP_H</c>, in the cap currency at
/// the invoice's own rate (<c>SSJR.FAT_FN_INDICE_FATURA_CONV</c>, OBJ:2659: <c>SSJR.FAT_CAMBIOFATURA</c> direct or inverted), else the
/// general table at the issue date (<c>RCR.INDICE_CONV2</c>, OBJ:2850-2852). With neither: left out, warning <c>cap-consumed-rate-missing</c>.
/// The arrangement's <see cref="BillingArrangement.CapLegacyConsumed"/> is the sum over the Casos whose fees it bills (one cap for a group:
/// warning <c>cap-shared-by-group</c> when two or more capped Casos share it, §7 question 7).</item>
/// <item><b>Carried balance.</b> SISJURI's <c>SSJR.FAT_SALDOBANCOHORAS_MOEDA</c> (ATU:9136-9249): Σ <c>SALDOFATPROXFAT − FATSALDOANT</c> over
/// the Caso's <c>FATPASTA</c> rows with a balance, outside a multi-payer limit group, less the cancelled ones without a write-off outside one,
/// less the cancelled ones whose write-off was itself cancelled (<c>RCR.WO</c>), each at <c>SSJR.FAT_FN_INDICE(cap, currency, DATA_EMI)</c>; less
/// what multi-payer invoices used (<c>SSJR.FAT_LIMITE_MULTIPAYER</c>, situation not N, valid) at <c>FAT_FN_INDICE</c> of the row's own
/// <c>DATA_ATUAL</c> (stored with the row, so a re-run converts the same amount). Summed over Payors and offices (Divergence
/// <c>invoice-cap-balance-per-payor</c>). Brought as a Carry ledger row per Caso, legacy key <c>ssjr.fat_saldolimite:&lt;client&gt;/&lt;pasta&gt;</c>;
/// a re-run writes the difference as another Carry row (the ledger is append-only). A balance on a Caso with no per-invoice cap is not
/// brought (SISJURI stops using it once <c>VALORLIMITEFAT</c> is cleared, ATU:9158-9159): warning <c>invoice-cap-balance-orphaned</c>.
/// SISJURI's rate functions are not called: their rule is read from <c>RCR.TABVAL_D</c> (<see cref="GeneralRatesAsync"/>).</item>
/// </list>
/// Capped Casos are a few thousand at most: read in pages of 500, their invoice rows in one query per page, rates and multi-payer rows in
/// one more each; our side by legacy key and coverage, 500 at a time. Reports carry codes and legacy keys only (ADR-0025).
/// </summary>
internal sealed partial class BillingArrangementsPreload
{
    public const string CarrySource = "ssjr.fat_saldolimite";

    /// <summary>Capped Casos per page (500; a test lowers it).</summary>
    internal static int CappedCasosPerPage { get; set; } = 500;

    private async Task SisjuriCapsAsync(PreloadContext context, CancellationToken ct)
    {
        if (!await CapTablesAsync(context, ct))
        {
            return; // LegalDesk 12 without SISJURI's invoices
        }

        var report = context.Report.For("billing-cap");
        report.RowForRow = false; // per arrangement, summed from invoices
        var codes = new LegacyCodes(context.Source);
        var page = new List<CappedCaso>(CappedCasosPerPage);
        var consumedBy = new Dictionary<Guid, decimal>();
        var casosBy = new Dictionary<Guid, int>();
        var invoiceCasosBy = new Dictionary<Guid, int>();
        var balanceBy = new Dictionary<Guid, List<(string Key, decimal Amount, string Currency)>>();
        await foreach (var r in context.Source.QueryAsync("""
            SELECT p.cod_cliente, p.pasta, p.moedalimitehora, p.moeda, p.valorlimitehora, p.valorlimitefat
            FROM rcr.pasta p
            WHERE NVL(p.valorlimitehora, 0) > 0 OR NVL(p.valorlimitefat, 0) <> 0
               OR EXISTS (SELECT 1 FROM rcr.fatpasta b WHERE b.cliente = p.cod_cliente AND b.pasta = p.pasta AND (b.fatsaldoant > 0 OR b.saldofatproxfat > 0))
            ORDER BY p.cod_cliente, p.pasta
            """, ct))
        {
            report.CountRead();
            page.Add(CappedCaso.Read(r));
            if (page.Count >= CappedCasosPerPage)
            {
                await CapPageAsync(context, codes, report, page, consumedBy, casosBy, invoiceCasosBy, balanceBy, ct);
                page.Clear();
            }
        }

        await CapPageAsync(context, codes, report, page, consumedBy, casosBy, invoiceCasosBy, balanceBy, ct);
        if (context.DryRun)
        {
            return;
        }

        await WriteCapsAsync(report, consumedBy, casosBy, invoiceCasosBy, balanceBy, ct);
    }

    private static async Task<bool> CapTablesAsync(PreloadContext context, CancellationToken ct)
    {
        try
        {
            await foreach (var _ in context.Source.QueryAsync(
                "SELECT b.valorh_faturado, b.desconto2, b.saldofatproxfat, b.fatsaldoant, f.calcularvldisp, f.situacao FROM rcr.fatpasta b, rcr.fatura f WHERE 1 = 0", ct))
            {
            }

            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// SISJURI's cap history of a page of capped Casos, each row in the cap currency and dated (billing-methods-m3.md §6.1): the consumption
    /// rows of <c>RCR.FN_RETORNAVALFATURADO</c> (by issue date) and the carried-balance rows of <c>SSJR.FAT_SALDOBANCOHORAS_MOEDA</c> (by issue
    /// date, a multi-payer use by its own date). The cap Pre-load sums them all; the Pre-bill Parity Run sums those before a pre-bill
    /// (<see cref="SisjuriCapHistory"/>). A row with no rate is left out (warned when a report is given).
    /// </summary>
    internal static async Task<SisjuriCapHistory> CapHistoryAsync(PreloadContext context, IReadOnlyList<CappedCaso> page, EntityReport? report, CancellationToken ct)
    {
        var pairs = string.Join(", ", page.Select(c => $"('{Esc(c.ClientText)}', '{Esc(c.PastaText)}')"));
        var byKey = page.ToDictionary(c => c.Key, StringComparer.Ordinal);

        // Consumption (RCR.FN_RETORNAVALFATURADO with vpcBruto = 'N', as the cap calls it, OBJ:12553, 8652): invoices with CALCULARVLDISP = 'S',
        // not cancelled (emitted less cancelled, OBJ:2904), round(VALORH_FATURADO) − round(DESCONTO2) less the gross-up (VALOR_GROSSUP_H).
        var consumedRows = new List<(string Caso, long Org, long Invoice, string Currency, DateTime? Issued, decimal Amount)>();
        await foreach (var r in context.Source.QueryAsync($"""
            SELECT b.cliente, b.pasta, {RatesPreload.Num("f.orgncodig", "orgncodig")}, {RatesPreload.Num("f.numero", "numero")}, f.moeda, f.data_emi,
                   {RatesPreload.Num("ROUND(NVL(b.valorh_faturado, 0), 2) - ROUND(NVL(b.desconto2, 0), 2) - NVL(b.valor_grossup_h, 0)", "consumido")}
            FROM rcr.fatpasta b JOIN rcr.fatura f ON f.orgncodig = b.orgncodig AND f.numero = b.fatura
            WHERE f.calcularvldisp = 'S' AND f.situacao <> 'C' AND (b.cliente, b.pasta) IN ({pairs})
            """, ct))
        {
            consumedRows.Add((CasoKey(Text(r, "CLIENTE")!, Text(r, "PASTA")!), (long)(RatesPreload.Decimal(r, "ORGNCODIG") ?? 0m), (long)(RatesPreload.Decimal(r, "NUMERO") ?? 0m),
                Text(r, "MOEDA")?.Trim() ?? "", r.GetValueOrDefault("DATA_EMI") as DateTime?, RatesPreload.Decimal(r, "CONSUMIDO") ?? 0m));
        }

        // Balance (SSJR.FAT_SALDOBANCOHORAS_MOEDA, ATU:9136-9249), rows with one: every invoice outside a multi-payer limit group, less the
        // cancelled ones without a write-off (WO = 0) outside one, less the cancelled ones whose write-off was itself cancelled (RCR.WO).
        var balanceRows = new List<(string Caso, string Currency, DateTime? Issued, decimal Amount)>();
        var multipayer = new HashSet<string>(StringComparer.Ordinal); // Casos whose balance a multi-payer limit group used or holds
        var hasWo = await TableReadableAsync(context, "SELECT wonfatura FROM rcr.wo WHERE 1 = 0", ct);
        var hasGroups = await TableReadableAsync(context, "SELECT grupolimite FROM ssjr.fat_limite_multipayer WHERE 1 = 0", ct);
        var inGroup = hasGroups
            ? """
              EXISTS (SELECT 1 FROM ssjr.fat_limite_multipayer x, ssjr.fat_limite_multipayer y WHERE y.fatura = f.numero AND y.orgncodig = f.orgncodig
                      AND x.grupolimite = y.grupolimite AND x.situacao <> 'N' AND x.valida = 'S')
              """
            : "1 = 0";
        var woCancelled = hasWo ? "EXISTS (SELECT 1 FROM rcr.wo d WHERE d.wonfatura = f.numero AND d.wonorgncodig = f.orgncodig AND d.wocsituacao = 'C')" : "1 = 0";
        await foreach (var r in context.Source.QueryAsync($"""
            SELECT b.cliente, b.pasta, f.moeda, f.data_emi, f.situacao, NVL(f.wo, 0) AS wo,
                   CASE WHEN {inGroup} THEN 1 ELSE 0 END AS em_grupo, CASE WHEN {woCancelled} THEN 1 ELSE 0 END AS wo_cancelado,
                   {RatesPreload.Num("NVL(b.saldofatproxfat, 0) - NVL(b.fatsaldoant, 0)", "saldo")}
            FROM rcr.fatpasta b JOIN rcr.fatura f ON f.orgncodig = b.orgncodig AND f.numero = b.fatura
            WHERE (b.fatsaldoant > 0 OR b.saldofatproxfat > 0) AND (b.cliente, b.pasta) IN ({pairs})
            """, ct))
        {
            var amount = RatesPreload.Decimal(r, "SALDO") ?? 0m;
            var grouped = (RatesPreload.Decimal(r, "EM_GRUPO") ?? 0m) == 1m;
            if (grouped)
            {
                multipayer.Add(CasoKey(Text(r, "CLIENTE")!, Text(r, "PASTA")!));
            }

            var cancelled = Text(r, "SITUACAO")?.Trim() == "C";
            var wo = RatesPreload.Decimal(r, "WO") ?? 0m;
            var factor = (grouped ? 0 : 1) - (cancelled && wo == 0m && !grouped ? 1 : 0) - (cancelled && wo != 0m && (RatesPreload.Decimal(r, "WO_CANCELADO") ?? 0m) == 1m ? 1 : 0);
            if (factor != 0)
            {
                balanceRows.Add((CasoKey(Text(r, "CLIENTE")!, Text(r, "PASTA")!), Text(r, "MOEDA")?.Trim() ?? "", r.GetValueOrDefault("DATA_EMI") as DateTime?, factor * amount));
            }
        }

        // What multi-payer invoices used of each Caso's balance, at each row's own date (DATA_ATUAL, stored with the row: a re-run converts
        // the same amount), only for a Caso that still has a per-invoice cap (ATU:9213-9224).
        var usedRows = new List<(string Caso, string Currency, DateTime? At, decimal Amount)>();
        if (hasGroups)
        {
            await foreach (var r in context.Source.QueryAsync(
                $"SELECT a.cod_cliente, a.pasta, a.moeda, a.data_atual, {RatesPreload.Num("a.valor", "valor")} FROM ssjr.fat_limite_multipayer a WHERE a.situacao <> 'N' AND a.valida = 'S' AND (a.cod_cliente, a.pasta) IN ({pairs})", ct))
            {
                usedRows.Add((CasoKey(Text(r, "COD_CLIENTE")!, Text(r, "PASTA")!), Text(r, "MOEDA")?.Trim() ?? "", r.GetValueOrDefault("DATA_ATUAL") as DateTime?,
                    RatesPreload.Decimal(r, "VALOR") ?? 0m));
                multipayer.Add(usedRows[^1].Caso);
            }
        }

        // Rates. Consumption: the invoice's own (SSJR.FAT_CAMBIOFATURA by RCR.TABCONV type D, direct, else inverted; OBJ:2659), else the
        // general table at the issue date (RCR.INDICE_CONV2(cap, currency, trunc(DATA_EMI)), OBJ:2850-2852). Balance and multi-payer use:
        // SSJR.FAT_FN_INDICE(cap, currency, date) (ATU:9148, 9213). Both general functions' rule is read from RCR.TABVAL_D, never called.
        var own = new Dictionary<(long Org, long Invoice, string From, string To), decimal>();
        var foreign = consumedRows.Where(x => !string.Equals(x.Currency, byKey[x.Caso].CapCurrencyOrOwn(x.Currency), StringComparison.Ordinal)).Select(x => (x.Org, x.Invoice)).Distinct().ToList();
        foreach (var chunk in foreign.Chunk(500))
        {
            var invoices = string.Join(", ", chunk.Select(i => $"({i.Org}, {i.Invoice})"));
            await foreach (var r in context.Source.QueryAsync($"""
                SELECT {RatesPreload.Num("tv.orgncodig", "orgncodig")}, {RatesPreload.Num("tv.fatura", "fatura")}, tc.codigo, tc.codigo2, {RatesPreload.Num("tv.valor", "valor")}
                FROM ssjr.fat_cambiofatura tv JOIN rcr.tabconv tc ON tc.cod_conv = tv.cod_conv
                WHERE tc.tipo = 'D' AND (tv.orgncodig, tv.fatura) IN ({invoices})
                """, ct))
            {
                if (RatesPreload.Decimal(r, "VALOR") is { } v and not 0m)
                {
                    own[((long)(RatesPreload.Decimal(r, "ORGNCODIG") ?? 0m), (long)(RatesPreload.Decimal(r, "FATURA") ?? 0m), Text(r, "CODIGO")!.Trim(), Text(r, "CODIGO2")!.Trim())] = v;
                }
            }
        }

        var general = await GeneralRatesAsync(context,
            consumedRows.Where(x => !own.ContainsKey((x.Org, x.Invoice, byKey[x.Caso].CapCurrencyOrOwn(x.Currency), x.Currency))
                && !own.ContainsKey((x.Org, x.Invoice, x.Currency, byKey[x.Caso].CapCurrencyOrOwn(x.Currency))))
                .Select(x => (byKey[x.Caso].CapCurrencyOrOwn(x.Currency), x.Currency, x.Issued)), ct);
        var indices = await GeneralRatesAsync(context,
            balanceRows.Select(x => (byKey[x.Caso].CapCurrencyOrOwn(x.Currency), x.Currency, x.Issued))
                .Concat(usedRows.Select(x => (byKey[x.Caso].CapCurrencyOrOwn(x.Currency), x.Currency, x.At))), ct);

        var consumedOut = new List<(string Caso, DateTime? At, decimal Amount)>();
        foreach (var x in consumedRows)
        {
            var cap = byKey[x.Caso].CapCurrencyOrOwn(x.Currency);
            decimal? rate = string.Equals(x.Currency, cap, StringComparison.Ordinal) ? 1m
                : own.TryGetValue((x.Org, x.Invoice, cap, x.Currency), out var direct) ? direct
                : own.TryGetValue((x.Org, x.Invoice, x.Currency, cap), out var inverse) ? 1m / inverse
                : general.TryGetValue((cap, x.Currency, x.Issued?.Date), out var table) ? table : null;
            if (rate is not { } r)
            {
                if (x.Amount != 0m)
                {
                    report?.Warning("cap-consumed-rate-missing", $"{x.Org}/{x.Invoice}");
                }

                continue;
            }

            consumedOut.Add((x.Caso, x.Issued, x.Amount * r));
        }

        var balanceOut = new List<(string Caso, DateTime? At, decimal Amount)>();
        foreach (var (caso, currency, at, amount, sign) in balanceRows.Select(x => (x.Caso, x.Currency, x.Issued, x.Amount, 1))
            .Concat(usedRows.Where(x => byKey[x.Caso].InvoiceCap).Select(x => (x.Caso, x.Currency, x.At, x.Amount, -1))))
        {
            var cap = byKey[caso].CapCurrencyOrOwn(currency);
            decimal? rate = string.Equals(currency, cap, StringComparison.Ordinal) ? 1m : indices.TryGetValue((cap, currency, at?.Date), out var index) ? index : null;
            if (rate is not { } r)
            {
                report?.Warning("cap-consumed-rate-missing", caso);
                continue;
            }

            balanceOut.Add((caso, at, sign * amount * r));
        }

        return new SisjuriCapHistory(consumedOut, balanceOut, multipayer);
    }

    /// <summary>One page of capped Casos: their consumption and balance from the invoices, then the arrangement that bills each one's fees.</summary>
    private async Task CapPageAsync(
        PreloadContext context, LegacyCodes codes, EntityReport report, List<CappedCaso> page, Dictionary<Guid, decimal> consumedBy, Dictionary<Guid, int> casosBy,
        Dictionary<Guid, int> invoiceCasosBy, Dictionary<Guid, List<(string Key, decimal Amount, string Currency)>> balanceBy, CancellationToken ct)
    {
        if (page.Count == 0)
        {
            return;
        }

        var history = await CapHistoryAsync(context, page, report, ct);
        var consumed = history.Consumed.GroupBy(x => x.Caso, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount), StringComparer.Ordinal);
        var balance = history.Balance.GroupBy(x => x.Caso, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount), StringComparer.Ordinal);
        var multipayer = history.Multipayer;

        // Our side: each Caso's Matter (LegalDesk 12 Casos by SISJURI code) and the arrangement billing its fees now.
        var casos = await codes.CasosAsync(page.Select(c => (c.ClientText, c.PastaText)), ct);
        var legacyIds = casos.Where(c => c.Value.Count == 1).ToDictionary(c => c.Key, c => c.Value[0], StringComparer.Ordinal);
        if (context.DryRun)
        {
            report.Totals["cappedCasos"] = report.Totals.GetValueOrDefault("cappedCasos") + page.Count(c => c.OverallCap || c.InvoiceCap);
            return;
        }

        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, legacyIds.Values.Distinct(StringComparer.Ordinal).ToList(), ct);
        var ids = matterIds.Values.Distinct().ToList();
        var month = Months.Start(clock.Today);
        var feesOf = new Dictionary<Guid, Guid>();
        foreach (var chunk in ids.Chunk(500))
        {
            var list = chunk.ToList();
            foreach (var c in await db.Coverage.AsNoTracking().Where(c => list.Contains(c.MatterId) && c.ItemKind == ItemKind.Fees).ToListAsync(ct))
            {
                if (c.Covers(month) || !feesOf.ContainsKey(c.MatterId))
                {
                    feesOf[c.MatterId] = c.ArrangementId;
                }
            }
        }

        foreach (var caso in page)
        {
            if (!legacyIds.TryGetValue(caso.Key, out var legacy) || !matterIds.TryGetValue(legacy, out var matter) || !feesOf.TryGetValue(matter, out var arrangement))
            {
                report.Count("cappedCasosWithoutArrangement");
                continue;
            }

            if (caso.OverallCap)
            {
                consumedBy[arrangement] = consumedBy.GetValueOrDefault(arrangement) + Money.Round(consumed.GetValueOrDefault(caso.Key));
                casosBy[arrangement] = casosBy.GetValueOrDefault(arrangement) + 1;
            }

            if (caso.InvoiceCap)
            {
                invoiceCasosBy[arrangement] = invoiceCasosBy.GetValueOrDefault(arrangement) + 1;
                if (multipayer.Contains(caso.Key))
                {
                    // SISJURI draws a cap group's balance only on single-payer invoices (OBJ:12888); the platform draws it on every Pre-bill.
                    report.Warning("invoice-cap-multipayer-draw", caso.Key);
                }
            }

            var carried = Money.Round(balance.GetValueOrDefault(caso.Key));
            if (carried == 0m)
            {
                continue;
            }

            if (!caso.InvoiceCap)
            {
                report.Warning("invoice-cap-balance-orphaned", caso.Key);
                continue;
            }

            (balanceBy.TryGetValue(arrangement, out var l) ? l : balanceBy[arrangement] = []).Add((caso.Key, carried, caso.CapCurrency ?? caso.Currency ?? ""));
        }
    }

    /// <summary>The arrangements' SISJURI consumption, and each Caso's carried balance as a Carry row (a difference on a re-run).</summary>
    private async Task WriteCapsAsync(
        EntityReport report, Dictionary<Guid, decimal> consumedBy, Dictionary<Guid, int> casosBy, Dictionary<Guid, int> invoiceCasosBy,
        Dictionary<Guid, List<(string Key, decimal Amount, string Currency)>> balanceBy, CancellationToken ct)
    {
        var now = clock.Now;
        foreach (var chunk in consumedBy.Keys.Union(balanceBy.Keys).Chunk(500))
        {
            var ids = chunk.ToList();
            var arrangements = await db.Arrangements.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            // The Carry rows earlier runs brought, for these arrangements (a few per capped Caso).
            var existing = await db.CapLedger.AsNoTracking()
                .Where(e => ids.Contains(e.ArrangementId) && e.LegacySource == CarrySource)
                .Select(e => new { e.LegacyId, e.Amount }).ToListAsync(ct);
            var carriedSoFar = existing.GroupBy(e => e.LegacyId!.Split('#')[0], StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => (Sum: g.Sum(e => e.Amount), Rows: g.Count()), StringComparer.Ordinal);
            foreach (var id in ids)
            {
                if (!arrangements.TryGetValue(id, out var arrangement))
                {
                    continue;
                }

                if (consumedBy.TryGetValue(id, out var consumed) && arrangement.CapsFromPreload && arrangement.CapOverallAmount is not null)
                {
                    if (arrangement.SetCapLegacyConsumed(consumed))
                    {
                        report.CountUpdated();
                    }

                    if (casosBy.GetValueOrDefault(id) > 1)
                    {
                        report.Warning("cap-shared-by-group", arrangement.LegacyId ?? arrangement.Code);
                    }

                    // SISJURI treats a remaining of 1 or less as exhausted (valordisponivelhora > 1, OBJ:6959-6960); the platform only 0,00.
                    if (arrangement.CapRemaining is > 0m and <= 1m)
                    {
                        report.Warning("cap-threshold", arrangement.LegacyId ?? arrangement.Code);
                    }
                }

                // SISJURI caps each Caso's own fees (OBJ:12882-12907); the platform caps the arrangement's Pre-bill (§7 question 7).
                if (invoiceCasosBy.GetValueOrDefault(id) > 1 && arrangement.CapInvoiceAmount is not null)
                {
                    report.Warning("invoice-cap-per-caso", arrangement.LegacyId ?? arrangement.Code);
                }

                foreach (var (key, amount, currency) in balanceBy.GetValueOrDefault(id) ?? [])
                {
                    if (arrangement.CapCurrency is null)
                    {
                        // A balance in a legacy currency with no ISO code is never taken as the arrangement's: the arrangement is flagged.
                        CheckCurrencies(report, arrangement, key, _sisjuriCurrencies, settle: false, ("MOEDALIMITEHORA", currency, ArrangementCurrencyField.CapCurrency));
                    }

                    if (arrangement.CapInvoiceAmount is null)
                    {
                        report.Warning("invoice-cap-balance-orphaned", key);
                        continue;
                    }

                    var (sum, count) = carriedSoFar.GetValueOrDefault(key);
                    if (amount == sum)
                    {
                        continue; // nothing changed since the last run
                    }

                    var entry = CapLedgerEntry.Create(id, null, CapLedgerKind.Carry, amount - sum, arrangement.CapCurrency ?? _sisjuriCurrencies.IsoFor(currency) ?? arrangement.Currency, Actor, now,
                        (CarrySource, count == 0 ? key : $"{key}#{count + 1}"));
                    db.CapLedger.Add(entry);
                    arrangement.Apply(entry);
                    report.CountCreated();
                }
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// SISJURI's general rate for each distinct need, read directly as <c>RCR.INDICE_CONV2</c> and <c>SSJR.FAT_FN_INDICE</c> compute it (the same
    /// rule; their bodies read from the reference environment, 2026-12-02): 1 in the same currency; else <c>RCR.TABVAL_D.VALOR</c> of the
    /// <c>RCR.TABCONV</c> pair (<c>CODIGO</c> = cap, <c>CODIGO2</c> = the other currency, type <c>D</c>) dated the day <b>before</b> the date
    /// (<c>TRUNC(date) − 1</c>); missing or zero, 1 / the reverse pair's. One query per 100 needs; the customer's functions are not called.
    /// </summary>
    private static async Task<Dictionary<(string Cap, string Currency, DateTime? Day), decimal>> GeneralRatesAsync(
        PreloadContext context, IEnumerable<(string Cap, string Currency, DateTime? Day)> needs, CancellationToken ct)
    {
        var result = new Dictionary<(string, string, DateTime?), decimal>();
        var wanted = needs.Where(n => !string.Equals(n.Cap, n.Currency, StringComparison.Ordinal) && n.Day is not null)
            .Select(n => (n.Cap, n.Currency, Day: (DateTime?)n.Day!.Value.Date)).Distinct().ToList();
        if (wanted.Count == 0 || !await TableReadableAsync(context, "SELECT cod_conv, data, valor FROM rcr.tabval_d WHERE 1 = 0", ct))
        {
            return result;
        }

        const string Rates = "SELECT tc.codigo, tc.codigo2, tv.data, tv.valor FROM rcr.tabval_d tv JOIN rcr.tabconv tc ON tc.cod_conv = tv.cod_conv WHERE tc.tipo = 'D'";
        foreach (var chunk in wanted.Chunk(100))
        {
            var rows = string.Join(" UNION ALL ", chunk.Select(n =>
                $"SELECT '{Esc(n.Cap)}' AS de, '{Esc(n.Currency)}' AS para, DATE '{n.Day!.Value:yyyy-MM-dd}' AS dia FROM dual"));
            await foreach (var r in context.Source.QueryAsync($"""
                SELECT q.de, q.para, TO_CHAR(q.dia, 'YYYY-MM-DD') AS dia, {RatesPreload.Num("d.valor", "direto")}, {RatesPreload.Num("i.valor", "inverso")}
                FROM ({rows}) q
                LEFT JOIN ({Rates}) d ON d.codigo = q.de AND d.codigo2 = q.para AND d.data = q.dia - 1
                LEFT JOIN ({Rates}) i ON i.codigo = q.para AND i.codigo2 = q.de AND i.data = q.dia - 1
                """, ct))
            {
                var key = (Text(r, "DE")!, Text(r, "PARA")!, (DateTime?)DateTime.ParseExact(Text(r, "DIA")!, "yyyy-MM-dd", CultureInfo.InvariantCulture));
                if (RatesPreload.Decimal(r, "DIRETO") is { } direct and not 0m)
                {
                    result[key] = direct;
                }
                else if (RatesPreload.Decimal(r, "INVERSO") is { } inverse and not 0m)
                {
                    result[key] = 1m / inverse;
                }
            }
        }

        return result;
    }

    private static async Task<bool> TableReadableAsync(PreloadContext context, string sql, CancellationToken ct)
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

    /// <summary>A Caso with an overall or per-invoice cap, or a balance, as <c>RCR.PASTA</c> has it.</summary>
    internal sealed record CappedCaso(string ClientText, string PastaText, string? CapCurrency, string? Currency, bool OverallCap, bool InvoiceCap)
    {
        public string Key { get; } = CasoKey(ClientText, PastaText);

        /// <summary>The cap currency (<c>MOEDALIMITEHORA</c>), else the Caso's, else the invoice's own (nothing to convert).</summary>
        public string CapCurrencyOrOwn(string invoiceCurrency) => CapCurrency ?? Currency ?? invoiceCurrency;

        public static CappedCaso Read(IReadOnlyDictionary<string, object?> r) => new(
            Text(r, "COD_CLIENTE")!, Text(r, "PASTA")!, Text(r, "MOEDALIMITEHORA")?.Trim().ToUpperInvariant(), Text(r, "MOEDA")?.Trim().ToUpperInvariant(),
            (RatesPreload.Decimal(r, "VALORLIMITEHORA") ?? 0m) > 0m, (RatesPreload.Decimal(r, "VALORLIMITEFAT") ?? 0m) != 0m);
    }
}

/// <summary>
/// SISJURI's cap history of some Casos (<see cref="BillingArrangementsPreload.CapHistoryAsync"/>): dated rows in each Caso's cap currency.
/// </summary>
internal sealed record SisjuriCapHistory(
    IReadOnlyList<(string Caso, DateTime? At, decimal Amount)> Consumed, IReadOnlyList<(string Caso, DateTime? At, decimal Amount)> Balance,
    IReadOnlySet<string> Multipayer)
{
    /// <summary>What the Caso had consumed of its overall cap by invoices issued before <paramref name="before"/>.</summary>
    public decimal ConsumedBefore(string caso, DateTime before) => Consumed.Where(x => x.Caso == caso && x.At < before).Sum(x => x.Amount);

    /// <summary>The Caso's carried balance from invoices issued (and multi-payer uses dated) before <paramref name="before"/>.</summary>
    public decimal BalanceBefore(string caso, DateTime before) => Balance.Where(x => x.Caso == caso && x.At < before).Sum(x => x.Amount);
}
