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
    public async Task Pre_load_maps_holidays_per_Office_with_their_hours_and_codes_and_can_run_again()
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
        foreach (var (report, created, updated) in new[] { (first, 9L, 0L), (second, 0L, 9L) })
        {
            var holidays = report.For("firm-holiday");
            Assert.Equal((10L, created, updated, 1L), (holidays.Read, holidays.Created, holidays.Updated, holidays.Merged)); // reconciles row for row
            Assert.Empty(holidays.Problems);
            Assert.Equal(
                ["holiday-code-repeated:fer-7", "holiday-dated-on-yearly-day:fer-10", "holiday-same-day:fer-6", "holiday-type-mismatch:fer-8"],
                holidays.Warnings.Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));
        }

        // Every row keeps its Office (null: the whole firm), never merged across Offices (ADR-0054 §13).
        await using var tenant = services.CreateTenantScope("hol_preload");
        var saved = await tenant.ServiceProvider.GetRequiredService<CalendarDbContext>().FirmHolidays.AsNoTracking().ToListAsync(ct);
        var offices = await tenant.ServiceProvider.GetRequiredService<LegalDesk.Modules.Legal.Infrastructure.LegalDbContext>().Offices.AsNoTracking()
            .ToDictionaryAsync(o => o.Id, o => o.LegacyId!, ct);
        Assert.Equal(
            [
                ("fer-1", "2000-01-01", true, "firm", (string?)"CONF"), ("fer-10", "2024-12-25", false, "firm", null), ("fer-2", "2000-12-25", true, "firm", null), ("fer-3", "2027-02-08", false, "firm", null),
                ("fer-4", "2000-12-25", true, "esc-2", null), ("fer-5", "2000-01-25", true, "esc-2", null), ("fer-7", "2027-12-24", false, "esc-sp", null),
                ("fer-8", "2028-11-15", false, "firm", null), ("fer-9", "2028-12-31", false, "firm", "REV-FIC"),
            ],
            saved.OrderBy(h => h.LegacyId, StringComparer.Ordinal).Select(h => (h.LegacyId!, h.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                h.EveryYear, h.OfficeId is { } o ? offices[o] : "firm", h.Code)));
        Assert.All(saved, h => Assert.Equal(("ldesk.cad_feriado", LegalDesk.Platform.Calendar.Domain.HolidaySource.Preload), (h.LegacySource, h.Source)));
        var partial = saved.Single(h => h.LegacyId == "fer-7");
        Assert.Equal(4m, partial.HoursOff);
        Assert.True(saved.Single(h => h.LegacyId == "fer-3").CountsForDeadlines);

        // 24.004 hours rounds to 24.00, outside (0, 24): a whole day, with a Data Issue holding the legacy value.
        var reveillon = saved.Single(h => h.LegacyId == "fer-9");
        Assert.Null(reveillon.HoursOff);
        var issues = await tenant.ServiceProvider.GetRequiredService<LegalDesk.Platform.DataIssues.Contracts.IDataIssues>().ForRecordAsync("firm-holiday", reveillon.Id, ct);
        Assert.Equal(("holiday-hours-invalid", "24.004"), (Assert.Single(issues).Code, issues[0].LegacyValue));

        // The SP Office's calendar has its half day; the Tenant calendar doesn't.
        var calendars = await tenant.ServiceProvider.GetRequiredService<LegalDesk.Platform.Calendar.Contracts.IBusinessDays>().GetAllAsync(ct);
        var sp = offices.Single(o => o.Value == "esc-sp").Key;
        Assert.Equal(4m, calendars.For(sp).PartialHoursOff(new DateOnly(2027, 12, 24)));
        Assert.True(calendars.Tenant.IsBusinessDay(new DateOnly(2027, 12, 24)));
    }
}
