using LegalDesk.Host.Migration;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of LegalDesk 12's offices, practice areas and sub-areas, legal groups and company groups as Reference Lists
/// (docs/specs/pilot-fields.md §5), from the synthetic legacy database. Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class ReferenceListsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_maps_the_reference_lists_as_they_are_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var first = await PreloadRunner.RunAsync(services, "ref_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var second = await PreloadRunner.RunAsync(services, "ref_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        foreach (var (report, created) in new[] { (first, true), (second, false) })
        {
            foreach (var (entity, rows) in new[] { ("office", 3L), ("practice-area", 2L), ("practice-group", 1L), ("client-group", 3L) })
            {
                var r = report.For(entity);
                Assert.Equal((rows, created ? rows : 0L, created ? 0L : rows), (r.Read, r.Created, r.Updated));
                Assert.Empty(r.Problems);
            }

            var subareas = report.For("practice-subarea");
            Assert.Equal((3L, created ? 2L : 0L, created ? 0L : 2L), (subareas.Read, subareas.Created, subareas.Updated));
            Assert.Equal(["subarea-without-area:sub-orfa"], subareas.Problems.Select(p => $"{p.Code}:{p.LegacyId}"));
            Assert.Equal(2, report.For("office").Totals["active:yes"]);
            Assert.Equal(1, report.For("client-group").Totals["duplicate:name"]); // ge-2 and ge-3 differ only by case and accents
        }

        // A Tenant Admin's change survives a later run: the migration never loses the customer's work.
        await using (var edit = services.CreateTenantScope("ref_preload"))
        {
            var lists = edit.ServiceProvider.GetRequiredService<LegalDesk.Modules.Legal.Application.ReferenceListService>();
            var rj = await edit.ServiceProvider.GetRequiredService<LegalDbContext>().Offices.AsNoTracking().SingleAsync(o => o.LegacyId == "esc-rj", ct);
            var changed = await lists.UpdateAsync<LegalDesk.Modules.Legal.Domain.Office>(rj.Id, rj.Version,
                new("RJ", "Unidade Carioca (renomeada)", "Rio office", null, Active: false), null, new("ana.admin", ["tenant-admin"]), ct);
            Assert.NotNull(changed.Value);
        }

        var third = await PreloadRunner.RunAsync(services, "ref_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal(1, third.For("office").Totals["kept:changed-by-tenant"]);

        Assert.Contains("SIGLA", first.LegacyTables["LDESK.CAD_ESCRITORIO"].MappedColumns);
        Assert.Contains("ID_EMPRESA", first.LegacyTables["LDESK.CAD_ESCRITORIO"].ArchivedOnlyColumns);

        await using var tenant = services.CreateTenantScope("ref_preload");
        var db = tenant.ServiceProvider.GetRequiredService<LegalDbContext>();
        var offices = await db.Offices.AsNoTracking().OrderBy(o => o.LegacyId).ToListAsync(ct);
        Assert.Equal(
            [("esc-2", "003", "Unidade Fictícia Antiga", false), ("esc-rj", "RJ", "Unidade Carioca (renomeada)", false), ("esc-sp", "SP", "Unidade Fictícia Paulista", true)],
            offices.Select(o => (o.LegacyId!, o.Code!, o.Name, o.Active)));
        // Offices keep their place (ADR-0054 §2): SP's city by its IBGE code, RJ's by name and UF; the old Office's city is no
        // Municipality, so it has none and a Data Issue holds the legacy city.
        Assert.Equal([(null, "BR"), ("3304557", "BR"), ("3550308", "BR")], offices.Select(o => (o.MunicipalityCode, o.CountryCode)));
        Assert.Equal(1, first.For("office").Totals["location:none"]);
        var issues = tenant.ServiceProvider.GetRequiredService<LegalDesk.Platform.DataIssues.Contracts.IDataIssues>();
        var old = offices.Single(o => o.LegacyId == "esc-2");
        Assert.Equal(["office-municipality-not-found"], (await issues.ForRecordAsync("office", old.Id, ct)).Select(i => i.Code));
        var areas = await db.PracticeAreas.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.LegacyId, ct);
        var subarea = await db.PracticeSubareas.AsNoTracking().SingleAsync(s => s.LegacyId == "sub-trab-cons", ct);
        Assert.Equal(("CONS", "area-trab"), (subarea.Code, areas[subarea.PracticeAreaId]));
        var groups = await db.ClientGroups.AsNoTracking().OrderBy(g => g.LegacyId).Select(g => new { g.Code, g.Active }).ToListAsync(ct);
        Assert.Equal([("GE1", true), ((string?)null, true), ((string?)null, true)], groups.Select(g => (g.Code, g.Active)));
    }
}
