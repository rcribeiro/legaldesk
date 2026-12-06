using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Demo;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Legal.Demo;
using LegalDesk.Modules.TimeExpense.Demo;
using LegalDesk.Platform.Calendar.Demo;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Demo;
using LegalDesk.Platform.Tenancy;

namespace LegalDesk.Host.Api;

/// <summary>
/// The demo Tenant (<c>make seed</c>): its Users with their built-in Profiles (ADR-0036) and a small, realistic set of records to
/// test each role with. SYNTHETIC data only, never real customer data (ADR-0015). Re-runnable: each step finds what an earlier
/// run made, so running the seed again adds nothing.
/// <para>
/// A new demo User is one line in <see cref="Users"/> plus its entry in <c>infra/keycloak/realm-dev.json</c> (same login, the
/// <c>DEMO_USER_PASSWORD</c> placeholder); <c>make realm-sync</c> then adds it to an existing local realm and <c>make seed</c> gives it
/// its Profile and, with <see cref="DemoProfessional"/>, its Professional.
/// </para>
/// </summary>
internal static class DemoTenant
{
    public const string Slug = "demo";
    public const string Name = "Escritório Demonstração (dados sintéticos)";

    /// <summary>The demo Users of infra/keycloak/realm-dev.json, one per built-in Profile. Names are made up ("Exemplo").</summary>
    public static IReadOnlyList<DemoUser> Users { get; } =
    [
        new("ana.admin", "Ana Exemplo", BuiltInProfiles.Administrator),
        new("bruno.lawyer", "Bruno Exemplo", BuiltInProfiles.Lawyer, new("BRU", Category.Lawyer)),
        new("carla.partner", "Carla Exemplo", BuiltInProfiles.Partner, new("CAR", Category.Partner, Partner: true, Reviewer: true)),
        new("diego.billing", "Diego Exemplo", BuiltInProfiles.BillingClerk),
        new("elisa.billingadmin", "Elisa Exemplo", BuiltInProfiles.BillingAdmin),
        new("fabio.finance", "Fábio Exemplo", BuiltInProfiles.FinanceAdmin),
        new("gabi.paralegal", "Gabriela Exemplo", BuiltInProfiles.Paralegal, new("GAB", Category.Paralegal)),
        new("heitor.trainee", "Heitor Exemplo", BuiltInProfiles.Trainee, new("HEI", Category.Trainee)),
        new("iris.secretary", "Íris Exemplo", BuiltInProfiles.Secretary),
        new("joao.readonly", "João Exemplo", BuiltInProfiles.ReadOnly),
        new("lucas.coordinator", "Lucas Exemplo", BuiltInProfiles.Coordinator, new("LUC", Category.Lawyer)),
        new("marina.manager", "Marina Exemplo", BuiltInProfiles.PracticeGroupLeader, new("MAR", Category.Partner, Partner: true)),
    ];

    /// <summary>Clients and Matters open from this day, so coverage and history read the same on every run.</summary>
    private static readonly DateOnly OpenedOn = new(2026, 9, 1);

    /// <summary>The custom Profile with the Faturista's Permissions but no amounts (<c>billing.view-amounts</c>), given to nobody.</summary>
    public const string BillingClerkWithoutAmounts = "Faturista sem valores";

    /// <summary>The demo Rate Table's code, its first month and its hourly rate per Category, in BRL.</summary>
    public const string RateTableCode = "DEMO-BRL";

    private static readonly DateOnly RatesFrom = new(2026, 1, 1);

    /// <summary>The capped Matter's overall cap: below a month of its seeded time, so the cap line shows on that month's Pre-bill.</summary>
    public const decimal OverallCap = 5000m;

    /// <summary>The first month of the demo minimum (Valor mínimo).</summary>
    private static readonly DateOnly MinimumFrom = new(2026, 11, 1);

    /// <summary>The demo hourly rate per Category code (BRL).</summary>
    public static readonly IReadOnlyDictionary<string, decimal> Rates = new Dictionary<string, decimal>
    {
        [Category.Partner] = 950m,
        [Category.Lawyer] = 600m,
        [Category.Paralegal] = 300m,
        [Category.Trainee] = 180m,
    };

    /// <summary>The years whose national holidays the seed imports.</summary>
    public static readonly int[] HolidayYears = [2026, 2027];

    /// <summary>When the demo Professionals started, and so when their Work Group memberships begin.</summary>
    private static readonly DateOnly ProfessionalsStart = new(2024, 2, 1);

    /// <param name="slug">The demo Tenant's; tests seed a Tenant of their own.</param>
    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct, string slug = Slug)
    {
        await using var scope = services.CreateTenantScope(slug);
        var sp = scope.ServiceProvider;
        var assignments = sp.GetRequiredService<IProfileAssignments>();
        foreach (var user in Users)
        {
            await assignments.AssignBuiltInAsync(user.Login, user.Profile, "seed", ct);
        }

        // A Faturista who sees no amounts, to try the hidden-amount screens: Tenant Admins give it to a User when they need it.
        await sp.GetRequiredService<IdentityDemoData>().EnsureCopyAsync(BillingClerkWithoutAmounts,
            "Demonstração: as permissões do Faturista, sem ver valores de faturamento.", BuiltInProfiles.BillingClerk, [Permissions.BillingViewAmounts], ct);

        // National holidays by law, as Feriados do escritório › Importar feriados would add them.
        await sp.GetRequiredService<CalendarDemoData>().EnsureNationalHolidaysAsync(HolidayYears, ct);

        await SeedRecordsAsync(sp.GetRequiredService<LegalDemoData>(), sp.GetRequiredService<TimeExpenseDemoData>(), sp.GetRequiredService<BillingDemoData>(),
            sp.GetService<ILoggerFactory>()?.CreateLogger(typeof(DemoTenant).FullName!), ct);
    }

    private static async Task SeedRecordsAsync(LegalDemoData legal, TimeExpenseDemoData time, BillingDemoData billing, ILogger? log, CancellationToken ct)
    {
        var office = await legal.EnsureOfficeAsync("SP-DEMO", "São Paulo (demonstração)", ct);
        var group = await legal.EnsurePracticeGroupAsync("CONT", "Contencioso (demonstração)", ct);
        var categories = new Dictionary<string, Guid>();
        foreach (var (code, name) in Category.All)
        {
            categories[code] = await time.EnsureCategoryAsync(code, name, ct);
        }

        // Professionals: a Person with a synthetic CPF per login, then the Professional who signs in with it.
        var professionals = new Dictionary<string, Guid>();
        foreach (var user in Users.Where(u => u.Professional is not null))
        {
            var p = user.Professional!;
            if (await time.FindProfessionalAsync(user.Login, ct) is { } found)
            {
                professionals[user.Login] = found; // an earlier run, or a test that linked the login: kept as it is
                continue;
            }

            var person = await legal.EnsureIndividualAsync(user.Name, CpfBase(user.Login), $"{user.Login}@demo.example", ct);
            professionals[user.Login] = await time.EnsureProfessionalAsync(
                user.Login, person, p.Initials, categories[p.Category], p.Partner, p.Reviewer, office, group, ProfessionalsStart, ct);
        }

        var carla = professionals["carla.partner"];

        // Carla is the Default Pre-bill Reviewer (ADR-0060): required before a batch, and the reviewer of sections nobody else may review.
        foreach (var problem in await billing.EnsureDefaultPrebillReviewerAsync(carla, ct))
        {
            log?.LogWarning("Demo seed: the default prebill reviewer was not set ({Problem}).", problem);
        }

        // Two Clients with two Matters each; Carla is the Responsible Partner of three.
        var horizonte = await legal.EnsureClientAsync("Construtora Horizonte Exemplo Ltda.", "990000010001", carla, OpenedOn, ct);
        var aurora = await legal.EnsureClientAsync("Distribuidora Aurora Exemplo Ltda.", "990000020001", carla, OpenedOn, ct);
        var insurer = await legal.EnsureCompanyAsync("Seguradora Atlântico Exemplo S.A.", "990000030001", ct);
        var contract = await legal.EnsureMatterAsync(horizonte, "Revisão de contrato de empreitada", OpenedOn, carla, office, ct);
        var collection = await legal.EnsureMatterAsync(horizonte, "Ação de cobrança contra fornecedor", OpenedOn, carla, office, ct);
        var advisory = await legal.EnsureMatterAsync(aurora, "Consultoria trabalhista contínua", OpenedOn, carla, office, ct);
        var claim = await legal.EnsureMatterAsync(aurora, "Reclamação trabalhista – filial Campinas", OpenedOn, null, office, ct);

        // A Rate Table in BRL from 01/2026 with a rate for every Category of the Tenant (the Advogado's for one the seed doesn't know): the Clients' default and every hourly Matter's terms, so hourly
        // pre-bills value their time (ADR-0039).
        var rateTable = await billing.EnsureRateTableAsync(RateTableCode, "Tabela padrão (demonstração)", "BRL", RatesFrom,
            Rates, Rates[Category.Lawyer], ct);
        await billing.EnsureClientRateDefaultAsync(horizonte, rateTable, ct);
        await billing.EnsureClientRateDefaultAsync(aurora, rateTable, ct);

        // One Matter billed with a minimum per month and one with an overall cap, so the method terms show (billing-methods-m3.md §3.3-3.4).
        var minimumMatter = await legal.EnsureMatterAsync(horizonte, "Consultoria tributária – valor mínimo", OpenedOn, carla, office, ct);
        var cappedMatter = await legal.EnsureMatterAsync(aurora, "Auditoria trabalhista – limite geral", OpenedOn, carla, office, ct);
        await billing.EnsureMethodAsync(minimumMatter, BillingMethod.MinimumValue,
            new FixedFeeTerms { Currency = "BRL", BaseValue = 3000m, PeriodicityMonths = 1, ReferenceStart = MinimumFrom, Correction = FixedFeeCorrection.None },
            new MinimumTerms { Variant = MinimumVariant.Plain }, null, ct);
        await billing.EnsureMethodAsync(cappedMatter, BillingMethod.HourlyOverallCap, null, null, new CapTerms { Currency = "BRL", OverallAmount = OverallCap }, ct);
        await billing.EnsureOverallCapAsync(cappedMatter, 40000m, OverallCap, ct); // an earlier seed's cap, too high to reach in one month
        foreach (var matter in new[] { contract, collection, advisory, claim, minimumMatter, cappedMatter })
        {
            await billing.EnsureMatterRateTermsAsync(matter, rateTable, RatesFrom, ct);
        }

        // Billing Arrangements (ADR-0045): two Payors on one Matter's own arrangement; one Matter whose expenses another
        // arrangement bills; two Matters whose fees one arrangement bills.
        await billing.EnsurePayorsAsync(contract, [(await legal.ClientPersonAsync(horizonte, ct), 60m), (insurer, 40m)], ct);
        await billing.EnsureSharedArrangementAsync(horizonte, "Despesas – Construtora Horizonte", [collection], [ItemKind.Expenses], OpenedOn, ct);
        await billing.EnsureSharedArrangementAsync(aurora, "Consultoria mensal – Distribuidora Aurora", [advisory, claim], [ItemKind.Fees], OpenedOn, ct);

        // Carla leads Bruno, Gabriela and Heitor's time (ADR-0043).
        await time.EnsureWorkGroupAsync("Equipe da Carla (demonstração)", [carla],
            [professionals["bruno.lawyer"], professionals["gabi.paralegal"], professionals["heitor.trainee"]], ProfessionalsStart, ct);

        // Lucas (Coordenador) leads Gabriela and Heitor too: he approves and corrects their time; Carla's group still sees it.
        await time.EnsureWorkGroupAsync("Equipe do Lucas (demonstração)", [professionals["lucas.coordinator"]],
            [professionals["gabi.paralegal"], professionals["heitor.trainee"]], ProfessionalsStart, ct);

        // Time Entries on the last business days; Íris (Secretariado) records Carla's on the contract review.
        var meeting = await time.EnsureActivityTypeAsync("Reunião", ct, "Reunião com o cliente para tratar de");
        var research = await time.EnsureActivityTypeAsync("Pesquisa jurídica", ct);
        var drafting = await time.EnsureActivityTypeAsync("Elaboração de peça", ct);
        var review = await time.EnsureActivityTypeAsync("Revisão de documentos", ct);
        var days = LastBusinessDays(4);
        await time.EnsureTimeEntriesAsync(carla, contract, "iris.secretary",
            [new(meeting, days[0], 60, "Reunião com o cliente sobre o aditivo do contrato"), new(review, days[2], 90, "Revisão das cláusulas de reajuste")], ct);
        await time.EnsureTimeEntriesAsync(carla, advisory, "carla.partner", [new(meeting, days[1], 45, "Reunião mensal de acompanhamento")], ct);
        await time.EnsureTimeEntriesAsync(professionals["bruno.lawyer"], contract, "bruno.lawyer",
            [new(research, days[0], 120, "Pesquisa de jurisprudência sobre multa contratual"), new(drafting, days[1], 150, "Minuta de aditivo contratual")], ct);
        await time.EnsureTimeEntriesAsync(professionals["bruno.lawyer"], collection, "bruno.lawyer",
            [new(drafting, days[3], 180, "Petição inicial da ação de cobrança")], ct);
        await time.EnsureTimeEntriesAsync(professionals["gabi.paralegal"], collection, "gabi.paralegal",
            [new(review, days[2], 60, "Organização dos documentos de cobrança"), new(review, days[3], 30, "Conferência de notas fiscais")], ct);
        await time.EnsureTimeEntriesAsync(professionals["heitor.trainee"], advisory, "heitor.trainee",
            [new(research, days[1], 90, "Pesquisa sobre banco de horas"), new(research, days[2], 60, "Levantamento de convenções coletivas")], ct);
        await time.EnsureTimeEntriesAsync(professionals["heitor.trainee"], claim, "heitor.trainee",
            [new(drafting, days[3], 120, "Rascunho da contestação")], ct);
        await time.EnsureTimeEntriesAsync(professionals["bruno.lawyer"], minimumMatter, "bruno.lawyer",
            [new(research, days[2], 60, "Análise de enquadramento tributário")], ct);
        await time.EnsureTimeEntriesAsync(carla, cappedMatter, "carla.partner",
            [new(review, days[1], 120, "Revisão dos contratos de trabalho da auditoria")], ct);

        // Last month's audit work on the capped Matter, worth more than the cap: a batch for that month shows the cap line. Made once
        // (when Bruno has no time on the Matter), so later runs, in later months, add nothing.
        var lastMonth = PreviousMonthWeekdays(2);
        await time.EnsureTimeEntriesAsync(professionals["bruno.lawyer"], cappedMatter, "bruno.lawyer",
            [new(review, lastMonth[0], 480, "Levantamento dos contratos de trabalho para a auditoria"), new(drafting, lastMonth[1], 360, "Relatório preliminar da auditoria")], ct);

        // Gabriela's document work billed as Bruno (ADR-0053 §7), so the billed-as marker shows on the review screens; Carla reviews.
        // An open entry (not on a Pre-bill) is chosen, recorded if Gabriela has none open there, so the marker always shows.
        if (!await time.EnsureBilledAsAsync(professionals["gabi.paralegal"], collection, "Organização dos documentos de cobrança", professionals["bruno.lawyer"],
            "carla.partner", new(review, days[0], 30, "Conferência de documentos da cobrança"), ct))
        {
            log?.LogWarning("Demo seed: no open entry of Gabriela on the collection Matter could be billed as Bruno; the billed-as marker won't show.");
        }

        // Vacations (docs/specs/timesheet-productivity.md §3.9): a Complementary Time Client with a Vacation Matter and an Activity Type,
        // set only where the Tenant has none yet.
        var (complementary, vacationMatter, vacationActivity) = await time.VacationSettingsAsync(ct);
        if (complementary is null && vacationMatter is null)
        {
            complementary = await legal.EnsureClientAsync("Escritório Demonstração – tempo interno Ltda.", "990000090001", null, OpenedOn, ct);
            vacationMatter = await legal.EnsureMatterAsync(complementary.Value, "Férias", OpenedOn, null, office, ct);
            await billing.EnsureMethodAsync(vacationMatter.Value, BillingMethod.NoCharge, null, null, null, ct);
        }
        else
        {
            (complementary, vacationMatter) = (null, null); // one of them is the Tenant's choice: both stay as they are
        }

        await time.EnsureVacationSettingsAsync(complementary, vacationMatter, vacationActivity ?? await time.EnsureActivityTypeAsync("Férias", ct), ct);
    }

    /// <summary>The first <paramref name="count"/> weekdays from the 10th of last month (Brasília), in order.</summary>
    private static DateOnly[] PreviousMonthWeekdays(int count)
    {
        var today = LastBusinessDays(1)[0];
        var day = new DateOnly(today.Year, today.Month, 10).AddMonths(-1);
        var days = new List<DateOnly>();
        while (days.Count < count)
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                days.Add(day);
            }

            day = day.AddDays(1);
        }

        return [.. days];
    }

    /// <summary>The last <paramref name="count"/> weekdays up to today in Brasília, most recent first.</summary>
    private static DateOnly[] LastBusinessDays(int count)
    {
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, LegalDesk.Platform.Calendar.Contracts.BusinessCalendar.DefaultTimeZone).DateTime);
        var days = new List<DateOnly>();
        while (days.Count < count)
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                days.Add(day);
            }

            day = day.AddDays(-1);
        }

        return [.. days];
    }

    /// <summary>9 digits of a synthetic CPF, stable per login (the check digits are added by the Legal module).</summary>
    private static string CpfBase(string login)
    {
        var hash = 2166136261u;
        foreach (var c in login)
        {
            hash = (hash ^ c) * 16777619u;
        }

        return "998" + (hash % 1_000_000).ToString("000000", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The demo Categories (codes as LegalDesk 12 firms often use them).</summary>
    internal static class Category
    {
        public const string Partner = "SOC";
        public const string Lawyer = "ADV";
        public const string Paralegal = "PAR";
        public const string Trainee = "EST";

        public static IReadOnlyList<(string Code, string Name)> All { get; } =
            [(Partner, "Sócio"), (Lawyer, "Advogado"), (Paralegal, "Paralegal"), (Trainee, "Estagiário")];
    }
}

/// <summary>A demo User: sign-in name, display name, built-in Profile key and, when they record time, their Professional.</summary>
internal sealed record DemoUser(string Login, string Name, string Profile, DemoProfessional? Professional = null);

/// <summary>A demo User's Professional: initials, Category code, partner and reviewer flags.</summary>
internal sealed record DemoProfessional(string Initials, string Category, bool Partner = false, bool Reviewer = false);
