using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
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
        Assert.Contains(entity.Warnings, w => w.Code == "payment-terms-business-mixed" && w.LegacyId == "client 101");
        Assert.DoesNotContain(entity.Warnings, w => w.Code == "payment-terms-not-migrated" && w.LegacyId == "client 101");

        await using var tenant = services.CreateTenantScope("terms_preload");
        var values = await tenant.ServiceProvider.GetRequiredService<ITenantSettings>().GetAsync(ct);
        Assert.Equal((10L, 30L, false), (values.Integer("billing.defaultDueDays.national"), values.Integer("billing.defaultDueDays.foreign"), values.Boolean("billing.draftApprovalRequired")));

        var db = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
        var clientTerms = await db.ClientPaymentTerms.AsNoTracking().ToListAsync(ct);
        // Client 103's rows are its terms; its own SUGVENCNAC (5) its days in reais for invoices without terms (§7 D5).
        Assert.Contains(clientTerms, t => Equals(t.Terms, new PaymentTerms(10, false, [15, 30], false, [], false)) && t.DaysNational == 5 && t.DaysForeign is null);
        // Client 102 has no rows: only its own SUGVENCNAC (15), as days, never as terms.
        Assert.Contains(clientTerms, t => t.Terms is null && t.DaysNational == 15 && t.DaysForeign is null);
        Assert.Contains(entity.Warnings, w => w.Code == "payment-terms-not-migrated" && w.LegacyId == "client 106"); // SUGVENCINTER of an ambiguous code
        // Client 101: the NULL D row counts as SISJURI's 0 days, day 35 is left out and flagged on the Client, mixed DIASUTEIS → calendar.
        var client101 = clientTerms.Single(t => Equals(t.Terms, new PaymentTerms(0, false, [10, 20], false, [], false)));
        Assert.Equal(15, client101.DaysNational);
        var issues = await tenant.ServiceProvider.GetRequiredService<IDataIssues>().ForRecordAsync("client", client101.ClientId, ct);
        Assert.Contains(issues, i => i.Code == "payment-terms-invalid" && i.LegacyValue == "M:35" && i.Status == DataIssueStatus.Open);
        Assert.All(clientTerms, t => Assert.Equal("ssjr.cad_cli_diasvenc", t.LegacySource));

        // Caso 102/1's arrangement: 5 business days, then the last Friday; every arrangement with terms came from the legacy.
        var arrangements = await db.Arrangements.AsNoTracking().Where(a => a.PaymentTermsJson != null).ToListAsync(ct);
        Assert.Contains(arrangements, a => a.PaymentTerms!.Equals(new PaymentTerms(5, true, [], false, [Weekday.Friday], true)));
        Assert.All(arrangements, a => Assert.False(a.PaymentTermsSetByUser));
        // The group under 103/1: its lead Caso has no rows, so the Client's terms, not the child 103/2's 20 days (§7 D7).
        var group = arrangements.Single(a => a.LegacySource == "ssjr.pasta" && a.LegacyId == "103/1");
        Assert.Equal(new PaymentTerms(10, false, [15, 30], false, [], false), group.PaymentTerms);
        Assert.Contains(entity.Warnings, w => w.Code == "payment-terms-member-differs" && w.LegacyId == group.Code);

        // A re-run writes nothing new: terms are compared as values, since PostgreSQL's jsonb hands back its own text.
        var again = await PreloadRunner.RunAsync(services, "terms_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal((0L, 0L), (again.Entities["payment-terms"].Created, again.Entities["payment-terms"].Updated));
    }
}
