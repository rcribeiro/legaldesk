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
/// The arrangement's billing office from the legacy (docs/specs/billing-arrangements.md §8; 09-rcr-billing-office-synthetic.sql): SISJURI's
/// billing Caso's <c>PASTA.ORGNCODIG</c> ("Escritório que será faturado"), never its own office (<c>PASTA.ESCRITORIO</c>, which became the
/// Matter's Office); a LegalDesk 12 rule's <c>ID_ESCRITORIO</c>. An office the platform can't name is a Problem; an arrangement left without
/// one gets a Data Issue. Every change to the synthetic legacy database is put back. Runs when LEGALDESK_TEST_LEGACY=1.
/// </summary>
[Collection(nameof(LegacyMutations))]
public sealed class BillingOfficePreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task The_billing_office_is_the_Casos_office_to_be_billed_never_the_Matters_office()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // m-7's Caso is an SP Caso billed by RJ: its own arrangement bills from RJ, its Matter stays in SP.
        var report = await PreloadRunner.RunAsync(services, "bo_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.DoesNotContain(report.For("billing-group").Problems, p => p.Code == "billing-office-not-migrated");
        await using (var scope = services.CreateTenantScope("bo_preload"))
        {
            var legal = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var offices = await legal.Offices.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.LegacyId!, ct);
            var matter = await legal.Matters.AsNoTracking().SingleAsync(m => m.LegacyId == "m-7", ct);
            var m7 = await billing.Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-7", ct);
            Assert.Equal(("esc-sp", "esc-rj"), (offices[matter.OfficeId!.Value], offices[m7.BillingOfficeId!.Value]));

            // A group takes its mother's; a LegalDesk 12 rule its own office.
            var group = await billing.Arrangements.AsNoTracking().SingleAsync(a => a.LegacySource == "ssjr.pasta" && a.LegacyId == "103/1", ct);
            Assert.Equal("esc-sp", offices[group.BillingOfficeId!.Value]);
            var rules = await billing.Arrangements.AsNoTracking().Where(a => a.LegacySource == "ldesk.cad_regra_faturamento").Select(a => a.BillingOfficeId).ToListAsync(ct);
            Assert.NotEmpty(rules);
            Assert.All(rules, o => Assert.Equal("esc-sp", offices[o!.Value]));
        }

        try
        {
            // A fresh Tenant where m-7's Caso names an office the legacy doesn't have: a Problem, and its arrangement has no billing office
            // (never the Matter's), with a Data Issue naming the legacy value.
            await LegacyAsync("UPDATE rcr.pasta SET orgncodig = 9 WHERE cod_cliente = 102 AND pasta = 1", ct);
            var scan = await PreloadRunner.RunAsync(services, "bo_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
            Assert.Contains(scan.For("billing-group").Problems, p => p.Code == "billing-office-not-migrated" && p.LegacyId == "102/1");
            // The scan counts the arrangements that will have no billing office (owner decision 2026-12-04), m-7's group among them.
            Assert.True(scan.For("billing-arrangement").Totals.GetValueOrDefault("arrangementsWithoutBillingOffice") >= 1);
            var unmapped = await PreloadRunner.RunAsync(services, "bo_unmapped", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Contains(unmapped.For("billing-group").Problems, p => p.Code == "billing-office-not-migrated" && p.LegacyId == "102/1");
            await using (var scope = services.CreateTenantScope("bo_unmapped"))
            {
                var m7 = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
                    .SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-7", ct);
                Assert.Null(m7.BillingOfficeId);
                var issue = await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                    .SingleAsync(i => i.Entity == "billing-arrangement" && i.RecordId == m7.Id && i.Code == "billing-office-not-migrated", ct);
                Assert.Equal(("102/1", "ORGNCODIG=9", DataIssueStatus.Open), (issue.LegacyId, issue.LegacyValue, issue.Status));
            }
            Assert.True(unmapped.For("billing-arrangement").Totals.GetValueOrDefault("arrangementsWithoutBillingOffice") >= 1);

            // The office is fixed in the legacy: the re-run sets it and settles the Data Issue.
            await LegacyAsync("UPDATE rcr.pasta SET orgncodig = 2 WHERE cod_cliente = 102 AND pasta = 1", ct);
            await PreloadRunner.RunAsync(services, "bo_unmapped", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            await using (var scope = services.CreateTenantScope("bo_unmapped"))
            {
                var m7 = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
                    .SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-7", ct);
                Assert.NotNull(m7.BillingOfficeId);
                Assert.False(await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                    .AnyAsync(i => i.RecordId == m7.Id && i.Code == "billing-office-not-migrated" && i.Status == DataIssueStatus.Open, ct));
            }
        }
        finally
        {
            await LegacyAsync("UPDATE rcr.pasta SET orgncodig = 2 WHERE cod_cliente = 102 AND pasta = 1", ct);
        }
    }

    [Fact]
    public async Task A_Payor_billed_from_its_own_office_in_SISJURI_is_a_Problem_that_holds_the_Cutover()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        try
        {
            // Client 103's mother Caso (1, billed by SP) has two Payors: address 5 billed by SP too, address 2 by RJ.
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = 1 WHERE cod_cliente = 103 AND pasta = 1 AND cod_endereco = 5", ct);
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = 2 WHERE cod_cliente = 103 AND pasta = 1 AND cod_endereco = 2", ct);
            // A mother/child group, billed Caso by Caso in SISJURI: the child Caso 3 (m-21) has a Payor of its own (address 7) billed by RJ.
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = 2 WHERE cod_cliente = 103 AND pasta = 3 AND cod_endereco = 7", ct);

            // The Readiness Scan counts it and holds the Cutover (a Problem, owner decision 2026-12-04): the draft would be numbered in another office's series.
            var scan = await PreloadRunner.RunAsync(services, "bo_payor_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
            var scanned = scan.For("billing-group");
            Assert.Equal(["103/1", "103/2", "103/3"], scanned.Issues.Where(i => i.Code == "payor-billing-office-differs").Select(i => i.LegacyId).Order(StringComparer.Ordinal));
            Assert.Contains(scanned.Problems, p => p.Code == "payor-billing-office-differs" && p.LegacyId == "103/1");
            Assert.DoesNotContain(scanned.Warnings, w => w.Code == "payor-billing-office-differs");

            // The Pre-load raises it on every Matter of the group (the mother's Payors are the arrangement's), the child's own Payor on the
            // child only, naming each Payor's address and office; the group still bills from SP.
            var report = await PreloadRunner.RunAsync(services, "bo_payor", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Equal(["103/1"], report.For("billing-group").Problems.Where(p => p.Code == "payor-billing-office-differs").Select(p => p.LegacyId));
            await using var scope = services.CreateTenantScope("bo_payor");
            var issues = await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                .Where(i => i.Entity == "matter" && i.Code == "payor-billing-office-differs" && i.Status == DataIssueStatus.Open).ToListAsync(ct);
            Assert.Equal(["m-12:103/2:ORGNCODIG=2", "m-20:103/2:ORGNCODIG=2", "m-21:103/2:ORGNCODIG=2, 103/7:ORGNCODIG=2"],
                issues.Select(i => $"{i.LegacyId}:{i.LegacyValue}").Order(StringComparer.Ordinal));
        }
        finally
        {
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = NULL WHERE cod_cliente = 103", ct);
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
