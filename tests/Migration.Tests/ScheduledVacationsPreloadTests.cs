using LegalDesk.Host.Migration;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// Approved LegalDesk 12 vacations whose entries weren't created yet become Scheduled Vacations with their entries
/// (docs/specs/timesheet-productivity.md §6). Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class ScheduledVacationsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task An_approved_vacation_not_yet_recorded_is_scheduled_with_its_entries_once()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var first = (await PreloadRunner.RunAsync(services, "vacation_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct)).For("scheduled-vacation");
        Assert.Equal((1L, 1L), (first.Read, first.Created)); // af-1 only: af-2 is finished, af-3 still in approval
        var second = (await PreloadRunner.RunAsync(services, "vacation_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct)).For("scheduled-vacation");
        Assert.Equal((0L, 1L), (second.Created, second.Updated));

        await using var tenant = services.CreateTenantScope("vacation_preload");
        var db = tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var vacation = await db.ScheduledVacations.AsNoTracking().SingleAsync(ct);
        Assert.Equal(("af-1", new DateOnly(2030, 3, 4), new DateOnly(2030, 3, 8)), (vacation.LegacyId, vacation.From, vacation.To));
        var entries = await db.TimeEntries.AsNoTracking().Where(e => e.ScheduledVacationId == vacation.Id).ToListAsync(ct);
        Assert.Equal(5 - first.Issues.Count, entries.Count); // Monday to Friday, less any day refused (raised as a Data Issue)
        Assert.All(entries, e => Assert.Equal("Férias fictícias", e.Narrative));
    }
}
