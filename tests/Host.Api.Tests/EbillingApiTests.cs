using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// E-billing codes on Time Entries (ADR-0037; docs/specs/ebilling.md, Part A, Acceptance Examples 2–4 and 6–9). Code Set
/// <c>TESTE-LIT</c> and every record are synthetic.
/// </summary>
public sealed class EbillingApiTests(DatabaseFixture database)
{
    private static readonly DateTimeOffset Noon = new(
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime).ToDateTime(new TimeOnly(12, 0)),
        TimeSpan.FromHours(-3));

    private static readonly DateOnly Today = DateOnly.FromDateTime(Noon.DateTime);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Noon.ToUniversalTime();
    }

    [Fact]
    public void The_official_seed_sets_ship_whole_with_their_source_and_notice()
    {
        var litigation = EbillingSeedSets.Find("UTBMS-LIT-1997")!;
        Assert.Equal((5, 29, 11), (litigation.Codes.Count(c => c.Type == EbillingCodeType.Phase), litigation.Codes.Count(c => c.Type == EbillingCodeType.Task),
            litigation.Codes.Count(c => c.Type == EbillingCodeType.Activity)));
        Assert.Contains(litigation.Codes, c => c is { Code: "L110", Name: "Fact Investigation/Development", Phase: "L100" });
        Assert.Contains(litigation.Codes, c => c is { Code: "L100", Name: "Case Assessment, Development and Administration" });
        Assert.Contains(litigation.Codes, c => c is { Code: "A102", Name: "Research" });
        var counseling = EbillingSeedSets.Find("UTBMS-CNS-1997")!;
        Assert.Equal(4, counseling.Codes.Count(c => c is { Type: EbillingCodeType.Task, Phase: null })); // C100–C400 are LEDES task codes
        foreach (var set in EbillingSeedSets.All)
        {
            Assert.StartsWith("This is the intellectual property of the American Bar Association.", set.Notice, StringComparison.Ordinal);
            Assert.Contains("utbms.com", set.Source, StringComparison.Ordinal);
            Assert.All(set.Codes, c => Assert.InRange(c.Code.Length, 1, EbillingCode.CodeMaxLength));
            Assert.All(set.Codes.Where(c => c.Phase is not null), c => Assert.Contains(set.Codes, p => p.Type == EbillingCodeType.Phase && p.Code == c.Phase));
            Assert.Equal(set.Codes.Count, set.Codes.Select(c => (c.Type, c.Code)).Distinct().Count());
        }
    }

    [Fact]
    public async Task Official_sets_are_activated_as_copies_and_only_ebilling_managers_change_Code_Sets_and_Profiles()
    {
        var s = await StartAsync("eb_sets");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;

        var seeds = (await s.Lawyer.GetFromJsonAsync<JsonArray>("/api/ebilling/seed-sets", ct))!;
        Assert.Contains(seeds, x => (string)x!["key"]! == "UTBMS-LIT-1997" && (int)x["tasks"]! == 29);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PostAsync("/api/ebilling/seed-sets/UTBMS-LIT-1997/activate", null, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PostAsJsonAsync("/api/ebilling/code-sets", new { key = "X", name = "X" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 0, enabled = false }, ct)).StatusCode);

        var lit = await JsonAsync(await s.Admin.PostAsync("/api/ebilling/seed-sets/UTBMS-LIT-1997/activate", null, ct), ct, HttpStatusCode.Created);
        Assert.Equal(("UTBMS-LIT-1997", 45), ((string)lit["key"]!, lit["codes"]!.AsArray().Count));
        Assert.StartsWith("This is the intellectual property", (string)lit["notice"]!, StringComparison.Ordinal);
        Assert.Equal("L100", (string)lit["codes"]!.AsArray().Single(c => (string)c!["code"]! == "L110")!["phase"]!);
        var again = await JsonAsync(await s.Admin.PostAsync("/api/ebilling/seed-sets/UTBMS-LIT-1997/activate", null, ct), ct, HttpStatusCode.Created);
        Assert.Equal("UTBMS-LIT-1997-2", (string)again["key"]!);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.PostAsync("/api/ebilling/seed-sets/NOPE/activate", null, ct)).StatusCode);

        // Code rules: unique per type, at most 10 characters, a task needs its phase when the set has phases.
        var set = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/ebilling/code-sets", new { key = "teste-lit", name = "Teste litígio" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal("TESTE-LIT", (string)set["key"]!);
        await AssertProblemAsync(s.Admin.PostAsJsonAsync("/api/ebilling/code-sets", new { key = "TESTE-LIT", name = "Outro" }, ct), "duplicate-key", ct);
        var id = (string)set["id"]!;
        set = await AddCodeAsync(s, id, set, "Phase", "P100", "Fase 1", null);
        await AssertProblemAsync(s.Admin.PostAsJsonAsync($"/api/ebilling/code-sets/{id}/codes", new { version = (int)set["version"]!, type = "Task", code = "T110", name = "Sem fase" }, ct), "required", ct);
        await AssertProblemAsync(s.Admin.PostAsJsonAsync($"/api/ebilling/code-sets/{id}/codes", new { version = (int)set["version"]!, type = "Phase", code = "p100", name = "Dup" }, ct), "duplicate-ebilling-code", ct);
        await AssertProblemAsync(s.Admin.PostAsJsonAsync($"/api/ebilling/code-sets/{id}/codes", new { version = (int)set["version"]!, type = "Activity", code = "A1234567890", name = "Longo" }, ct), "invalid-code", ct);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Admin.PostAsJsonAsync($"/api/ebilling/code-sets/{id}/codes", new { version = 0, type = "Activity", code = "A1", name = "X" }, ct)).StatusCode);
        await AssertProblemAsync(s.Admin.PutAsJsonAsync($"/api/ebilling/code-sets/{id}", new { version = (int)set["version"]!, key = "OUTRA", name = "X" }, ct), "key-immutable", ct);

        // A Profile that is on needs a Code Set and a LEDES format; an inactive set can't be newly chosen.
        await AssertProblemAsync(s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 0, enabled = true, format = "Ledes1998B" }, ct), "required", ct);
        await AssertProblemAsync(s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 0, enabled = true, codeSetId = id }, ct), "required", ct);
        var off = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/ebilling/code-sets/{(string)again["id"]!}", new { version = (int)again["version"]!, name = "Cópia", active = false }, ct), ct);
        Assert.False((bool)off["active"]!);
        await AssertProblemAsync(s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 0, enabled = true, codeSetId = (string)off["id"]!, format = "Ledes1998B" }, ct), "code-set-inactive", ct);
        var profile = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 0, enabled = true, codeSetId = id, format = "Ledes1998BIV2" }, ct), ct);
        Assert.True((bool)profile["enabled"]!);
        Assert.Equal(("TESTE-LIT", true, true), ((string)profile["codeSet"]!["key"]!, (bool)profile["requiresTask"]!, (bool)profile["requiresActivity"]!));
        Assert.Equal(HttpStatusCode.Conflict, (await s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 0, enabled = false }, ct)).StatusCode);
        Assert.Equal(1, (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/clients/{s.ClientId}/ebilling-profile", ct))!["version"]!);
        // A Client's billing requirements are billing data (docs/specs/access-by-permission.md §3.3).
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Lawyer.GetAsync($"/api/clients/{s.ClientId}/ebilling-profile", ct)).StatusCode);
    }

    [Fact]
    public async Task Time_entries_on_an_ebilled_Matter_need_active_codes_of_its_Code_Set_copied_as_text()
    {
        var s = await StartAsync("eb_entries");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var setId = await TesteLitAsync(s, ct);
        var profile = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 0, enabled = true, codeSetId = setId, format = "Ledes1998B" }, ct), ct);

        // The form's context: on, the set, required codes and only active codes.
        var context = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries/ebilling-context?matterId={s.MatterId}", ct))!;
        Assert.True((bool)context["enabled"]!);
        Assert.Equal("TESTE-LIT", (string)context["codeSet"]!["key"]!);
        Assert.Equal(["A102", "A106"], context["activities"]!.AsArray().Select(a => (string)a!["code"]!));
        Assert.Equal("P100", (string)context["tasks"]!.AsArray().Single(t => (string)t!["code"]! == "T110")!["phase"]!);
        Assert.False((bool)(await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries/ebilling-context?matterId={s.OtherMatterId}", ct))!["enabled"]!);

        // 2. A required code missing; the phase is taken from the task; codes are stored upper case.
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 90, "Reunião", activity: "A106"), ct), "ebilling-code-required", ct);
        var entry = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 90, "Pesquisa", task: "t110", activity: "A102"), ct), ct, HttpStatusCode.Created);
        Assert.Equal(("TESTE-LIT", "P100", "T110", "A102"), Codes(entry));

        // 3. A task of another phase is refused; the task alone takes its own phase.
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 30, "X", phase: "P100", task: "T210", activity: "A102"), ct), "ebilling-task-not-in-phase", ct);
        var other = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 30, "X", task: "T210", activity: "A102"), ct), ct, HttpStatusCode.Created);
        Assert.Equal("P200", Codes(other).Phase);

        // 4. Inactive or unknown codes; an activity without a task when the task is not required.
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 30, "X", task: "T110", activity: "A199"), ct), "ebilling-code-unknown", ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 30, "X", task: "T110", activity: "A999"), ct), "ebilling-code-unknown", ct);
        profile = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile",
            new { version = (int)profile["version"]!, enabled = true, codeSetId = setId, format = "Ledes1998B", requiresTask = false, requiresActivity = false }, ct), ct);
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 30, "X", activity: "A102"), ct), "ebilling-activity-without-task", ct);
        profile = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile",
            new { version = (int)profile["version"]!, enabled = true, codeSetId = setId, format = "Ledes1998B" }, ct), ct);

        // 7. Codes are copies: renaming and deactivating T110 leaves the entry as recorded; an edit must choose an active task.
        var set = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/ebilling/code-sets/{setId}", ct))!;
        var t110 = (string)set["codes"]!.AsArray().Single(c => (string)c!["code"]! == "T110")!["id"]!;
        set = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/ebilling/code-sets/{setId}/codes/{t110}", new { version = (int)set["version"]!, name = "Renomeada", active = true }, ct), ct);
        await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/ebilling/code-sets/{setId}/codes/{t110}", new { version = (int)set["version"]!, name = "Renomeada", active = false }, ct), ct);
        var id = (string)entry["id"]!;
        Assert.Equal("T110", Codes((await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries/{id}", ct))!).Task);
        var narrativeOnly = new { version = (int)entry["version"]!, professionalId = s.Bruno, matterId = s.MatterId, activityTypeId = s.ActivityTypeId, workedOn = Today, minutes = 90, narrative = "Pesquisa revista" };
        await AssertProblemAsync(s.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", narrativeOnly, ct), "ebilling-code-unknown", ct);
        var edited = await JsonAsync(await s.Lawyer.PutAsJsonAsync($"/api/time-entries/{id}", Entry(s, 90, "Pesquisa revista", task: "T120", activity: "A102") with { version = (int)entry["version"]! }, ct), ct);
        Assert.Equal(("TESTE-LIT", "P100", "T120", "A102"), Codes(edited));

        // Duplicate copies the codes and checks them again.
        var copy = await JsonAsync(await s.Lawyer.PostAsJsonAsync($"/api/time-entries/{id}/duplicate", new { }, ct), ct, HttpStatusCode.Created);
        Assert.Equal("T120", Codes(copy).Task);

        // On a Matter that is not e-billed the codes sent are not stored; moving an entry checks the new Matter's Profile (example 8).
        var plain = await JsonAsync(await s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 30, "Sem e-billing", task: "T120", activity: "A102") with { matterId = s.OtherMatterId }, ct), ct, HttpStatusCode.Created);
        Assert.Null(plain["ebilling"]);
        var move = new { version = (int)plain["version"]!, professionalId = s.Bruno, matterId = s.MatterId, activityTypeId = s.ActivityTypeId, workedOn = Today, minutes = 30, narrative = "Sem e-billing" };
        await AssertProblemAsync(s.Lawyer.PutAsJsonAsync($"/api/time-entries/{(string)plain["id"]!}", move, ct), "ebilling-code-required", ct);

        // The list filters by code and the export carries the codes.
        Assert.Equal(1, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/time-entries?f=ebillingTask:eq:T210", ct))!["total"]!);
        Assert.Equal(1, (int)(await s.Lawyer.GetFromJsonAsync<JsonObject>("/api/time-entries?f=ebillingCodeSet:empty", ct))!["total"]!);
        var csv = await s.Lawyer.ExportStringAsync("time-entries", "f=ebillingTask:eq:T210", ct);
        Assert.Contains(ExportClient.Headers("ebilling_code_set", "ebilling_phase", "ebilling_task", "ebilling_activity"), csv, StringComparison.Ordinal);
        Assert.True(csv.Contains("\"TESTE-LIT\";\"P200\";\"T210\";\"A102\"", StringComparison.Ordinal), csv);
    }

    [Fact]
    public async Task A_phase_and_its_tasks_stay_consistent_and_a_phase_alone_is_refused()
    {
        var s = await StartAsync("eb_phases");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var setId = await TesteLitAsync(s, ct);
        await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 0, enabled = true, codeSetId = setId, format = "Ledes1998B" }, ct), ct);

        // A phase without a task classifies nothing.
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 30, "X", phase: "P200", activity: "A102"), ct), "ebilling-phase-without-task", ct);

        // P200 has an active task (T210): it can't be deactivated until T210 is.
        var set = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/ebilling/code-sets/{setId}", ct))!;
        string Id(JsonObject x, string code) => (string)x["codes"]!.AsArray().Single(c => (string)c!["code"]! == code)!["id"]!;
        await AssertProblemAsync(s.Admin.PutAsJsonAsync($"/api/ebilling/code-sets/{setId}/codes/{Id(set, "P200")}", new { version = (int)set["version"]!, name = "Fase 2", active = false }, ct), "phase-has-active-tasks", ct);
        set = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/ebilling/code-sets/{setId}/codes/{Id(set, "T210")}", new { version = (int)set["version"]!, name = "Tarefa", active = false }, ct), ct);
        set = await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/ebilling/code-sets/{setId}/codes/{Id(set, "P200")}", new { version = (int)set["version"]!, name = "Fase 2", active = false }, ct), ct);

        // Its task can't come back alone, can't be added under it, and neither shows in the pickers.
        await AssertProblemAsync(s.Admin.PutAsJsonAsync($"/api/ebilling/code-sets/{setId}/codes/{Id(set, "T210")}", new { version = (int)set["version"]!, name = "Tarefa", active = true }, ct), "phase-inactive", ct);
        await AssertProblemAsync(s.Admin.PostAsJsonAsync($"/api/ebilling/code-sets/{setId}/codes", new { version = (int)set["version"]!, type = "Task", code = "T220", name = "Nova", phase = "P200" }, ct), "ebilling-code-unknown", ct);
        var context = (await s.Lawyer.GetFromJsonAsync<JsonObject>($"/api/time-entries/ebilling-context?matterId={s.MatterId}", ct))!;
        Assert.Equal(["P100"], context["phases"]!.AsArray().Select(p => (string)p!["code"]!));
        Assert.Equal(["T110", "T120"], context["tasks"]!.AsArray().Select(t => (string)t!["code"]!));
        await AssertProblemAsync(s.Lawyer.PostAsJsonAsync("/api/time-entries", Entry(s, 30, "X", task: "T210", activity: "A102"), ct), "ebilling-code-unknown", ct);
    }

    [Fact]
    public async Task Concurrent_saves_answer_409_or_422_never_500()
    {
        var s = await StartAsync("eb_races");
        await using var _ = s.Factory;
        var ct = TestContext.Current.CancellationToken;
        var setId = await TesteLitAsync(s, ct);
        await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 0, enabled = true, codeSetId = setId, format = "Ledes1998B" }, ct), ct);

        // Six changes of the same Profile version at once: one is saved, the others are told it changed.
        var saves = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            s.Admin.PutAsJsonAsync($"/api/clients/{s.ClientId}/ebilling-profile", new { version = 1, enabled = true, codeSetId = setId, format = "Ledes1998B", requiresExpense = false }, ct)));
        Assert.All(saves, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.Single(saves, r => r.StatusCode == HttpStatusCode.OK);

        // The same official set activated at once: each gets a key of its own or is refused as a duplicate key.
        var activations = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => s.Admin.PostAsync("/api/ebilling/seed-sets/UTBMS-CNS-1997/activate", null, ct)));
        Assert.All(activations, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity }));
        Assert.Contains(activations, r => r.StatusCode == HttpStatusCode.Created);
    }

    private static (string? CodeSet, string? Phase, string? Task, string? Activity) Codes(JsonObject entry) =>
        entry["ebilling"] is JsonObject e ? ((string?)e["codeSet"], (string?)e["phase"], (string?)e["task"], (string?)e["activity"]) : (null, null, null, null);

    /// <summary>Code Set TESTE-LIT of the Acceptance Examples: P100 (T110, T120), P200 (T210), A102, A106 and an inactive A199.</summary>
    private static async Task<string> TesteLitAsync(Setup s, CancellationToken ct)
    {
        var set = await JsonAsync(await s.Admin.PostAsJsonAsync("/api/ebilling/code-sets", new { key = "TESTE-LIT", name = "Teste litígio" }, ct), ct, HttpStatusCode.Created);
        var id = (string)set["id"]!;
        foreach (var (type, code, phase) in new[]
        {
            ("Phase", "P100", (string?)null), ("Phase", "P200", null), ("Task", "T110", "P100"), ("Task", "T120", "P100"), ("Task", "T210", "P200"),
            ("Activity", "A102", null), ("Activity", "A106", null), ("Activity", "A199", null),
        })
        {
            set = await AddCodeAsync(s, id, set, type, code, $"Código {code}", phase);
        }

        var a199 = (string)set["codes"]!.AsArray().Single(c => (string)c!["code"]! == "A199")!["id"]!;
        await JsonAsync(await s.Admin.PutAsJsonAsync($"/api/ebilling/code-sets/{id}/codes/{a199}", new { version = (int)set["version"]!, name = "Inativa", active = false }, ct), ct);
        return id;
    }

    private static async Task<JsonObject> AddCodeAsync(Setup s, string setId, JsonObject set, string type, string code, string name, string? phase) =>
        await JsonAsync(await s.Admin.PostAsJsonAsync($"/api/ebilling/code-sets/{setId}/codes",
            new { version = (int)set["version"]!, type, code, name, phase }, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

    private sealed record Setup(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory, HttpClient Admin, HttpClient Lawyer, string Bruno, string ClientId, string MatterId,
        string OtherMatterId, string ActivityTypeId);

    private sealed record EntryBody(
        int? version, string professionalId, string matterId, string activityTypeId, DateOnly workedOn, int minutes, string narrative, object? ebilling);

    private static EntryBody Entry(Setup s, int minutes, string narrative, string? phase = null, string? task = null, string? activity = null) =>
        new(null, s.Bruno, s.MatterId, s.ActivityTypeId, Today, minutes, narrative, new { phase, task, activity });

    private async Task<Setup> StartAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var factory = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedClock())));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", tenant, "user");
        var category = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var person = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Bruno Fictício", taxId = "39053344705" }, ct), ct, HttpStatusCode.Created))["id"]!;
        var bruno = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "BF", startedOn = "2024-01-02", login = "bruno.lawyer", period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = false, dailyHours = 8m } }, ct), ct, HttpStatusCode.Created))["id"]!;

        async Task<(string Client, string Matter)> ClientAsync(string name, string cnpj, string title)
        {
            var client = await JsonAsync(await admin.PostAsJsonAsync("/api/clients", new
            {
                person = new { kind = "Company", name, taxId = cnpj, addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
            }, ct), ct, HttpStatusCode.Created);
            var matter = await JsonAsync(await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title, openedOn = "2024-01-02" }, ct), ct, HttpStatusCode.Created);
            return ((string)client["id"]!, (string)matter["id"]!);
        }

        var (clientId, matterId) = await ClientAsync("Empresa Fictícia Ltda", "11222333000181", "Consultoria Fictícia");
        var (_, otherMatter) = await ClientAsync("Outra Fictícia Ltda", "11444777000161", "Contencioso Fictício");
        var type = (string)(await JsonAsync(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct, HttpStatusCode.Created))["id"]!;
        return new Setup(factory, admin, lawyer, bruno, clientId, matterId, otherMatter, type);
    }

    private static async Task AssertProblemAsync(Task<HttpResponseMessage> call, string code, CancellationToken ct)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {body}");
        Assert.Contains($"\"{code}\"", body, StringComparison.Ordinal);
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
