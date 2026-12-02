using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Migration.Contracts;
using static LegalDesk.Modules.Billing.Preload.RatesPreload;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// The independent cap check of the Pre-bill Parity Run (billing-methods-m3.md §6, "Caps in the Parity Run"). The unit's comparison
/// replays SISJURI's own cut (it checks the arithmetic); this check rebuilds each capped unit's cap state from SISJURI's configuration and
/// history instead, as of the pre-bill's generation: the Casos' terms (<c>VALORLIMITEFAT</c>, <c>VALORLIMITEHORA</c>, <c>SALDOINICIALHORA</c>),
/// what each had consumed of its overall cap by invoices issued before it (<c>RCR.FN_RETORNAVALFATURADO</c>'s rows) and its carried balance
/// before it (<c>SSJR.FAT_SALDOBANCOHORAS_MOEDA</c>'s rows), read through the cap Pre-load's own reader
/// (<see cref="BillingArrangementsPreload.CapHistoryAsync"/>). It then compares what the platform's rule cuts and draws (the one money function,
/// on the arrangement's Pre-bill) with what SISJURI cut and drew (<c>PRE_FATPASTA.SALDOFATPROXFAT</c>, <c>VALORUTILFAT</c>, <c>DESCONTO</c>):
/// <list type="bullet">
/// <item><c>cap-check:same</c>: the same totals;</item>
/// <item>explained (warnings): <c>invoice-cap-multipayer-draw</c> (SISJURI skipped the draw of a multi-payer pre-bill of a cap group,
/// OBJ:12888), <c>invoice-cap-per-caso</c> / <c>cap-shared-by-group</c> (SISJURI capped each Caso on its own, OBJ:12882-12907);</item>
/// <item><c>cap-check:history-unknown</c> (counted): SISJURI's own rule on the rebuilt state doesn't give SISJURI's amounts either, so the state
/// can't be rebuilt from today's records (terms changed since, a later cancellation, another currency);</item>
/// <item>otherwise the Issue <c>prebill-cap-rule-differs</c>.</item>
/// </list>
/// <c>cap-threshold</c> can't show here: SISJURI's "1,00 or less is exhausted" decides which time it attaches to a pre-bill
/// (OBJ:6959-6960), not the amounts on one (<c>RCR.LIMITE</c> and <c>FNLIMITE</c> cut to the remaining however small, §3.4), so a pre-bill
/// holds no trace of it; the cap Pre-load pass reports it on each Caso's remaining. Today's terms are taken as the terms of then (SISJURI keeps no history of them), and an invoice cancelled since is left out of what was
/// consumed: both show as <c>history-unknown</c>, never as a difference of the rule. Per page: one cap-history read for the capped Casos of its
/// units (none when it has none); the terms are read once per run.
/// </summary>
internal sealed partial class PrebillParityPreload
{
    /// <summary>A capped Caso's terms, as today.</summary>
    private sealed record CapCasoTerms(BillingArrangementsPreload.CappedCaso Caso, decimal? Overall, decimal Opening, decimal? Invoice);

    private sealed record CapTermsSet(Dictionary<string, CapCasoTerms> Casos, bool BillWhenExhausted);

    /// <summary>Every capped Caso's terms (<c>RCR.PASTA</c> with a cap) and the <c>EMIPREFATLIMTOTALEXCEDIDO</c> preference, once per run.</summary>
    private static async Task<CapTermsSet> CapTermsAsync(PreloadContext context, CancellationToken ct)
    {
        var casos = new Dictionary<string, CapCasoTerms>(StringComparer.Ordinal);
        if (!await ReadableAsync(context, "SELECT valorlimitehora, saldoinicialhora, valorlimitefat, moedalimitehora FROM rcr.pasta WHERE 1 = 0", ct))
        {
            return new(casos, false);
        }

        await foreach (var r in context.Source.QueryAsync("""
            SELECT p.cod_cliente, p.pasta, p.moedalimitehora, p.moeda, p.valorlimitehora, p.saldoinicialhora, p.valorlimitefat
            FROM rcr.pasta p WHERE NVL(p.valorlimitehora, 0) > 0 OR NVL(p.valorlimitefat, 0) <> 0
            """, ct))
        {
            var caso = BillingArrangementsPreload.CappedCaso.Read(r);
            var overall = Decimal(r, "VALORLIMITEHORA");
            var invoice = Decimal(r, "VALORLIMITEFAT");
            casos[caso.Key] = new(caso, overall is > 0m ? overall : null, Decimal(r, "SALDOINICIALHORA") ?? 0m, invoice is > 0m ? invoice : null);
        }

        var exhausted = false;
        if (await ReadableAsync(context, "SELECT nome, valor FROM ssjr.cad_preferencia WHERE 1 = 0", ct))
        {
            await foreach (var r in context.Source.QueryAsync("SELECT p.valor FROM ssjr.cad_preferencia p WHERE p.nome = 'EMIPREFATLIMTOTALEXCEDIDO'", ct))
            {
                exhausted = string.Equals(Text(r, "VALOR")?.Trim(), "S", StringComparison.OrdinalIgnoreCase);
            }
        }

        return new(casos, exhausted);
    }

    /// <summary>The independent cap check of a page's capped hourly units (counted in the report, warned or raised as an Issue).</summary>
    private static async Task CapRuleAsync(
        PreloadContext context, EntityReport report, IReadOnlyList<(long Number, ParityUnitKind Kind)> page, LegacyPage legacy, CapTermsSet caps, CancellationToken ct)
    {
        if (caps.Casos.Count == 0)
        {
            return;
        }

        var units = new List<(long Number, Header Header, List<Pasta> Pastas)>();
        foreach (var (number, _) in page)
        {
            if (legacy.Headers.TryGetValue(number, out var header) && !header.Fixed && legacy.Pastas.TryGetValue(number, out var pastas)
                && pastas.Any(p => caps.Casos.ContainsKey(CasoOf(p))))
            {
                units.Add((number, header, pastas));
            }
        }

        if (units.Count == 0)
        {
            return;
        }

        var capped = units.SelectMany(u => u.Pastas).Select(CasoOf).Where(caps.Casos.ContainsKey).Distinct(StringComparer.Ordinal)
            .Select(k => caps.Casos[k].Caso).ToList();
        var history = await BillingArrangementsPreload.CapHistoryAsync(context, capped, null, ct);
        foreach (var (number, header, pastas) in units)
        {
            var key = legacy.Keys.GetValueOrDefault(number) ?? $"rcr.pre_fatura:{number}";
            var outcome = CapCheck(header, pastas, caps, history);
            report.Count($"cap-check:{outcome}");
            switch (outcome)
            {
                // Literal codes for the catalogue test (IntentionalDivergenceCatalogueTests).
                case "invoice-cap-multipayer-draw":
                    report.Warning("invoice-cap-multipayer-draw", key);
                    break;
                case "invoice-cap-per-caso":
                    report.Warning("invoice-cap-per-caso", key);
                    break;
                case "cap-shared-by-group":
                    report.Warning("cap-shared-by-group", key);
                    break;
                case "differs":
                    report.Issue("prebill-cap-rule-differs", key);
                    break;
            }
        }
    }

    private static string CasoOf(Pasta pasta) => $"{pasta.Client}/{pasta.Caso}";

    /// <summary>
    /// One unit: SISJURI's rule per Caso on the rebuilt state (OBJ:12887-12929) and the platform's on the arrangement, against SISJURI's
    /// amounts. Same currency only (a cap in another currency, or an undated pre-bill, is <c>not-checked</c>).
    /// </summary>
    internal static string CapCheck(
        DateTime? issued, string currency, bool multipayerGroup, IReadOnlyList<(string Caso, decimal Time, decimal InvoiceCut, decimal Draw, decimal Excess)> pastas,
        IReadOnlyDictionary<string, (string? Currency, decimal? Overall, decimal Opening, decimal? Invoice)> terms, bool billWhenExhausted,
        Func<string, DateTime, decimal> consumedBefore, Func<string, DateTime, decimal> balanceBefore)
    {
        if (issued is not { } at)
        {
            return "not-checked:undated";
        }

        var cappedCasos = pastas.Where(p => terms.ContainsKey(p.Caso)).ToList();
        if (cappedCasos.Any(p => terms[p.Caso].Currency is { } c && c != currency))
        {
            return "not-checked:conversion";
        }

        // SISJURI's rule, per Caso, on the rebuilt state.
        var rebuilt = true;
        var (skipped, carriedTotal, consumedTotal) = (false, 0m, 0m);
        var perCaso = new List<(decimal Fees, decimal? Invoice, decimal Carried, decimal? Remaining)>();
        foreach (var p in cappedCasos)
        {
            var t = terms[p.Caso];
            var (cut, draw, carried) = (0m, 0m, 0m);
            decimal? left = null;
            if (t.Invoice is { } cap)
            {
                carried = Money.Round(balanceBefore(p.Caso, at));
                carriedTotal += carried;
                if (p.Time >= cap)
                {
                    cut = p.Time - cap;
                }
                else if (multipayerGroup)
                {
                    skipped |= carried > 0m; // OBJ:12888: under the cap, a cap group's multi-payer invoice doesn't draw
                }
                else
                {
                    draw = Math.Min(cap - p.Time, Math.Max(carried, 0m));
                }
            }

            var excess = 0m;
            if (t.Overall is { } overall)
            {
                var consumed = Money.Round(consumedBefore(p.Caso, at)) + t.Opening;
                consumedTotal += consumed;
                var remaining = Math.Max(overall - consumed, 0m); // RCR.LIMITE
                left = remaining;
                excess = Money.Round(Math.Max(p.Time - cut + draw - remaining, 0m)); // RCR.FNLIMITE('i')
            }

            perCaso.Add((p.Time, t.Invoice, carried, left));

            rebuilt &= Math.Abs(cut - p.InvoiceCut) <= 0.01m && Math.Abs(draw - p.Draw) <= 0.01m && Math.Abs(excess - p.Excess) <= 0.01m;
        }

        // The platform's rule on the arrangement's Pre-bill: the first capped Caso's terms (the group's mother) over the unit's fees.
        var first = terms[cappedCasos[0].Caso];
        var fees = pastas.Sum(p => p.Time);
        var legacy = (Cut: pastas.Sum(p => p.InvoiceCut), Draw: pastas.Sum(p => p.Draw), Excess: pastas.Sum(p => p.Excess));
        var overallLeft = first.Overall is { } o ? o - consumedTotal : (decimal?)null;
        if (Ours(fees, first.Invoice, carriedTotal, overallLeft, billWhenExhausted, currency) == legacy)
        {
            return "same";
        }

        if (!rebuilt)
        {
            return "history-unknown";
        }

        // An explanation holds only when the platform's side, with that one behaviour of SISJURI's put in, gives SISJURI's amounts exactly.
        // The multi-payer skip (OBJ:12888): the arrangement's Pre-bill drawing nothing.
        if (skipped && Ours(fees, first.Invoice, 0m, overallLeft, billWhenExhausted, currency) == legacy)
        {
            return "invoice-cap-multipayer-draw";
        }

        // SISJURI's cap per Caso (OBJ:12882-12907): the platform's rule on each capped Caso's own fees and terms (with the skip, if any).
        if (cappedCasos.Count > 1)
        {
            var sum = (Cut: 0m, Draw: 0m, Excess: 0m);
            foreach (var c in perCaso)
            {
                var one = Ours(c.Fees, c.Invoice, skipped ? 0m : c.Carried, c.Remaining, billWhenExhausted, currency);
                sum = (sum.Cut + one.Cut, sum.Draw + one.Draw, sum.Excess + one.Excess);
            }

            if (sum == legacy)
            {
                return cappedCasos.Any(p => terms[p.Caso].Invoice is not null) ? "invoice-cap-per-caso" : "cap-shared-by-group";
            }
        }

        return "differs";
    }

    /// <summary>What the platform's rule (the one money function) cuts and draws on these fees with these caps: (per-invoice cut, draw, overall cut).</summary>
    private static (decimal Cut, decimal Draw, decimal Excess) Ours(decimal fees, decimal? invoiceCap, decimal carried, decimal? remaining, bool billWhenExhausted, string currency)
    {
        var cap = PrebillMath.Compute(new PrebillMathInput(
            [new MathMatter(Guid.Empty, "", [new MathTimeLine(Guid.Empty, 0m, null, currency, 1m, fees)], [])], [], [],
            Cap: new MathCap(invoiceCap, carried, remaining, billWhenExhausted))).Cap!;
        return (cap.Carry, cap.Draw, cap.Fees - cap.Carry + cap.Draw - cap.Billed);
    }

    private static string CapCheck(Header header, List<Pasta> pastas, CapTermsSet caps, SisjuriCapHistory history) => CapCheck(
        header.Issued, header.Currency, header.Multipayer && header.CapGroup is < 0m,
        [.. pastas.Select(p => (CasoOf(p), p.Time, p.InvoiceCut, p.Draw, p.CapExcess))],
        caps.Casos.ToDictionary(c => c.Key, c => (c.Value.Caso.CapCurrency ?? c.Value.Caso.Currency, c.Value.Overall, c.Value.Opening, c.Value.Invoice), StringComparer.Ordinal),
        caps.BillWhenExhausted, history.ConsumedBefore, history.BalanceBefore);
}
