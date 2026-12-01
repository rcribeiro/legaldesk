using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Infrastructure;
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
        Assert.Equal(11, first.TimeEntries);
        Assert.Equal(2, await time.TimeEntries.AsNoTracking().CountAsync(e => e.CreatedBy == "iris.secretary", ct));

        var billing = check.ServiceProvider.GetRequiredService<BillingDbContext>();
        var arrangements = await billing.Arrangements.AsNoTracking().ToListAsync(ct);
        Assert.Contains(arrangements, a => a.Payors.Count == 2 && a.Payors.Sum(p => p.Share) == 100m);
        Assert.Contains(arrangements, a => a.Name == "Despesas – Construtora Horizonte");
        Assert.Contains(arrangements, a => a.Name == "Consultoria mensal – Distribuidora Aurora");
    }

    private static async Task<SeedCounts> CountsAsync(ApiFactory factory, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateTenantScope("demo_seed");
        var sp = scope.ServiceProvider;
        var legal = sp.GetRequiredService<LegalDbContext>();
        var time = sp.GetRequiredService<TimeExpenseDbContext>();
        var billing = sp.GetRequiredService<BillingDbContext>();
        return new(
            await sp.GetRequiredService<IdentityDbContext>().Users.CountAsync(ct),
            await legal.Persons.CountAsync(ct), await legal.Clients.CountAsync(ct), await legal.Matters.CountAsync(ct),
            await time.Professionals.CountAsync(ct), await time.WorkGroups.CountAsync(ct), await time.TimeEntries.CountAsync(ct),
            await billing.Arrangements.CountAsync(ct), await billing.Coverage.CountAsync(ct));
    }

    private sealed record SeedCounts(int Users, int Persons, int Clients, int Matters, int Professionals, int WorkGroups, int TimeEntries, int Arrangements, int Coverage);
}
