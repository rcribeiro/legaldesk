using System.Diagnostics;
using LegalDesk.Modules.Billing.Demo;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Demo;
using LegalDesk.Modules.TimeExpense.Demo;
using LegalDesk.Platform.Tenancy;

namespace LegalDesk.Host.Api;

/// <summary>
/// The part of <c>make seed</c> that needs the worker (docs/specs/invoices.md §3.3, eyeball test of 2026-12-05; SYNTHETIC data only,
/// ADR-0015): the demo Tenant can issue out of the box.
/// <list type="bullet">
/// <item>Every office with an active draft series gets an active standard Invoice series, so an Invoice issue there never refuses
/// <c>no-series</c> for want of one (an office whose Invoice series was switched off is left as it is).</item>
/// <item>A Pre-bill ready to issue Drafts from two offices: the Matter <see cref="MatterTitle"/> of <see cref="ClientName"/> has two
/// Payors, the Client billed from SP-DEMO and <see cref="SecondPayorName"/> from RJ-DEMO (its own billing office), each office with its
/// Draft and Invoice series (RJ-DEMO's prefixed "RJ"). Last month's time is billed by a real Pre-bill Batch (the worker emits it), its
/// sections concluded by Carla (their Section Reviewer) and the Pre-bill forwarded for Drafts by Diego (Faturista), who issues the two
/// Drafts, each numbered in its own office's series.</item>
/// </list>
/// Re-runnable: what exists is kept, and an arrangement that already has a Pre-bill (other than a canceled one) is taken from where it
/// is. When the worker does not emit within <see cref="WorkerWait"/>, it says so and goes on: the next <c>make seed</c> finishes it.
/// </summary>
internal static class DemoIssue
{
    public const string ClientName = "Consórcio Delta Exemplo Ltda.";
    public const string SecondPayorName = "Holding Sul Exemplo S.A.";
    public const string MatterTitle = "Parecer societário – dois escritórios";

    /// <summary>How long the seed waits for the worker to emit the Pre-bill and settle its amounts.</summary>
    internal static TimeSpan WorkerWait { get; set; } = TimeSpan.FromMinutes(2);

    private static readonly DateOnly OpenedOn = new(2026, 1, 5);
    private static readonly DateOnly RatesFrom = new(2026, 1, 1);

    /// <returns>The Pre-bill forwarded for Drafts (or further along), or null when the worker did not finish in time.</returns>
    public static async Task<DemoPrebill?> SeedAsync(IServiceProvider services, CancellationToken ct, string slug = DemoTenant.Slug, Action<string>? log = null)
    {
        var clock = Stopwatch.StartNew();
        log ??= message => Console.WriteLine($"[seed {clock.Elapsed:mm\\:ss}] {message}");
        await using var scope = services.CreateTenantScope(slug);
        var sp = scope.ServiceProvider;
        var legal = sp.GetRequiredService<LegalDemoData>();
        var time = sp.GetRequiredService<TimeExpenseDemoData>();
        var billing = sp.GetRequiredService<BillingDemoData>();

        // Two billing offices, each with its Draft and Invoice series; then an Invoice series wherever Drafts are numbered.
        var sp1 = await legal.EnsureOfficeAsync("SP-DEMO", "São Paulo (demonstração)", ct);
        var rj = await legal.EnsureOfficeAsync("RJ-DEMO", "Rio de Janeiro (demonstração)", ct);
        foreach (var (office, prefix) in new[] { (sp1, (string?)null), (rj, "RJ") })
        {
            await billing.EnsureSeriesAsync(office, SeriesDocument.Draft, prefix, ct);
            await billing.EnsureSeriesAsync(office, SeriesDocument.Invoice, prefix, ct);
        }

        var given = await billing.EnsureInvoiceSeriesWhereDraftsAsync(ct);
        if (given.Count > 0)
        {
            log($"Invoice series (standard, from 1) added for {given.Count} office(s) that numbered only Drafts.");
        }

        // The Matter with two Payors in two offices, its rates from the demo table, and last month's time by Bruno.
        var carla = await time.FindProfessionalAsync("carla.partner", ct);
        var bruno = await time.FindProfessionalAsync("bruno.lawyer", ct);
        if (carla is not { } partner || bruno is not { } lawyer)
        {
            log("Demo issue Pre-bill skipped: the demo Professionals are missing (run the whole `make seed`).");
            return null;
        }

        var client = await legal.EnsureClientAsync(ClientName, "990000040001", partner, OpenedOn, ct);
        var holding = await legal.EnsureCompanyAsync(SecondPayorName, "990000050001", ct);
        var matter = await legal.EnsureMatterAsync(client, MatterTitle, OpenedOn, partner, sp1, ct);
        var table = await billing.EnsureRateTableAsync(DemoTenant.RateTableCode, "Tabela padrão (demonstração)", "BRL", RatesFrom,
            DemoTenant.Rates, DemoTenant.Rates[DemoTenant.Category.Lawyer], ct);
        await billing.EnsureClientRateDefaultAsync(client, table, ct);
        await billing.EnsureMatterRateTermsAsync(matter, table, RatesFrom, ct);
        var arrangement = await billing.EnsurePayorOfficesAsync(matter,
            [(await legal.ClientPersonAsync(client, ct), 50m, null), (holding, 50m, rj)], ct);
        var research = await time.EnsureActivityTypeAsync("Pesquisa jurídica", ct);
        var drafting = await time.EnsureActivityTypeAsync("Elaboração de peça", ct);
        var month = LastMonth();
        await time.EnsureTimeEntriesAsync(lawyer, matter, "bruno.lawyer",
            [new(research, month.Days[0], 120, "Pesquisa sobre acordo de acionistas"), new(drafting, month.Days[1], 180, "Minuta do parecer societário")], ct);

        // Its Pre-bill: generated by a batch (the worker emits it), concluded by Carla, forwarded for Drafts by Diego.
        var prebill = await billing.LatestPrebillAsync(arrangement, ct);
        var wait = Stopwatch.StartNew();
        if (prebill is null)
        {
            var batch = await billing.StartBatchAsync([arrangement], month.End, "diego.billing", ct);
            log($"Demo issue Pre-bill: batch started for fees up to {month.End:dd/MM/yyyy}; waiting for the worker.");
            while (prebill is null && wait.Elapsed < WorkerWait)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
                var (state, units) = await billing.BatchAsync(batch, ct);
                if (state is PrebillBatchState.Finished or PrebillBatchState.Canceled)
                {
                    prebill = await billing.LatestPrebillAsync(arrangement, ct);
                    if (prebill is null)
                    {
                        log($"Demo issue Pre-bill: the batch made none ({string.Join(", ", units.Select(u => $"{u.Outcome} {u.Error}"))}).");
                        return null;
                    }
                }
            }
        }

        while (prebill is { State: PrebillState.InReview } && wait.Elapsed < WorkerWait)
        {
            var refused = await billing.ConcludeSectionsAsync(prebill.Id, "carla.partner", ct);
            if (refused.Any(code => code != "recalculating"))
            {
                log($"Demo issue Pre-bill {prebill.Number}: sections not concluded ({string.Join(", ", refused.Distinct())}).");
                return null;
            }

            if (refused.Count > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), ct); // the worker is still spreading its amounts
            }

            prebill = await billing.LatestPrebillAsync(arrangement, ct);
        }

        if (prebill is { State: PrebillState.Reviewed or PrebillState.ReviewedWithRestrictions })
        {
            string? code;
            while ((code = await billing.ForwardAsync(prebill.Id, SeriesDocument.Draft, "diego.billing", ct)) == "recalculating" && wait.Elapsed < WorkerWait)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }

            if (code is not null)
            {
                log($"Demo issue Pre-bill {prebill.Number}: not forwarded ({code}).");
                return null;
            }

            prebill = await billing.LatestPrebillAsync(arrangement, ct);
        }

        if (prebill is null || prebill.State is PrebillState.InReview or PrebillState.Reviewed or PrebillState.ReviewedWithRestrictions)
        {
            log("Demo issue Pre-bill: the worker did not finish in time (is it running? `make logs s=worker`); run `make seed` again to finish it.");
            return null;
        }

        log($"Demo issue Pre-bill {prebill.Number} ({prebill.State}): two Payors billed from SP-DEMO and RJ-DEMO, "
            + $"http://localhost:5173/prebills/{prebill.Id}");
        return prebill;
    }

    /// <summary>Two weekdays from the 10th of last month and that month's last day (Brasília).</summary>
    private static (DateOnly[] Days, DateOnly End) LastMonth()
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, LegalDesk.Platform.Calendar.Contracts.BusinessCalendar.DefaultTimeZone).DateTime);
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        var days = Enumerable.Range(9, 10).Select(first.AddDays).Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).Take(2).ToArray();
        return (days, first.AddMonths(1).AddDays(-1));
    }
}
