using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// Billing's Pre-load reads SISJURI's currency codes through the currencies the Indicators Pre-load brought (RCR.MOEDA, 06-indicators-synthetic.sql:
/// R → BRL, US → USD, PX without an ISO code), never falling back to the default currency: a code with no ISO code keeps the row as it
/// was, with a Data Issue carrying the legacy code and a Problem that holds the Cutover. SISJURI is the back-office here (LD_BACKOFFICE
/// switched to S, so Indicators reads RCR.MOEDA); every change to the synthetic legacy database is put back. Runs when LEGALDESK_TEST_LEGACY=1.
/// </summary>
[Collection(nameof(LegacyMutations))]
public sealed class BillingCurrenciesPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Legacy_currency_codes_become_ISO_codes_and_one_without_an_ISO_code_is_a_Data_Issue_and_a_Problem_never_a_guess()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);
        const string tenant = "cur_preload";

        await LegacyAsync("UPDATE ldesk.sis_preferencia SET valor = 'S' WHERE nome = 'LD_BACKOFFICE'", ct);
        await LegacyAsync("UPDATE rcr.pasta SET moeda = 'R' WHERE cod_cliente = 103 AND pasta = 1", ct);
        await LegacyAsync("UPDATE rcr.pasta SET moeda = 'US', moedalimitehora = 'US' WHERE cod_cliente = 102 AND pasta = 1", ct);
        await LegacyAsync("UPDATE rcr.tabhonor SET moeda = 'PX' WHERE tabela = 'PAD'", ct);
        await LegacyAsync("UPDATE rcr.tabhonor SET moeda = 'US' WHERE tabela = 'USD1'", ct);
        try
        {
            // A first Readiness Scan has no migrated currency to map with: nothing is reported for currencies.
            var scan = await PreloadRunner.RunAsync(services, "cur_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
            Assert.DoesNotContain(scan.For("rate-table").Problems, p => p.Code == "currency-not-iso");

            var first = await PreloadRunner.RunAsync(services, tenant, "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Equal(["currency-not-iso:PAD"], first.For("rate-table").Problems.Where(p => p.Code == "currency-not-iso").Select(p => $"{p.Code}:{p.LegacyId}"));
            Assert.DoesNotContain(first.For("billing-group").Problems, p => p.Code == "currency-not-iso");

            await using (var scope = services.CreateTenantScope(tenant))
            {
                var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
                // R is BRL, US is USD, for the arrangement, its caps and the Rate Table (no longer the legacy code nor the default).
                var group = await billing.Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ssjr.pasta" && a.LegacyId == "103/1", ct);
                Assert.Equal("BRL", group.Currency);
                var m7 = await billing.Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-7", ct);
                Assert.Equal(("USD", "USD"), (m7.Currency, m7.CapCurrency));
                var tables = await billing.RateTables.AsNoTracking().Where(t => t.LegacyId != null).ToDictionaryAsync(t => t.LegacyId!, ct);
                Assert.Equal("USD", tables["USD1"].Currency);

                // PX has no ISO code: the table is kept (the firm's default as a placeholder), flagged with the legacy code.
                Assert.Equal("BRL", tables["PAD"].Currency);
                var issue = await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                    .SingleAsync(i => i.RecordId == tables["PAD"].Id && i.Code == "currency-not-iso", ct);
                Assert.Equal(("PAD", "MOEDA=PX", DataIssueStatus.Open), (issue.LegacyId, issue.LegacyValue, issue.Status));
            }

            // The group's mother moves to PX: the arrangement keeps BRL, its Matters get the Data Issue and the run a Problem.
            await LegacyAsync("UPDATE rcr.pasta SET moeda = 'PX' WHERE cod_cliente = 103 AND pasta = 1", ct);
            var second = await PreloadRunner.RunAsync(services, tenant, "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Contains(second.For("billing-group").Problems, p => p.Code == "currency-not-iso" && p.LegacyId == "103/1");
            await using (var scope = services.CreateTenantScope(tenant))
            {
                var group = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
                    .SingleAsync(a => a.LegacySource == "ssjr.pasta" && a.LegacyId == "103/1", ct);
                Assert.Equal("BRL", group.Currency);
                var m12 = await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Matters.AsNoTracking().Where(m => m.LegacyId == "m-12").Select(m => m.Id).SingleAsync(ct);
                var issue = await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                    .SingleAsync(i => i.RecordId == m12 && i.Code == "currency-not-iso", ct);
                Assert.Equal(("MOEDA=PX", DataIssueStatus.Open), (issue.LegacyValue, issue.Status));
            }
        }
        finally
        {
            await LegacyAsync("UPDATE rcr.pasta SET moeda = 'BRL' WHERE cod_cliente = 103 AND pasta = 1", ct);
            await LegacyAsync("UPDATE rcr.pasta SET moeda = 'USD', moedalimitehora = 'USD' WHERE cod_cliente = 102 AND pasta = 1", ct);
            await LegacyAsync("UPDATE rcr.tabhonor SET moeda = 'BRL' WHERE tabela = 'PAD'", ct);
            await LegacyAsync("UPDATE rcr.tabhonor SET moeda = 'USD' WHERE tabela = 'USD1'", ct);
            await LegacyAsync("UPDATE ldesk.sis_preferencia SET valor = 'L' WHERE nome = 'LD_BACKOFFICE'", ct);
        }

        // The legacy fixed (ISO codes again): a re-run settles both issues and reports no Problem.
        var fixedRun = await PreloadRunner.RunAsync(services, tenant, "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.DoesNotContain(fixedRun.Entities.Values.SelectMany(e => e.Problems), p => p.Code == "currency-not-iso");
        await using (var scope = services.CreateTenantScope(tenant))
        {
            Assert.False(await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                .AnyAsync(i => i.Code == "currency-not-iso" && i.Status == DataIssueStatus.Open, ct));
        }
    }

    /// <summary>One statement on the synthetic legacy database (restored by the caller).</summary>
    private async Task LegacyAsync(string sql, CancellationToken ct)
    {
        await using var connection = new Oracle.ManagedDataAccess.Client.OracleConnection(legacy.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(ct);
    }
}
