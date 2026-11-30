using LegalDesk.Host.Migration;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of LegalDesk 12's holidays (CAD_FERIADO) as Firm Holidays (ADR-0042), from the synthetic legacy database.
/// Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class FirmHolidaysPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_maps_holidays_one_per_day_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var first = await PreloadRunner.RunAsync(services, "hol_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var second = await PreloadRunner.RunAsync(services, "hol_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        foreach (var (report, created, updated) in new[] { (first, 4L, 0L), (second, 0L, 4L) })
        {
            var holidays = report.For("firm-holiday");
            Assert.Equal((5L, created, updated, 1L), (holidays.Read, holidays.Created, holidays.Updated, holidays.Merged)); // reconciles row for row
            Assert.Empty(holidays.Problems);
            Assert.Equal(
                ["holiday-same-day:fer-4", "office-holiday-tenant-wide:fer-5"],
                holidays.Warnings.Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
        }

        await using var tenant = services.CreateTenantScope("hol_preload");
        var saved = await tenant.ServiceProvider.GetRequiredService<CalendarDbContext>().FirmHolidays.AsNoTracking().ToListAsync(ct);
        Assert.Equal(
            [("fer-1", "2000-01-01", true), ("fer-2", "2000-12-25", true), ("fer-3", "2027-02-08", false), ("fer-5", "2000-01-25", true)],
            saved.OrderBy(h => h.LegacyId, StringComparer.Ordinal).Select(h => (h.LegacyId!, h.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), h.EveryYear)));
        Assert.All(saved, h => Assert.Equal("ldesk.cad_feriado", h.LegacySource));
    }
}
