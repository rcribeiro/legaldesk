using LegalDesk.Host.Migration;
using LegalDesk.Platform.Migration.Application;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Migration.Domain;
using LegalDesk.Platform.Migration.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>Which run's Migration Report can be signed, and what a run that stops part-way leaves (ADR-0028). No legacy database needed.</summary>
public sealed class MigrationRunTests(DatabaseFixture database)
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 29, 3, 0, 0, TimeSpan.Zero);

    private static MigrationRun Run(string kind, int minutes, bool finished = true, bool? ready = true) => new()
    {
        Id = Guid.NewGuid(),
        Kind = kind,
        StartedAt = T0.AddMinutes(minutes),
        FinishedAt = finished ? T0.AddMinutes(minutes + 1) : null,
        Ready = finished ? ready : null,
    };

    [Fact]
    public void Only_the_latest_finished_ready_migration_run_can_be_signed_once()
    {
        var scan = Run(MigrationRunKind.ReadinessScan, 0);
        var archive = Run(MigrationRunKind.ArchiveOnly, 1, ready: null);
        var blocked = Run(MigrationRunKind.PreLoad, 2, ready: false);
        var older = Run(MigrationRunKind.PreLoad, 3);
        var latest = Run(MigrationRunKind.PreLoad, 4);
        var laterScan = Run(MigrationRunKind.ReadinessScan, 5); // a scan writes nothing: it doesn't make a Pre-load stale
        List<MigrationRun> runs = [scan, archive, blocked, older, latest, laterScan];

        Assert.Null(MigrationReportService.BlockedBy(latest, runs, null));
        Assert.Equal("readiness-scan", MigrationReportService.BlockedBy(scan, runs, null));
        Assert.Equal("not-a-migration", MigrationReportService.BlockedBy(archive, runs, null));
        Assert.Equal("not-ready", MigrationReportService.BlockedBy(blocked, runs, null));
        Assert.Equal("newer-run", MigrationReportService.BlockedBy(older, runs, null));
        Assert.Equal("already-accepted", MigrationReportService.BlockedBy(latest, runs,
            new MigrationReportAcceptance { RunId = latest.Id, AcceptedBy = "ana.admin", SignerName = "Ana" }));

        // A newer Pre-load that is running, or stopped part-way, has already rewritten data.
        var running = Run(MigrationRunKind.PreLoad, 6, finished: false);
        Assert.Equal("run-in-progress", MigrationReportService.BlockedBy(latest, [.. runs, running], null));
        Assert.Equal("unfinished", MigrationReportService.BlockedBy(running, [.. runs, running], null));

        // Ready unknown (never finished properly) is not ready.
        var odd = Run(MigrationRunKind.Delta, 7, ready: null);
        Assert.Equal("not-ready", MigrationReportService.BlockedBy(odd, [odd], null));
    }

    [Fact]
    public async Task A_run_that_stops_part_way_stays_unfinished_and_is_never_the_latest_report()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = PreloadRunner.BuildServices(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }).Build(), s => s.AddScoped<IPreloadStep, FailingStep>()); // no object storage: the failing step runs before anything uses it

        // The failing step runs first, so the (unreachable) legacy database is never contacted.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PreloadRunner.RunAsync(services, "run_fails", "Failing run", "Data Source=legacy.invalid:1521/NONE", "LDESK", dryRun: false, ct));

        await using var scope = services.CreateTenantScope("run_fails");
        var run = await scope.ServiceProvider.GetRequiredService<MigrationDbContext>().Runs.SingleAsync(ct);
        Assert.Equal((MigrationRunKind.PreLoad, (DateTimeOffset?)null, (bool?)null, "{}"), (run.Kind, run.FinishedAt, run.Ready, run.Summary));
        var report = await scope.ServiceProvider.GetRequiredService<MigrationReportService>().ReportAsync(ct);
        Assert.Null(report.Latest);
        Assert.Equal(run.Id, Assert.Single(report.Runs).Id);
    }

    private sealed class FailingStep : IPreloadStep
    {
        public string Name => "test.failing";

        public int Order => -1;

        public Task RunAsync(PreloadContext context, CancellationToken cancellationToken) => throw new InvalidOperationException("Stopped part-way.");
    }
}
