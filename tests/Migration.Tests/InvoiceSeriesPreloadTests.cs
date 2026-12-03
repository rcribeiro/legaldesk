using LegalDesk.Host.Migration;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of SISJURI's invoice numbering (docs/specs/invoices.md §6.3, example 20) from the synthetic database
/// (infra/legacy-oracle/init/07-invoice-numbering-synthetic.sql): per office, the standard series continues after the last invoice
/// outside the reserved ranges, the foreign-currency band after its own last, the draft series after the last draft sent to the
/// Client; reserved ranges come over; a re-run never lowers a next number. Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class InvoiceSeriesPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_continues_each_series_after_the_legacy_numbers_and_never_lowers_them()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);
        var report = await PreloadRunner.RunAsync(services, "series_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var entity = report.Entities["invoice-series"];
        Assert.Empty(entity.Problems);
        Assert.Contains(entity.Warnings, w => w.Code == "legacy-number-in-reserved-range" && w.LegacyId == "1");

        async Task<List<InvoiceNumberingSeries>> SeriesAsync()
        {
            await using var tenant = services.CreateTenantScope("series_preload");
            return await tenant.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeries.AsNoTracking().Include(s => s.Reserved).ToListAsync(ct);
        }

        var series = await SeriesAsync();
        var standard = series.Single(s => s.Document == SeriesDocument.Invoice && s.Kind == SeriesKind.Standard);
        var foreign = series.Single(s => s.Document == SeriesDocument.Invoice && s.Kind == SeriesKind.ForeignCurrency);
        var draft = series.Single(s => s.Document == SeriesDocument.Draft);
        Assert.Equal(3, series.Count);

        // 9550 lies in the reserved 9500-9599 (issued by hand): the next standard number follows 9007, the last outside it.
        Assert.Equal((1L, 899_999L, 9007L, 9008L), (standard.FirstNumber, standard.LastNumber!.Value, standard.HighestIssued!.Value, standard.NextNumber));
        Assert.Equal([(9500L, 9599L)], standard.Reserved.Select(r => (r.From, r.To)));
        Assert.Equal((900_000L, (long?)null, 900_120L, 900_121L), (foreign.FirstNumber, foreign.LastNumber, foreign.HighestIssued!.Value, foreign.NextNumber));
        Assert.Empty(foreign.Reserved);
        Assert.Equal((812L, 813L), (draft.HighestIssued!.Value, draft.NextNumber)); // 900 is a proof copy
        Assert.All(series, s => Assert.NotNull(s.LegacyKey));

        // A Tenant Admin moved the standard series up; a re-run (or the Cutover's delta) keeps the higher number and adds nothing.
        await using (var tenant = services.CreateTenantScope("series_preload"))
        {
            var db = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
            var row = await db.InvoiceSeries.SingleAsync(s => s.Id == standard.Id, ct);
            row.Change(10_000, row.LastNumber, "SP-", active: true, "test", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(ct);
        }

        await PreloadRunner.RunAsync(services, "series_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var again = await SeriesAsync();
        Assert.Equal(3, again.Count);
        var standardAgain = again.Single(s => s.Id == standard.Id);
        Assert.Equal((10_000L, "SP-"), (standardAgain.NextNumber, standardAgain.Prefix));
        Assert.Single(standardAgain.Reserved);
        Assert.Equal(813L, again.Single(s => s.Id == draft.Id).NextNumber);
    }
}
