using LegalDesk.Host.Migration;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of LegalDesk 12 timers from the synthetic database (docs/specs/timesheet-productivity.md §6). Runs when
/// LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class TimersPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_brings_timers_paused_with_their_draft_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        var first = await PreloadRunner.RunAsync(services, "timer_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        var report = first.For("timer");
        Assert.Equal((4L, 3L), (report.Read, report.Created));
        Assert.Contains(report.Warnings, w => w.Code == "timer-professional-not-migrated" && w.LegacyId == "tm-3");
        Assert.Contains(report.Warnings, w => w.Code == "timer-was-running" && w.LegacyId == "tm-2");
        Assert.Contains(report.Warnings, w => w.Code == "timer-draft-unmapped" && w.LegacyId == "tm-2");

        var second = await PreloadRunner.RunAsync(services, "timer_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        Assert.Equal((0L, 3L), (second.For("timer").Created, second.For("timer").Updated));

        await using var tenant = services.CreateTenantScope("timer_preload");
        var timers = await tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Timers.AsNoTracking().OrderBy(t => t.LegacyId).ToListAsync(ct);
        Assert.Equal(["tm-1", "tm-2", "tm-4"], timers.Select(t => t.LegacyId));
        var paused = timers[0];
        Assert.Equal((1500L, "Ligação fictícia", "Reunião fictícia", new DateOnly(2025, 2, 3)), (paused.ElapsedSeconds, paused.Title, paused.Narrative, paused.WorkedOn));
        Assert.NotNull(paused.MatterId);
        Assert.NotNull(paused.ActivityTypeId);
        Assert.All(timers, t => Assert.Null(t.RunningSince)); // never running after a migration
        Assert.True(timers[1].ElapsedSeconds >= 60 && timers[1].MatterId is null);
        // The instants keep their offset (SYS_EXTRACT_UTC): 01:30 in Brasília is 5 February there, not the 4th.
        Assert.Equal((new DateOnly(2025, 2, 5), 120L), (timers[2].WorkedOn, timers[2].ElapsedSeconds));
        Assert.Equal(new DateTimeOffset(2025, 2, 5, 4, 30, 0, TimeSpan.Zero), timers[2].CreatedAt);
    }
}
