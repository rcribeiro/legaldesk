using System.Diagnostics;
using System.Globalization;
using LegalDesk.Modules.Billing.Demo;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Demo;
using LegalDesk.Modules.TimeExpense.Demo;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy;

namespace LegalDesk.Host.Api;

/// <summary>
/// <c>make seed-volume [PROFILE=small|medium|large] [RESET=1]</c> (docs/specs/prebill-review.md §8 step 12): large SYNTHETIC
/// Pre-bills in the demo Tenant to eyeball the Pre-bill review at volume (never real data, ADR-0015). Opt-in, so <c>make seed</c>
/// stays fast; run it after <c>make seed</c>, with the worker up (<c>make up</c>).
/// <list type="bullet">
/// <item><b>Volume</b>: one arrangement over many Matters and Payors, a few Matters with tens of thousands of entries.</item>
/// <item><b>Deep</b>: one Matter alone with many entries.</item>
/// <item>Smaller realistic ones: a USD arrangement with a USD Rate Table (entries recorded and valued one by one, as in the app), a
/// per-invoice cap, a Valor mínimo above the month's time, and deferred entries (picked up and left out).</item>
/// </list>
/// Reference records (Clients, Matters, Payors, arrangements, Professionals, one template entry per Professional) go through the
/// services the screens use. The bulk entries and their valuations are written set-based (<c>INSERT … SELECT</c> over
/// <c>generate_series</c>, ≤ 50,000 rows a statement), copying the columns of one template entry per Professional; their valuations are
/// the engine's own results, computed once per distinct input and joined in (<see cref="BillingDemoData.ValueVolumeAsync"/>), so a later
/// revaluation changes nothing. The Pre-bills are then made by a real Pre-bill Batch, which the
/// worker emits through the Item Stage (set-based emission). Re-runnable: what exists is kept, missing entries are topped up, and an
/// arrangement that already has an open Pre-bill is skipped unless <c>RESET=1</c>, which cancels those Pre-bills first (their entries
/// are released and billed again). Section Reviewers come from each Matter's Responsible Partner and Other Reviewers who may review
/// Pre-bills (owner decision 2026-12-04): Carla, Marina and Lucas find sections under <i>Minhas revisões</i>; Bruno (Advogado) is in
/// routes but skipped, as a lawyer without that Permission is; one in ten sections, and the Valor mínimo Pre-bill, have nobody on their route
/// and go to the Default Pre-bill Reviewer, Carla (ADR-0060), so no section is <i>Sem revisor</i>.
/// </summary>
internal static class DemoVolume
{
    /// <summary>How big: Matters and Payors of the volume Pre-bill, its entries and its deep Matters, the deep Pre-bill, synthetic Professionals.</summary>
    internal sealed record Profile(string Name, int Matters, int Payors, int Entries, int[] DeepMatters, int DeepPrebill, int Professionals)
    {
        public int Total => Entries + DeepPrebill + VarietyEntries;
    }

    private const int VarietyEntries = 1_000;

    internal static readonly IReadOnlyDictionary<string, Profile> Profiles = new Dictionary<string, Profile>(StringComparer.OrdinalIgnoreCase)
    {
        ["small"] = new("small", 30, 10, 8_000, [2_000], 1_000, 12),
        ["medium"] = new("medium", 200, 50, 90_000, [20_000, 10_000], 10_000, 40),
        ["large"] = new("large", 500, 300, 950_000, [50_000, 30_000, 20_000], 50_000, 60),
    };

    /// <summary>The USD Rate Table's hourly rates per Category code.</summary>
    private static readonly IReadOnlyDictionary<string, decimal> UsdRates = new Dictionary<string, decimal>
    {
        [DemoTenant.Category.Partner] = 420m,
        [DemoTenant.Category.Lawyer] = 260m,
        [DemoTenant.Category.Paralegal] = 120m,
        [DemoTenant.Category.Trainee] = 75m,
    };

    private const string TemplateNarrative = "Lançamento modelo (seed-volume)";
    private static readonly DateOnly OpenedOn = new(2026, 1, 5);
    private static readonly DateOnly CoverageFrom = new(2026, 1, 1);

    private static readonly string[] Narratives =
    [
        "Análise de contrato e preparação de minuta de aditivo",
        "Reunião com o cliente para alinhamento de estratégia processual",
        "Pesquisa de jurisprudência no STJ sobre o tema",
        "Elaboração de petição intermediária",
        "Revisão de documentos enviados pelo cliente",
        "Conferência de cálculos de liquidação",
        "Audiência de instrução e julgamento",
        "Elaboração de parecer sobre risco tributário",
        "Acompanhamento processual e análise de publicações",
        "Ligação com a parte contrária para proposta de acordo",
        "Preparação de memoriais",
        "Due diligence: análise de certidões e contratos",
        "Elaboração de recurso de apelação",
        "Revisão de cláusulas de confidencialidade",
        "Organização de documentos para auditoria",
        "Minuta de notificação extrajudicial",
    ];

    private static readonly string[] MatterKinds =
    [
        "Contrato de fornecimento", "Ação de cobrança", "Reclamação trabalhista", "Consultoria tributária", "Execução fiscal",
        "Revisão contratual", "Ação indenizatória", "Assessoria societária", "Licenciamento ambiental", "Recuperação de crédito",
    ];

    public static async Task SeedAsync(IServiceProvider services, string profileName, bool reset, CancellationToken ct, string slug = DemoTenant.Slug)
    {
        if (!Profiles.TryGetValue(profileName, out var profile))
        {
            throw new ArgumentException($"Unknown profile '{profileName}': use {string.Join(", ", Profiles.Keys)}.");
        }

        var clock = Stopwatch.StartNew();
        void Log(string message) => Console.WriteLine($"[seed-volume {clock.Elapsed:mm\\:ss}] {message}");
        Log($"profile {profile.Name}: ≈ {profile.Total:N0} entries (volume Pre-bill {profile.Matters} Matters, {profile.Payors} Payors, {profile.Entries:N0} entries; deep Pre-bill {profile.DeepPrebill:N0}).");

        await using var scope = services.CreateTenantScope(slug);
        var sp = scope.ServiceProvider;
        var legal = sp.GetRequiredService<LegalDemoData>();
        var time = sp.GetRequiredService<TimeExpenseDemoData>();
        var billing = sp.GetRequiredService<BillingDemoData>();

        // The demo Users' Professionals come from `make seed`.
        var people = new Dictionary<string, Guid>();
        foreach (var login in new[] { "carla.partner", "marina.manager", "bruno.lawyer", "lucas.coordinator", "gabi.paralegal", "heitor.trainee" })
        {
            people[login] = await time.FindProfessionalAsync(login, ct)
                ?? throw new InvalidOperationException($"The demo Professional {login} is missing: run `make seed` first.");
        }

        var (carla, marina, bruno, lucas) = (people["carla.partner"], people["marina.manager"], people["bruno.lawyer"], people["lucas.coordinator"]);
        var office = await legal.EnsureOfficeAsync("SP-DEMO", "São Paulo (demonstração)", ct);
        var group = await legal.EnsurePracticeGroupAsync("CONT", "Contencioso (demonstração)", ct);
        var categories = new Dictionary<string, Guid>();
        foreach (var (code, name) in DemoTenant.Category.All)
        {
            categories[code] = await time.EnsureCategoryAsync(code, name, ct);
        }

        var rateTable = await billing.EnsureRateTableAsync(DemoTenant.RateTableCode, "Tabela padrão (demonstração)", "BRL", CoverageFrom, DemoTenant.Rates,
            DemoTenant.Rates[DemoTenant.Category.Lawyer], ct);

        // Synthetic Professionals without a User, Categories in a firm's usual mix: they record the bulk time. At volume a synthetic
        // Professional has more than 24 hours on a day (the bulk insert skips the timesheet rules); the demo Users' own days stay real.
        string[] mix = [DemoTenant.Category.Lawyer, DemoTenant.Category.Lawyer, DemoTenant.Category.Paralegal, DemoTenant.Category.Trainee, DemoTenant.Category.Partner];
        var professionals = new List<Guid>();
        for (var p = 1; p <= profile.Professionals; p++)
        {
            var person = await legal.EnsureIndividualAsync($"Profissional Volume {p:00} Exemplo", "997" + (100000 + p).ToString("000000", CultureInfo.InvariantCulture), null, ct);
            professionals.Add(await time.EnsureProfessionalAsync("", person, $"V{p:00}", categories[mix[p % mix.Length]], false, false, office, group,
                new DateOnly(2024, 2, 1), ct));
        }

        Log($"{professionals.Count} synthetic Professionals.");

        // The billed month: last month (Brasília), weekdays only. Fees up to its last day.
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, LegalDesk.Platform.Calendar.Contracts.BusinessCalendar.DefaultTimeZone).DateTime);
        var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        var feesTo = month.AddMonths(1).AddDays(-1);
        var days = Weekdays(month);
        var activities = new List<Guid>();
        foreach (var name in new[] { "Reunião", "Pesquisa jurídica", "Elaboração de peça", "Revisão de documentos", "Audiência", "Due diligence" })
        {
            activities.Add(await time.EnsureActivityTypeAsync(name, ct));
        }

        // The volume Pre-bill: one Client, many Matters under one arrangement with many Payors and a contractual discount.
        var volumeClient = await legal.EnsureClientAsync("Grupo Industrial Volume Exemplo S.A.", "990000100001", null, OpenedOn, ct);
        var volumeMatters = new List<Guid>();
        for (var m = 1; m <= profile.Matters; m++)
        {
            // Section Reviewers (spec §3.2: the Responsible Partner, then the Other Reviewers who may review): Carla 4 in 10 (Bruno, an
            // Advogado, is in the route but skipped), Marina 2, Lucas 3 (Marina next in 2 of them), nobody 1 (the firm default, Carla).
            (Guid? Partner, Guid? Reviewer) route = (m % 10) switch
            {
                1 or 2 or 3 or 4 => (carla, bruno),
                5 or 6 => (marina, null),
                7 or 8 => (marina, lucas),
                9 => (null, lucas),
                _ => (null, null),
            };
            var title = $"{MatterKinds[m % MatterKinds.Length]} – unidade {m:000}";
            volumeMatters.Add(await legal.EnsureMatterAsync(volumeClient, title, OpenedOn, route.Partner, office, ct, route.Reviewer));
        }

        var payors = new List<(Guid, decimal)>();
        var share = Math.Floor(10000m / profile.Payors) / 100m;
        for (var p = 1; p <= profile.Payors; p++)
        {
            var person = await legal.EnsureCompanyAsync($"Pagador Volume {p:000} Exemplo Ltda.", "9901" + (10000000 + p).ToString("00000000", CultureInfo.InvariantCulture), ct);
            payors.Add((person, p == 1 ? 100m - share * (profile.Payors - 1) : share));
        }

        var volume = await billing.EnsureVolumeArrangementAsync(volumeClient, "Contrato global – volume (demonstração)", volumeMatters, CoverageFrom, "BRL", payors,
            BillingMethod.Hourly, [new DiscountData("Desconto contratual", DiscountKind.Percentage, 10m)], null, null, null, ct);
        Log($"volume arrangement: {volumeMatters.Count} Matters, {payors.Count} Payors.");

        // The deep Pre-bill: one Matter, many entries.
        var deepClient = await legal.EnsureClientAsync("Mineradora Profunda Exemplo S.A.", "990000110001", carla, OpenedOn, ct);
        var deepMatter = await legal.EnsureMatterAsync(deepClient, "Ação civil pública – volume (demonstração)", OpenedOn, carla, office, ct, bruno);
        var deep = await billing.EnsureVolumeArrangementAsync(deepClient, "Ação civil pública – volume (demonstração)", [deepMatter], CoverageFrom, "BRL",
            [(await legal.ClientPersonAsync(deepClient, ct), 100m)], BillingMethod.Hourly, null, null, null, null, ct);

        // Smaller realistic ones, each its own arrangement and Pre-bill.
        var trading = await legal.EnsureClientAsync("Exemplo Trading International Inc.", "990000120001", carla, OpenedOn, ct);
        var tradingPerson = await legal.ClientPersonAsync(trading, ct);
        var partnerCompany = await legal.EnsureCompanyAsync("Exemplo Holding Participações S.A.", "990000130001", ct);
        var usdMatter = await legal.EnsureMatterAsync(trading, "Contrato de distribuição internacional (USD)", OpenedOn, carla, office, ct);
        var capMatter = await legal.EnsureMatterAsync(trading, "Assessoria regulatória – limite por fatura", OpenedOn, marina, office, ct);
        var minimumMatter = await legal.EnsureMatterAsync(trading, "Consultoria societária – valor mínimo", OpenedOn, null, office, ct, bruno);
        var deferredMatter = await legal.EnsureMatterAsync(trading, "Contencioso tributário – lançamentos adiados", OpenedOn, carla, office, ct, lucas);
        foreach (var matter in volumeMatters.Append(deepMatter).Concat([capMatter, minimumMatter, deferredMatter]))
        {
            await billing.EnsureMatterRateTermsAsync(matter, rateTable, CoverageFrom, ct);
        }

        // A USD arrangement priced by a USD Rate Table, two Payors 70/30. (Converting a BRL table into a USD arrangement is milestone 3b:
        // today emission raises missing-exchange-rate for it.)
        var usdTable = await billing.EnsureRateTableAsync("DEMO-USD", "Tabela em dólar (demonstração)", "USD", CoverageFrom, UsdRates, UsdRates[DemoTenant.Category.Lawyer], ct);
        await billing.EnsureMatterRateTermsAsync(usdMatter, usdTable, CoverageFrom, ct);
        var usd = await billing.EnsureVolumeArrangementAsync(trading, "Distribuição internacional – USD (demonstração)", [usdMatter], CoverageFrom, "USD",
            [(tradingPerson, 70m), (partnerCompany, 30m)], BillingMethod.Hourly, null, null, null, null, ct);
        var cap = await billing.EnsureVolumeArrangementAsync(trading, "Assessoria regulatória – limite por fatura (demonstração)", [capMatter], CoverageFrom, "BRL",
            [(tradingPerson, 100m)], BillingMethod.HourlyInvoiceCap, null, null, null, new CapTerms { Currency = "BRL", InvoiceAmount = 20_000m }, ct);
        var minimum = await billing.EnsureVolumeArrangementAsync(trading, "Consultoria societária – valor mínimo (demonstração)", [minimumMatter], CoverageFrom, "BRL",
            [(tradingPerson, 100m)], BillingMethod.MinimumValue, null,
            new FixedFeeTerms { Currency = "BRL", BaseValue = 80_000m, PeriodicityMonths = 1, ReferenceStart = month, Correction = FixedFeeCorrection.None },
            new MinimumTerms { Variant = MinimumVariant.Plain }, null, ct);
        var deferred = await billing.EnsureVolumeArrangementAsync(trading, "Contencioso tributário – adiados (demonstração)", [deferredMatter], CoverageFrom, "BRL",
            [(tradingPerson, 60m), (partnerCompany, 40m)], BillingMethod.Hourly, [new DiscountData("Desconto de fidelidade", DiscountKind.Percentage, 5m)], null, null, null, ct);
        Log("deep and variety arrangements (USD, per-invoice cap, Valor mínimo, deferred).");

        // One template entry per Professional through the service: the bulk entries copy its columns.
        var templates = await time.VolumeTemplatesAsync(volumeMatters[0], TemplateNarrative, ct);
        foreach (var professional in professionals.Where(p => !templates.ContainsKey(p)))
        {
            templates[professional] = await time.CreateTimeEntryAsync(professional, volumeMatters[0], new(activities[0], days[0], 60, TemplateNarrative), ct);
        }

        var templateIds = professionals.Select(p => templates[p]).ToList();

        // The entries, topped up to each Matter's target (a re-run adds only what is missing).
        var targets = new List<(Guid Matter, int Count)>();
        var spread = profile.Entries - profile.DeepMatters.Sum();
        var rest = volumeMatters.Count - profile.DeepMatters.Length;
        for (var i = 0; i < volumeMatters.Count; i++)
        {
            targets.Add((volumeMatters[i], i < profile.DeepMatters.Length ? profile.DeepMatters[i] : spread / rest + (i - profile.DeepMatters.Length < spread % rest ? 1 : 0)));
        }

        targets.Add((deepMatter, profile.DeepPrebill));
        targets.AddRange([(capMatter, 250), (minimumMatter, 40)]);
        var have = await time.VolumeEntryCountsAsync(targets.Select(t => t.Matter).Append(deferredMatter).ToList(), ct);
        var missing = targets.Select(t => (t.Matter, Count: t.Count - have.GetValueOrDefault(t.Matter))) // the templates count on the first Matter
            .Where(t => t.Count > 0).ToList();
        var inserted = await time.InsertVolumeEntriesAsync(missing, templateIds, days, activities, Narratives, null, ct);
        if (!have.ContainsKey(deferredMatter))
        {
            // Billed this month; deferred two months ago until the 10th of this month (picked up); deferred to next month (left out).
            inserted += await time.InsertVolumeEntriesAsync([(deferredMatter, 400)], templateIds, days, activities, Narratives, null, ct);
            inserted += await time.InsertVolumeEntriesAsync([(deferredMatter, 120)], templateIds, Weekdays(month.AddMonths(-1)), activities, Narratives, month.AddDays(9), ct);
            inserted += await time.InsertVolumeEntriesAsync([(deferredMatter, 40)], templateIds, days, activities, Narratives, month.AddMonths(1).AddDays(14), ct);
        }

        // The USD Matter's entries: 25 per demo Professional, through the service and valued by the engine (USD rates).
        foreach (var (login, professional) in people)
        {
            var entries = Enumerable.Range(0, 25).Select(i => new DemoTimeEntry(activities[i % activities.Count], days[(i * 3) % days.Count], 30 * (1 + i % 6),
                Narratives[(i + login.Length) % Narratives.Length])).ToList();
            await time.EnsureTimeEntriesAsync(professional, usdMatter, login, entries, ct);
        }

        await sp.GetRequiredService<IOutboxDrain>().DrainAsync("valuation", ct);
        await time.AnalyzeAsync(ct);
        var valued = await billing.ValueVolumeAsync(TimeExpenseDemoData.VolumeAuthor, ct);
        Log($"{inserted:N0} entries inserted set-based; {valued:N0} valued here, the rest by the worker (both by the engine).");

        // The Pre-bills: a real batch, emitted by the worker. An arrangement with an open Pre-bill is kept unless RESET=1.
        var arrangements = new[] { volume, deep, usd, cap, minimum, deferred };
        var open = await billing.OpenPrebillsAsync(arrangements, ct);
        if (reset)
        {
            foreach (var prebill in open)
            {
                Log($"RESET: canceling Pre-bill {prebill.Number} ({prebill.Lines:N0} lines).");
                await billing.CancelPrebillAsync(prebill, ct);
            }

            open = [];
        }

        var toBill = arrangements.Where(a => open.All(p => p.ArrangementId != a)).ToList();
        if (toBill.Count == 0)
        {
            Log("every arrangement already has an open Pre-bill (RESET=1 makes them again).");
        }
        else
        {
            var batch = await billing.StartBatchAsync(toBill, feesTo, "diego.billing", ct);
            Log($"Pre-bill Batch started for {toBill.Count} arrangements, fees up to {feesTo:dd/MM/yyyy}; waiting for the worker.");
            var emission = Stopwatch.StartNew();
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
                var (state, units) = await billing.BatchAsync(batch, ct);
                if (state is PrebillBatchState.Finished or PrebillBatchState.Canceled)
                {
                    Log($"batch {state} in {emission.Elapsed.TotalSeconds:N0} s: "
                        + string.Join(", ", units.GroupBy(u => u.Outcome).Select(g => $"{g.Count()} {g.Key}")));
                    foreach (var unit in units.Where(u => u.Outcome is PrebillUnitOutcome.Failed or PrebillUnitOutcome.BillingIssues))
                    {
                        Log($"  {unit.Outcome}: {unit.Error} {unit.Note}");
                    }

                    break;
                }

                if (state == PrebillBatchState.Expanding && emission.Elapsed > TimeSpan.FromMinutes(1))
                {
                    throw new InvalidOperationException("The batch is still expanding after a minute: is the worker running? (`make up`, `make logs s=worker`)");
                }

                if (emission.Elapsed > TimeSpan.FromMinutes(45))
                {
                    throw new TimeoutException("The batch did not finish in 45 minutes; follow it at http://localhost:5173/prebill-batches.");
                }
            }
        }

        foreach (var prebill in await billing.OpenPrebillsAsync(arrangements, ct))
        {
            Log($"Pre-bill {prebill.Number}: {prebill.Lines:N0} lines, {prebill.Matters} Matters, {prebill.Total.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))} {prebill.Currency} "
                + $"http://localhost:5173/prebills/{prebill.Id}");
        }

        Log("done.");
    }

    /// <summary>The weekdays of the month that starts on <paramref name="month"/>.</summary>
    private static List<DateOnly> Weekdays(DateOnly month) =>
        Enumerable.Range(0, DateTime.DaysInMonth(month.Year, month.Month)).Select(month.AddDays)
            .Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();
}
