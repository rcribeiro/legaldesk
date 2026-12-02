using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Shared Entries (docs/specs/timesheet-productivity.md §3.10; LegalDesk 12 "vinculados"): offer, notify, accept, sync, edit stops
/// the sync, reject, withdraw on delete, and who may be offered. Synthetic data only.
/// </summary>
public sealed class SharedEntryApiTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_colleague_accepts_a_shared_entry_which_follows_the_source_until_edited_and_another_rejects_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var (factory, team) = await StartAsync("shared_flow", ct);
        await using var _ = factory;
        var carla = factory.CreateClient().As("carla.lider", "shared_flow", "user");
        var eva = factory.CreateClient().As("eva.socia", "shared_flow", "user");
        var source = await EntryAsync(team, team.Lawyer, 60, "Audiência fictícia", ct);

        // Bruno shares with Carla and Eva (time and narrative follow by default); each is told who and which day.
        var offered = (await JsonAsync<JsonArray>(await team.Lawyer.PostAsJsonAsync($"/api/time-entries/{(string)source["id"]!}/shares",
            new { colleagues = new[] { new { professionalId = team.Carla }, new { professionalId = team.Eva } } }, ct), ct));
        Assert.Equal(2, offered.Count);
        var bell = (await carla.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray();
        Assert.Contains(bell, n => (string?)n!["kind"] == "time-entries.shared");

        // Carla's inbox: one pending, the source as it is now; she accepts it as it is.
        var inbox = await carla.GetFromJsonAsync<JsonObject>("/api/shared-entries", ct);
        var offer = Assert.Single(inbox!["items"]!.AsArray())!;
        Assert.Equal(("Pending", 60), ((string)offer["status"]!, (int)offer["source"]!["minutes"]!));
        var accepted = await JsonAsync<JsonObject>(await carla.PostAsJsonAsync($"/api/shared-entries/{(string)offer["id"]!}/accept", new { version = (int)offer["version"]! }, ct), ct);
        var carlasEntry = (string)accepted["colleagueEntryId"]!;
        var mine = await carla.GetFromJsonAsync<JsonObject>($"/api/time-entries/{carlasEntry}", ct);
        Assert.Equal((team.Carla, 60, "Audiência fictícia", true), ((string)mine!["professional"]!["id"]!, (int)mine["minutes"]!, (string)mine["narrative"]!, (bool)mine["billable"]!));
        // Answered: the bell's notice of the offer is taken back.
        Assert.DoesNotContain((await carla.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray(), n => (string?)n!["kind"] == "time-entries.shared");

        // Bruno changes his entry: Carla's follows while it is Pending.
        source = await UpdateAsync(team.Lawyer, team, source, 90, "Audiência fictícia e ata", ct);
        mine = await carla.GetFromJsonAsync<JsonObject>($"/api/time-entries/{carlasEntry}", ct);
        Assert.Equal((90, "Audiência fictícia e ata"), ((int)mine!["minutes"]!, (string)mine["narrative"]!));

        // A change Carla's day can't take (it would pass 24 hours) leaves hers as it was, and Bruno is told.
        await JsonAsync<JsonObject>(await carla.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Carla,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = "2026-12-09",
            minutes = 1350,
            narrative = "Plantão fictício",
        }, ct), ct, HttpStatusCode.Created);
        source = await UpdateAsync(team.Lawyer, team, source, 120, "Audiência fictícia longa", ct);
        mine = await carla.GetFromJsonAsync<JsonObject>($"/api/time-entries/{carlasEntry}", ct);
        Assert.Equal(90, (int)mine!["minutes"]!);
        Assert.Contains((await team.Lawyer.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray(),
            n => (string?)n!["kind"] == "time-entries.shared-sync-refused" && (string?)n!["values"]!["colleague"] == "CF");

        // Carla edits hers: it follows no more.
        mine = await UpdateAsync(carla, team, mine, 30, "Ata fictícia", ct, team.Carla);
        source = await UpdateAsync(team.Lawyer, team, source, 60, "Audiência fictícia curta", ct);
        mine = await carla.GetFromJsonAsync<JsonObject>($"/api/time-entries/{carlasEntry}", ct);
        Assert.Equal((30, "Ata fictícia"), ((int)mine!["minutes"]!, (string)mine["narrative"]!));

        // Eva rejects with a note; answering twice is refused.
        var evas = Assert.Single((await eva.GetFromJsonAsync<JsonObject>("/api/shared-entries", ct))!["items"]!.AsArray())!;
        var rejected = await JsonAsync<JsonObject>(await eva.PostAsJsonAsync($"/api/shared-entries/{(string)evas["id"]!}/reject", new { version = (int)evas["version"]!, note = "Não participei" }, ct), ct);
        Assert.Equal(("Rejected", "Não participei"), ((string)rejected["status"]!, (string)rejected["rejectionNote"]!));
        await WorkGroupTeam.AssertProblemAsync(eva.PostAsJsonAsync($"/api/shared-entries/{(string)evas["id"]!}/accept", new { version = (int)rejected["version"]! }, ct), "already-answered", ct);
        Assert.Equal(1, (int)(await eva.GetFromJsonAsync<JsonObject>("/api/shared-entries?status=Rejected", ct))!["counts"]!["Rejected"]!);
    }

    [Fact]
    public async Task Deleting_the_source_withdraws_pending_offers_and_only_colleagues_with_a_sign_in_are_offered()
    {
        var ct = TestContext.Current.CancellationToken;
        var (factory, team) = await StartAsync("shared_rules", ct);
        await using var _ = factory;
        var carla = factory.CreateClient().As("carla.lider", "shared_rules", "user");
        var first = await EntryAsync(team, team.Lawyer, 30, "Reunião fictícia", ct);
        var second = await EntryAsync(team, team.Lawyer, 45, "Pesquisa fictícia", ct);
        foreach (var e in new[] { first, second })
        {
            await JsonAsync<JsonArray>(await team.Lawyer.PostAsJsonAsync($"/api/time-entries/{(string)e["id"]!}/shares", new { colleagues = new[] { new { professionalId = team.Carla } } }, ct), ct);
        }

        // Offering again to the same colleague adds nothing; the inbox pages newest first.
        var again = await JsonAsync<JsonArray>(await team.Lawyer.PostAsJsonAsync($"/api/time-entries/{(string)first["id"]!}/shares", new { colleagues = new[] { new { professionalId = team.Carla } } }, ct), ct);
        Assert.Single(again);
        var page = await carla.GetFromJsonAsync<JsonObject>("/api/shared-entries?pageSize=1", ct);
        Assert.Equal(2, (int)page!["counts"]!["Pending"]!);
        var rest = await carla.GetFromJsonAsync<JsonObject>($"/api/shared-entries?pageSize=1&after={(string)page["next"]!}", ct);
        Assert.NotEqual((string)page["items"]![0]!["id"]!, (string)rest!["items"]![0]!["id"]!);

        // The source deleted: Carla's pending offer is withdrawn, and its notice taken back (the other stays).
        Assert.Equal(HttpStatusCode.NoContent, (await team.Lawyer.DeleteAsync($"/api/time-entries/{(string)first["id"]!}?version={(int)first["version"]!}", ct)).StatusCode);
        var withdrawn = await carla.GetFromJsonAsync<JsonObject>("/api/shared-entries?status=Withdrawn", ct);
        Assert.Single(withdrawn!["items"]!.AsArray());
        Assert.Single((await carla.GetFromJsonAsync<JsonObject>("/api/notifications", ct))!["items"]!.AsArray(), n => (string?)n!["kind"] == "time-entries.shared");

        // Not to oneself; not to a Professional without a sign-in (LegalDesk 12: "ainda não é usuário do sistema").
        await WorkGroupTeam.AssertProblemAsync(team.Lawyer.PostAsJsonAsync($"/api/time-entries/{(string)second["id"]!}/shares", new { colleagues = new[] { new { professionalId = team.Bruno } } }, ct), "share-with-self", ct);
        var person = (string)(await JsonAsync<JsonObject>(await team.Admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Gil Fictício", taxId = "86288366757" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var category = (string)(await team.Admin.GetFromJsonAsync<JsonArray>("/api/professional-categories", ct))![0]!["id"]!;
        var gil = (string)(await JsonAsync<JsonObject>(await team.Admin.PostAsJsonAsync("/api/professionals", new
        {
            personId = person,
            initials = "GF",
            startedOn = "2024-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(team.Admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(team.Admin), categoryId = category, partner = false, dailyHours = 8m },
        }, ct), ct, HttpStatusCode.Created))["id"]!;
        await WorkGroupTeam.AssertProblemAsync(team.Lawyer.PostAsJsonAsync($"/api/time-entries/{(string)second["id"]!}/shares", new { colleagues = new[] { new { professionalId = gil } } }, ct), "professional-has-no-user", ct);

        // Only whoever may change the entry shares it.
        Assert.Equal(HttpStatusCode.NotFound, (await carla.PostAsJsonAsync($"/api/time-entries/{(string)second["id"]!}/shares", new { colleagues = new[] { new { professionalId = team.Eva } } }, ct)).StatusCode);
    }

    [Fact]
    [QueryBudget("GET /api/shared-entries (20 offers)")]
    [QueryBudget("POST /api/shared-entries/accept (20 offers)")]
    public async Task The_inbox_and_bulk_accept_run_a_bounded_number_of_queries()
    {
        // docs/specs/timesheet-productivity.md §4: a page of the inbox reads its offers, their sources and the Professionals at once;
        // bulk accept saves each offer on its own (its entry, under every rule) without reading the batch again.
        var ct = TestContext.Current.CancellationToken;
        var (factory, team) = await StartAsync("shared_budget", ct);
        await using var _ = factory;
        var carla = factory.CreateClient().As("carla.lider", "shared_budget", "user");
        for (var i = 0; i < 20; i++)
        {
            var e = await EntryAsync(team, team.Lawyer, 10, $"Reunião fictícia {i}", ct);
            await JsonAsync<JsonArray>(await team.Lawyer.PostAsJsonAsync($"/api/time-entries/{(string)e["id"]!}/shares", new { colleagues = new[] { new { professionalId = team.Carla } } }, ct), ct);
        }

        var inbox = await JsonAsync<JsonObject>(await carla.MeasuredAsync("GET /api/shared-entries (20 offers)", new HttpRequestMessage(HttpMethod.Get, "/api/shared-entries"), ct), ct);
        var items = inbox["items"]!.AsArray();
        Assert.Equal(20, items.Count);
        var accept = new HttpRequestMessage(HttpMethod.Post, "/api/shared-entries/accept")
        {
            Content = JsonContent.Create(new { items = items.Select(i => new { id = (string)i!["id"]!, version = (int)i!["version"]! }).ToArray() }),
        };
        var answers = await JsonAsync<JsonArray>(await carla.MeasuredAsync("POST /api/shared-entries/accept (20 offers)", accept, ct), ct);
        Assert.All(answers, a => Assert.True((bool)a!["ok"]!));
    }

    private async Task<(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory, WorkGroupTeam Team)> StartAsync(string tenant, CancellationToken ct)
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.FromHours(-3)));
        var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        return (factory, await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false));
    }

    private static async Task<JsonObject> EntryAsync(WorkGroupTeam team, HttpClient client, int minutes, string narrative, CancellationToken ct) =>
        await JsonAsync<JsonObject>(await client.PostAsJsonAsync("/api/time-entries", new
        {
            professionalId = team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = "2026-12-09",
            minutes,
            narrative,
        }, ct), ct, HttpStatusCode.Created);

    private static async Task<JsonObject> UpdateAsync(HttpClient client, WorkGroupTeam team, JsonObject entry, int minutes, string narrative, CancellationToken ct, string? professionalId = null) =>
        await JsonAsync<JsonObject>(await client.PutAsJsonAsync($"/api/time-entries/{(string)entry["id"]!}", new
        {
            version = (int)entry["version"]!,
            professionalId = professionalId ?? team.Bruno,
            matterId = team.Matter,
            activityTypeId = team.ActivityType,
            workedOn = "2026-12-09",
            minutes,
            narrative,
            billable = true,
        }, ct), ct);

    private static async Task<T> JsonAsync<T>(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
        where T : JsonNode
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return (T)JsonNode.Parse(body)!;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
    }
}
