using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Messaging.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Pre-bill emission, second half (docs/specs/prebill-emission.md §3.4-3.9): the Cap Ledger check, minimum-fee periods, mixed fees
/// and the fifty-thousand-line memory cap. Split from <see cref="PrebillEmissionApiTests"/> so the Oracle shards can spread the two
/// (same collection and fixtures; setup and helpers in <see cref="PrebillEmissionTestBase"/>).
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillEmissionVolumeTests(DatabaseFixture database) : PrebillEmissionTestBase(database)
{
    [Fact(Timeout = 180_000)]
    [QueryBudget("Cap Ledger check, a run with nothing to raise")]
    public async Task The_nightly_check_raises_a_Billing_Issue_when_the_cap_amounts_differ_from_the_ledger_and_never_fixes_them()
    {
        var s = await SetupAsync("pe_cap_check");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // A per-invoice cap of 1.000,00 and 1.400,00 of time: 400,00 carried, one Carry row (billing-methods-m3.md §4, nightly recompute).
        var id = await CapArrangementAsync(s, "HORA-LF", new { invoiceAmount = 1000m }, ct);
        await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 210);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-09-01", feesTo = "2026-09-30" });
        async Task<(int Arrangements, int Mismatches)> CheckAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            var result = await LegalDesk.Modules.Billing.BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
            return (result.Arrangements, result.Mismatches);
        }

        async Task<JsonArray> IssuesAsync(string state) =>
            (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?code=cap-ledger-mismatch&state={state}", ct))!["items"]!.AsArray();

        // Everything adds up: nothing raised, four statements (claim the lease, one page of arrangements with their ledger sums, the open mismatches, release).
        Assert.Equal((1, 0), await CheckAsync()); // the Tenant's first check also creates its lease row (more statements, once)
        await QueryBudgets.MeasuredWorkAsync("Cap Ledger check, a run with nothing to raise", async () => Assert.Equal((1, 0), await CheckAsync()));
        Assert.Empty(await IssuesAsync("Open"));

        // The stored balance drifts from the ledger: a Billing Issue on the arrangement with both values; the amount is left as it is.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == Guid.Parse(id))
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, 999m), ct);
        }

        Assert.Equal((1, 1), await CheckAsync());
        Assert.Equal((1, 1), await CheckAsync()); // met again: still one issue
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var stored = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issues.AsNoTracking().Where(i => i.Code == "cap-ledger-mismatch")
                .Select(i => new { i.State, i.Attempts, i.ArrangementId }).ToListAsync(ct);
            Assert.Equal([(BillingIssueState.Open, 2, (Guid?)Guid.Parse(id))], stored.Select(i => (i.State, i.Attempts, i.ArrangementId)));
        }

        var issue = Assert.Single(await IssuesAsync("Open"))!;
        Assert.Equal((id, s.M1), ((string)issue["arrangement"]!["id"]!, (string)issue["matter"]!["id"]!));
        Assert.Equal((0m, 999m), await CapStateAsync(s, id, ct));

        // Put right (by support): the next check resolves it.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == Guid.Parse(id))
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, 400m), ct);
        }

        Assert.Equal((1, 0), await CheckAsync());
        Assert.Empty(await IssuesAsync("Open"));
        Assert.Single(await IssuesAsync("Resolved"));

        // An arrangement that no longer covers any Matter still gets its issue, on a Matter of a Pre-bill its ledger came from.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await billing.Coverage.Where(c => c.ArrangementId == Guid.Parse(id)).ExecuteDeleteAsync(ct);
            await billing.Arrangements.Where(a => a.Id == Guid.Parse(id)).ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, 1m), ct);
        }

        Assert.Equal((1, 1), await CheckAsync());
        Assert.Equal(s.M1, (string)Assert.Single(await IssuesAsync("Open"))!["matter"]!["id"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task Two_arrangements_shown_on_one_Matter_share_one_mismatch_issue_whether_it_is_open_resolved_or_dismissed()
    {
        var s = await SetupAsync("pe_cap_shared");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // A: M1's own arrangement until September; B: a new one billing M1's fees from October. M1 is the lowest Matter of both, so both
        // arrangements' mismatches are shown on M1 (one issue per code, Matter, Item Kind and month).
        var a = (string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!;
        var hourly = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "HORA")!["id"]!;
        var b = (string)(await s.Api.PostAsJsonAsync("/api/billing-arrangements", new { billingOfficeId = await StaffReferences.OfficeAsync(s.Api), clientId = s.Client, name = "Mensal", feeTypeId = hourly }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        await s.Api.PostAsJsonAsync($"/api/matters/{s.M1}/billing-coverage/move", new { itemKind = "Fees", arrangementId = b, fromMonth = "2026-10-01", reason = "Novo contrato" }, ct)
            .OkAsync(ct);
        async Task DriftAsync(decimal carried)
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(x => x.Id == Guid.Parse(a) || x.Id == Guid.Parse(b))
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.CarriedBalance, carried), ct);
        }

        async Task<(int, int)> CheckAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            var result = await LegalDesk.Modules.Billing.BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
            return (result.Arrangements, result.Mismatches);
        }

        async Task<string[]> IssuesAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            return [.. (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issues.AsNoTracking().Where(i => i.Code == "cap-ledger-mismatch")
                .ToListAsync(ct)).Select(i => $"{i.State} {(i.MatterId == Guid.Parse(s.M1) ? "M1" : "?")} {(i.ArrangementId == new[] { Guid.Parse(a), Guid.Parse(b) }.Min() ? "lead" : "other")} {JsonNode.Parse(i.Detail!)!["arrangements"]!.AsArray().Count}")];
        }

        // Both drift: one open issue on M1, led by the lower arrangement id, listing both. Again: still one (no second row for the key).
        await DriftAsync(7m);
        Assert.Equal((2, 2), await CheckAsync());
        Assert.Equal((2, 2), await CheckAsync());
        Assert.Equal(["Open M1 lead 2"], await IssuesAsync());

        // Both add up: resolved. Both drift again the same month: the resolved issue reopens, still one.
        await DriftAsync(0m);
        Assert.Equal((0, 0), await CheckAsync());
        Assert.Equal(["Resolved M1 lead 2"], await IssuesAsync());
        await DriftAsync(7m);
        Assert.Equal((2, 2), await CheckAsync());
        Assert.Equal(["Open M1 lead 2"], await IssuesAsync());

        // A User dismisses it: the next check keeps it dismissed (its detail as found), never opens a second one.
        var id = (string)(await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=cap-ledger-mismatch&state=Open", ct))!["items"]![0]!["id"]!;
        await s.Api.PostAsJsonAsync($"/api/billing-issues/{id}/dismiss", new { reason = "Suporte acompanhando" }, ct).OkAsync(ct);
        Assert.Equal((2, 2), await CheckAsync());
        Assert.Equal(["Dismissed M1 lead 2"], await IssuesAsync());
    }

    [Fact(Timeout = 180_000)]
    public async Task The_Cap_Ledger_check_runs_only_with_its_lease_and_releases_it()
    {
        var s = await SetupAsync("pe_cap_lease");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        const string lease = "cap-ledger-check-lease";

        async Task<LegalDesk.Modules.Billing.Application.CapLedgerCheckResult> CheckAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            return await LegalDesk.Modules.Billing.BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
        }

        async Task<long?> LeaseAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Counters.Where(c => c.Key == lease)
                .Select(c => (long?)c.Value).SingleOrDefaultAsync(ct);
        }

        async Task SetAsync(Func<BillingDbContext, Task> change)
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            await change(scope.ServiceProvider.GetRequiredService<BillingDbContext>());
        }

        async Task<int> OpenIssuesAsync() =>
            (await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=cap-ledger-mismatch&state=Open", ct))!["items"]!.AsArray().Count;

        // A first run with no lease row creates it, runs, and releases it (0).
        Assert.Null(await LeaseAsync());
        Assert.False((await CheckAsync()).Skipped);
        Assert.Equal(0L, await LeaseAsync());

        // M1's arrangement drifts. Another Worker holds the lease (it ends in the future): this check skips and raises nothing.
        var a = Guid.Parse((string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!);
        await SetAsync(db => db.Arrangements.Where(x => x.Id == a).ExecuteUpdateAsync(u => u.SetProperty(x => x.CarriedBalance, 7m), ct));
        var held = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds();
        await SetAsync(db => db.Counters.Where(c => c.Key == lease).ExecuteUpdateAsync(u => u.SetProperty(c => c.Value, held), ct));
        Assert.True((await CheckAsync()).Skipped);
        Assert.Equal(0, await OpenIssuesAsync());
        Assert.Equal(held, await LeaseAsync());

        // That Worker died: once its lease has lapsed, the check runs, raises the issue and puts the lease back to 0.
        var lapsed = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds();
        await SetAsync(db => db.Counters.Where(c => c.Key == lease).ExecuteUpdateAsync(u => u.SetProperty(c => c.Value, lapsed), ct));
        var run = await CheckAsync();
        Assert.False(run.Skipped);
        Assert.Equal(1, run.Mismatches);
        Assert.Equal(1, await OpenIssuesAsync());
        Assert.Equal(0L, await LeaseAsync());
    }

    [Fact(Timeout = 180_000)]
    public async Task A_mismatch_whose_arrangement_moved_to_another_Matter_closes_its_old_issue_saying_where_it_went()
    {
        var s = await SetupAsync("pe_cap_moved");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // M1's own arrangement drifts: its issue is on M1.
        var a = (string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(x => x.Id == Guid.Parse(a))
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.CarriedBalance, 7m), ct);
        }

        async Task CheckAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            await LegalDesk.Modules.Billing.BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
        }

        await CheckAsync();
        var first = (await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=cap-ledger-mismatch&state=Open", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal(s.M1, (string)first["matter"]!["id"]!);

        // The arrangement now bills M2 and no longer covers M1: still drifting, its issue moves to M2, and M1's says so (not "adds up").
        await s.Api.PostAsJsonAsync($"/api/matters/{s.M2}/billing-coverage/move", new { itemKind = "Fees", arrangementId = a, fromMonth = "2026-01-01", reason = "Mesmo contrato" }, ct)
            .OkAsync(ct);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Coverage.Where(c => c.ArrangementId == Guid.Parse(a) && c.MatterId == Guid.Parse(s.M1))
                .ExecuteDeleteAsync(ct);
        }

        await CheckAsync();
        var now = (await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=cap-ledger-mismatch&state=Open", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal(s.M2, (string)now["matter"]!["id"]!);
        var history = (await s.Api.GetFromJsonAsync<JsonArray>($"/api/billing-issues/{first["id"]}/history", ct))!;
        var code = (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/matters/{s.M2}", ct))!["code"]!;
        Assert.Contains(history, e => (string)e!["kind"]! == "Resolved" && (string)e["reason"]! == $"moved to Matter {code}");
    }

    [Fact(Timeout = 180_000)]
    public async Task A_migrated_overall_cap_whose_consumption_is_unknown_is_not_billed()
    {
        var s = await SetupAsync("pe_cap_unknown");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var id = await CapArrangementAsync(s, "HORA-LG", new { overallAmount = 5000m }, ct);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == Guid.Parse(id))
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.CapsFromPreload, true), ct);
        }

        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        var batch = await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        Assert.Equal(["cap-consumption-unknown"],
            (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch}", ct))!["items"]!.AsArray().Select(i => (string)i!["code"]!).ToArray());
        Assert.Empty((await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray());
    }

    [Fact(Timeout = 180_000)]
    public async Task A_quarterly_minimum_period_is_read_from_its_own_start_when_the_batch_starts_later()
    {
        var s = await SetupAsync("pe_min_quarter");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // Minimum R$ 1.000,00 a quarter from 07/2026. A monthly batch for September ("mês anterior": from 01/09) still bills July to
        // September whole: July's and September's hour (400,00 each) topped up by 200,00. The period is the unit (spec §3.3).
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var minimo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 3, referenceStart = "2026-07-01", correction = "None" },
        }, ct).OkAsync(ct);
        var id = (string)arrangement["id"]!;
        var july = await s.EntryAsync(s.M1, s.Cf, "2026-07-10", 60);
        var september = await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 60);

        // With the hold setting on, the period's whole time waits for its Billing Review: July's entry too, though before the batch's "from".
        async Task HoldAsync(bool on)
        {
            var settings = (await s.Api.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
            await s.Api.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object> { ["billing.holdPrebillsUntilTimeReviewed"] = on } }, ct).OkAsync(ct);
        }

        await HoldAsync(true);
        var held = await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-09-01", feesTo = "2026-09-30" });
        var hold = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={held}", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal(("time-not-reviewed", 2), ((string)hold["code"]!, (int)hold["items"]!));
        await HoldAsync(false);

        await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-09-01", feesTo = "2026-09-30" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!;
        Assert.Equal(1000.00m, (decimal)row["total"]!);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["MinimumAdjustment:200.00", "Time:400.00", "Time:400.00"],
            lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal));
        Assert.Equal(new[] { july, september }.Order(), lines.Where(l => (string)l!["kind"]! == "Time").Select(l => (string)l!["sourceId"]!).Order());
    }

    [Fact(Timeout = 180_000)]
    public async Task More_than_three_minimum_periods_at_once_wait_for_a_User_to_confirm_them()
    {
        var s = await SetupAsync("pe_min_many");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // A new arrangement whose minimum (R$ 100,00 a month) starts in 01/2026: a batch up to 31/10 would bill ten periods at once.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var minimo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 100m, periodicityMonths = 1, referenceStart = "2026-01-01", correction = "None" },
        }, ct).OkAsync(ct);
        var id = (string)arrangement["id"]!;
        Assert.True((int)arrangement["minimumPending"]!["count"]! > 3);

        var held = await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        var issue = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={held}", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal(("minimum-many-periods", 10), ((string)issue["code"]!, (int)issue["items"]!));
        Assert.Empty((await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray());

        // Before the reference start (no period begins there): refused. Confirmed through the last ended period: the next batch bills all ten.
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await s.Api.PostAsJsonAsync($"/api/billing-arrangements/{id}/minimum-periods/confirm", new { version = (int)arrangement["version"]!, through = "2025-12-01" }, ct)).StatusCode);
        var confirmed = await s.Api.PostAsJsonAsync($"/api/billing-arrangements/{id}/minimum-periods/confirm",
            new { version = (int)arrangement["version"]!, through = (string)arrangement["minimumPending"]!["lastFrom"]! }, ct).OkAsync(ct);
        Assert.Equal((string)arrangement["minimumPending"]!["lastFrom"]!, (string)confirmed["minimumPending"]!["confirmedThrough"]!);
        Assert.Contains((await s.Api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{id}/history", ct))!, c => (string)c!["kind"]! == "MinimumPeriodsConfirmed");

        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!;
        Assert.Equal(1000.00m, (decimal)row["total"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task Late_entries_of_a_billed_minimum_period_bill_the_difference_they_make()
    {
        var s = await SetupAsync("pe_min_late");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // billing-arrangements §4.2 (decided 2026-11-29): minimum R$ 1.000,00 a month from 09/2026; September billed with 1 h (400,00)
        // topped up to 1.000,00.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var minimo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-09-01", correction = "None" },
        }, ct).OkAsync(ct);
        var id = (string)arrangement["id"]!;
        await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        async Task<JsonObject> LatestAsync() => (JsonObject)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray()
            .OrderByDescending(p => (long)p!["number"]!).First()!;
        Assert.Equal(1000.00m, (decimal)(await LatestAsync())["total"]!);

        // A late September hour: 800,00 of hours is still below the 1.000,00 already billed, so it adds nothing.
        var late = await s.EntryAsync(s.M1, s.Cf, "2026-09-20", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        var second = await LatestAsync();
        Assert.Equal(0.00m, (decimal)second["total"]!);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{second["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["MinimumAdjustment:-400.00", "Time:400.00"], lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal));
        Assert.True((bool)JsonNode.Parse((string)lines.Single(l => (string)l!["kind"]! == "MinimumAdjustment")!["instalment"]!)!["late"]!);
        Assert.True((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{late}", ct))!["locked"]!);

        // Another: 1.200,00 of hours now, 200,00 above what was billed (1.000,00 + 0,00).
        await s.EntryAsync(s.M1, s.Cf, "2026-09-25", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        Assert.Equal(200.00m, (decimal)(await LatestAsync())["total"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task A_line_marked_non_billable_on_a_billed_minimum_period_is_not_counted_as_billed()
    {
        var s = await SetupAsync("pe_min_nonbillable");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // Minimum R$ 1.000,00 a month: September billed with 2 h (800,00) topped up to 1.000,00. The reviewer marks one hour
        // non-billable on that Pre-bill (prebill-review §3.4): it leaves the totals, so the re-spread tops up 600,00.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var minimo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-09-01", correction = "None" },
        }, ct).OkAsync(ct);
        var id = (string)arrangement["id"]!;
        await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 60);
        await s.EntryAsync(s.M1, s.Cf, "2026-09-11", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        async Task<JsonObject> LatestAsync() => (JsonObject)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray()
            .OrderByDescending(p => (long)p!["number"]!).First()!;
        var first = await LatestAsync();
        Assert.Equal(1000.00m, (decimal)first["total"]!);
        var prebill = (string)first["id"]!;
        var line = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/lines?kind=Time", ct))!["items"]![0]!;
        var section = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters", ct))!["items"]![0]!;
        using (var request = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/review")
        {
            Content = JsonContent.Create(new
            {
                action = "set-billable",
                lineIds = new[] { (string)line["id"]! },
                sectionVersions = new Dictionary<string, int> { [(string)section["matterId"]!] = (int)section["review"]!["contentVersion"]! },
                billable = false,
            }),
        })
        {
            request.Headers.Add("Idempotency-Key", "nb-1");
            var answer = await s.Api.SendAsync(request, ct).OkAsync(ct);
            Assert.True((bool)answer["results"]![0]!["ok"]!, answer.ToJsonString());
        }

        await s.RunHandlerAsync(LegalDesk.Modules.Billing.Application.Prebills.PrebillRespread.Kind, Guid.Parse(prebill));
        Assert.Equal(1000.00m, (decimal)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["totals"]!["total"]!);

        // A late September hour: the billed hours are the one billable hour (400,00), so 800,00 now is still below the 1.000,00 billed
        // and adds nothing. Counting the non-billable hour as billed would make it 1.200,00 against 1.400,00.
        await s.EntryAsync(s.M1, s.Cf, "2026-09-20", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        var second = await LatestAsync();
        Assert.Equal(0.00m, (decimal)second["total"]!);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{second["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["MinimumAdjustment:-400.00", "Time:400.00"], lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal));
    }

    [Fact(Timeout = 180_000)]
    public async Task A_mixed_fee_bills_its_instalments_and_each_ended_quarters_hours_above_the_allowance()
    {
        var s = await SetupAsync("pe_mixed");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // billing-methods-m3.md §3.2, example 1 at a small scale: M1 on MISTO, R$ 1.000,00 a month (first due 05/08/2026), excess
        // quarterly from 07/2026 over an allowance of R$ 3.000,00. CF (400,00/h) records 10 h in the quarter: 4.000,00.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var misto = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MISTO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = misto,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-07-01", referenceEnd = "2027-06-30", firstDueDate = "2026-08-05", correction = "None" },
            excess = new { frequencyMonths = 3, allowanceKind = "Value", allowanceValue = 3000m },
        }, ct).OkAsync(ct);
        Assert.Equal("Ready", (string)arrangement["status"]!);
        var id = (string)arrangement["id"]!;
        await s.Api.PostAsJsonAsync($"/api/billing-arrangements/{id}/instalments/generate", new { version = (int)arrangement["version"]! }, ct).OkAsync(ct);
        foreach (var (day, minutes) in new[] { ("2026-07-10", 240), ("2026-08-10", 180), ("2026-09-10", 180) })
        {
            await s.EntryAsync(s.M1, s.Cf, day, minutes);
        }

        var october = await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60); // next quarter's: stays Unbilled

        // Up to 30/09: the instalments due 05/08 and 05/09 (2.000,00), the quarter's hours (4.000,00) less the allowance (3.000,00).
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!;
        Assert.Equal(3000.00m, (decimal)row["total"]!);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["ExcessAllowance:-3000.00", "Instalment:1000.00", "Instalment:1000.00", "Time:1200.00", "Time:1200.00", "Time:1600.00"],
            lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal));
        Assert.False((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{october}", ct))!["locked"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var period = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().BillingPeriods.AsNoTracking().SingleAsync(p => p.ArrangementId == Guid.Parse(id), ct);
        Assert.Equal((BillingPeriodKind.Excess, new DateOnly(2026, 7, 1), new DateOnly(2026, 9, 1), 1000.00m), (period.Kind, period.FromMonth, period.ToMonth, period.BilledAmount));
    }

    [Fact(Timeout = 180_000)]
    public async Task Entries_on_an_open_Pre_bill_stay_there_and_a_canceled_one_releases_its_entries_to_the_next()
    {
        var s = await SetupAsync("pe_open");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var arrangement = (string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!;
        async Task<JsonArray> PrebillsAsync() => (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement}", ct))!["items"]!.AsArray();

        // Example 13: P1 holds three October entries; two more are recorded; the next batch makes P2 with the two only, P1 unchanged.
        foreach (var day in new[] { "2026-10-05", "2026-10-06", "2026-10-07" })
        {
            await s.EntryAsync(s.M1, s.Cf, day, 60);
        }

        await s.BatchAsync(new { arrangementIds = new[] { arrangement }, feesTo = "2026-10-31" });
        var p1 = (string)(await PrebillsAsync()).Single()!["id"]!;
        var later = new[] { await s.EntryAsync(s.M1, s.Cf, "2026-10-08", 30), await s.EntryAsync(s.M1, s.Cf, "2026-10-09", 30) };
        await s.BatchAsync(new { arrangementIds = new[] { arrangement }, feesTo = "2026-10-31" });
        var p2 = (await PrebillsAsync()).Single(p => (string)p!["id"]! != p1)!;
        Assert.Equal((2, 400.00m), ((int)p2["lines"]!, (decimal)p2["total"]!));
        var first = (await PrebillsAsync()).Single(p => (string)p!["id"]! == p1)!;
        Assert.Equal((3, 1200.00m), ((int)first["lines"]!, (decimal)first["total"]!));

        // Example 14: canceling P2 releases its two entries (editable again); the next batch puts them on P3.
        await s.Api.PostAsJsonAsync($"/api/prebills/{p2["id"]}/cancel", new { version = (int)p2["version"]!, reason = "Gerada com período errado" }, ct).OkAsync(ct);
        foreach (var id in later)
        {
            Assert.False((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{id}", ct))!["locked"]!);
        }

        await s.BatchAsync(new { arrangementIds = new[] { arrangement }, feesTo = "2026-10-31" });
        var p3 = (await PrebillsAsync()).Single(p => (string)p!["state"]! == "InReview" && (string)p["id"]! != p1)!;
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{p3["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(later.Order(), lines.Select(l => (string)l!["sourceId"]!).Order());
    }

    [Fact(Timeout = 900_000)]
    [QueryBudget("Pre-bill emission, per unit")]
    public async Task Emission_of_fifty_thousand_valued_lines_stays_within_the_memory_cap()
    {
        var s = await SetupAsync("pe_volume", routed: true);
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // 50,000 billable entries of CF on M1, half in September and half in October, written directly (the API would take an hour),
        // valued before measuring. The Matter discount changes in October, so the Pre-bill is split by month (spec §3.6 step 3).
        const int Lines = 50_000;
        var now = DateTimeOffset.UtcNow;
        for (var start = 0; start < Lines; start += 5000)
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            var te = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            for (var i = start; i < start + 5000; i++)
            {
                te.TimeEntries.Add(LegalDesk.Modules.TimeExpense.Domain.TimeEntry.Create(new LegalDesk.Modules.TimeExpense.Domain.TimeEntryData(
                    Guid.Parse(s.Cf), Guid.Parse(s.M1), Guid.Parse(s.Activity), new DateOnly(2026, 9 + (i % 2), 1 + (i % 30)), 6 + (i % 7), "Lançamento sintético", null, true), "test", now));
            }

            await te.SaveChangesAsync(ct);
        }

        // Valued as the worker does it: one pending change on M1, handled.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var messaging = scope.ServiceProvider.GetRequiredService<MessagingDbContext>();
            messaging.Messages.Add(OutboxMessage.Create(ValuationScope.Kind, new ValuationScope(Matters: [Guid.Parse(s.M1)]).ToJson(), DateTimeOffset.UtcNow));
            await messaging.SaveChangesAsync(ct);
            // The engine's first sight on this Tenant queues "every entry" once; handled here like the rest, not inside the measured unit.
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Billing.Application.ValuationChecks>().SettingsAsync(ct);
        }

        await s.DrainValuationsAsync();

        // The batch alone (this collection runs on its own): the live managed heap after a full collection, every 100 ms; its peak above
        // the baseline is the run's working set, at most 64 MB (spec §4).
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var rows = arrangement["coverage"]!.AsArray().SelectMany(c => (string)c!["itemKind"]! == "Fees"
            ? new object[]
            {
                new { matterId = (string)c["matterId"]!, itemKind = "Fees", fromMonth = (string)c["fromMonth"]!, toMonth = (string?)"2026-09-01", matterDiscountPercent = (decimal?)10m },
                new { matterId = (string)c["matterId"]!, itemKind = "Fees", fromMonth = (string)"2026-10-01", toMonth = (string?)c["toMonth"], matterDiscountPercent = (decimal?)5m },
            }
            : [new { matterId = (string)c["matterId"]!, itemKind = (string)c["itemKind"]!, fromMonth = (string)c["fromMonth"]!, toMonth = (string?)c["toMonth"], matterDiscountPercent = (decimal?)null }]).ToList();
        await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/coverage", new { version = (int)arrangement["version"]!, coverage = rows }, ct).OkAsync(ct);
        GC.Collect();
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        var peak = baseline;
        using var sampling = new CancellationTokenSource();
        var sampler = Task.Run(async () =>
        {
            while (!sampling.IsCancellationRequested)
            {
                peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true));
                await Task.Delay(100, CancellationToken.None);
            }
        }, CancellationToken.None);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // The unit's own work, measured: its handler run directly (the job runner's lease renewals and cancel checks depend on time,
        // not on lines, and are not the unit's statements).
        var batch = (string)(await s.Api.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { (string)arrangement["id"]! }, feesTo = "2026-10-31" }, ct)
            .OkAsync(ct, HttpStatusCode.Accepted))["id"]!;
        await s.RunHandlerAsync("prebill-batch", Guid.Parse(batch));
        var unit = (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}/units", ct))!["items"]![0]!["id"]!;
        // The published configuration (Tenant Settings) is cached for 30 s from when it was read: read it afresh now, so the cached copy
        // outlives the measured unit (a 50,000-line unit takes about 13 s on CI). Read earlier, it could expire in the middle of the unit
        // and be read once more: 38 or 39 commands from run to run, depending only on how long the steps before took.
        s.Factory.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>().Remove($"configuration:published:{LegalDesk.Platform.Tenancy.Contracts.TenantSchema.ForSlug(s.Tenant)}");
        await using (var warm = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await warm.ServiceProvider.GetRequiredService<LegalDesk.Platform.Configuration.Contracts.ITenantSettings>().GetAsync(ct);
        }

        await QueryBudgets.MeasuredWorkAsync("Pre-bill emission, per unit", () => s.RunHandlerAsync("prebill-unit", Guid.Parse(unit)));
        clock.Stop();
        await sampling.CancelAsync();
        await sampler;
        var megabytes = (peak - baseline) / 1024.0 / 1024.0;
        TestContext.Current.TestOutputHelper?.WriteLine($"{Lines:N0}-line emission: {clock.ElapsedMilliseconds} ms, peak live heap +{megabytes:F1} MB");
        Assert.True(megabytes < 64, $"peak live heap +{megabytes:F1} MB");
        var prebill = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?batchId={batch}", ct))!["items"]![0]!;
        Assert.Equal(Lines, (int)prebill["lines"]!);
        Assert.Equal(["2026-09-01", "2026-10-01"], (await SectionAsync(s.Api, (string)prebill["id"]!, ct))["discountLines"]!.AsArray().Select(d => (string)d!["month"]!));
    }
}
