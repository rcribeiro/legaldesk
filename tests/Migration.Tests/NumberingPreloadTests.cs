using LegalDesk.Host.Migration;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of Matter numbering (ADR-0049 §6) from the synthetic LegalDesk 12 database: per Client, typed codes allowed,
/// legacy numbers kept, codes written in the default format. Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class NumberingPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_sets_the_numbering_and_writes_every_migrated_Matter_Code()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);
        await PreloadRunner.RunAsync(services, "num_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);

        await using var tenant = services.CreateTenantScope("num_preload");
        var values = await tenant.ServiceProvider.GetRequiredService<ITenantSettings>().GetAsync(ct);
        Assert.Equal(("client", "{client}/{number}", "allowed"),
            (values.Text("legal.matterNumberScope"), values.Text("legal.matterCodeFormat"), values.Text("legal.manualNumbers")));
        var matters = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.AsNoTracking()
            .Select(m => new { m.Code, m.CodeKey, m.Number, ClientCode = m.Client.Code }).ToListAsync(ct);
        Assert.NotEmpty(matters);
        Assert.All(matters, m => Assert.Equal($"{m.ClientCode}/{m.Number}", m.Code));
    }
}
