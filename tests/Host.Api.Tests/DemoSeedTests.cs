using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>The demo Tenant's seed (<c>make seed</c>, SYNTHETIC data only): one User per built-in Profile and their records, re-runnable.</summary>
public sealed class DemoSeedTests(DatabaseFixture database)
{
    [Fact]
    public async Task The_seed_gives_every_demo_User_a_Profile_makes_their_records_and_adds_nothing_when_run_again()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("demo_seed", "Synthetic Firm demo_seed", ct);
        }

        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed");
        var first = await CountsAsync(factory, ct);
        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed");
        Assert.Equal(first, await CountsAsync(factory, ct));

        await using var check = factory.Services.CreateTenantScope("demo_seed");
        var identity = check.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var users = await identity.Users.AsNoTracking().Include(u => u.Profiles).ToListAsync(ct);
        var profiles = await identity.Profiles.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.BuiltInKey, ct);
        Assert.All(DemoTenant.Users, d => Assert.Contains(users.Single(u => u.Login == d.Login).Profiles, p => profiles[p.ProfileId] == d.Profile));

        var time = check.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        Assert.Equal(["bruno.lawyer", "carla.partner", "gabi.paralegal", "heitor.trainee", "lucas.coordinator", "marina.manager"],
            (await time.Professionals.AsNoTracking().Select(p => p.Login).ToListAsync(ct)).Order(StringComparer.Ordinal));
        var groups = await time.WorkGroups.AsNoTracking().Include(g => g.Memberships).ToListAsync(ct);
        Assert.Equal(4, groups.Single(g => g.Name.StartsWith("Equipe da Carla", StringComparison.Ordinal)).Members.Count);
        Assert.Equal(3, groups.Single(g => g.Name.StartsWith("Equipe do Lucas", StringComparison.Ordinal)).Members.Count);
        // From the Professionals' start, so Leaders see their team's earlier time.
        Assert.All(groups.SelectMany(g => g.Memberships), m => Assert.Equal(new DateOnly(2024, 2, 1), m.JoinedOn));
        Assert.Equal(15, first.TimeEntries);
        Assert.Equal(2, await time.TimeEntries.AsNoTracking().CountAsync(e => e.CreatedBy == "iris.secretary", ct));

        var billing = check.ServiceProvider.GetRequiredService<BillingDbContext>();
        var arrangements = await billing.Arrangements.AsNoTracking().ToListAsync(ct);
        Assert.Contains(arrangements, a => a.Payors.Count == 2 && a.Payors.Sum(p => p.Share) == 100m);
        Assert.Contains(arrangements, a => a.Name == "Despesas – Construtora Horizonte");
        Assert.Contains(arrangements, a => a.Name == "Consultoria mensal – Distribuidora Aurora");

        // Method terms to look at: a minimum per month and an overall cap.
        var feeTypes = await billing.FeeTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Method, ct);
        Assert.Contains(arrangements, a => a.FeeTypeId is { } t && feeTypes[t] == LegalDesk.Modules.Billing.Domain.BillingMethod.MinimumValue && a.FixedFee.BaseValue == 3000m);
        Assert.Contains(arrangements, a => a.FeeTypeId is { } t && feeTypes[t] == LegalDesk.Modules.Billing.Domain.BillingMethod.HourlyOverallCap && a.Caps.OverallAmount == DemoTenant.OverallCap);

        // A BRL Rate Table with a rate per Category, on the terms of every Matter of the two demo Clients.
        var table = await billing.RateTables.AsNoTracking().Include(t => t.Versions).ThenInclude(v => v.Rates).SingleAsync(t => t.Code == DemoTenant.RateTableCode, ct);
        Assert.Equal(("BRL", 4), (table.Currency, table.Versions.Single().Rates.Count)); // one per Category of the Tenant
        var legal = check.ServiceProvider.GetRequiredService<LegalDbContext>();
        var withTerms = await billing.MatterRateTerms.AsNoTracking().Where(t => t.RateTableId == table.Id).Select(t => t.MatterId).Distinct().CountAsync(ct);
        Assert.Equal(6, withTerms);

        // Last month's time on the capped Matter is worth more than its cap.
        var capped = await legal.Matters.AsNoTracking().Where(m => m.Title == "Auditoria trabalhista – limite geral").Select(m => m.Id).SingleAsync(ct);
        var lastMonth = await time.TimeEntries.AsNoTracking().Where(e => e.MatterId == capped && e.Narrative != "Revisão dos contratos de trabalho da auditoria")
            .Select(e => new { e.WorkedOn, e.WorkedMinutes }).ToListAsync(ct);
        Assert.Equal(840, lastMonth.Sum(e => e.WorkedMinutes));
        Assert.Single(lastMonth.Select(e => (e.WorkedOn.Year, e.WorkedOn.Month)).Distinct());
        Assert.True(840 / 60m * DemoTenant.Rates[DemoTenant.Category.Lawyer] > DemoTenant.OverallCap); // Bruno is an Advogado: his month passes the cap

        // An Activity Type with a Default Narrative.
        Assert.Equal("Reunião com o cliente para tratar de",
            await time.ActivityTypes.AsNoTracking().Where(a => a.Name == "Reunião").Select(a => a.DefaultNarrative).SingleAsync(ct));

        // One entry billed as another Professional.
        Assert.Equal(1, await time.TimeEntries.AsNoTracking().CountAsync(e => e.BilledAsProfessionalId != e.ProfessionalId, ct));

        // Vacations configured: the Complementary Time Client, its Vacation Matter and the Activity Type.
        var settings = await check.ServiceProvider.GetRequiredService<ITenantSettings>().GetAsync(ct);
        var vacationMatter = settings.Id("timeExpense.vacationMatterId");
        Assert.NotNull(settings.Id("timeExpense.vacationActivityTypeId"));
        Assert.Equal(settings.Id("timeExpense.complementaryTimeClientId"),
            await legal.Matters.AsNoTracking().Where(m => m.Id == vacationMatter).Select(m => (Guid?)m.ClientId).SingleAsync(ct));

        // National holidays of 2026 and 2027.
        var holidays = await check.ServiceProvider.GetRequiredService<CalendarDbContext>().FirmHolidays.AsNoTracking().Select(h => h.Date).ToListAsync(ct);
        Assert.Contains(new DateOnly(2026, 12, 25), holidays);
        Assert.Contains(new DateOnly(2027, 1, 1), holidays);
        Assert.Contains(new DateOnly(2027, 4, 21), holidays);

        // The Faturista without amounts, given to nobody.
        var noAmounts = await identity.Profiles.AsNoTracking().Include(p => p.Permissions).SingleAsync(p => p.Name == DemoTenant.BillingClerkWithoutAmounts, ct);
        Assert.DoesNotContain(Permissions.BillingViewAmounts, noAmounts.Granted());
        Assert.Contains(Permissions.PrebillsView, noAmounts.Granted());
        Assert.DoesNotContain(users, u => u.Profiles.Any(p => p.ProfileId == noAmounts.Id));
    }

    [Fact]
    public async Task A_rerun_rates_Categories_added_since_and_bills_an_open_entry_as_another_when_the_first_is_on_a_Pre_bill()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("demo_seed_more", "Synthetic Firm demo_seed_more", ct);
        }

        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed_more");
        Guid added;
        await using (var scope = factory.Services.CreateTenantScope("demo_seed_more"))
        {
            added = await scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Demo.TimeExpenseDemoData>().EnsureCategoryAsync("ADVS", "Advogado Sênior", ct);
            // The billed-as entry goes on a Pre-bill: the review no longer shows it.
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.BilledAsProfessionalId != e.ProfessionalId)
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.OnPreBill, true), ct);
        }

        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed_more");

        await using var check = factory.Services.CreateTenantScope("demo_seed_more");
        var billing = check.ServiceProvider.GetRequiredService<BillingDbContext>();
        var rates = (await billing.RateTables.AsNoTracking().Include(t => t.Versions).ThenInclude(v => v.Rates).SingleAsync(t => t.Code == DemoTenant.RateTableCode, ct))
            .Versions.Single().Rates;
        Assert.Equal(5, rates.Count);
        Assert.Equal(DemoTenant.Rates[DemoTenant.Category.Lawyer], rates.Single(r => r.CategoryId == added).Rate); // the Advogado's, for a Category the seed doesn't know
        var time = check.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        Assert.Equal(1, await time.TimeEntries.AsNoTracking().CountAsync(e => e.BilledAsProfessionalId != e.ProfessionalId && !e.OnPreBill, ct));
        Assert.Equal(2, await time.TimeEntries.AsNoTracking().CountAsync(e => e.BilledAsProfessionalId != e.ProfessionalId, ct));
    }

    [Fact]
    public async Task A_rerun_lowers_an_earlier_seeds_cap_only_while_no_Pre_bill_used_it()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("demo_seed_cap", "Synthetic Firm demo_seed_cap", ct);
        }

        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed_cap");

        // The cap an earlier seed set (R$ 40.000,00), nothing used yet: lowered.
        async Task<Guid> OldCapAsync(bool used)
        {
            await using var scope = factory.Services.CreateTenantScope("demo_seed_cap");
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var id = await db.Arrangements.Where(a => a.CapOverallAmount == DemoTenant.OverallCap || a.CapOverallAmount == 40000m).Select(a => a.Id).SingleAsync(ct);
            await db.Arrangements.Where(a => a.Id == id).ExecuteUpdateAsync(u => u.SetProperty(a => a.CapOverallAmount, 40000m), ct);
            if (used)
            {
                db.CapLedger.Add(LegalDesk.Modules.Billing.Domain.CapLedgerEntry.Create(id, null, LegalDesk.Modules.Billing.Domain.CapLedgerKind.Reserve, 1000m, "BRL", "t",
                    DateTimeOffset.UtcNow));
                await db.SaveChangesAsync(ct);
            }

            return id;
        }

        async Task<decimal?> CapAsync(Guid id)
        {
            await using var scope = factory.Services.CreateTenantScope("demo_seed_cap");
            return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking().Where(a => a.Id == id)
                .Select(a => a.CapOverallAmount).SingleAsync(ct);
        }

        var arrangement = await OldCapAsync(used: false);
        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed_cap");
        Assert.Equal(DemoTenant.OverallCap, await CapAsync(arrangement));

        // A Pre-bill already used part of it (a Cap Ledger row): lowering would leave less than nothing, so it stays.
        await OldCapAsync(used: true);
        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed_cap");
        Assert.Equal(40000m, await CapAsync(arrangement));
    }

    [Fact]
    public async Task The_seed_keeps_vacation_settings_and_rate_terms_the_Tenant_already_chose()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("demo_seed_kept", "Synthetic Firm demo_seed_kept", ct);
        }

        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed_kept");
        Guid otherActivity;
        int version;
        await using (var scope = factory.Services.CreateTenantScope("demo_seed_kept"))
        {
            var time = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Demo.TimeExpenseDemoData>();
            otherActivity = await time.EnsureActivityTypeAsync("Ausência (teste)", ct);
            var settings = scope.ServiceProvider.GetRequiredService<ITenantSettings>();
            version = (await settings.ChangeAsync(null, new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["timeExpense.vacationActivityTypeId"] = TenantSettingValues.ToJson(otherActivity),
            }, "t", null, ct)).Version!.Value;
        }

        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed_kept");

        await using var check = factory.Services.CreateTenantScope("demo_seed_kept");
        var after = await check.ServiceProvider.GetRequiredService<ITenantSettings>().GetAsync(ct);
        Assert.Equal((version, otherActivity), (after.Version, after.Id("timeExpense.vacationActivityTypeId")));
    }

    [Fact]
    public async Task The_seed_moves_back_memberships_an_earlier_run_started_on_the_day_it_ran()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("demo_seed_late", "Synthetic Firm demo_seed_late", ct);
        }

        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed_late");
        var late = new DateOnly(2026, 11, 30);
        await using (var scope = factory.Services.CreateTenantScope("demo_seed_late"))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            foreach (var m in (await db.WorkGroups.ToListAsync(ct)).SelectMany(g => g.Memberships))
            {
                m.SetJoinedOn(late);
            }

            await db.SaveChangesAsync(ct);
        }

        await DemoTenant.SeedAsync(factory.Services, ct, "demo_seed_late");

        await using var check = factory.Services.CreateTenantScope("demo_seed_late");
        var memberships = (await check.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().WorkGroups.AsNoTracking().ToListAsync(ct))
            .SelectMany(g => g.Memberships).ToList();
        Assert.Equal(7, memberships.Count);
        Assert.All(memberships, m => Assert.Equal((new DateOnly(2024, 2, 1), (DateOnly?)null), (m.JoinedOn, m.LeftOn)));
    }

    private static async Task<SeedCounts> CountsAsync(ApiFactory factory, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateTenantScope("demo_seed");
        var sp = scope.ServiceProvider;
        var legal = sp.GetRequiredService<LegalDbContext>();
        var time = sp.GetRequiredService<TimeExpenseDbContext>();
        var billing = sp.GetRequiredService<BillingDbContext>();
        var identity = sp.GetRequiredService<IdentityDbContext>();
        return new(
            await sp.GetRequiredService<IdentityDbContext>().Users.CountAsync(ct),
            await legal.Persons.CountAsync(ct), await legal.Clients.CountAsync(ct), await legal.Matters.CountAsync(ct),
            await time.Professionals.CountAsync(ct), await time.WorkGroups.CountAsync(ct), await time.TimeEntries.CountAsync(ct),
            await billing.Arrangements.CountAsync(ct), await billing.Coverage.CountAsync(ct), await billing.RateTables.CountAsync(ct),
            await billing.MatterRateTerms.CountAsync(ct), await identity.Profiles.CountAsync(ct),
            await sp.GetRequiredService<CalendarDbContext>().FirmHolidays.CountAsync(ct), (await sp.GetRequiredService<ITenantSettings>().GetAsync(ct)).Version,
            await time.TimeEntries.CountAsync(e => e.BilledAsProfessionalId != e.ProfessionalId, ct));
    }

    private sealed record SeedCounts(
        int Users, int Persons, int Clients, int Matters, int Professionals, int WorkGroups, int TimeEntries, int Arrangements, int Coverage, int RateTables,
        int MatterRateTerms, int Profiles, int Holidays, int SettingsVersion, int BilledAs);
}
