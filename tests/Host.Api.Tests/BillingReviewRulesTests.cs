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
/// Billing Review's limits and edges (docs/specs/time-review-by-matter.md §3.3-§3.4, Examples 3, 10, 11, 17, 18): Billable Time's
/// range and "follow again", locks, per-entry answers in bulk, the 2,000 cap, the own-time rule's refusals, and Billing's
/// coverage told when a billing action changes the billable flag (ADR-0045 §2). Synthetic data only.
/// </summary>
public sealed class BillingReviewRulesTests(DatabaseFixture database)
{
    [Fact]
    public async Task Billing_actions_answer_each_entry_respect_locks_and_limits_and_tell_Billing()
    {
        var ct = TestContext.Current.CancellationToken;
        var coverage = new RecordingCoverage();
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IWorkRecordedHandler>(_ => coverage)));
        const string tenant = "billing_rules";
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
        var carla = factory.CreateClient().As("carla.lider", tenant, "user");
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(-1));
        async Task<JsonObject> RecordAsync(HttpClient who, string professional, int minutes) =>
            await WorkGroupTeam.JsonAsync(await who.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = professional,
                matterId = team.Matter,
                activityTypeId = team.ActivityType,
                workedOn = $"{day:yyyy-MM-dd}",
                minutes,
                narrative = "Pesquisa fictícia",
            }, ct), ct, HttpStatusCode.Created);
        async Task<JsonArray> ActAsync(HttpClient who, string action, IEnumerable<JsonObject> entries, object? values = null)
        {
            var items = new JsonArray();
            foreach (var entry in entries)
            {
                var current = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/time-entries/{entry["id"]}", ct), ct);
                var item = JsonSerializerExtensions.ToJsonObject(values ?? new { });
                item["id"] = (string)entry["id"]!;
                item["version"] = (int)current["version"]!;
                items.Add(item);
            }

            return (await WorkGroupTeam.JsonAsync(await who.PostAsJsonAsync("/api/time-entries/billing-review", new JsonObject { ["action"] = action, ["items"] = items }, ct), ct))["results"]!.AsArray();
        }

        static string? Code(JsonNode? result) => (bool)result!["ok"]! ? null : (string)result["code"]!;

        // Example 3: above worked is accepted; over 24 hours is out-of-range; null follows the worked time again.
        var entry = await RecordAsync(team.Lawyer, team.Bruno, 120);
        Assert.Null(Code((await ActAsync(carla, "set-billable-time", [entry], new { billableMinutes = 150 }))[0]));
        Assert.Equal("out-of-range", Code((await ActAsync(carla, "set-billable-time", [entry], new { billableMinutes = 1450 }))[0]));
        Assert.Null(Code((await ActAsync(carla, "set-billable-time", [entry], new { billableMinutes = (int?)null }))[0]));
        var followed = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/time-entries/{entry["id"]}", ct), ct);
        Assert.Equal((120, false), ((int)followed["billableMinutes"]!, (bool)followed["billableMinutesSet"]!));

        // Billing's coverage hears of billable → non-billable and back, once per Matter and day.
        coverage.Calls.Clear();
        var other = await RecordAsync(team.Lawyer, team.Bruno, 30);
        coverage.Calls.Clear();
        Assert.All(await ActAsync(carla, "set-billable", [entry, other], new { billable = false }), r => Assert.Null(Code(r)));
        Assert.Equal([$"removed:{team.Matter}:{day:yyyy-MM-dd}"], coverage.Calls);
        coverage.Calls.Clear();
        Assert.All(await ActAsync(carla, "set-billable", [entry], new { billable = true }), r => Assert.Null(Code(r)));
        Assert.Contains($"recorded:{team.Matter}:{day:yyyy-MM-dd}", coverage.Calls);

        // Examples 17 and 18: one of three on a Pre-bill answers entry-locked, the others pass; approval is locked too.
        var a = await RecordAsync(team.Lawyer, team.Bruno, 30);
        var b = await RecordAsync(team.Lawyer, team.Bruno, 30);
        var onPrebill = await RecordAsync(team.Lawyer, team.Bruno, 30);
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == Guid.Parse((string)onPrebill["id"]!))
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.OnPreBill, true), ct);
        }

        Assert.Equal([null, null, "entry-locked"], (await ActAsync(carla, "mark-reviewed", [a, b, onPrebill])).Select(Code));
        var locked = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/time-entries/{onPrebill["id"]}", ct), ct);
        var approve = await carla.PostAsJsonAsync($"/api/time-entries/{onPrebill["id"]}/approval", new { action = "Approve", version = (int)locked["version"]! }, ct);
        Assert.Contains("entry-locked", await approve.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // Examples 10 and 11: Davi, with billing-review-any but on no route, is refused on his own time; on Bruno's he acts.
        var any = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/access/profiles", new
        {
            name = "Revisor de todos os casos",
            permissions = new[] { Permissions.TimeEntriesRecord, Permissions.TimeEntriesBillingReview, Permissions.TimeEntriesBillingReviewAny, Permissions.TimeEntriesEditBillableTime },
        }, ct), ct, HttpStatusCode.Created);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/access/users/davi.lider/profiles", new
        {
            version = await WorkGroupTeam.VersionAsync(admin, "davi.lider", ct),
            profileIds = new[] { (string)any["id"]! },
        }, ct), ct);
        var davi = factory.CreateClient().As("davi.lider", tenant, "user");
        var davis = await RecordAsync(davi, team.Davi, 60);
        Assert.Equal("billable-own-time", Code((await ActAsync(davi, "set-billable-time", [davis], new { billableMinutes = 30 }))[0]));
        Assert.Equal("cannot-review-own", Code((await ActAsync(davi, "mark-reviewed", [davis]))[0]));
        Assert.Equal("entry-billing-reviewed", Code((await ActAsync(davi, "set-billable-time", [b], new { billableMinutes = 20 }))[0])); // b was marked reviewed above

        // Example 18: more than 2,000 Pending entries in the period: too-many, nothing marked.
        await using (var scope = factory.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            var now = DateTimeOffset.UtcNow;
            for (var i = 0; i < 2_001; i++)
            {
                db.TimeEntries.Add(TimeEntry.Create(new TimeEntryData(Guid.Parse(team.Eva), Guid.Parse(team.Matter), Guid.Parse(team.ActivityType),
                    day.AddDays(-10), 10, $"Entrada sintética {i}", null, true), "test", now));
            }

            await db.SaveChangesAsync(ct);
        }

        var tooMany = await carla.PostAsJsonAsync("/api/time-entries/billing-review/matter",
            new { matterId = team.Matter, from = $"{day.AddDays(-10):yyyy-MM-dd}", to = $"{day.AddDays(-10):yyyy-MM-dd}", expectedPending = 2_001 }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooMany.StatusCode);
        Assert.Contains("too-many", await tooMany.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
    }

    /// <summary>Records what Billing's coverage was told.</summary>
    private sealed class RecordingCoverage : IWorkRecordedHandler
    {
        public ConcurrentQueue<string> Calls { get; } = new();

        public Task<IReadOnlyList<string>> OnWorkRecordedAsync(Guid matterId, string kind, DateOnly day, string user, CancellationToken cancellationToken)
        {
            Calls.Enqueue($"recorded:{matterId}:{day:yyyy-MM-dd}");
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        public Task OnWorkRemovedAsync(Guid matterId, string kind, DateOnly day, string user, CancellationToken cancellationToken)
        {
            Calls.Enqueue($"removed:{matterId}:{day:yyyy-MM-dd}");
            return Task.CompletedTask;
        }
    }
}
