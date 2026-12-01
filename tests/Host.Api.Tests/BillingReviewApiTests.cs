using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.TestSupport;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Billing Review and the billing actions (docs/specs/time-review-by-matter.md §3.3-§3.5, Acceptance Examples 2, 5-11, 13, 18,
/// 24, 25; ADR-0053): the Matter route, per-action Permissions, the own-time rule, what each review freezes, the review reset,
/// and the matter-wide action. Synthetic data only.
/// </summary>
public sealed class BillingReviewApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task The_Matter_route_reviews_billing_independently_of_the_quality_review()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "billing_review";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var admin = team.Admin;
        // Carla reviews the Matter (an Other Reviewer, Sócio revisor); Davi is Sócio revisor with no role on it.
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.Partner, ["carla.lider", "davi.lider"], ct);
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
        var davi = factory.CreateClient().As("davi.lider", tenant, "user");
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3).AddDays(-1)).ToString("yyyy-MM-dd");

        async Task<JsonObject> RecordAsync(HttpClient who, string professional, int minutes) =>
            await WorkGroupTeam.JsonAsync(await who.PostAsJsonAsync("/api/time-entries", new
            {
                professionalId = professional,
                matterId = team.Matter,
                activityTypeId = team.ActivityType,
                workedOn = day,
                minutes,
                narrative = "Pesquisa fictícia",
            }, ct), ct, HttpStatusCode.Created);
        async Task<JsonObject> GetAsync(JsonObject entry) => await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/time-entries/{entry["id"]}", ct), ct);
        async Task<JsonObject> ActAsync(HttpClient who, string action, JsonObject entry, object? values = null, string? justification = null)
        {
            var item = new JsonObject { ["id"] = (string)entry["id"]!, ["version"] = (int)(await GetAsync(entry))["version"]! };
            foreach (var (k, v) in JsonSerializerExtensions.ToJsonObject(values ?? new { }))
            {
                item[k] = v?.DeepClone();
            }

            var response = await who.PostAsJsonAsync("/api/time-entries/billing-review", new JsonObject
            {
                ["action"] = action,
                ["items"] = new JsonArray(item),
                ["justification"] = justification,
            }, ct);
            return (await WorkGroupTeam.JsonAsync(response, ct))["results"]![0]!.AsObject();
        }

        static string? Code(JsonObject result) => (bool)result["ok"]! ? null : (string)result["code"]!;

        // Example 2: a cut never touches the worked time; rounded up to the increment.
        var entry = await RecordAsync(team.Lawyer, team.Bruno, 100);
        Assert.Null(Code(await ActAsync(carla, "set-billable-time", entry, new { billableMinutes = 45 })));
        var cut = await GetAsync(entry);
        Assert.Equal((100, 50), ((int)cut["minutes"]!, (int)cut["billableMinutes"]!));

        // Example 11: no route, no billing action; the team route and approve-any don't give it.
        Assert.Equal("not-your-matter", Code(await ActAsync(davi, "set-billable-time", entry, new { billableMinutes = 30 })));

        // Example 6: Reviewed freezes the billing fields until an undo.
        Assert.Null(Code(await ActAsync(carla, "mark-reviewed", entry)));
        Assert.Equal("entry-billing-reviewed", Code(await ActAsync(carla, "set-billable-time", entry, new { billableMinutes = 60 })));
        Assert.Equal("Reviewed", (string)(await GetAsync(entry))["billingReview"]!["status"]!);

        // Example 7: the worker's edit of the record resets it; editing only the note keeps it.
        var saved = await GetAsync(entry);
        object Edit(JsonObject e, string narrative, string? note) => new
        {
            version = (int)e["version"]!,
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes = (int)e["minutes"]!,
            narrative,
            note,
        };
        saved = await WorkGroupTeam.JsonAsync(await team.Lawyer.PutAsJsonAsync($"/api/time-entries/{entry["id"]}", Edit(saved, "Pesquisa fictícia", "nota interna"), ct), ct);
        Assert.Equal("Reviewed", (string)saved["billingReview"]!["status"]!);
        saved = await WorkGroupTeam.JsonAsync(await team.Lawyer.PutAsJsonAsync($"/api/time-entries/{entry["id"]}", Edit(saved, "Pesquisa fictícia revista", "nota interna"), ct), ct);
        Assert.Equal("Pending", (string)saved["billingReview"]!["status"]!);
        Assert.Equal(50, (int)(await GetAsync(entry))["billableMinutes"]!); // the reviewer's Billable Time stays (the lawyer doesn't see it)

        // Example 13: the timesheet never changes the billable flag or the billed-as Professional.
        var refused = await admin.PutAsJsonAsync($"/api/time-entries/{entry["id"]}", new
        {
            version = (int)saved["version"]!,
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = day,
            minutes = 100,
            narrative = "Pesquisa fictícia revista",
            billable = false,
        }, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("billable-on-review", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // Examples 5 and 24: Carla approves on the Matter route; the approval freezes the record, not the billing.
        var approve = await carla.PostAsJsonAsync($"/api/time-entries/{entry["id"]}/approval", new { action = "Approve", version = (int)saved["version"]! }, ct);
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        Assert.Null(Code(await ActAsync(carla, "edit-narrative", entry, new { narrative = "Pesquisa de jurisprudência sobre o tema fictício" })));
        Assert.Null(Code(await ActAsync(carla, "set-billable", entry, new { billable = false })));
        var approved = await GetAsync(entry);
        Assert.Equal(("Approved", "Pending", false), ((string)approved["approval"]!["status"]!, (string)approved["billingReview"]!["status"]!, (bool)approved["billable"]!));
        Assert.Null(Code(await ActAsync(carla, "mark-reviewed", entry)));
        Assert.Equal("entry-billing-reviewed", Code(await ActAsync(carla, "edit-narrative", entry, new { narrative = "Outra" })));

        // Example 25 (interim): billed-as by a Matter reviewer, never on one's own time.
        var other = await RecordAsync(team.Lawyer, team.Bruno, 60);
        Assert.Null(Code(await ActAsync(carla, "set-billed-as", other, new { billedAsProfessionalId = team.Eva })));
        Assert.Equal(team.Eva, (string)(await GetAsync(other))["billedAs"]!["id"]!);

        // Examples 9 and 10: a reviewer's own time on a Matter they review: billing actions yes, billed-as never.
        var own = await RecordAsync(carla, team.Carla, 60);
        Assert.Null(Code(await ActAsync(carla, "set-billable-time", own, new { billableMinutes = 30 })));
        Assert.Null(Code(await ActAsync(carla, "mark-reviewed", own)));
        Assert.Equal("billed-as-own-time", Code(await ActAsync(carla, "set-billed-as", own, new { billedAsProfessionalId = team.Eva })));

        // Example 8: a Rejected entry can't be marked reviewed.
        var reason = await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/rejection-reasons", new { name = "Descrição insuficiente" }, ct), ct, HttpStatusCode.Created);
        var toReject = await RecordAsync(team.Lawyer, team.Bruno, 30);
        Assert.Equal(HttpStatusCode.OK, (await carla.PostAsJsonAsync($"/api/time-entries/{toReject["id"]}/approval",
            new { action = "Reject", version = (int)toReject["version"]!, reasonIds = new[] { (string)reason["id"]! } }, ct)).StatusCode);
        Assert.Equal("entry-rejected", Code(await ActAsync(carla, "mark-reviewed", toReject)));

        // Example 4: with justifyBillableCuts on, a cut below the worked time needs a reason, kept in the history.
        var settings = await WorkGroupTeam.JsonAsync(await admin.GetAsync("/api/configuration/settings", ct), ct);
        await WorkGroupTeam.JsonAsync(await admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?> { ["timeExpense.justifyBillableCuts"] = true },
        }, ct), ct);
        var justified = await RecordAsync(team.Lawyer, team.Bruno, 120);
        Assert.Equal("justification-required", Code(await ActAsync(carla, "set-billable-time", justified, new { billableMinutes = 60 })));
        Assert.Null(Code(await ActAsync(carla, "set-billable-time", justified, new { billableMinutes = 60 }, "Pesquisa repetida")));
        var history = (await admin.GetFromJsonAsync<JsonArray>($"/api/time-entries/{justified["id"]}/approval-history", ct))!;
        var row = history.Single(h => (string)h!["action"]! == "billable-time")!;
        Assert.Equal(("Billing", "Pesquisa repetida", 60), ((string)row["kind"]!, (string)row["text"]!, (int)row["changes"]![0]!["after"]!));

        // Example 18: matter-wide, with the count the User confirmed.
        var pending = await WorkGroupTeam.JsonAsync(await carla.PostAsJsonAsync("/api/time-entries/billing-review/matter",
            new { matterId = team.Matter, from = day, to = day, expectedPending = 999 }, ct), ct, HttpStatusCode.Conflict);
        Assert.Contains("counts-changed", pending.ToJsonString(), StringComparison.Ordinal);
    }
}
