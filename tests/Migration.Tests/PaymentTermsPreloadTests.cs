using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of SISJURI's Payment Terms (docs/specs/invoices.md §6.2) from the synthetic database
/// (infra/legacy-oracle/init/08-payment-terms-synthetic.sql): Client rows and Client SUGVENCNAC become Client defaults, a Caso's rows
/// its arrangement's terms, the Client's apply to its other arrangements, and the preferences the Tenant Settings. Runs when
/// LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class PaymentTermsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_brings_the_Clients_and_Casos_terms_and_the_invoice_preferences()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);
        var report = await PreloadRunner.RunAsync(services, "terms_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var entity = report.Entities["payment-terms"];
        Assert.Empty(entity.Problems);
        Assert.Contains(entity.Warnings, w => w.Code == "payment-terms-not-migrated" && w.LegacyId == "caso 999/1");

        await using var tenant = services.CreateTenantScope("terms_preload");
        var values = await tenant.ServiceProvider.GetRequiredService<ITenantSettings>().GetAsync(ct);
        Assert.Equal((10L, 30L, false), (values.Integer("billing.defaultDueDays.national"), values.Integer("billing.defaultDueDays.foreign"), values.Boolean("billing.draftApprovalRequired")));

        var db = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
        var clientTerms = await db.ClientPaymentTerms.AsNoTracking().ToListAsync(ct);
        Assert.Contains(clientTerms, t => t.Terms.Equals(new PaymentTerms(10, false, [15, 30], false, [], false))); // client 103's rows
        Assert.Contains(clientTerms, t => t.Terms.Equals(PaymentTerms.DaysOnly(15))); // clients 101 and 102: their own SUGVENCNAC
        Assert.All(clientTerms, t => Assert.Equal("ssjr.cad_cli_diasvenc", t.LegacySource));

        // Caso 102/1's arrangement: 5 business days, then the last Friday; every arrangement with terms came from the legacy.
        var arrangements = await db.Arrangements.AsNoTracking().Where(a => a.PaymentTermsJson != null).ToListAsync(ct);
        Assert.Contains(arrangements, a => a.PaymentTerms!.Equals(new PaymentTerms(5, true, [], false, [Weekday.Friday], true)));
        Assert.All(arrangements, a => Assert.False(a.PaymentTermsSetByUser));

        // A re-run writes nothing new.
        var again = await PreloadRunner.RunAsync(services, "terms_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal((0L, 0L), (again.Entities["payment-terms"].Created, again.Entities["payment-terms"].Updated));
    }
}
