using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure;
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
/// LEGALDESK_TEST_LEGACY=1 (CI's Oracle job). One test adds a Client's own SUGVENCINTER for a while: the class runs with the
/// other tests that change the legacy database, alone.
/// </summary>
[Collection(nameof(LegacyMutations))]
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

    /// <summary>
    /// A Client's own SUGVENCINTER (<c>CAD_PREFEXCECAO</c>, <c>CODIGO1</c> = its code) becomes its days for Invoices in a foreign
    /// currency, next to its own SUGVENCNAC; a value that is not a number of days is left out and named in a Data Issue (§7 D5). Client
    /// 100 (two branches, no terms, no lead days elsewhere) takes them only during this test, so the synthetic database's other Clients,
    /// and the instalment lead-days tests that read the same preferences, see nothing of it.
    /// </summary>
    [Fact]
    public async Task A_Clients_own_foreign_days_come_over_and_an_invalid_value_is_a_Data_Issue()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);
        // SUGVENCNAC is preference 1 and SUGVENCINTER 2 (01-ldesk-synthetic.sql).
        await LegacyAsync("INSERT INTO ssjr.cad_prefexcecao VALUES (1, '100', NULL, '45')", ct);
        await LegacyAsync("INSERT INTO ssjr.cad_prefexcecao VALUES (2, '100', NULL, '60 dias')", ct);
        try
        {
            var report = await PreloadRunner.RunAsync(services, "terms_days", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Empty(report.Entities["payment-terms"].Problems);
            await using (var tenant = services.CreateTenantScope("terms_days"))
            {
                var acme = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Clients.AsNoTracking()
                    .Where(c => c.LegacyId == "c-acme-01" || c.LegacyId == "c-acme-02").Select(c => c.Id).ToListAsync(ct);
                var rows = await tenant.ServiceProvider.GetRequiredService<BillingDbContext>().ClientPaymentTerms.AsNoTracking()
                    .Where(t => acme.Contains(t.ClientId)).ToListAsync(ct);
                Assert.Equal(2, rows.Count); // both branches
                Assert.All(rows, t => Assert.Equal(((PaymentTerms?)null, (int?)45, (int?)null), (t.Terms, t.DaysNational, t.DaysForeign)));
                var issues = await tenant.ServiceProvider.GetRequiredService<IDataIssues>().ForRecordAsync("client", acme[0], ct);
                Assert.Contains(issues, i => i.Code == "payment-terms-invalid" && i.LegacyValue == "SUGVENCINTER:60 dias" && i.Status == DataIssueStatus.Open);
            }

            await LegacyAsync("UPDATE ssjr.cad_prefexcecao SET valor = '60' WHERE id_preferencia = 2 AND codigo1 = '100'", ct);
            await PreloadRunner.RunAsync(services, "terms_days", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            await using (var tenant = services.CreateTenantScope("terms_days"))
            {
                var acme = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Clients.AsNoTracking()
                    .Where(c => c.LegacyId == "c-acme-01" || c.LegacyId == "c-acme-02").Select(c => c.Id).ToListAsync(ct);
                var rows = await tenant.ServiceProvider.GetRequiredService<BillingDbContext>().ClientPaymentTerms.AsNoTracking()
                    .Where(t => acme.Contains(t.ClientId)).ToListAsync(ct);
                Assert.All(rows, t => Assert.Equal(((int?)45, (int?)60), (t.DaysNational, t.DaysForeign)));
                var issues = await tenant.ServiceProvider.GetRequiredService<IDataIssues>().ForRecordAsync("client", acme[0], ct);
                Assert.DoesNotContain(issues, i => i.Code == "payment-terms-invalid" && i.Status == DataIssueStatus.Open); // fixed at the source
            }
        }
        finally
        {
            await LegacyAsync("DELETE FROM ssjr.cad_prefexcecao WHERE id_preferencia IN (1, 2) AND codigo1 = '100'", ct);
        }
    }

    private async Task LegacyAsync(string sql, CancellationToken ct)
    {
        await using var connection = new Oracle.ManagedDataAccess.Client.OracleConnection(legacy.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }
}
