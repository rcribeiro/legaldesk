using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Billing.Preload;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The SISJURI side of the arrangements Pre-load (docs/specs/billing-arrangements.md §8): groups of Casos, their Payors, invoice
/// copies, groupings of services and expenses and Matter discounts, on the synthetic RCR tables (02-rcr-arrangements-synthetic.sql).
/// Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
// Lowers the static page size while it runs, so never beside the other tests that change shared legacy state.
[Collection("Legacy writes")]
public sealed class SisjuriArrangementsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Sisjuri_groups_become_arrangements_with_the_mothers_settings_and_every_difference_is_a_Data_Issue()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // Readiness Scan: groups and findings from the legacy alone.
        var scan = await PreloadRunner.RunAsync(services, "sg_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
        var scanned = scan.For("billing-group");
        Assert.Equal((7L, 1L, 2L, 1L, 1L, 1L), (scanned.Read, scanned.Totals.GetValueOrDefault("groupsToCreate"), scanned.Totals.GetValueOrDefault("casosAlone"),
            scanned.Totals.GetValueOrDefault("casosWithoutMatter"), scanned.Totals.GetValueOrDefault("casosWithAmbiguousMatter"), scanned.Totals.GetValueOrDefault("casosInLegacyRules")));
        Assert.Contains(scanned.Issues, i => i.Code == "arrangement-member-differs" && i.LegacyId == "103/2");

        // One Client per batch, so batches are crossed; then a re-run that finds everything by legacy key and moves nothing.
        BillingArrangementsPreload.CasosPerBatch = 1;
        try
        {
            await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        }
        finally
        {
            BillingArrangementsPreload.CasosPerBatch = 500;
        }

        var second = await PreloadRunner.RunAsync(services, "sg_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var again = second.For("billing-group");
        Assert.Equal((0L, 0L, 0L, 0L), (again.Created, again.Updated, again.Totals.GetValueOrDefault("coverageMoved"), again.Totals.GetValueOrDefault("coverageRemoved")));

        await using var tenant = services.CreateTenantScope("sg_preload");
        var legal = tenant.ServiceProvider.GetRequiredService<LegalDbContext>();
        var billing = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
        var matters = await legal.Matters.AsNoTracking().Where(m => m.LegacyId != null).ToDictionaryAsync(m => m.LegacyId!, m => m.Id, ct);
        var persons = await legal.Persons.AsNoTracking().Where(p => p.LegacyId != null).ToDictionaryAsync(p => p.LegacyId!, p => p.Id, ct);
        var feeTypes = await billing.FeeTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Code, ct);

        // The group of Casos 1 and 2 of client 103: one arrangement with the mother's settings, presented as one Matter under m-12.
        var group = await billing.Arrangements.AsNoTracking().Include(a => a.Coverage).SingleAsync(a => a.LegacySource == "ssjr.pasta", ct);
        Assert.Equal("103/1", group.LegacyId);
        Assert.Equal(("MISTO", "BRL", InvoicePresentation.AsOneMatter, (Guid?)matters["m-12"], true),
            (feeTypes[group.FeeTypeId!.Value], group.Currency, group.Presentation, group.PresentedAsMatterId, group.Active));
        string Kinds(IEnumerable<BillingCoverage> coverage, string matter) =>
            string.Join(",", coverage.Where(c => c.MatterId == matters[matter]).Select(c => c.ItemKind.ToString()).Order(StringComparer.Ordinal));
        Assert.Equal("Expenses,Fees,Services,SuccessFees", Kinds(group.Coverage, "m-12"));
        Assert.Equal("Fees,Services,SuccessFees", Kinds(group.Coverage, "m-20")); // DESPESAS = 3: its expenses are not covered
        Assert.False(await billing.Coverage.AnyAsync(c => c.MatterId == matters["m-20"] && c.ItemKind == ItemKind.Expenses, ct));

        // Each Caso's DESCPADRAO is its Matter discount, on its fees row.
        Assert.Equal(10m, group.Coverage.Single(c => c.MatterId == matters["m-12"] && c.ItemKind == ItemKind.Fees).MatterDiscountPercent);
        Assert.Equal(5m, group.Coverage.Single(c => c.MatterId == matters["m-20"] && c.ItemKind == ItemKind.Fees).MatterDiscountPercent);

        // Payors from the mother's multipayer rows; the copy to address 1 (p-holding's) is a non-primary Invoice Contact of the first Payor.
        Assert.Equal([(persons["p-acme"], 60m), (persons["p-holding"], 40m)], group.Payors.OrderByDescending(p => p.Share).Select(p => (p.PersonId, p.Share)));
        var first = group.Payors.Single(p => p.PersonId == persons["p-acme"]);
        Assert.Equal([(persons["p-acme"], true), (persons["p-holding"], false)], first.Contacts.OrderBy(c => c.SortOrder).Select(c => (c.PersonId, c.IsPrimary)));

        // The grouped Matters' own arrangements bill nothing any more and are deactivated; their Payors stay as Legal's step left them.
        var own = await billing.Arrangements.AsNoTracking().Include(a => a.Coverage).Where(a => a.LegacySource == "ldesk.cad_caso").ToDictionaryAsync(a => a.LegacyId!, ct);
        Assert.Equal((false, 0), (own["m-12"].Active, own["m-12"].Coverage.Count));
        Assert.Equal((false, 0), (own["m-20"].Active, own["m-20"].Coverage.Count));

        // m-21 has Payors of its own, so SISJURI billed it alone: its own arrangement takes its settings: a flat fee without services,
        // expenses with its fees (its grouping names a Caso that doesn't exist), the Payor that came at its rounded share, no Matter
        // discount (150% refused).
        Assert.Equal("FIXO", feeTypes[own["m-21"].FeeTypeId!.Value]);
        Assert.Equal("Expenses,Fees,SuccessFees", Kinds(own["m-21"].Coverage, "m-21"));
        Assert.True(own["m-21"].Active);
        Assert.Equal([(persons["p-holding"], 33.33m)], own["m-21"].Payors.Select(p => (p.PersonId, p.Share)));
        Assert.Null(own["m-21"].Coverage.Single(c => c.ItemKind == ItemKind.Fees).MatterDiscountPercent);
        Assert.Equal(("HORA-LG", "USD"), (feeTypes[own["m-7"].FeeTypeId!.Value], own["m-7"].Currency));
        // m-4 is billed by a LegalDesk 12 rule, and Caso 1 of client 100 matches two Matters: SISJURI leaves them as they are.
        Assert.False(await billing.Coverage.AnyAsync(c => (c.MatterId == matters["m-4"] || c.MatterId == matters["m-1"]) && c.ArrangementId == group.Id, ct));

        // Data Issues on the Matters, with the legacy values: the group's on each member, a member's own on itself. The rules' sync
        // (which runs after) never resolves them.
        string[] sisjuri = ["arrangement-member-differs", "payor-repeated", "invoice-copy-not-migrated", "matter-discount-invalid", "payor-not-migrated", "payor-shares-not-100",
            "group-member-own-payors", "group-mother-not-migrated"];
        var issues = (await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .Where(i => i.Entity == "matter" && i.Status == LegalDesk.Platform.DataIssues.Contracts.DataIssueStatus.Open).ToListAsync(ct))
            .Where(i => i.LegacyId is "m-12" or "m-20" or "m-21" or "m-7" && sisjuri.Contains(i.Code)).ToList();
        Assert.Equal(
            [
                "arrangement-member-differs:m-20:MOEDA=USD", "group-member-own-payors:m-21:103/1, 103/3", "invoice-copy-not-migrated:m-12:103/9",
                "invoice-copy-not-migrated:m-20:103/9", "matter-discount-invalid:m-21:150", "payor-not-migrated:m-21:103/7", "payor-shares-not-100:m-21:33.333",
            ],
            issues.Select(i => $"{i.Code}:{i.LegacyId}:{i.LegacyValue}").Order(StringComparer.Ordinal));
    }
}
