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
    public async Task A_Payor_billed_from_its_own_office_in_SISJURI_bills_from_it_here_and_holds_the_Cutover_when_the_office_is_not_brought_or_a_child_differs()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        async Task<(IReadOnlyList<string?> Offices, IReadOnlyList<string> Issues)> ReadAsync(string tenant)
        {
            await using var scope = services.CreateTenantScope(tenant);
            var offices = await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Offices.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.LegacyId!, ct);
            var group = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
                .SingleAsync(a => a.LegacySource == "ssjr.pasta" && a.LegacyId == "103/1", ct);
            Assert.Equal("esc-sp", offices[group.BillingOfficeId!.Value]); // the group still bills from the mother's office
            var issues = await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
                .Where(i => i.Entity == "matter" && i.Code == "payor-billing-office-differs" && i.Status == DataIssueStatus.Open).ToListAsync(ct);
            return ([.. group.Payors.Select(p => p.BillingOfficeOverrideId is { } o ? offices[o] : null).Order()],
                [.. issues.Select(i => $"{i.LegacyId}:{i.LegacyValue}").Order(StringComparer.Ordinal)]);
        }

        try
        {
            // Client 103's mother Caso (1, billed by SP) has two Payors: address 5 billed by SP too, address 2 by RJ.
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = 1 WHERE cod_cliente = 103 AND pasta = 1 AND cod_endereco = 5", ct);
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = 2 WHERE cod_cliente = 103 AND pasta = 1 AND cod_endereco = 2", ct);

            // RJ is brought over: nothing holds the Cutover and nothing is flagged.
            var scan = await PreloadRunner.RunAsync(services, "bo_payor_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
            var scanned = scan.For("billing-group");
            Assert.DoesNotContain(scanned.Problems, p => p.Code is "payor-billing-office-differs" or "billing-office-not-migrated" && p.LegacyId == "103/1");
            Assert.DoesNotContain(scanned.Issues, i => i.Code == "payor-billing-office-differs");

            // The Pre-load gives address 2's Payor RJ as its own billing office; address 5's (the mother's office) inherits the arrangement's.
            var report = await PreloadRunner.RunAsync(services, "bo_payor", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.DoesNotContain(report.For("billing-group").Problems, p => p.Code is "payor-billing-office-differs" or "billing-office-not-migrated" && p.LegacyId == "103/1");
            var (offices, issues) = await ReadAsync("bo_payor");
            Assert.Equal([null, "esc-rj"], offices);
            Assert.Empty(issues);

            // A mother/child group, billed Caso by Caso in SISJURI: the child Caso 3 (m-21) has a Payor of its own (address 7) billed by RJ.
            // Here the child bills with the mother's Payors in the mother's office, which can't be represented: a Problem, flagged on the child.
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = 2 WHERE cod_cliente = 103 AND pasta = 3 AND cod_endereco = 7", ct);
            scanned = (await PreloadRunner.RunAsync(services, "bo_payor_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct)).For("billing-group");
            Assert.Contains(scanned.Problems, p => p.Code == "payor-billing-office-differs" && p.LegacyId == "103/1");
            Assert.Equal(["103/3"], scanned.Issues.Where(i => i.Code == "payor-billing-office-differs").Select(i => i.LegacyId));
            var child = await PreloadRunner.RunAsync(services, "bo_payor", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Contains(child.For("billing-group").Problems, p => p.Code == "payor-billing-office-differs" && p.LegacyId == "103/1");
            Assert.DoesNotContain(child.For("billing-group").Problems, p => p.Code == "billing-office-not-migrated" && p.LegacyId == "103/1");
            (offices, issues) = await ReadAsync("bo_payor");
            Assert.Equal([null, "esc-rj"], offices);
            Assert.Equal(["m-21:103/7:ORGNCODIG=2"], issues);

            // Offices the legacy doesn't have (9) on both of the mother's Payors: neither can take it, both Problems hold the Cutover (the
            // office one once for the group, however many of its Payors name it), every member says why.
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = 9 WHERE cod_cliente = 103 AND pasta = 1", ct);
            var unmapped = await PreloadRunner.RunAsync(services, "bo_payor_unmapped", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.Contains(unmapped.For("billing-group").Problems, p => p.Code == "payor-billing-office-differs" && p.LegacyId == "103/1");
            Assert.Single(unmapped.For("billing-group").Problems, p => p.Code == "billing-office-not-migrated" && p.LegacyId == "103/1");
            (offices, issues) = await ReadAsync("bo_payor_unmapped");
            Assert.Equal([null, null], offices);
            Assert.Equal(["m-12", "m-20", "m-21"], issues.Select(i => i[..4]));
            Assert.All(issues, i => Assert.Contains("103/2:ORGNCODIG=9", i, StringComparison.Ordinal));
            Assert.All(issues, i => Assert.Contains("103/5:ORGNCODIG=9", i, StringComparison.Ordinal));
            Assert.Contains("103/7:ORGNCODIG=2", issues[2], StringComparison.Ordinal);

            // Fixed in the legacy (RJ for address 2, SP for 5; the child's own row removed): the re-run gives the Payor its office and
            // settles the members' Data Issues.
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = 2 WHERE cod_cliente = 103 AND pasta = 1 AND cod_endereco = 2", ct);
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = 1 WHERE cod_cliente = 103 AND pasta = 1 AND cod_endereco = 5", ct);
            await LegacyAsync("UPDATE ssjr.cad_multipayer_pasta SET orgncodig = NULL WHERE cod_cliente = 103 AND pasta = 3", ct);
            var fixedRun = await PreloadRunner.RunAsync(services, "bo_payor_unmapped", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            Assert.DoesNotContain(fixedRun.For("billing-group").Problems, p => p.Code is "payor-billing-office-differs" or "billing-office-not-migrated" && p.LegacyId == "103/1");
            (offices, issues) = await ReadAsync("bo_payor_unmapped");
            Assert.Equal([null, "esc-rj"], offices);
            Assert.Empty(issues);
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
