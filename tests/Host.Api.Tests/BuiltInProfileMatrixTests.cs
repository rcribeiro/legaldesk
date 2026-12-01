using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.TestSupport;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Key endpoints × every built-in Profile (docs/specs/access-by-permission.md §3.2, §7; ADR-0036 §11): each Profile, acting as
/// a Work Group Leader of the same Member, approves only if it holds approve (or approve-any); sees a Professional it doesn't
/// lead only with view-all or approve-any; registers Clients only with clients.edit; manages Profiles only with
/// profiles.manage. A step that adds a read gate adds its row here. Synthetic data only.
/// </summary>
public sealed class BuiltInProfileMatrixTests(DatabaseFixture database)
{
    /// <summary>Expected per built-in Profile: (approves the team, sees everyone's time, registers Clients, manages Profiles).</summary>
    private static readonly Dictionary<string, (bool Approves, bool SeesAll, bool EditsClients, bool ManagesProfiles)> Expected = new()
    {
        [BuiltInProfiles.Administrator] = (true, true, true, true),
        [BuiltInProfiles.Partner] = (true, true, false, false),
        [BuiltInProfiles.PracticeGroupLeader] = (true, true, false, false),
        [BuiltInProfiles.Coordinator] = (true, false, false, false),
        [BuiltInProfiles.Lawyer] = (false, false, false, false),
        [BuiltInProfiles.Paralegal] = (false, false, false, false),
        [BuiltInProfiles.Trainee] = (false, false, false, false),
        [BuiltInProfiles.Secretary] = (false, false, false, false), // record-for-others shows only what she recorded (step 4)
        [BuiltInProfiles.BillingClerk] = (false, true, true, false),
        [BuiltInProfiles.BillingAdmin] = (false, true, true, false), // view-all: time-review-by-matter.md §3.10 (TimeReviewPermissions)
        [BuiltInProfiles.FinanceAdmin] = (false, false, false, false),
        [BuiltInProfiles.ReadOnly] = (false, false, false, false),
    };

    /// <summary>The built-in Profiles that see how time is billed (Spec §3.2); the Administrator has every Permission.</summary>
    private static readonly HashSet<string> ViewsBilling =
        [BuiltInProfiles.Administrator, BuiltInProfiles.Partner, BuiltInProfiles.BillingClerk, BuiltInProfiles.BillingAdmin];

    [Fact]
    public async Task Each_built_in_Profile_approves_sees_and_registers_exactly_as_the_Spec_grants()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        const string tenant = "profile_matrix";
        var team = await WorkGroupTeam.CreateAsync(factory, tenant, ct, coordinators: false);
        var admin = team.Admin;
        var profiles = (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        Assert.Equal(Expected.Keys.Order(StringComparer.Ordinal), profiles.Select(p => (string?)p!["builtInKey"]).OfType<string>().Order(StringComparer.Ordinal));

        // One Professional per Profile, all Leaders of Bruno in one group; Eva records time outside it.
        var category = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "MTX", name = "Matriz" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var leaders = new Dictionary<string, string>();
        var n = 0;
        foreach (var key in Expected.Keys)
        {
            n++;
            var person = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = $"Matriz Fictícia {n}", taxId = Cpf(n) }, ct), ct, HttpStatusCode.Created))["id"]!;
            leaders[key] = (string)(await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/professionals", new
            {
                personId = person,
                initials = $"MX{n}",
                startedOn = "2024-01-02",
                login = $"matrix.{key}",
                period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m },
            }, ct), ct, HttpStatusCode.Created))["id"]!;
            await WorkGroupTeam.GiveAsync(admin, key, [$"matrix.{key}"], ct);
        }

        await WorkGroupTeam.JsonAsync(await admin.PostAsJsonAsync("/api/work-groups", new
        {
            name = "Matriz",
            purposes = new[] { "TimeEntries" },
            leadersOverMembers = Array.Empty<string>(),
            members = leaders.Values.Select(id => (object)new { professionalId = id, role = "Leader" }).Append(new { professionalId = team.Bruno, role = "Member" }).ToArray(),
        }, ct), ct, HttpStatusCode.Created);

        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)).ToString("yyyy-MM-dd"); // today in Brasília (the Tenant's day), never a future one
        object Entry(string professionalId) =>
            new { professionalId, matterId = team.Matter, activityTypeId = team.ActivityType, workedOn = day, minutes = 60, narrative = "Pesquisa fictícia" };
        var entry = await WorkGroupTeam.JsonAsync(await team.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(team.Bruno), ct), ct, HttpStatusCode.Created);
        var evas = await WorkGroupTeam.JsonAsync(await factory.CreateClient().As("eva.socia", tenant, "user").PostAsJsonAsync("/api/time-entries", Entry(team.Eva), ct), ct, HttpStatusCode.Created);

        foreach (var (key, expected) in Expected)
        {
            var who = factory.CreateClient().As($"matrix.{key}", tenant, "user");
            var access = (await who.GetFromJsonAsync<JsonObject>("/api/me/access", ct))!;
            Assert.Equal(key, (string?)access["activeProfile"]!["builtInKey"]);
            // How time is billed (time-entries.view-billing, access-by-permission step 5): billing Profiles only.
            var viewsBilling = access["permissions"]!.AsArray().Any(x => (string?)x == Permissions.TimeEntriesViewBilling);
            Assert.True(ViewsBilling.Contains(key) == viewsBilling, $"{key} views billing: {viewsBilling}");
            Assert.True((key == BuiltInProfiles.Administrator) == access["permissions"]!.AsArray().Any(x => (string?)x == Permissions.TimeEntriesViewOwnBillableTime),
                $"{key} views own billable time");

            // Approve (bulk: refusals come per entry). Once approved, others answer invalid-approval-status: still permitted.
            var bulk = await WorkGroupTeam.JsonAsync(await who.PostAsJsonAsync("/api/time-entries/approval",
                new { action = "Approve", items = new[] { new { id = (string)entry["id"]!, version = (int)entry["version"]! } } }, ct), ct);
            var result = bulk["results"]![0]!;
            var approves = (bool)result["ok"]! || (string?)result["code"] is not "approval-not-permitted" and not "not-your-team";
            Assert.True(expected.Approves == approves, $"{key} approves: {result.ToJsonString()}");
            if ((bool)result["ok"]!)
            {
                entry = await WorkGroupTeam.JsonAsync(await admin.GetAsync($"/api/time-entries/{(string)entry["id"]!}", ct), ct);
            }

            // Everyone's time: Eva's entry, outside the group.
            var seen = (await who.GetAsync($"/api/time-entries/{(string)evas["id"]!}", ct)).StatusCode == HttpStatusCode.OK;
            Assert.True(expected.SeesAll == seen, $"{key} sees everyone's time: {seen}");

            // Registers: an empty Client is 422 (validated) when permitted, 403 otherwise.
            var client = (await who.PostAsJsonAsync("/api/clients", new { }, ct)).StatusCode;
            Assert.True(expected.EditsClients == (client != HttpStatusCode.Forbidden), $"{key} registers Clients: {client}");

            var manage = (await who.GetAsync("/api/access/profiles", ct)).StatusCode;
            Assert.True(expected.ManagesProfiles == (manage == HttpStatusCode.OK), $"{key} manages Profiles: {manage}");
        }
    }

    /// <summary>A valid synthetic CPF from <paramref name="seed"/> (check digits computed).</summary>
    private static string Cpf(int seed)
    {
        var digits = $"{700000000 + (seed * 7919):D9}".Select(c => c - '0').ToList();
        int Check(IReadOnlyList<int> d)
        {
            var sum = d.Select((x, i) => x * (d.Count + 1 - i)).Sum();
            var rest = sum * 10 % 11;
            return rest == 10 ? 0 : rest;
        }

        digits.Add(Check(digits));
        digits.Add(Check(digits));
        return string.Concat(digits);
    }
}
