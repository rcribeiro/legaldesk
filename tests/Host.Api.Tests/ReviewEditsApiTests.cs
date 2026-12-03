using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Review edits on the Matter route (docs/specs/time-review-by-matter.md §3.6, Examples 15 and 16): transfer to another Matter,
/// a new day, and recording an entry from Revisão por caso. Synthetic data only.
/// </summary>
public sealed class ReviewEditsApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_Matter_reviewer_transfers_moves_and_records_entries_on_the_Matters_they_review()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "review_edits";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var admin = team.Admin;
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.Partner, ["carla.lider"], ct);
        var matter = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/matters/{team.Matter}", ct), ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/matters/{team.Matter}", new
        {
            version = (int)matter["version"]!,
            title = (string)matter["title"]!,
            openedOn = (string)matter["openedOn"]!,
            confidential = false,
            otherReviewerIds = new[] { team.Carla },
        }, ct), ct);
        var clientId = (string)matter["client"]!["id"]!;
        var m2 = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/matters",
            new { clientId, title = "Contencioso Fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var m3 = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/matters",
            new { clientId, title = "Parecer Fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(-2));
        async Task<JsonObject> RecordAsync(int minutes) =>
            await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = team.Bruno,
                matterId = team.Matter,
                activityTypeId = team.ActivityType,
                workedOn = $"{day:yyyy-MM-dd}",
                minutes,
                narrative = "Pesquisa fictícia",
            }, ct), ct, HttpStatusCode.Created);
        async Task<JsonObject> GetAsync(JsonObject entry) => await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/time-entries/{entry["id"]}", ct), ct);
        async Task<JsonObject> BillingAsync(string action, JsonObject entry, object? values = null)
        {
            var item = JsonSerializerExtensions.ToJsonObject(values ?? new { });
            item["id"] = (string)entry["id"]!;
            item["version"] = (int)(await GetAsync(entry))["version"]!;
            return (await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries/billing-review",
                new JsonObject { ["action"] = action, ["items"] = new JsonArray(item) }, ct), ct))["results"]![0]!.AsObject();
        }

        async Task<JsonArray> TransferAsync(string to, params JsonObject[] list)
        {
            var items = new JsonArray();
            foreach (var e in list)
            {
                items.Add(new JsonObject { ["id"] = (string)e["id"]!, ["version"] = (int)(await GetAsync(e))["version"]! });
            }

            return (await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries/transfer",
                new JsonObject { ["matterId"] = to, ["items"] = items }, ct), ct))["results"]!.AsArray();
        }

        // Example 15: a Pending, Reviewed entry with a cut Billable Time moves to M2: Billing Pending, quality Pending, following again.
        var entry = await RecordAsync(120);
        Assert.True((bool)(await BillingAsync("set-billable-time", entry, new { billableMinutes = 60 }))["ok"]!);
        Assert.True((bool)(await BillingAsync("mark-reviewed", entry))["ok"]!);
        Assert.True((bool)(await TransferAsync(m2, entry))[0]!["ok"]!);
        var moved = await GetAsync(entry);
        Assert.Equal((m2, "Pending", "Pending", 120), ((string)moved["matter"]!["id"]!, (string)moved["approval"]!["status"]!,
            (string)moved["billingReview"]!["status"]!, (int)moved["billableMinutes"]!));
        var history = (await admin.GetFromJsonAsync<JsonArray>($"/api/time-entries/{entry["id"]}/approval-history", ct))!;
        Assert.Contains(history, h => (string)h!["action"]! == "transfer");
        Assert.Contains(history, h => (string)h!["action"]! == "review-reset");

        // M2 is not on Carla's route: moving it on again is refused; an Approved entry on M1 is refused; a blocked Matter too.
        Assert.Equal("not-your-matter", (string)(await TransferAsync(team.Matter, entry))[0]!["code"]!);
        var approved = await RecordAsync(30);
        var current = await GetAsync(approved);
        await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync($"/api/time-entries/{approved["id"]}/approval", new { action = "Approve", version = (int)current["version"]! }, ct), ct);
        Assert.Equal("entry-approved", (string)(await TransferAsync(m2, approved))[0]!["code"]!);
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync($"/api/matters/{m3}/block-time-entries", new { reason = "Suspenso" }, ct), ct);
        Assert.Equal("matter-time-entries-blocked", (string)(await TransferAsync(m3, await RecordAsync(30)))[0]!["code"]!);

        // A new day on the Matter route; an Approved entry refuses it.
        var dated = await RecordAsync(45);
        var dayBefore = day.AddDays(-1);
        var edit = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync($"/api/time-entries/{dated["id"]}/review-edit",
            new { version = (int)(await GetAsync(dated))["version"]!, workedOn = $"{dayBefore:yyyy-MM-dd}" }, ct), ct);
        Assert.True((bool)edit["results"]![0]!["ok"]!);
        Assert.Equal($"{dayBefore:yyyy-MM-dd}", (string)(await GetAsync(dated))["workedOn"]!);
        var refusedDay = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync($"/api/time-entries/{approved["id"]}/review-edit",
            new { version = (int)(await GetAsync(approved))["version"]!, workedOn = $"{dayBefore:yyyy-MM-dd}" }, ct), ct);
        Assert.Equal("entry-approved", (string)refusedDay["results"]![0]!["code"]!);

        // Example 16: Carla records for Bruno on M1 from review: Pending / Pending, billed as Bruno; on M2 (no route): 403.
        object Record(string matterId) => new
        {
            professionalId = team.Bruno,
            matterId,
            activityTypeId = team.ActivityType,
            workedOn = $"{day:yyyy-MM-dd}",
            minutes = 30,
            narrative = "Reunião fictícia",
            onReview = true,
        };
        var recorded = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries", Record(team.Matter), ct), ct, HttpStatusCode.Created);
        var seen = await GetAsync(recorded);
        Assert.Equal((team.Bruno, team.Bruno, "Pending", "Pending"), ((string)seen["professional"]!["id"]!, (string)seen["billedAs"]!["id"]!,
            (string)seen["approval"]!["status"]!, (string)seen["billingReview"]!["status"]!));
        Assert.Equal(HttpStatusCode.Forbidden, (await carla.PostAsJsonAsync("/api/time-entries", Record(m2), ct)).StatusCode);
    }

    /// <summary>The refusals and edges of review edits: no-ops, stale versions, locks, closed and e-billed targets, the Permission, the cap, and Billing's coverage told for both Matters.</summary>
    [Fact]
    public async Task Review_edits_refuse_each_entry_for_its_own_reason_and_tell_Billing_about_both_Matters()
    {
        var ct = TestContext.Current.CancellationToken;
        var coverage = new RecordingCoverage();
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IWorkRecordedHandler>(_ => coverage)));
        const string tenant = "review_edit_rules";
        var (team, carla, m2, day) = await SetUpAsync(factory, tenant, ct);
        var admin = team.Admin;
        async Task<JsonObject> RecordAsync(int minutes) =>
            await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = team.Bruno,
                matterId = team.Matter,
                activityTypeId = team.ActivityType,
                workedOn = $"{day:yyyy-MM-dd}",
                minutes,
                narrative = "Pesquisa fictícia",
            }, ct), ct, HttpStatusCode.Created);
        async Task<int> VersionAsync(JsonObject e) => (int)(await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/time-entries/{e["id"]}", ct), ct))["version"]!;
        async Task<JsonArray> TransferAsync(HttpClient who, string to, object? ebilling, params (JsonObject Entry, int? Version)[] list)
        {
            var items = new JsonArray();
            foreach (var (e, v) in list)
            {
                items.Add(new JsonObject { ["id"] = (string)e["id"]!, ["version"] = v ?? await VersionAsync(e) });
            }

            var body = new JsonObject { ["matterId"] = to, ["items"] = items, ["ebilling"] = ebilling is null ? null : JsonSerializerExtensions.ToJsonObject(ebilling) };
            return (await WorkGroupTeam.JsonAsync(await who.PostAsJsonAsync("/api/time-entries/transfer", body, ct), ct))["results"]!.AsArray();
        }

        static string? Code(JsonNode? r) => (bool)r!["ok"]! ? null : (string)r["code"]!;

        // Per entry: same Matter, stale version, on a Pre-bill; the good one moves, and Billing hears of both Matters once.
        var good = await RecordAsync(30);
        var stale = await RecordAsync(30);
        var locked = await RecordAsync(30);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == Guid.Parse((string)locked["id"]!))
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.OnPreBill, true), ct);
        }

        coverage.Calls.Clear();
        var answers = await TransferAsync(carla, m2, null, (good, null), (stale, await VersionAsync(stale) + 7), (locked, null));
        Assert.Equal([null, "stale", "entry-locked"], answers.Select(Code));
        Assert.Equal(new[] { $"recorded:{m2}", $"removed:{team.Matter}" }.Order(StringComparer.Ordinal), coverage.Calls.Order(StringComparer.Ordinal));
        Assert.Equal("same-matter", Code((await TransferAsync(carla, team.Matter, null, (stale, null)))[0]));
        var sameDay = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync($"/api/time-entries/{stale["id"]}/review-edit",
            new { version = await VersionAsync(stale), workedOn = $"{day:yyyy-MM-dd}" }, ct), ct);
        Assert.Equal("same-day", Code(sameDay["results"]![0]));

        // A target Matter closed before the entry's day; one whose Client is e-billed asks for codes, and takes valid ones.
        var clientId = (string)(await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/matters/{team.Matter}", ct), ct))["client"]!["id"]!;
        var closed = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId, title = "Encerrado Fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync($"/api/matters/{closed}/close", new { reason = "Concluído", on = "2024-06-30" }, ct), ct);
        Assert.Equal("matter-closed", Code((await TransferAsync(carla, closed, null, (stale, null)))[0]));
        await WorkGroupTeam.JsonAsync(await admin.PostAsync("/api/ebilling/seed-sets/UTBMS-LIT-1997/activate", null, ct), ct, HttpStatusCode.Created);
        var listed = (await admin.GetFromJsonAsync<JsonNode>("/api/ebilling/code-sets", ct))!;
        var sets = listed is JsonArray array ? array : listed["items"]!.AsArray();
        var setId = (string)sets.First(x => (string)x!["key"]! == "UTBMS-LIT-1997")!["id"]!;
        var ebilled = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Cliente Fatura Eletrônica Fictícia", taxId = "44555666000181" },
        }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/clients/{ebilled["id"]}/ebilling-profile", new { version = 0, enabled = true, codeSetId = setId, format = "Ledes1998B" }, ct), ct);
        var ebilledMatter = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/matters",
            new { clientId = (string)ebilled["id"]!, title = "Litígio Fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        Assert.Equal("ebilling-code-required", Code((await TransferAsync(carla, ebilledMatter, null, (stale, null)))[0]));
        Assert.Null(Code((await TransferAsync(carla, ebilledMatter, new { phase = "L100", task = "L110", activity = "A102" }, (stale, null)))[0]));

        // Eva reviews the Matter with the Advogado role: on the route, but the Profile doesn't allow review edits.
        var matter = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/matters/{team.Matter}", ct), ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/matters/{team.Matter}", new
        {
            version = (int)matter["version"]!,
            title = (string)matter["title"]!,
            openedOn = (string)matter["openedOn"]!,
            confidential = false,
            otherReviewerIds = new[] { team.Carla, team.Eva },
        }, ct), ct);
        var eva = factory.CreateClient().As("eva.socia", tenant, "user");
        Assert.Equal("review-edit-not-permitted", Code((await TransferAsync(eva, m2, null, (await RecordAsync(15), null)))[0]));

        // At most 500 entries at once.
        var tooMany = new JsonArray();
        for (var i = 0; i < 501; i++)
        {
            tooMany.Add(new JsonObject { ["id"] = Guid.NewGuid().ToString(), ["version"] = 0 });
        }

        var refused = await carla.PostAsJsonAsync("/api/time-entries/transfer", new JsonObject { ["matterId"] = m2, ["items"] = tooMany }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("too-many", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
    }

    /// <summary>Example 14's review edits: a Reclassification Window lets a transfer through a closed month, not a day change.</summary>
    [Fact]
    public async Task On_a_closed_day_a_window_passes_a_transfer_but_a_day_change_needs_an_unlock()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new TestClock(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.FromHours(-3)));
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        const string tenant = "review_edit_cutoff";
        var (team, carla, m2, _) = await SetUpAsync(factory, tenant, ct);
        var admin = team.Admin;
        var october = await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = "2026-10-20",
            minutes = 60,
            narrative = "Análise fictícia",
        }, ct), ct, HttpStatusCode.Created);
        var settings = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/configuration/settings", ct), ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/configuration/settings",
            new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.cutoff.monthly"] = true } }, ct), ct);
        clock.Now = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.FromHours(-3)); // October is closed
        async Task<int> VersionAsync() => (int)(await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/time-entries/{october["id"]}", ct), ct))["version"]!;
        async Task<string?> TransferAsync() => (await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries/transfer",
            new { matterId = m2, items = new[] { new { id = (string)october["id"]!, version = await VersionAsync() } } }, ct), ct))["results"]![0]!["code"]?.GetValue<string>();
        async Task<string?> MoveDayAsync() => (await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync($"/api/time-entries/{october["id"]}/review-edit",
            new { version = await VersionAsync(), workedOn = "2026-10-21" }, ct), ct))["results"]![0]!["code"]?.GetValue<string>();

        Assert.Equal("period-closed", await TransferAsync());
        Assert.Equal(HttpStatusCode.OK, (await carla.GetAsync("/api/me/access", ct)).StatusCode); // a known User for the window
        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/reclassification-windows",
            new { users = new[] { "carla.lider" }, from = "2026-10-01", to = "2026-10-31", until = "2026-12-15T23:59", reason = "Revisão de cobrança" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal("period-closed", await MoveDayAsync());
        Assert.Null(await TransferAsync());
        await using var scope = factory.Services.CreateTenantScope(tenant);
        var use = Assert.Single(await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntryCutoffUses.AsNoTracking()
            .Where(u => u.TimeEntryId == Guid.Parse((string)october["id"]!)).ToListAsync(ct));
        Assert.Equal((CutoffBypass.ReclassificationWindow, "transfer", "carla.lider"), (use.Bypass, use.Action, use.UsedBy));
    }

    /// <summary>A 500-entry transfer runs a fixed number of queries (docs/specs/time-review-by-matter.md §4).</summary>
    [Fact]
    [QueryBudget("POST /api/time-entries/transfer (500 entries)")]
    public async Task A_500_entry_transfer_stays_within_its_query_budget()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "review_edit_budget";
        var (team, carla, m2, day) = await SetUpAsync(factory, tenant, ct);
        var ids = new List<Guid>();
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var now = DateTimeOffset.UtcNow;
            // Twenty days back, kept in the month of `day`: the budget counts Billing's coverage once per (Matter, month), so entries
            // that straddled a month boundary (any run on the 1st to the 21st) would measure two months, not the one the budget is for.
            DateOnly Within(int back) => day.AddDays(-back) is var d && d.Month == day.Month ? d : new DateOnly(day.Year, day.Month, 1);
            foreach (var (worker, i) in Enumerable.Range(0, 500).Select(i => (i % 2 == 0 ? team.Bruno : team.Eva, i)))
            {
                var entry = TimeEntry.Create(new TimeEntryData(Guid.Parse(worker), Guid.Parse(team.Matter), Guid.Parse(team.ActivityType), Within(i % 20), 10,
                    $"Entrada sintética {i}", null, true), "test", now);
                db.TimeEntries.Add(entry);
                ids.Add(entry.Id);
            }

            await db.SaveChangesAsync(ct);
        }

        Dictionary<Guid, int> versions;
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            versions = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking()
                .Where(e => e.MatterId == Guid.Parse(team.Matter)).ToDictionaryAsync(e => e.Id, e => e.Version, ct);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/time-entries/transfer")
        {
            Content = JsonContent.Create(new { matterId = m2, items = ids.Select(id => new { id, version = versions[id] }).ToArray() }),
        };
        var response = await carla.MeasuredAsync("POST /api/time-entries/transfer (500 entries)", request, ct);
        var body = await WorkGroupTeam.JsonAsync(response, ct);
        Assert.Equal(500, (int)body["done"]!);
    }

    private static async Task<(WorkGroupTeam Team, HttpClient Carla, string M2, DateOnly Day)> SetUpAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, string tenant, CancellationToken ct)
    {
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var admin = team.Admin;
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.Partner, ["carla.lider"], ct);
        var matter = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/matters/{team.Matter}", ct), ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync($"/api/matters/{team.Matter}", new
        {
            version = (int)matter["version"]!,
            title = (string)matter["title"]!,
            openedOn = (string)matter["openedOn"]!,
            confidential = false,
            otherReviewerIds = new[] { team.Carla },
        }, ct), ct);
        var m2 = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/matters",
            new { clientId = (string)matter["client"]!["id"]!, title = "Contencioso Fictício", openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created))["id"]!;
        return (team, factory.CreateClient().As("carla.lider", tenant, "user"), m2, DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(-2)));
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    /// <summary>Records which Matters Billing's coverage was told about.</summary>
    private sealed class RecordingCoverage : IWorkRecordedHandler
    {
        public ConcurrentQueue<string> Calls { get; } = new();

        public Task<IReadOnlyList<string>> OnWorkRecordedAsync(Guid matterId, string kind, DateOnly day, string user, CancellationToken cancellationToken)
        {
            Calls.Enqueue($"recorded:{matterId}");
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        public Task OnWorkRemovedAsync(Guid matterId, string kind, DateOnly day, string user, CancellationToken cancellationToken)
        {
            Calls.Enqueue($"removed:{matterId}");
            return Task.CompletedTask;
        }
    }
}
