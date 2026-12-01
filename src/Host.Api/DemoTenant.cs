using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Demo;
using LegalDesk.Modules.Legal.Demo;
using LegalDesk.Modules.TimeExpense.Demo;
using LegalDesk.Platform.Identity.Contracts;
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

        await SeedRecordsAsync(sp.GetRequiredService<LegalDemoData>(), sp.GetRequiredService<TimeExpenseDemoData>(), sp.GetRequiredService<BillingDemoData>(), ct);
    }

    private static async Task SeedRecordsAsync(LegalDemoData legal, TimeExpenseDemoData time, BillingDemoData billing, CancellationToken ct)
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

        // Two Clients with two Matters each; Carla is the Responsible Partner of three.
        var horizonte = await legal.EnsureClientAsync("Construtora Horizonte Exemplo Ltda.", "990000010001", carla, OpenedOn, ct);
        var aurora = await legal.EnsureClientAsync("Distribuidora Aurora Exemplo Ltda.", "990000020001", carla, OpenedOn, ct);
        var insurer = await legal.EnsureCompanyAsync("Seguradora Atlântico Exemplo S.A.", "990000030001", ct);
        var contract = await legal.EnsureMatterAsync(horizonte, "Revisão de contrato de empreitada", OpenedOn, carla, office, ct);
        var collection = await legal.EnsureMatterAsync(horizonte, "Ação de cobrança contra fornecedor", OpenedOn, carla, office, ct);
        var advisory = await legal.EnsureMatterAsync(aurora, "Consultoria trabalhista contínua", OpenedOn, carla, office, ct);
        var claim = await legal.EnsureMatterAsync(aurora, "Reclamação trabalhista – filial Campinas", OpenedOn, null, office, ct);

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
        var meeting = await time.EnsureActivityTypeAsync("Reunião", ct);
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
