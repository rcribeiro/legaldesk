using LegalDesk.Host.Migration;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of favourite Matters from the synthetic LegalDesk 12 database (docs/specs/matter-search.md). Runs when
/// LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class FavoriteMattersPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_keeps_favourites_whose_Matter_and_Professional_were_migrated_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var first = await PreloadRunner.RunAsync(services, "fav_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var report = first.For("favorite-matter");
        Assert.Equal((2L, 1L), (report.Read, report.Created));
        Assert.Contains(report.Problems, w => w.Code == "favorite-matter-not-migrated");

        var second = await PreloadRunner.RunAsync(services, "fav_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal((0L, 1L), (second.For("favorite-matter").Created, second.For("favorite-matter").Updated));

        await using var tenant = services.CreateTenantScope("fav_preload");
        var favorite = Assert.Single(await tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().FavoriteMatters.AsNoTracking().ToListAsync(ct));
        var matter = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.AsNoTracking().SingleAsync(m => m.Id == favorite.MatterId, ct);
        Assert.Equal(("m-1", "fav-1"), (matter.LegacyId, favorite.LegacyId));
    }
}
