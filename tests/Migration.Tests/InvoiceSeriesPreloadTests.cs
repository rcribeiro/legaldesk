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
/// Client; reserved ranges come over (an invalid one is reported, an overlapping one loaded and reported); with foreign currency and
/// expenses both apart, the highest band stops below SISJURI's foreign-currency expense band; a re-run never lowers a next number
/// and keeps a ceiling a Tenant Admin set. Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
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
        Assert.Contains(entity.Warnings, w => w.Code == "legacy-number-in-reserved-range" && w.LegacyId == "2");
        Assert.Contains(entity.Warnings, w => w.Code == "foreign-expenses-band-not-mapped" && w.LegacyId == "2");
        Assert.Contains(entity.Warnings, w => w.Code == "reserved-range-invalid" && w.LegacyId == "2/9700/9600");
        Assert.Single(entity.Warnings, w => w.Code == "reserved-range-overlap" && w.LegacyId == "2/9590/9610");
        Assert.Single(entity.Warnings, w => w.Code == "legacy-invoice-future-dated" && w.LegacyId == "2");
        Assert.Single(entity.Warnings, w => w.Code == "legacy-month-closing-dates" && w.LegacyId == "UTILFECHAMENTOFAT");
        Assert.DoesNotContain(entity.Warnings, w => w.Code == "series-overlap" && w.LegacyId.StartsWith("2/", StringComparison.Ordinal));

        // The Readiness Scan warns the same, before anything is loaded.
        var scan = await PreloadRunner.RunAsync(services, "series_scan", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: true, ct);
        Assert.Single(scan.Entities["invoice-series"].Warnings, w => w.Code == "legacy-month-closing-dates" && w.LegacyId == "UTILFECHAMENTOFAT");

        // Office 2's series only (07-invoice-numbering-synthetic.sql): other synthetic files number office 1 for their own steps.
        async Task<List<InvoiceNumberingSeries>> SeriesAsync()
        {
            await using var tenant = services.CreateTenantScope("series_preload");
            return await tenant.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeries.AsNoTracking().Include(s => s.Reserved)
                .Where(s => s.LegacyKey != null && s.LegacyKey.StartsWith("sisjuri:2/")).ToListAsync(ct);
        }

        var series = await SeriesAsync();
        var standard = series.Single(s => s.Document == SeriesDocument.Invoice && s.Kind == SeriesKind.Standard);
        var foreign = series.Single(s => s.Document == SeriesDocument.Invoice && s.Kind == SeriesKind.ForeignCurrency);
        var expenses = series.Single(s => s.Document == SeriesDocument.Invoice && s.Kind == SeriesKind.ExpensesOnly);
        var draft = series.Single(s => s.Document == SeriesDocument.Draft);
        Assert.Equal(4, series.Count);

        // 9550 lies in the reserved 9500-9599 (issued by hand): the next standard number follows 7007, the last outside it.
        Assert.Equal((1L, 499_999L, 7007L, 7008L), (standard.FirstNumber, standard.LastNumber!.Value, standard.HighestIssued!.Value, standard.NextNumber));
        Assert.Equal([(9500L, 9599L), (9590L, 9610L)], standard.Reserved.OrderBy(r => r.From).Select(r => (r.From, r.To)));
        Assert.Equal((500_000L, 899_999L, (long?)null, 500_000L), (expenses.FirstNumber, expenses.LastNumber!.Value, expenses.HighestIssued, expenses.NextNumber));
        // 1400005 is a foreign-currency expense-only invoice (from 500000 + 900000): the foreign-currency series stops at 1399999.
        Assert.Equal((900_000L, 1_399_999L, 900_120L, 900_121L), (foreign.FirstNumber, foreign.LastNumber!.Value, foreign.HighestIssued!.Value, foreign.NextNumber));
        Assert.Empty(foreign.Reserved);
        Assert.Equal((812L, 813L), (draft.HighestIssued!.Value, draft.NextNumber)); // 900 is a proof copy
        // The latest day each band issued on, never the future-dated 9551 (2099): the platform's first Invoice is never dated before it.
        Assert.Equal(new DateOnly(2025, 2, 10), standard.LastIssueDate);
        Assert.Equal(new DateOnly(2025, 2, 11), foreign.LastIssueDate);
        Assert.Null(expenses.LastIssueDate);
        Assert.Null(draft.LastIssueDate); // RCR.FATURAMINUTA keeps no issue date the step reads
        Assert.All(series, s => Assert.NotNull(s.LegacyKey));

        // A Tenant Admin moved the standard series up and lowered its ceiling (with its history line, as the service writes it); a
        // re-run (or the Cutover's delta) keeps the higher number and the Admin's ceiling, and adds nothing.
        await using (var tenant = services.CreateTenantScope("series_preload"))
        {
            var db = tenant.ServiceProvider.GetRequiredService<BillingDbContext>();
            var row = await db.InvoiceSeries.SingleAsync(s => s.Id == standard.Id, ct);
            var changes = row.Change(10_000, 400_000, "SP-", active: true, "test", DateTimeOffset.UtcNow);
            db.InvoiceSeriesChanges.Add(InvoiceSeriesChange.Of(row.Id, "changed", string.Join("; ", changes), "test", DateTimeOffset.UtcNow));
            // And added a fees-only series inside the standard one's range (300000-350000 within 10000-400000): the re-run reports it.
            db.InvoiceSeries.Add(InvoiceNumberingSeries.Create(row.OfficeId, SeriesDocument.Invoice, SeriesKind.FeesOnly, 300_000, 350_000, null, "test", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(ct);
            // A series loaded before the last legacy invoice: the re-run raises its last issue date, with a history line.
            await db.InvoiceSeries.Where(s => s.Id == foreign.Id).ExecuteUpdateAsync(u => u.SetProperty(s => s.LastIssueDate, (DateOnly?)new DateOnly(2025, 1, 2)), ct);
        }

        var rerun = await PreloadRunner.RunAsync(services, "series_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        // The overlap is loaded as it is and reported once, by office code and kinds only (ADR-0025; invoices.md §6.6).
        var overlap = Assert.Single(rerun.Entities["invoice-series"].Warnings, w => w.Code == "series-overlap" && w.LegacyId.StartsWith("2/", StringComparison.Ordinal));
        Assert.Contains("Standard", overlap.LegacyId, StringComparison.Ordinal);
        Assert.Contains("FeesOnly", overlap.LegacyId, StringComparison.Ordinal);
        var again = await SeriesAsync();
        Assert.Equal(4, again.Count);
        var standardAgain = again.Single(s => s.Id == standard.Id);
        Assert.Equal((10_000L, "SP-", 400_000L), (standardAgain.NextNumber, standardAgain.Prefix, standardAgain.LastNumber!.Value));
        Assert.Equal(2, standardAgain.Reserved.Count);
        Assert.Equal(813L, again.Single(s => s.Id == draft.Id).NextNumber);
        Assert.Equal(new DateOnly(2025, 2, 10), standardAgain.LastIssueDate);
        Assert.Equal(new DateOnly(2025, 2, 11), again.Single(s => s.Id == foreign.Id).LastIssueDate);
        await using (var tenant = services.CreateTenantScope("series_preload"))
        {
            var history = await tenant.ServiceProvider.GetRequiredService<BillingDbContext>().InvoiceSeriesChanges.AsNoTracking()
                .Where(c => c.SeriesId == foreign.Id && c.Action == "preloaded").Select(c => c.Detail).ToListAsync(ct);
            Assert.Contains("last issue date 2025-01-02 → 2025-02-11", history);
        }
    }
}
