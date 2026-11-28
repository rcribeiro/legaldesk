using LegalDesk.Host.Migration;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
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
        Assert.Equal(6, dryRun.For("client").Created);
        await using (var scope = services.CreateTenantScope("preload_dry"))
        {
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<LegalDbContext>().Clients.CountAsync(ct));
        }

        var first = await PreloadRunner.RunAsync(services, "preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        AssertReport(first, created: true);
        var second = await PreloadRunner.RunAsync(services, "preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        AssertReport(second, created: false);

        await using var tenant = services.CreateTenantScope("preload");
        var db = tenant.ServiceProvider.GetRequiredService<LegalDbContext>();
        Assert.Equal(["100-01", "100-02", "101", "102", "103", "104"], await db.Clients.OrderBy(c => c.Code).Select(c => c.Code).ToListAsync(ct));
        var globex = await db.Clients.SingleAsync(c => c.LegacyId == "c-globex", ct);
        Assert.Equal((OpenStatus.Closed, new DateOnly(2023, 12, 31)), (globex.Status, globex.ClosedOn!.Value));

        var matters = await db.Matters.ToDictionaryAsync(m => m.LegacyId!, ct);
        Assert.Equal("CONSULTORIA TRABALHISTA (0004)", matters["m-4"].Title);
        Assert.Equal(matters["m-2"].Id, matters["m-3"].ParentMatterId);
        Assert.True(matters["m-2"].TimeEntriesBlocked);
        var holding = await db.Persons.SingleAsync(p => p.LegacyId == "p-holding", ct);
        Assert.Equal(holding.Id, Assert.Single(matters["m-2"].Payors).PersonId); // paid by another Person
        var mariaPerson = await db.Clients.Where(c => c.Id == matters["m-9"].ClientId).Select(c => c.PersonId).SingleAsync(ct);
        Assert.Equal(mariaPerson, Assert.Single(matters["m-9"].Payors).PersonId); // invalid payor → the Client

        // Duplicate CNPJ rows are one Person; the duplicate's address comes along and is the Payor's contact.
        var acme = await db.Persons.SingleAsync(p => p.LegacyId == "p-acme", ct);
        var m10Payor = Assert.Single(matters["m-10"].Payors);
        Assert.Equal(acme.Id, m10Payor.PersonId);
        Assert.Equal(acme.Addresses.Single(a => a.LegacyId == "a-acme-dup").Id, m10Payor.AddressId);
        Assert.False(await db.Persons.AnyAsync(p => p.LegacyId == "p-acme-dup", ct));
        // Closed without a date: its last Matter's close date. A billing address filed under a contact Person moves to the payor.
        var dormant = await db.Clients.SingleAsync(c => c.LegacyId == "c-dormant", ct);
        Assert.Equal((OpenStatus.Closed, new DateOnly(2022, 8, 15)), (dormant.Status, dormant.ClosedOn!.Value));
        var m12Payor = Assert.Single(matters["m-12"].Payors);
        Assert.Equal((holding.Id, holding.Addresses.Single(a => a.LegacyId == "a-holding-c").Id), (m12Payor.PersonId, m12Payor.AddressId));
        Assert.False(await db.Persons.AnyAsync(p => p.LegacyId == "p-holding-c", ct)); // the stand-in contact is not a Person here

        // History is written once, not on every run; counters continue after the legacy numbers.
        Assert.Equal(3, await db.StatusChanges.CountAsync(ct));
        Assert.Equal(105, await db.NextAsync("client", ct));
    }

    private static void AssertReport(PreloadReport report, bool created)
    {
        Assert.False(report.Ready);
        foreach (var (entity, rows) in new[] { ("person", 6L), ("client", 6L), ("matter", 11L) })
        {
            var r = report.For(entity);
            Assert.Equal(created ? (rows, 0L) : (0L, rows), (r.Created, r.Updated));
        }
        Assert.Equal(["invalid-tax-id:p-invalido", "required-tax-id:p-semdoc"], Findings(report.For("person").Problems));
        Assert.Contains("merged-duplicate-tax-id:p-acme-dup", Findings(report.For("person").Warnings));
        Assert.Equal(["person-not-migrated:c-semdoc", "temporary-code:c-temp"], Findings(report.For("client").Problems));
        Assert.Equal(["branch-code:c-acme-01", "branch-code:c-acme-02", "close-date-inferred:c-dormant"], Findings(report.For("client").Warnings));
        Assert.Equal(["temporary-code:m-8"], Findings(report.For("matter").Problems));
        Assert.Equal(["duplicate-title:m-4", "payor-fallback-to-client:m-9", "tariffed-block-dropped:m-9"], Findings(report.For("matter").Warnings));
        Assert.Equal(4, report.For("client").Totals["status:Open"]);
        // Names and tax IDs stay in the local details, never in the findings.
        Assert.Equal("Empresa Sem Documento Ltda; ", report.For("person").LocalDetails[new Finding("required-tax-id", "p-semdoc")]);
    }

    private static IEnumerable<string> Findings(IEnumerable<Finding> findings) =>
        findings.Select(f => $"{f.Code}:{f.LegacyId}").Order(StringComparer.Ordinal);
}
