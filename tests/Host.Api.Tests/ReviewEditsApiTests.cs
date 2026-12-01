using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.TestSupport;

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
}
