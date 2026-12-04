using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Migration.Application;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Migration.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(DatabaseFixture))]
[assembly: AssemblyFixture(typeof(LegacyOracleFixture))]
[assembly: AssemblyFixture(typeof(StorageFixture))]

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of Persons, Clients, Matters and Payors from the synthetic LegalDesk 12 database, into PostgreSQL or Oracle
/// (docs/specs/migration-clients-matters.md). Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class ClientsAndMattersPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_follows_the_mapping_spec_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var dryRun = await PreloadRunner.RunAsync(services, "preload_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
        Assert.Equal(7, dryRun.For("client").Created);
        await using (var scope = services.CreateTenantScope("preload_dry"))
        {
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Clients.CountAsync(ct));
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.CountAsync(ct));
        }

        // A Tenant pre-loaded before Billing Arrangements (so before Billing's own Pre-load step, which maps the billing rules): its
        // Matter Payors were moved by the migration (Down and Up here), and the Pre-load run again finds each Matter's arrangement by
        // the Matter's legacy key, never making a second one.
        await using (var beforeBilling = PreloadRunner.BuildServices(configuration, s =>
        {
            foreach (var step in s.Where(d => d.ImplementationType?.Name == "BillingArrangementsPreload").ToList())
            {
                s.Remove(step);
            }
        }))
        {
            var first = await PreloadRunner.RunAsync(beforeBilling, "preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
            AssertReport(first, created: true);
        }

        await using (var scope = services.CreateTenantScope("preload"))
        {
            var migrator = scope.ServiceProvider.GetRequiredService<BillingDbContext>().GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            await migrator.MigrateAsync("FeeTypes", ct);
            await migrator.MigrateAsync(null, ct);
        }

        var second = await PreloadRunner.RunAsync(services, "preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        AssertReport(second, created: false);
        await using (var scope = services.CreateTenantScope("preload"))
        {
            // The Matters' own arrangements (the billing rules' and SISJURI groups' are Billing's step, BillingArrangementsPreloadTests and
            // SisjuriArrangementsPreloadTests).
            var arrangements = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
                .Where(a => a.LegacySource != "ldesk.cad_regra_faturamento" && a.LegacySource != "ssjr.pasta").ToListAsync(ct);
            Assert.DoesNotContain(arrangements, a => a.Name.EndsWith("(2)", StringComparison.Ordinal));
            Assert.Equal(arrangements.Count, arrangements.Select(a => a.LegacyId).Distinct().Count());
            Assert.All(arrangements, a => Assert.Equal("ldesk.cad_caso", a.LegacySource));
        }
        await AssertStoredRunsAsync(services, ct);

        await using var tenant = services.CreateTenantScope("preload");
        var db = tenant.ServiceProvider.GetRequiredService<LegalDbContext>();
        Assert.Equal(["100-01", "100-02", "101", "102", "103", "104", "105"], await db.Clients.OrderBy(c => c.Code).Select(c => c.Code).ToListAsync(ct));
        var globex = await db.Clients.SingleAsync(c => c.LegacyId == "c-globex", ct);
        Assert.Equal((OpenStatus.Closed, new DateOnly(2023, 12, 31)), (globex.Status, globex.ClosedOn!.Value));

        var matters = await db.Matters.ToDictionaryAsync(m => m.LegacyId!, ct);
        // Each Matter's Payor is on its own Billing Arrangement, matched by the Matter's legacy key (ADR-0045 §10).
        var payors = await tenant.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
            .Where(a => a.LegacySource == "ldesk.cad_caso").ToDictionaryAsync(a => a.LegacyId!, a => a.Payors.ToList(), ct);
        Assert.Equal(matters.Count, payors.Count);
        Assert.Equal("CONSULTORIA TRABALHISTA (0004)", matters["m-4"].Title);
        Assert.Equal(matters["m-2"].Id, matters["m-3"].ParentMatterId);
        Assert.True(matters["m-2"].TimeEntriesBlocked);
        var holding = await db.Persons.SingleAsync(p => p.LegacyId == "p-holding", ct);
        Assert.Equal(holding.Id, Assert.Single(payors["m-2"]).PersonId); // paid by another Person

        // Every Person is migrated (ADR-0028): an invalid CNPJ is left empty and still pays its Matter; a company without a
        // CNPJ is still a Client; rows sharing a CNPJ stay separate Persons, each with its own address.
        var invalid = await db.Persons.SingleAsync(p => p.LegacyId == "p-invalido", ct);
        Assert.Null(invalid.TaxId);
        Assert.Equal(invalid.Id, Assert.Single(payors["m-9"]).PersonId);
        Assert.True(await db.Clients.AnyAsync(c => c.LegacyId == "c-semdoc", ct));
        var acmeDup = await db.Persons.SingleAsync(p => p.LegacyId == "p-acme-dup", ct);
        var m10Payor = Assert.Single(payors["m-10"]);
        Assert.Equal((acmeDup.Id, acmeDup.Addresses.Single(a => a.LegacyId == "a-acme-dup").Id), (m10Payor.PersonId, m10Payor.AddressId));
        Assert.Equal(2, await db.Persons.CountAsync(p => p.TaxId == "11222333000181", ct));

        // Brazilian addresses point at their IBGE Municipality: by CODIGO_IBGE (whatever the spelling), by a Protheus-style
        // CODIGO (MG_06200), else by name and UF ignoring case and accents. An unmatched one keeps its text, with a Data Issue holding it for the Tenant.
        var acmeAddress = (await db.Persons.SingleAsync(p => p.LegacyId == "p-acme", ct)).Addresses.Single(a => a.LegacyId == "a-acme");
        Assert.Equal(("3550308", null, null), (acmeAddress.MunicipalityCode, acmeAddress.City, acmeAddress.State));
        Assert.Equal("3304557", (await db.Persons.SingleAsync(p => p.LegacyId == "p-maria", ct)).Addresses.Single().MunicipalityCode);
        Assert.Equal("3106200", holding.Addresses.Single(a => a.LegacyId == "a-holding").MunicipalityCode);
        var unmatched = holding.Addresses.Single(a => a.LegacyId == "a-holding-c");
        Assert.Equal((null, "Vila Fictícia do Norte", "MG"), (unmatched.MunicipalityCode, unmatched.City, unmatched.State));
        Assert.Null((await db.Persons.SingleAsync(p => p.LegacyId == "p-globex", ct)).Addresses.Single().MunicipalityCode); // foreign

        // Closed without a date: its last Matter's close date. A billing address filed under a contact Person moves to the payor.
        var dormant = await db.Clients.SingleAsync(c => c.LegacyId == "c-dormant", ct);
        Assert.Equal((OpenStatus.Closed, new DateOnly(2022, 8, 15)), (dormant.Status, dormant.ClosedOn!.Value));
        var m12Payor = Assert.Single(payors["m-12"]);
        Assert.Equal((holding.Id, holding.Addresses.Single(a => a.LegacyId == "a-holding-c").Id), (m12Payor.PersonId, m12Payor.AddressId));
        Assert.False(await db.Persons.AnyAsync(p => p.LegacyId == "p-holding-c", ct)); // the stand-in contact is not a Person here

        // The Tenant's Data Issues, raised once however often the Pre-load runs, with the legacy value for the Tenant to see.
        // Billing's Pre-load raises its own Matter issues (BillingArrangementsPreloadTests): not this step's.
        var issues = (await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking().Where(i => i.Entity != "professional" && i.Entity != "time-entry" && i.Entity != "work-group" && i.Entity != "firm-holiday"
                && i.Entity != "rate-table" && i.Entity != "rate-rule" && i.Entity != "matter-rate-terms" && i.Entity != "time-entry-valuation" && i.Entity != "fixed-fee-instalment" && i.Entity != "scheduled-vacation" && i.Entity != "shared-entry" && i.Entity != "narrative-shortcut"
                && i.Entity != "currency" && i.Entity != "exchange-rate" && i.Entity != "correction-index").ToListAsync(ct)) // other steps' own tests check theirs
            .Where(i => !LegalDesk.Modules.Legal.Contracts.MatterPayorIssues.RaisedByBillingPreload.Contains(i.Code))
            .Where(i => i.Code != "payment-terms-invalid").ToList(); // Billing's Payment Terms step (PaymentTermsPreloadTests)
        Assert.Equal(
            ["client:client-group-not-found", "client:close-date-inferred", "client:responsible-partner-not-found", "matter:close-date-inferred",
             "matter:duplicate-title", "matter:office-not-found", "matter:reviewer-not-found", "matter:reviewer-not-migrated", "office:office-municipality-not-found", "person:invalid-tax-id", "person:missing-tax-id", "person:possible-duplicate",
             "person:possible-duplicate", "person:unknown-country", "person:unknown-municipality", "person:unknown-municipality"],
            issues.Select(i => $"{i.Entity}:{i.Code}").Order(StringComparer.Ordinal));
        Assert.All(issues, i => Assert.Equal(DataIssueStatus.Open, i.Status));
        Assert.Equal("11222333000199", issues.Single(i => i.Code == "invalid-tax-id").LegacyValue);
        Assert.Equal("Vila Fictícia do Norte, MG", issues.Single(i => i.Code == "unknown-municipality" && i.RecordId == holding.Id).LegacyValue);
        Assert.Equal(invalid.Id, issues.Single(i => i.Code == "invalid-tax-id").RecordId);
        // Closed without a close date: migrated, closed on its last change (DATA_ALTERACAO), flagged (ADR-0028).
        Assert.Equal((OpenStatus.Closed, new DateOnly(2024, 5, 20)), (matters["m-13"].Status, matters["m-13"].ClosedOn!.Value));
        Assert.Equal("2024-05-20", issues.Single(i => i.Entity == "matter" && i.Code == "close-date-inferred").LegacyValue);
        Assert.Equal(1, (await db.Persons.AsNoTracking().SingleAsync(p => p.LegacyId == "p-invalido", ct)).OpenDataIssues); // for "Com pendências"
        Assert.Equal(1, (await db.Clients.AsNoTracking().SingleAsync(c => c.LegacyId == "c-dormant", ct)).OpenDataIssues);

        // A merge done before the Cutover survives a rerun (and the Delta): the merged row resolves to the kept Person, which
        // keeps the address it received; nothing is recreated.
        var acme = await db.Persons.SingleAsync(p => p.LegacyId == "p-acme", ct);
        var merge = tenant.ServiceProvider.GetRequiredService<PersonMergeService>();
        var outcome = await merge.MergeAsync(new MergePersons(acme.Id, [acmeDup.Id], new PersonData(PersonKind.Company, acme.Name, acme.TradeName, acme.TaxId)),
            new Actor("ana.admin", ["tenant-admin"]), ct);
        Assert.True(outcome.Problems.Count == 0, string.Join("; ", outcome.Problems.Select(p => p.Code)));
        var third = await PreloadRunner.RunAsync(services, "preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal(1, third.For("person").Merged);
        Assert.DoesNotContain(third.For("person").Issues, i => i.Code == "possible-duplicate");
        await using (var after = services.CreateTenantScope("preload"))
        {
            var adb = after.ServiceProvider.GetRequiredService<LegalDbContext>();
            var keptAcme = await adb.Persons.AsNoTracking().SingleAsync(p => p.LegacyId == "p-acme", ct);
            Assert.Equal(keptAcme.Id, (await adb.Persons.AsNoTracking().SingleAsync(p => p.LegacyId == "p-acme-dup", ct)).MergedIntoId);
            var m10 = Assert.Single((await after.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking()
                .SingleAsync(a => a.LegacySource == "ldesk.cad_caso" && a.LegacyId == "m-10", ct)).Payors);
            Assert.Equal((keptAcme.Id, keptAcme.Addresses.Single(a => a.LegacyId == "a-acme-dup").Id), (m10.PersonId, m10.AddressId));
            Assert.Equal(1, await adb.Persons.CountAsync(p => p.TaxId == "11222333000181" && p.MergedIntoId == null, ct));
        }

        // History is written once, not on every run; counters continue after the legacy numbers.
        Assert.Equal((0, 4), (await db.ClientStatusChanges.CountAsync(ct), await db.MatterStatusChanges.CountAsync(ct)));
        Assert.Equal(106, await db.NextAsync("client", ct));
    }

    private static void AssertReport(PreloadReport report, bool created)
    {
        Assert.False(report.Ready); // the temporary codes block the Cutover
        foreach (var (entity, rows) in new[] { ("person", 13L), ("client", 7L), ("matter", 15L) }) // Persons of Clients, Payors and Professionals
        {
            var r = report.For(entity);
            Assert.Equal(created ? (rows, 0L) : (0L, rows), (r.Created, r.Updated));
        }
        Assert.Empty(report.For("person").Problems);
        Assert.Equal(["temporary-code:c-temp"], Findings(report.For("client").Problems));
        Assert.Equal(["temporary-code:m-8"], Findings(report.For("matter").Problems));
        Assert.Equal(
            ["invalid-tax-id:p-invalido", "missing-tax-id:p-semdoc", "possible-duplicate:p-acme", "possible-duplicate:p-acme-dup", "unknown-country:a-novo",
             "unknown-municipality:a-holding-c", "unknown-municipality:a-novo"],
            Findings(report.For("person").Issues));

        // Legacy cities matched to IBGE Municipalities (ADR-0032): counts only, per address and per legacy city.
        var totals = report.For("person").Totals;
        // By name: a-maria twice (its own Person's, and the copy filed under payor p-invalido) and a-dormant.
        Assert.Equal((2L, 1L, 3L, 2L),
            (totals["municipality:by-ibge-code"], totals["municipality:by-legacy-code"], totals["municipality:by-name"], totals["municipality:unmatched"]));
        Assert.Equal((3L, 1L), (totals["cities:matched"], totals["cities:unmatched"]));
        Assert.Equal(["client-group-not-found:c-maria", "close-date-inferred:c-dormant"], Findings(report.For("client").Issues));
        Assert.Equal(["close-date-inferred:m-13", "duplicate-title:m-4", "office-not-found:m-2"], Findings(report.For("matter").Issues));
        Assert.Equal(["branch-code:c-acme-01", "branch-code:c-acme-02"], Findings(report.For("client").Warnings));
        Assert.Equal(["tariffed-block-dropped:m-9"], Findings(report.For("matter").Warnings));
        Assert.Equal(5, report.For("client").Totals["status:Open"]);
    }

    /// <summary>
    /// Every run is stored in the Tenant with its summary (ADR-0028): the Readiness Scan in its own Tenant, both Pre-loads here,
    /// and the Migration Report reconciles every legacy row read.
    /// </summary>
    private static async Task AssertStoredRunsAsync(IServiceProvider services, CancellationToken ct)
    {
        await using (var dry = services.CreateTenantScope("preload_dry"))
        {
            var scan = Assert.Single(await dry.ServiceProvider.GetRequiredService<MigrationDbContext>().Runs.ToListAsync(ct));
            Assert.Equal((MigrationRunKind.ReadinessScan, false), (scan.Kind, scan.Ready));
            Assert.NotNull(scan.FinishedAt);
        }

        await using var scope = services.CreateTenantScope("preload");
        var report = await scope.ServiceProvider.GetRequiredService<MigrationReportService>().ReportAsync(ct);
        Assert.Equal([MigrationRunKind.PreLoad, MigrationRunKind.PreLoad], report.Runs.Select(r => r.Kind));
        var latest = report.Latest!;
        Assert.Equal(report.Runs[0].Id, latest.Id);
        Assert.False(latest.Ready); // the temporary codes block the Cutover
        Assert.Equal("not-ready", latest.AcceptBlockedBy);

        // Rows read = migrated + not migrated, per entity.
        var reconciliation = latest.Reconciliation.ToDictionary(r => r.Entity);
        Assert.Subset(reconciliation.Keys.ToHashSet(), new HashSet<string> { "client", "matter", "person" });
        // Periods, the Professional references (fields of migrated rows, step 205), the Matters' other reviewers and review routes, the
        // rates rebuilt from SISJURI's monthly rows, the valuation and Pre-bill Parity Runs (comparisons, no records) and SISJURI's groups of
        // Casos are not one record per legacy row, nor are the fixed-fee preferences (a few settings) the invoice series (a few per office) or the Payment Terms (per Client and Caso, then per arrangement).
        string[] rebuilt = ["professional-period", "client-professionals", "matter-professionals", "matter-reviewers", "matter-review-route", "rate-table-version", "matter-rate-terms", "rate-rule", "valuation-parity", "prebill-parity", "billing-group", "fixed-fee-setting", "billing-cap", "invoice-series", "payment-terms"];
        Assert.All(reconciliation.Values.Where(r => !rebuilt.Contains(r.Entity)), r => Assert.True(r.Balanced, r.Entity));
        Assert.All(rebuilt.Where(reconciliation.ContainsKey), e => Assert.Null(reconciliation[e].Balanced));
        if (reconciliation.TryGetValue("professional-period", out var periods))
        {
            Assert.Null(periods.Balanced); // rebuilt from the monthly history, not one per legacy row
        }
        Assert.Equal((8L, 0L, 7L, 1L), (reconciliation["client"].Read, reconciliation["client"].Created, reconciliation["client"].Updated, reconciliation["client"].NotMigrated));
        Assert.Equal((16L, 15L, 1L), (reconciliation["matter"].Read, reconciliation["matter"].Updated, reconciliation["matter"].NotMigrated));
        Assert.Equal(5, reconciliation["client"].Totals["status:Open"]);

        // Per legacy table, every row read is in the archive.
        var tables = latest.LegacyTables.ToDictionary(t => t.Table);
        Assert.All(tables.Values, t => Assert.True(t.Balanced, t.Table));
        Assert.Equal((16L, 16L), (tables["LDESK.CAD_CASO"].Rows, tables["LDESK.CAD_CASO"].Unchanged));
        Assert.Contains("CODIGO", tables["LDESK.CAD_CLIENTE"].MappedColumns);
        Assert.Contains("ID_PROFISSIONAL_RESP", tables["LDESK.CAD_CLIENTE"].MappedColumns); // step 205
        Assert.Contains("ID_MOEDA", tables["LDESK.CAD_CLIENTE"].ArchivedOnlyColumns);

        // Problems with their legacy IDs, Data Issues and Intentional Divergences by code: no names, no values (ADR-0025).
        // Legal's own problems; m-8's time entry is refused by the Time Entries step for the same reason (time-entry:matter-not-migrated).
        Assert.Equal(["client:temporary-code:c-temp", "matter:temporary-code:m-8"],
            latest.Problems.Where(p => p.Entity is "client" or "matter").SelectMany(p => p.LegacyIds.Select(id => $"{p.Entity}:{p.Code}:{id}")).Order(StringComparer.Ordinal));
        Assert.Equal(2, latest.DataIssues.Single(i => i.Entity == "person" && i.Code == "possible-duplicate").Count);
        Assert.Subset(
            latest.Divergences.Select(d => $"{d.Entity}:{d.Code}:{d.DecidedIn}").ToHashSet(),
            new HashSet<string> { "archive:table-not-in-this-database:adr-0030", "client:branch-code:spec:clients-matters", "matter:tariffed-block-dropped:spec:clients-matters" });
        Assert.All(latest.Divergences, d => Assert.NotNull(d.DecidedIn)); // every warning is catalogued
        Assert.Equal(2, latest.Divergences.Single(d => d.Code == "branch-code").Count);
    }

    private static IEnumerable<string> Findings(IEnumerable<Finding> findings) =>
        findings.Select(f => $"{f.Code}:{f.LegacyId}").Order(StringComparer.Ordinal);
}
