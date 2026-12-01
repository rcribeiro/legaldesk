using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Messaging.Application;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Messaging.Infrastructure;
using LegalDesk.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Stored valuations kept current through the outbox (ADR-0041 §3, §4, §6, §7). Synthetic data only.</summary>
public sealed partial class RateRuleApiTests
{
    [Fact]
    public async Task Before_a_Pre_bill_its_Matters_are_revalued_now_and_a_change_another_worker_holds_raises_valuation_pending()
    {
        var s = await SetupAsync("val_ready");
        await using var _ = s.Factory;
        var ct = s.Ct;
        var (onM1, onM2) = await EntriesAsync(s);
        await DrainAsync(s.Factory, "val_ready", ct);

        // A rule on M1 (pending, not yet handled by the worker) and a change on M2 another worker holds.
        await s.Api.PostAsJsonAsync("/api/rate-rules", Rule("Matter", s.M1, "Category", s.Sr, "Fixed", amount: 450m, start: "2026-11-01"), ct).OkAsync(ct, HttpStatusCode.Created);
        var held = OutboxMessage.Create(ValuationScope.Kind, new ValuationScope(Matters: [Guid.Parse(s.M2)]).ToJson(), DateTimeOffset.UtcNow);
        held.RenewLease(DateTimeOffset.UtcNow.AddMinutes(10));
        await using (var scope = s.Factory.Services.CreateTenantScope("val_ready"))
        {
            var messaging = scope.ServiceProvider.GetRequiredService<MessagingDbContext>();
            messaging.Messages.Add(held);
            await messaging.SaveChangesAsync(ct);
        }

        // M1: not touched by the held change; revalued now, the M1 change released for the worker (still pending, due).
        var ready = await ReadinessAsync(s, [s.M1], TimeSpan.FromSeconds(1));
        Assert.True(ready.Ready);
        Assert.Equal(450m, await RateAsync(s, onM1));
        await using (var scope = s.Factory.Services.CreateTenantScope("val_ready"))
        {
            var pending = await scope.ServiceProvider.GetRequiredService<MessagingDbContext>().Messages.AsNoTracking()
                .Where(m => m.ProcessedAt == null).ToListAsync(ct);
            Assert.Contains(pending, m => ValuationScope.FromJson(m.Scope).Matters?.Contains(Guid.Parse(s.M1)) == true);
            Assert.All(pending.Where(m => m.Id != held.Id), m => Assert.True(m.NextAttemptAt <= DateTimeOffset.UtcNow));
        }

        // M2: the held change outlasts the wait: not ready, and the Matter gets valuation-pending.
        var notReady = await ReadinessAsync(s, [s.M2], TimeSpan.FromMilliseconds(300));
        Assert.Equal((false, 1), (notReady.Ready, notReady.StillHeld));
        Assert.Equal(BillingIssueState.Open, await IssueStateAsync(s, s.M2));

        // Released (the other worker stopped): ready, M2 valued, the issue resolved.
        await using (var scope = s.Factory.Services.CreateTenantScope("val_ready"))
        {
            // The other worker's claim ends (it stopped).
            await scope.ServiceProvider.GetRequiredService<MessagingDbContext>().Messages.Where(m => m.Id == held.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.LeasedUntil, (DateTimeOffset?)null), ct);
        }

        Assert.True((await ReadinessAsync(s, [s.M2], TimeSpan.FromSeconds(1))).Ready);
        Assert.Equal(600m, await RateAsync(s, onM2));
        Assert.Equal(BillingIssueState.Resolved, await IssueStateAsync(s, s.M2));

        // A failing "every entry" change waiting for its retry, and one whose worker died (its claim expired), never make a Pre-bill
        // wait: the readiness check claims them and values its own Matters itself; the failing one keeps its retry time.
        var failing = OutboxMessage.Create(ValuationScope.Kind, new ValuationScope(All: true).ToJson(), DateTimeOffset.UtcNow);
        failing.MarkFailed("synthetic failure", DateTimeOffset.UtcNow.AddMinutes(16));
        var orphan = OutboxMessage.Create(ValuationScope.Kind, new ValuationScope(Matters: [Guid.Parse(s.M2)]).ToJson(), DateTimeOffset.UtcNow);
        orphan.RenewLease(DateTimeOffset.UtcNow.AddMinutes(-1));
        await using (var scope = s.Factory.Services.CreateTenantScope("val_ready"))
        {
            var messaging = scope.ServiceProvider.GetRequiredService<MessagingDbContext>();
            messaging.Messages.AddRange(failing, orphan);
            await messaging.SaveChangesAsync(ct);
        }

        var quick = await ReadinessAsync(s, [s.M2], TimeSpan.FromSeconds(5));
        Assert.Equal((true, 0), (quick.Ready, quick.StillHeld));
        await using (var scope = s.Factory.Services.CreateTenantScope("val_ready"))
        {
            var row = await scope.ServiceProvider.GetRequiredService<MessagingDbContext>().Messages.AsNoTracking().SingleAsync(m => m.Id == failing.Id, ct);
            Assert.Equal((null, (DateTimeOffset?)null), (row.ProcessedAt, row.LeasedUntil));
            Assert.True(row.NextAttemptAt > DateTimeOffset.UtcNow.AddMinutes(15));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task Parallel_readiness_checks_sharing_pending_changes_never_wait_for_each_other_into_valuation_pending()
    {
        // Two Pre-bill units of one batch touch the same pending changes (every entry, a Professional): each must end ready. Claiming
        // some and waiting for the rest deadlocked them until the timeout (both valuation-pending); claims are now all or none.
        var s = await SetupAsync("val_parallel");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        await EntriesAsync(s);
        await DrainAsync(s.Factory, "val_parallel", ct);
        await using (var scope = s.Factory.Services.CreateTenantScope("val_parallel"))
        {
            var messaging = scope.ServiceProvider.GetRequiredService<MessagingDbContext>();
            for (var i = 0; i < 40; i++)
            {
                messaging.Messages.Add(OutboxMessage.Create(ValuationScope.Kind,
                    (i % 2 == 0 ? new ValuationScope(All: true) : new ValuationScope(Professionals: [Guid.Parse(s.Cf)])).ToJson(), DateTimeOffset.UtcNow));
            }

            await messaging.SaveChangesAsync(ct);
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var results = await Task.WhenAll(
            ReadinessAsync(s, [s.M1], TimeSpan.FromSeconds(20)), ReadinessAsync(s, [s.M2], TimeSpan.FromSeconds(20)),
            ReadinessAsync(s, [s.M3], TimeSpan.FromSeconds(20)), ReadinessAsync(s, [s.M1, s.M2], TimeSpan.FromSeconds(20)));
        Assert.All(results, r => Assert.Equal((true, 0), (r.Ready, r.StillHeld)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"took {clock.Elapsed}");
        Assert.Null(await IssueStateAsync(s, s.M1));
        Assert.Null(await IssueStateAsync(s, s.M2));
    }

    [Fact]
    public async Task A_valuation_written_by_another_worker_at_the_same_moment_never_fails_the_batch_nor_doubles_the_history()
    {
        var s = await SetupAsync("val_race");
        await using var _ = s.Factory;
        var ct = s.Ct;
        var (onM1, _) = await EntriesAsync(s);
        await DrainAsync(s.Factory, "val_race", ct);
        var entryId = Guid.Parse(onM1);
        await using (var scope = s.Factory.Services.CreateTenantScope("val_race"))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Valuations.Where(v => v.TimeEntryId == entryId).ExecuteDeleteAsync(ct);
        }

        await using (var scope = s.Factory.Services.CreateTenantScope("val_race"))
        {
            var writer = scope.ServiceProvider.GetRequiredService<ValuationWriter>();
            var facts = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Contracts.ITimeEntryFacts>();
            var page = await facts.FilteredPageAsync(new(EntryIds: [entryId], UnbilledOnly: false), null, 10, ct);

            // "Another worker" inserts the same entry's valuation between this writer's read and its save.
            writer.BeforeSaveForTests = async () =>
            {
                await using var other = s.Factory.Services.CreateTenantScope("val_race");
                await other.ServiceProvider.GetRequiredService<ValuationWriter>().ValueAsync(page, "other-worker", ct);
            };
            await writer.ValueAsync(page, "this-worker", ct);
        }

        await using (var scope = s.Factory.Services.CreateTenantScope("val_race"))
        {
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            Assert.Equal("other-worker", await billing.Valuations.Where(v => v.TimeEntryId == entryId).Select(v => v.Cause).SingleAsync(ct));
            Assert.Equal(0, await billing.ValuationChanges.CountAsync(c => c.TimeEntryId == entryId && c.NewCause == "this-worker", ct));
        }

        Assert.Equal(600m, await RateAsync(s, onM1));
    }

    [Fact]
    public async Task A_rate_table_change_revalues_the_child_Matter_in_the_worker_and_touches_it_before_a_Pre_bill()
    {
        var s = await SetupAsync("val_child");
        await using var _ = s.Factory;
        var ct = s.Ct;
        await EntriesAsync(s); // the table's SR rate: 600
        var activity = (string)(await s.Api.PostAsJsonAsync("/api/activity-types", new { name = "Revisão" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var onM3 = (string)(await s.Api.PostAsJsonAsync("/api/time-entries",
            new { professionalId = s.Cf, matterId = s.M3, activityTypeId = activity, workedOn = "2026-11-03", minutes = 60, narrative = "Pesquisa fictícia", billable = true }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        await DrainAsync(s.Factory, "val_child", ct);
        Assert.Equal(600m, await RateAsync(s, onM3));

        // The table changes: the worker revalues M3, child of M1, through the table's scope.
        var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
        await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}/versions/2026-01", new
        {
            version = (int)table["version"]!,
            rates = new[] { new { categoryId = s.Sr, rate = 700m } },
        }, ct).OkAsync(ct);
        await DrainAsync(s.Factory, "val_child", ct);
        Assert.Equal(700m, await RateAsync(s, onM3));

        // A table change a worker is handling right now touches M3: a Pre-bill of M3 waits for it.
        var held = OutboxMessage.Create(ValuationScope.Kind, new ValuationScope(Tables: [Guid.Parse(s.Table)]).ToJson(), DateTimeOffset.UtcNow);
        held.RenewLease(DateTimeOffset.UtcNow.AddMinutes(10));
        await using (var scope = s.Factory.Services.CreateTenantScope("val_child"))
        {
            var messaging = scope.ServiceProvider.GetRequiredService<MessagingDbContext>();
            messaging.Messages.Add(held);
            await messaging.SaveChangesAsync(ct);
        }

        var result = await ReadinessAsync(s, [s.M3], TimeSpan.FromMilliseconds(300));
        Assert.Equal((false, 1), (result.Ready, result.StillHeld));
    }

    [Fact]
    public async Task The_settings_check_revalues_every_entry_once_per_change_and_the_nightly_check_is_recorded()
    {
        var s = await SetupAsync("val_check");
        await using var _ = s.Factory;
        var ct = s.Ct;
        async Task<T> WithChecksAsync<T>(Func<ValuationChecks, Task<T>> run)
        {
            await using var scope = s.Factory.Services.CreateTenantScope("val_check");
            return await run(scope.ServiceProvider.GetRequiredService<ValuationChecks>());
        }

        Assert.True(await WithChecksAsync(c => c.SettingsAsync(ct))); // first sight of this engine version
        Assert.False(await WithChecksAsync(c => c.SettingsAsync(ct)));

        var settings = (await s.Api.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        await s.Api.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?> { [BillingSettings.ValuationRounding] = BillingSettings.Raw },
        }, ct).OkAsync(ct);
        Assert.True(await WithChecksAsync(c => c.SettingsAsync(ct))); // the rounding mode changed
        Assert.False(await WithChecksAsync(c => c.SettingsAsync(ct)));

        var run = await WithChecksAsync(c => c.NightlyAsync(ct));
        Assert.NotNull(run);
        Assert.Equal((0, 0, "nightly"), (run.StaleOutbox, run.BilledChanged, run.Reason));
        Assert.Null(await WithChecksAsync(c => c.NightlyAsync(ct))); // once a day
        var report = (await s.Api.GetFromJsonAsync<JsonArray>("/api/rates/valuation-checks", ct))!;
        Assert.Equal(3, report.Count);
        Assert.All(report, r => Assert.True((bool)r!["clean"]!));
    }

    [Fact]
    public async Task A_Matter_moved_under_another_publishes_its_revaluation_in_the_same_save()
    {
        var s = await SetupAsync("val_legal");
        await using var _ = s.Factory;
        var ct = s.Ct;
        await DrainAsync(s.Factory, "val_legal", ct);
        await using var scope = s.Factory.Services.CreateTenantScope("val_legal");
        var legal = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
        var m2 = await legal.Matters.SingleAsync(m => m.Id == Guid.Parse(s.M2), ct);
        m2.SetParent(Guid.Parse(s.M1));
        await legal.SaveChangesAsync(ct);

        var pending = await scope.ServiceProvider.GetRequiredService<MessagingDbContext>().Messages.AsNoTracking()
            .Where(m => m.ProcessedAt == null).Select(m => m.Scope).ToListAsync(ct);
        Assert.Contains(pending, scopeJson => ValuationScope.FromJson(scopeJson).Matters?.Contains(Guid.Parse(s.M2)) == true);
    }

    [Fact]
    public async Task A_run_stops_at_its_budget_and_cap_small_changes_go_first_and_a_long_one_resumes_from_its_cursor_with_its_lease_renewed()
    {
        var s = await SetupAsync("val_fair");
        await using var _ = s.Factory;
        var ct = s.Ct;
        await DrainAsync(s.Factory, "val_fair", ct);
        await using var scope = s.Factory.Services.CreateTenantScope("val_fair");
        var db = scope.ServiceProvider.GetRequiredService<MessagingDbContext>();
        var slow = OutboxMessage.Create("test-slow", "{\"all\":true}", DateTimeOffset.UtcNow.AddSeconds(-2)); // oldest, but long
        db.Messages.Add(slow);
        for (var i = 0; i < OutboxDispatcher.PerRun + 5; i++)
        {
            db.Messages.Add(OutboxMessage.Create("test-fast", $"{{\"n\":{i}}}", DateTimeOffset.UtcNow.AddSeconds(-1)));
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var handler = new SteppingHandler(scope.ServiceProvider);
        var dispatcher = new OutboxDispatcher(db, [handler, new FastHandler()], TimeProvider.System, NullLogger<OutboxDispatcher>.Instance);
        Task<int> FastLeftAsync() => db.Messages.CountAsync(m => m.Kind == "test-fast" && m.ProcessedAt == null, ct);
        Task<OutboxMessage> SlowAsync() => db.Messages.AsNoTracking().SingleAsync(m => m.Id == slow.Id, ct);

        // Run 1: the small changes first, at most PerRun of them.
        await dispatcher.RunAsync(ct);
        Assert.Equal(5, await FastLeftAsync());
        Assert.Null((await SlowAsync()).Cursor);

        // Run 2: the other small ones, then one step of the long one: its lease renewed while it works, then released with its cursor.
        await dispatcher.RunAsync(ct);
        Assert.Equal(0, await FastLeftAsync());
        var row = await SlowAsync();
        Assert.Equal(("1", null, null), (row.Cursor, row.ProcessedAt, row.LeasedUntil));
        Assert.True(handler.LeaseSeen > DateTimeOffset.UtcNow.AddMinutes(9));
        Assert.True(row.NextAttemptAt <= DateTimeOffset.UtcNow);

        // A small change saved while the long one is under way goes before its next step (no head-of-line blocking).
        db.Messages.Add(OutboxMessage.Create("test-fast", "{\"n\":99}", DateTimeOffset.UtcNow));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        await dispatcher.RunAsync(ct);
        Assert.Equal((0, "2"), (await FastLeftAsync(), (await SlowAsync()).Cursor));

        await dispatcher.RunAsync(ct);
        row = await SlowAsync();
        Assert.Equal("3", row.Cursor);
        Assert.NotNull(row.ProcessedAt);
    }

    private sealed class SteppingHandler(IServiceProvider services) : IOutboxHandler
    {
        public DateTimeOffset LeaseSeen { get; private set; }

        public string Kind => "test-slow";

        public async Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken)
        {
            var step = int.Parse(message.Cursor ?? "0", System.Globalization.CultureInfo.InvariantCulture) + 1;
            message.Progress(step.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await saveProgress();

            // What another worker reads while this one works: the claim renewed.
            LeaseSeen = await services.GetRequiredService<MessagingDbContext>().Messages.AsNoTracking()
                .Where(m => m.Id == message.Id).Select(m => m.NextAttemptAt).SingleAsync(cancellationToken);

            return step >= 3; // one step per run: its time is up after each
        }
    }

    private sealed class FastHandler : IOutboxHandler
    {
        public string Kind => "test-fast";

        public Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private async Task<(string OnM1, string OnM2)> EntriesAsync(Setup s)
    {
        var ct = s.Ct;
        var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
        await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}/versions/2026-01", new
        {
            version = (int)table["version"]!,
            rates = new[] { new { categoryId = s.Sr, rate = 600m } },
        }, ct).OkAsync(ct);
        var activity = (string)(await s.Api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        async Task<string> EntryAsync(string matter) => (string)(await s.Api.PostAsJsonAsync("/api/time-entries",
            new { professionalId = s.Cf, matterId = matter, activityTypeId = activity, workedOn = "2026-11-03", minutes = 60, narrative = "Pesquisa fictícia", billable = true }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        return (await EntryAsync(s.M1), await EntryAsync(s.M2));
    }

    private static async Task<decimal> RateAsync(Setup s, string entry) =>
        (decimal)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}/valuation", s.Ct))!["current"]!["rate"]!;

    private static async Task<ValuationReadinessResult> ReadinessAsync(Setup s, string[] matters, TimeSpan timeout)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await scope.ServiceProvider.GetRequiredService<IValuationReadiness>()
            .EnsureCurrentAsync([.. matters.Select(Guid.Parse)], timeout, "ana.admin", s.Ct);
    }

    private static async Task<BillingIssueState?> IssueStateAsync(Setup s, string matter)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issues.AsNoTracking()
            .Where(i => i.Code == "valuation-pending" && i.MatterId == Guid.Parse(matter)).Select(i => (BillingIssueState?)i.State).SingleOrDefaultAsync(s.Ct);
    }
}
