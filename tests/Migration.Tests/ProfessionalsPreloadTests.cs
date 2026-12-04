using LegalDesk.Host.Migration;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Infrastructure;
using LegalDesk.Platform.DataIssues.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Migration.Tests;

/// <summary>
/// The Pre-load of Categories and Professionals, with their Professional Periods, from the synthetic LegalDesk 12 database
/// (docs/specs/migration-professionals.md). Runs when LEGALDESK_TEST_LEGACY=1 (CI's Oracle job).
/// </summary>
public sealed class ProfessionalsPreloadTests(DatabaseFixture database, LegacyOracleFixture legacy, StorageFixture storage)
{
    [Fact]
    public async Task Pre_load_maps_Professionals_with_their_periods_and_can_run_again()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        await using var services = PreloadRunner.BuildServices(configuration);

        // The dry run (Readiness Scan) finds no problem although Legal wrote no Person yet.
        var dryRun = await PreloadRunner.RunAsync(services, "prof_dry", "Dry run", legacy.ConnectionString, "LDESK", dryRun: true, ct);
        Assert.Empty(dryRun.For("professional").Problems);
        Assert.Equal(6, dryRun.For("professional").Created);

        var first = await PreloadRunner.RunAsync(services, "prof_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        AssertReport(first, created: true);
        Dictionary<string, List<Guid>> periodIds;
        await using (var before = services.CreateTenantScope("prof_preload"))
        {
            periodIds = (await before.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Professionals.AsNoTracking().ToListAsync(ct))
                .ToDictionary(p => p.LegacyId!, p => p.Periods.Select(x => x.Id).ToList());
        }

        var second = await PreloadRunner.RunAsync(services, "prof_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        AssertReport(second, created: false);

        await using var tenant = services.CreateTenantScope("prof_preload");
        var db = tenant.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var categories = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.LegacyId!, ct);
        Assert.Equal(["ADV", "EST", "SOC"], categories.Values.Select(c => c.Code).Order(StringComparer.Ordinal));
        Assert.False(categories["cat-est"].Active);
        // LIMITE_HORAS 6 is a Daily Hour Limit of 360 minutes; null is no limit (ADR-0044).
        Assert.Equal([null, 360, null], categories.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => c.Value.DailyLimitMinutes));

        // Tenant Settings from the LegalDesk 12 preferences (ADR-0044), published once however often the Pre-load runs.
        var legal = tenant.ServiceProvider.GetRequiredService<LegalDbContext>();
        var settings = await tenant.ServiceProvider.GetRequiredService<ITenantSettings>().GetAsync(ct);
        Assert.Equal(6, settings.Integer("timeExpense.billingIncrementMinutes"));
        Assert.Equal((await legal.Clients.AsNoTracking().SingleAsync(c => c.LegacyId == "c-acme-01", ct)).Id, settings.Id("timeExpense.complementaryTimeClientId"));
        Assert.Equal((await legal.Matters.AsNoTracking().SingleAsync(m => m.LegacyId == "m-4", ct)).Id, settings.Id("timeExpense.vacationMatterId"));
        // The Cut-off from PERIODO_CORTE_* (ADR-0042): monthly with 1 business day at 12:00, weekly closing on Monday at 12:00.
        Assert.True(settings.Boolean("timeExpense.cutoff.monthly"));
        Assert.Equal((1L, "12:00"), (settings.Integer("timeExpense.cutoff.monthlyToleranceDays"), settings.Text("timeExpense.cutoff.monthlyToleranceTime")));
        Assert.Equal("monday", settings.Text("timeExpense.cutoff.weekly"));
        Assert.Equal((0L, "12:00"), (settings.Integer("timeExpense.cutoff.weeklyToleranceDays"), settings.Text("timeExpense.cutoff.weeklyToleranceTime")));
        Assert.Equal(0L, settings.Integer("timeExpense.cutoff.dayOfMonth")); // unset: off
        Assert.Equal(2L, settings.Integer("timeExpense.rejectedGraceDays")); // CORTE_FLUXO_REVISAO
        // The time entry settings and the Cut-off preferences; each step publishes once (with Legal's numbering and the
        // rates step's first-run rounding and the invoice preferences of billing.payment-terms, five versions), a rerun nothing.
        Assert.Equal((11L, 11L), (first.For("tenant-setting").Read, first.For("tenant-setting").Updated));
        Assert.Equal((11L, 11L), (second.For("tenant-setting").Read, second.For("tenant-setting").Updated));
        Assert.True(settings.Boolean("timeExpense.showProductiveTime")); // EXIBIR_TEMPO_PRODUTIVO_PREFAT = S
        Assert.Equal(5, await tenant.ServiceProvider.GetRequiredService<ConfigurationDbContext>().Versions.CountAsync(ct));
        // The Grace Window now applies with the monthly close too (LegalDesk 12 skipped it there).
        // LegalDesk 12 showed revised time to every timekeeper: a Permission per Profile now (access-by-permission §7).
        Assert.Equal(["billable-time-shown-to-timekeepers:TIMESHEET_EXIBIR_TEMPO_REVISADO", "cutoff-monthly-grace:CORTE_FLUXO_REVISAO"],
            first.For("tenant-setting").Warnings.Select(w => $"{w.Code}:{w.LegacyId}").Order(StringComparer.Ordinal));

        var professionals = await db.Professionals.AsNoTracking().ToDictionaryAsync(p => p.LegacyId!, ct);
        Assert.All(professionals, p => Assert.Equal(periodIds[p.Key], p.Value.Periods.Select(x => x.Id))); // a rerun keeps the periods' ids
        var persons = await tenant.ServiceProvider.GetRequiredService<LegalDbContext>().Persons.AsNoTracking()
            .Where(p => p.LegacyId != null).ToDictionaryAsync(p => p.LegacyId!, ct);

        // A partner promoted in 2020: two periods; the partner flag (not in the install's history) is the current one.
        var ana = professionals["prof-1"];
        Assert.Equal((persons["p-prof-ana"].Id, "AFA", "Ana", "SP100001", true), (ana.PersonId, ana.Initials, ana.DisplayName, ana.BarNumber, ana.Reviewer));
        Assert.Equal(
            [(new DateOnly(2015, 2, 1), categories["cat-adv"].Id, true, 8m), (new DateOnly(2020, 1, 1), categories["cat-soc"].Id, true, 8m)],
            ana.Periods.Select(p => (p.StartsOn, p.CategoryId, p.Partner, p.DailyHours)));
        Assert.Equal(categories["cat-adv"].Id, ana.PeriodFor(new DateOnly(2019, 12, 31)).CategoryId);

        // A gap is bridged by the earlier period; a change of office starts a period (docs/specs/pilot-fields.md §3); the
        // current hours and legal group start a new one.
        var bruno = professionals["prof-2"];
        var thisMonth = Professional.Month(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime));
        var offices = await legal.Offices.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.LegacyId!, ct);
        var groups = await legal.PracticeGroups.AsNoTracking().ToDictionaryAsync(g => g.Id, g => g.LegacyId!, ct);
        Assert.Equal(
            [(new DateOnly(2021, 5, 1), categories["cat-est"].Id, 6m, (string?)null, (string?)null), (new DateOnly(2022, 9, 1), categories["cat-adv"].Id, 8m, "esc-sp", null),
             (new DateOnly(2025, 1, 1), categories["cat-adv"].Id, 8m, "esc-rj", null), (thisMonth, categories["cat-adv"].Id, 7.5m, "esc-rj", "gj-1")],
            bruno.Periods.Select(p => (p.StartsOn, p.CategoryId, p.DailyHours, p.OfficeId is { } o ? offices[o] : null, p.PracticeGroupId is { } g ? groups[g] : null)));

        // A row nested inside another interrupts it; the outer row resumes the month after (no false gap).
        Assert.Equal(
            [(new DateOnly(2020, 1, 1), categories["cat-soc"].Id, 8m), (new DateOnly(2021, 3, 1), categories["cat-adv"].Id, 8m),
             (new DateOnly(2021, 6, 1), categories["cat-soc"].Id, 8m), (new DateOnly(2023, 1, 1), categories["cat-adv"].Id, 6m)],
            professionals["prof-6"].Periods.Select(p => (p.StartsOn, p.CategoryId, p.DailyHours)));

        // A Client's Person is also a Professional; a legacy end date means Inactive, with a history entry written once.
        var maria = professionals["prof-3"];
        Assert.Equal((persons["p-maria"].Id, ProfessionalStatus.Inactive, new DateOnly(2023, 6, 30)), (maria.PersonId, maria.Status, maria.LeftOn!.Value));
        Assert.Equal(new DateOnly(2019, 1, 1), Assert.Single(maria.Periods).StartsOn);
        Assert.Equal(2, await db.StatusChanges.CountAsync(ct)); // prof-3 and prof-4, not again on the second run
        // Any legacy end date means Inactive (LancamentoProfissionalInativo), even a future one, which is flagged.
        Assert.Equal((ProfessionalStatus.Inactive, new DateOnly(2099, 12, 31)), (professionals["prof-4"].Status, professionals["prof-4"].LeftOn!.Value));

        // Data Issues for the Tenant, raised once however often the Pre-load runs.
        var issues = await tenant.ServiceProvider.GetRequiredService<DataIssuesDbContext>().Issues.AsNoTracking()
            .Where(i => i.Entity == "professional").ToListAsync(ct);
        Assert.Equal(
            Expected,
            issues.Select(i => $"{i.Code}:{i.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal("2022-07..2022-08", issues.Single(i => i.Code == "history-gap").LegacyValue);
        Assert.Equal("AFA2", issues.Single(i => i.Code == "shared-person" && i.LegacyId == "prof-1").LegacyValue);
        Assert.Equal("2021-05", issues.Single(i => i.Code == "office-missing" && i.LegacyId == "prof-2").LegacyValue);
        Assert.Equal("2021-05; 2022-09; 2025-01", issues.Single(i => i.Code == "practice-group-missing" && i.LegacyId == "prof-2").LegacyValue);
        Assert.Equal("current; 2015-02; 2020-01", issues.Single(i => i.Code == "office-missing" && i.LegacyId == "prof-1").LegacyValue);
        Assert.Equal(4, professionals["prof-4"].OpenDataIssues);

        // Reactivated here but still inactive in the legacy system: the next run sets it back, and the history says so.
        await db.Professionals.Where(p => p.LegacyId == "prof-3").ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, ProfessionalStatus.Active).SetProperty(p => p.LeftOn, (DateOnly?)null), ct);
        await PreloadRunner.RunAsync(services, "prof_preload", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        await using var third = services.CreateTenantScope("prof_preload");
        var tdb = third.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        Assert.Equal(ProfessionalStatus.Inactive, (await tdb.Professionals.AsNoTracking().SingleAsync(p => p.LegacyId == "prof-3", ct)).Status);
        Assert.Equal(3, await tdb.StatusChanges.CountAsync(ct));
    }

    private static readonly string[] Expected =
    [
        "end-date-in-future:prof-4", "history-current-mismatch:prof-2", "history-gap:prof-2", "history-overlap:prof-6",
        // Every Professional Period needs an Office and a Practice Group (owner, 2026-12-01): one issue per Professional listing the
        // current value and the months without one (prof-2 has both today but not in its first history rows).
        "office-missing:prof-1", "office-missing:prof-2", "office-missing:prof-3", "office-missing:prof-4", "office-missing:prof-5", "office-missing:prof-6",
        "office-not-found:prof-6", "practice-group-missing:prof-1", "practice-group-missing:prof-2", "practice-group-missing:prof-3", "practice-group-missing:prof-4",
        "practice-group-missing:prof-5", "practice-group-missing:prof-6", "shared-person:prof-1", "shared-person:prof-5", "virtual-professional:prof-4",
    ];

    private static void AssertReport(PreloadReport report, bool created)
    {
        foreach (var (entity, rows) in new[] { ("category", 3L), ("professional", 6L) })
        {
            var r = report.For(entity);
            Assert.Equal((rows, created ? (rows, 0L) : (0L, rows)), (r.Read, (r.Created, r.Updated)));
            Assert.Empty(r.Problems);
        }

        Assert.Equal(8, report.For("professional-period").Read);
        Assert.Equal(
            Expected,
            report.For("professional").Issues.Select(f => $"{f.Code}:{f.LegacyId}").Order(StringComparer.Ordinal));
        Assert.Equal(4, report.For("professional").Totals["status:Active"]);
        Assert.Equal(2, report.For("professional").Totals["status:Inactive"]);
    }

    /// <summary>A clock the test moves.</summary>
    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    [Fact]
    public async Task A_rerun_in_a_later_month_keeps_the_periods_and_their_ids()
    {
        Assert.SkipUnless(LegacyOracleFixture.Enabled, "Set LEGALDESK_TEST_LEGACY=1 to run Pre-load tests (starts the legacy Oracle).");
        var ct = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:LegalDesk"] = database.ConnectionString,
            ["Database:Provider"] = database.Provider.ToString(),
        }.Concat(storage.Settings)).Build();
        // The last evening of November in Brasília, then two days later: prof-2's current values differ from its open history
        // row, so the first run starts a period for them in November; the rerun in December must keep it (not move it).
        var clock = new TestClock(new DateTimeOffset(2026, 11, 30, 22, 0, 0, TimeSpan.FromHours(-3)));
        await using var services = PreloadRunner.BuildServices(configuration, s => s.AddSingleton<TimeProvider>(clock));

        await PreloadRunner.RunAsync(services, "prof_months", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        List<(Guid Id, DateOnly StartsOn)> before;
        await using (var scope = services.CreateTenantScope("prof_months"))
        {
            var prof2 = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Professionals.AsNoTracking().SingleAsync(p => p.LegacyId == "prof-2", ct);
            before = prof2.Periods.OrderBy(p => p.StartsOn).Select(p => (p.Id, p.StartsOn)).ToList();
        }

        Assert.Equal(new DateOnly(2026, 11, 1), before[^1].StartsOn);
        clock.Now = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(-3));
        await PreloadRunner.RunAsync(services, "prof_months", "Pre-load", legacy.ConnectionString, "LDESK", dryRun: false, ct);
        await using var after = services.CreateTenantScope("prof_months");
        var all = await after.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().Professionals.AsNoTracking().ToListAsync(ct);
        Assert.Equal(before, all.Single(p => p.LegacyId == "prof-2").Periods.OrderBy(p => p.StartsOn).Select(p => (p.Id, p.StartsOn)));
    }
}
