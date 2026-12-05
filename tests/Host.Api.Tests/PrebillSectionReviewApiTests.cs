using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Sections and reviewers (docs/specs/prebill-review.md §3.2, §3.3, plan step 7; Examples 9 and 12): generation copies each section's
/// reviewer flow (Matter Reviewer, Responsible Partner, Other Reviewers with a User); conclude, conclude with restrictions, reopen,
/// return, delegate, take over and move along the flow, one by one and in bulk by filter; the roll-up to <i>Revisada</i> (±) and back;
/// concluding marks the section's entries Reviewed; <i>Minhas revisões</i> and Section Reviewer visibility without <c>prebills.view</c>.
/// Who may review (owner decision 2026-12-04): only Users whose Profiles grant <c>prebills.review-own</c> or <c>review-edit</c> enter flows,
/// receive a delegation or a second review, and act as Section Reviewer; <i>Pedir segunda revisão</i>.
/// Synthetic data: Professionals Carla (Sócio revisor), Bruno (Advogado), Marina (Coordenador), all partners with Users, Xavier (no User),
/// Diego (Faturista); Matters M1-M3.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillSectionReviewApiTests(DatabaseFixture database)
{
    [Fact(Timeout = 240_000)]
    [QueryBudget("POST /api/prebills/{id}/sections/{matterId}/conclude")]
    [QueryBudget("POST /api/prebills/{id}/sections/{matterId}/delegate")]
    [QueryBudget("GET /api/prebills/{id}/sections/nav")]
    public async Task Sections_roll_up_return_and_move_between_reviewers_as_LegalDesk_12()
    {
        var s = await SetupAsync("pr_sections");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var carla = s.As("carla.partner");
        var bruno = s.As("bruno.lawyer");
        var marina = s.As("marina.manager");
        var diego = s.As("diego.billing");

        // Generation copied the flows: M1 Carla; M2 Bruno; M3 Marina → Bruno → Carla (Xavier has no User and is left out).
        var sections = await SectionsAsync(s.Admin, prebill);
        Assert.Equal(["Pending", "Pending", "Pending"], sections.Select(x => (string)x["review"]!["state"]!));
        Assert.Equal([s.Carla, s.Bruno, s.Marina], sections.Select(x => (string)x["review"]!["reviewerId"]!));
        var detail = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters/{s.M3}", ct))!;
        Assert.Equal([s.Marina, s.Bruno, s.Carla], detail["flow"]!.AsArray().Select(f => (string)f!["professionalId"]!));
        var summary = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!;
        Assert.Equal(3, (int)summary["sectionStates"]!["pending"]!);

        // Visibility (Example 12): Bruno, a Section Reviewer without prebills.view, sees the Pre-bill and lists it under Minhas revisões;
        // Gabi, who reviews nothing, gets 403.
        Assert.Equal(HttpStatusCode.OK, (await bruno.GetAsync($"/api/prebills/{prebill}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bruno.GetAsync($"/api/prebills/{prebill}/matters?reviewer=me", ct)).StatusCode);
        var mine = (await bruno.GetFromJsonAsync<JsonObject>("/api/prebills?tab=mine-to-review", ct))!;
        Assert.Equal(prebill.ToString(), (string)Assert.Single(mine["items"]!.AsArray())!["id"]!);
        Assert.Equal(1, (int)mine["counts"]!["mineToReview"]!);
        var gabi = s.As("gabi.paralegal");
        Assert.Equal(HttpStatusCode.Forbidden, (await gabi.GetAsync($"/api/prebills/{prebill}", ct)).StatusCode);
        Assert.Empty((await gabi.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["items"]!.AsArray());

        // A Section Reviewer writes Matter-level instructions on his own open section, as a review-edit holder does, and not on another's;
        // the Pre-bill level stays review-edit only (prebill-review §3.7).
        var own = await bruno.PostAsJsonAsync($"/api/prebills/{prebill}/instructions", new { level = "Matter", kind = "Instruction", matterId = s.M2, text = "Conferir audiência" }, ct);
        Assert.Equal(HttpStatusCode.Created, own.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.PostAsJsonAsync($"/api/prebills/{prebill}/instructions", new { level = "Matter", kind = "Instruction", matterId = s.M1, text = "Não é meu" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.PostAsJsonAsync($"/api/prebills/{prebill}/instructions", new { level = "Prebill", kind = "Instruction", text = "Geral" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bruno.GetAsync($"/api/prebills/{prebill}/instructions?matterId={s.M2}", ct)).StatusCode);

        // Example 9. Carla concludes M1: its entries are marked Reviewed; nothing else moves (no all-Matters tick).
        var m1 = await PostAsync(carla, $"/api/prebills/{prebill}/sections/{s.M1}/conclude", new { contentVersion = 1 }, HttpStatusCode.OK, "POST /api/prebills/{id}/sections/{matterId}/conclude");
        Assert.Equal(("Concluded", "InReview"), ((string)m1["review"]!["state"]!, (string)m1["prebillState"]!));
        Assert.Equal((2, 0), await ReviewedAsync(s, s.M1, s.M2));
        Assert.Equal(["Concluded", "Pending", "Pending"], (await SectionsAsync(s.Admin, prebill)).Select(x => (string)x["review"]!["state"]!));
        // A stale version: 409 with the current one.
        var stale = await PostAsync(carla, $"/api/prebills/{prebill}/sections/{s.M1}/reopen", new { contentVersion = 1 }, HttpStatusCode.Conflict);
        Assert.Equal(("stale", 2), ((string)stale["code"]!, (int)stale["contentVersion"]!));

        // Marina may not delegate Bruno's M2 without prebills.delegate; she may delegate her own M3 (to Bruno, a later step of its flow).
        Assert.Equal("delegate-not-permitted", (string)(await PostAsync(marina, $"/api/prebills/{prebill}/sections/{s.M2}/delegate", new { professionalId = s.Carla }, HttpStatusCode.Forbidden))["code"]!);
        var delegated = await PostAsync(marina, $"/api/prebills/{prebill}/sections/{s.M3}/delegate", new { professionalId = s.Bruno, reason = "Férias" }, HttpStatusCode.OK,
            "POST /api/prebills/{id}/sections/{matterId}/delegate");
        Assert.Equal((s.Bruno, 1, true, true), ((string)delegated["review"]!["reviewerId"]!, (int)delegated["review"]!["step"]!, (bool)delegated["review"]!["hasPrevious"]!, (bool)delegated["review"]!["hasNext"]!));
        Assert.Equal(HttpStatusCode.Forbidden, (await marina.PostAsJsonAsync($"/api/prebills/{prebill}/sections/{s.M3}/conclude", new { }, ct)).StatusCode);
        // Marina keeps read access (she was in its flow).
        Assert.Equal(HttpStatusCode.OK, (await marina.GetAsync($"/api/prebills/{prebill}", ct)).StatusCode);

        // Bruno concludes M2, then M3 with restrictions: the last conclusion rolls the Pre-bill up in its own transaction.
        await PostAsync(bruno, $"/api/prebills/{prebill}/sections/{s.M2}/conclude", new { }, HttpStatusCode.OK);
        var last = await PostAsync(bruno, $"/api/prebills/{prebill}/sections/{s.M3}/conclude", new { restriction = "Aguardar aprovação do cliente para 2 horas" }, HttpStatusCode.OK,
            "POST /api/prebills/{id}/sections/{matterId}/conclude");
        Assert.Equal(("ConcludedWithRestrictions", "ReviewedWithRestrictions"), ((string)last["review"]!["state"]!, (string)last["prebillState"]!));
        Assert.Equal("ReviewedWithRestrictions", (string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["state"]!);
        // The navigator (prebill-review-ux-v2 §2.1): every section with its reviewer, and Bruno's part in each for "my progress":
        // M2 and M3 done by him, M1 none of his. Marina's part in M3 is done too (an earlier step of its flow).
        var nav = await NavAsync(bruno, prebill);
        Assert.Equal(s.Bruno, (string)nav["me"]!);
        Assert.Equal([null, "done", "done"], nav["items"]!.AsArray().Select(x => (string?)x!["mine"]));
        Assert.Equal(["Concluded", "Concluded", "ConcludedWithRestrictions"], nav["items"]!.AsArray().Select(x => (string)x!["state"]!));
        Assert.Contains(nav["reviewers"]!.AsArray(), r => (string)r!["id"]! == s.Bruno);
        Assert.Equal("done", (string?)(await NavAsync(marina, prebill))["items"]![2]!["mine"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.As("gabi.paralegal").GetAsync($"/api/prebills/{prebill}/sections/nav", ct)).StatusCode);

        // He still finds it under Minhas revisões: it lists the open Pre-bills he reviews or reviewed, concluded or not; nothing is
        // left for him there (mineOpen 0: the list hides "Revisar meus N casos" and "next pre-bill" skips it).
        var stillMine = Assert.Single((await bruno.GetFromJsonAsync<JsonObject>("/api/prebills?tab=mine-to-review", ct))!["items"]!.AsArray())!;
        Assert.Equal(0, (int)stillMine["mineOpen"]!);
        Assert.Null((await s.Admin.GetFromJsonAsync<JsonObject>("/api/prebills", ct))!["items"]![0]!["mineOpen"]);

        // Diego (Faturista: prebills.recall) returns M2 with an instruction: Devolvida, and the Pre-bill is back in review.
        Assert.Equal("instruction-required", (string)(await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M2}/return", new { }, (HttpStatusCode)422))["problems"]![0]!["code"]!);
        var returned = await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M2}/return", new { instruction = "Rever narrativa da audiência" }, HttpStatusCode.OK);
        Assert.Equal(("Returned", "Rever narrativa da audiência", "InReview"),
            ((string)returned["review"]!["state"]!, (string)returned["review"]!["returnInstruction"]!, (string)returned["prebillState"]!));
        Assert.Equal("recall-not-permitted", (string)(await PostAsync(carla, $"/api/prebills/{prebill}/sections/{s.M1}/return", new { instruction = "x" }, HttpStatusCode.Forbidden))["code"]!);
        Assert.Equal(["Concluded", "Returned", "ConcludedWithRestrictions"], (await SectionsAsync(s.Admin, prebill)).Select(x => (string)x["review"]!["state"]!));
        Assert.Single((await SectionsAsync(s.Admin, prebill, "?state=open")));
        Assert.Single((await bruno.GetFromJsonAsync<JsonObject>("/api/prebills?tab=mine-to-review", ct))!["items"]!.AsArray());

        // The flow: M2's has one step (no next); M3 goes back to Marina and forward to Bruno again; Diego (prebills.delegate) takes it over.
        Assert.Equal("no-next-reviewer", (string)(await PostAsync(bruno, $"/api/prebills/{prebill}/sections/{s.M2}/next-reviewer", new { }, HttpStatusCode.Conflict))["code"]!);
        Assert.Equal("invalid-state", (string)(await PostAsync(bruno, $"/api/prebills/{prebill}/sections/{s.M3}/previous-reviewer", new { }, HttpStatusCode.Conflict))["code"]!);
        await PostAsync(bruno, $"/api/prebills/{prebill}/sections/{s.M3}/reopen", new { }, HttpStatusCode.OK);
        Assert.Equal(s.Marina, (string)(await PostAsync(bruno, $"/api/prebills/{prebill}/sections/{s.M3}/previous-reviewer", new { }, HttpStatusCode.OK))["review"]!["reviewerId"]!);
        Assert.Equal(s.Bruno, (string)(await PostAsync(marina, $"/api/prebills/{prebill}/sections/{s.M3}/next-reviewer", new { }, HttpStatusCode.OK))["review"]!["reviewerId"]!);
        var taken = await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M3}/assume", new { }, HttpStatusCode.OK);
        Assert.Equal(s.Diego, (string)taken["review"]!["reviewerId"]!);
        var flow = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters/{s.M3}", ct))!["flow"]!.AsArray();
        Assert.Equal([s.Marina, s.Diego, s.Carla], flow.Select(f => (string)f!["professionalId"]!)); // LegalDesk 12: the current step's reviewer is replaced
        Assert.Equal("professional-without-user", (string)(await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M3}/delegate", new { professionalId = s.Xavier }, (HttpStatusCode)422))["problems"]![0]!["code"]!);

        // Idempotency: the same key answers the same, once.
        using (var first = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/sections/{s.M3}/delegate") { Content = JsonContent.Create(new { professionalId = s.Carla }) })
        using (var again = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/sections/{s.M3}/delegate") { Content = JsonContent.Create(new { professionalId = s.Carla }) })
        {
            first.Headers.Add("Idempotency-Key", "k-delegate-1");
            again.Headers.Add("Idempotency-Key", "k-delegate-1");
            var a = await diego.SendAsync(first, ct).OkAsync(ct);
            var b = await diego.SendAsync(again, ct).OkAsync(ct);
            Assert.Equal(a.ToJsonString(), b.ToJsonString());
        }

        // Bulk conclude marks entries in the request: more lines than the limit are refused, telling the User to choose fewer sections.
        s.Options.MaxBulkConcludeLines = 3;
        Assert.Equal("too-many-lines", (string)(await PostAsync(diego, $"/api/prebills/{prebill}/sections/conclude", new { state = "open", expectedCount = 2 }, (HttpStatusCode)422))["problems"]![0]!["code"]!);
        s.Options.MaxBulkConcludeLines = 30_000;

        // Bulk conclude by filter: the count the User saw must still hold; then every open section concludes and the Pre-bill rolls up.
        var refused = await diego.PostAsJsonAsync($"/api/prebills/{prebill}/sections/conclude", new { state = "open", expectedCount = 5 }, ct);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var bulk = await PostAsync(diego, $"/api/prebills/{prebill}/sections/conclude", new { state = "open", expectedCount = 2 }, HttpStatusCode.OK);
        Assert.Equal((2, 0), ((int)bulk["done"]!, (int)bulk["refused"]!));
        Assert.Equal("Reviewed", (string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["state"]!);

        // The history tells every act; without amounts nothing but states and counts.
        var history = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/history?pageSize=100", ct))!["items"]!.AsArray();
        Assert.Equal(3, history.Count(e => (string)e!["kind"]! == "RolledUp"));
        Assert.Contains(history, e => (string)e!["kind"]! == "SectionReturned" && (string)e["reason"]! == "Rever narrativa da audiência");

        // Canceling a reviewed Pre-bill is allowed; no section act afterwards.
        var version = (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["version"]!;
        await s.Admin.PostAsJsonAsync($"/api/prebills/{prebill}/cancel", new { version, reason = "Teste" }, ct).OkAsync(ct);
        Assert.Equal("prebill-not-in-review", (string)(await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M1}/reopen", new { }, HttpStatusCode.Conflict))["code"]!);
    }

    /// <summary>
    /// Example 13 (owner decision 2026-12-04): only Users who may review enter flows, receive a delegation or a second review, and act as
    /// the Section Reviewer, checked at each act; <i>Pedir segunda revisão</i>. Here the built-in Advogado doesn't review.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Only_Users_who_may_review_enter_flows_receive_reviews_and_act()
    {
        var s = await SetupAsync("pr_reviewers", lawyersReview: false);
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        // The Default Pre-bill Reviewer becomes an Advogado after the batch was accepted (a later batch is refused, ADR-0060 §3): still
        // the setting on record (ADR-0060 §5), but nobody M2 can fall back to.
        var prebill = await GenerateAsync(s, accepted: () => WorkGroupTeam.GiveAsync(s.Admin, BuiltInProfiles.Lawyer, [PrebillDefaultReviewer.Login], ct));
        var carla = s.As("carla.partner");
        var bruno = s.As("bruno.lawyer");
        var marina = s.As("marina.manager");
        var diego = s.As("diego.billing");

        // Generation skipped Bruno (Advogado): M1 Carla; M2 nobody, not even the firm default (Sem revisor); M3 Marina → Carla (Bruno and Xavier left out).
        var sections = await SectionsAsync(s.Admin, prebill);
        Assert.Equal([s.Carla, null, s.Marina], sections.Select(x => (string?)x["review"]!["reviewerId"]));
        var detail = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters/{s.M3}", ct))!;
        Assert.Equal([s.Marina, s.Carla], detail["flow"]!.AsArray().Select(f => (string)f!["professionalId"]!));
        Assert.Single(await SectionsAsync(s.Admin, prebill, "?reviewer=none"));
        var batchId = (string)(await s.Admin.GetFromJsonAsync<JsonObject>("/api/prebill-batches?tab=finished&pageSize=5", ct))!["items"]![0]!["id"]!;
        var batch = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batchId}", ct))!;
        Assert.Equal(1, (int)batch["sectionsWithoutReviewer"]!);
        var units = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batchId}/units?withoutReviewer=true", ct))!["items"]!.AsArray();
        Assert.Equal(1, (int)Assert.Single(units)!["sectionsWithoutReviewer"]!);
        foreach (var (matter, origin) in new[] { (s.M1, "Matter"), (s.M2, "None"), (s.M3, "Matter") })
        {
            Assert.Equal(origin, (string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters/{matter}", ct))!["reviewerOrigin"]!);
        }

        // Bruno sees no Pre-bill and has no Minhas revisões.
        Assert.Equal(HttpStatusCode.Forbidden, (await bruno.GetAsync($"/api/prebills/{prebill}", ct)).StatusCode);
        Assert.Empty((await bruno.GetFromJsonAsync<JsonObject>("/api/prebills?tab=mine-to-review", ct))!["items"]!.AsArray());

        // Nobody hands a section to him, and the picker lists only who may review.
        Assert.Equal(PrebillReviewerRights.NotPermitted,
            (string)(await PostAsync(carla, $"/api/prebills/{prebill}/sections/{s.M1}/delegate", new { professionalId = s.Bruno }, (HttpStatusCode)422))["problems"]![0]!["code"]!);
        Assert.Equal(PrebillReviewerRights.NotPermitted,
            (string)(await PostAsync(diego, $"/api/prebills/{prebill}/sections/delegate", new { matterIds = new[] { s.M2 }, professionalId = s.Bruno }, (HttpStatusCode)422))["problems"]![0]!["code"]!);
        var picker = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/professionals?status=Active&withLogin=true&reviewsPrebills=true&pageSize=50", ct))!["items"]!.AsArray()
            .Select(p => (string)p!["id"]!).ToHashSet();
        Assert.Superset(new HashSet<string> { s.Carla, s.Marina, s.Diego }, picker);
        Assert.DoesNotContain(s.Bruno, picker);

        // Carla concludes M1, then asks Marina for a second review: M1 is back in review with Marina, right after Carla in its flow.
        await PostAsync(carla, $"/api/prebills/{prebill}/sections/{s.M1}/conclude", new { }, HttpStatusCode.OK);
        Assert.Equal(PrebillReviewerRights.NotPermitted,
            (string)(await PostAsync(carla, $"/api/prebills/{prebill}/sections/{s.M1}/second-review", new { professionalId = s.Bruno }, (HttpStatusCode)422))["problems"]![0]!["code"]!);
        var second = await PostAsync(carla, $"/api/prebills/{prebill}/sections/{s.M1}/second-review", new { professionalId = s.Marina, reason = "Valor alto" }, HttpStatusCode.OK);
        Assert.Equal(("InReview", s.Marina, 1), ((string)second["review"]!["state"]!, (string)second["review"]!["reviewerId"]!, (int)second["review"]!["step"]!));
        Assert.Equal([s.Carla, s.Marina], (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters/{s.M1}", ct))!["flow"]!.AsArray()
            .Select(f => (string)f!["professionalId"]!));
        Assert.Equal((2, 0), await ReviewedAsync(s, s.M1, s.M2)); // Carla's conclusion marked them; reopening keeps it
        var history = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/history?pageSize=100", ct))!["items"]!.AsArray();
        Assert.Contains(history, e => (string)e!["kind"]! == "SecondReviewRequested" && (string)e["reason"]! == "Valor alto");
        // Marina asks Carla for a second review of her open M3: Carla moves right after Marina, and reviews it.
        var m3 = await PostAsync(marina, $"/api/prebills/{prebill}/sections/{s.M3}/second-review", new { professionalId = s.Carla }, HttpStatusCode.OK);
        Assert.Equal(("InReview", s.Carla), ((string)m3["review"]!["state"]!, (string)m3["review"]!["reviewerId"]!));

        // A Tenant Admin takes "Revisar pré-faturas dos meus casos" away from Coordenador (leaving Ver pré-faturas): Marina, still M1's
        // reviewer on record, can no longer act on it, and nobody may pass M3 back to her. Diego (review-edit) concludes M1.
        await WorkGroupTeam.ChangeAsync(s.Admin, BuiltInProfiles.Coordinator, [Permissions.PrebillsView], [Permissions.PrebillsReviewOwn], ct);
        Assert.Equal(PrebillSectionReview.ReviewNotPermitted,
            (string)(await PostAsync(marina, $"/api/prebills/{prebill}/sections/{s.M1}/conclude", new { }, HttpStatusCode.Forbidden))["code"]!);
        Assert.Equal(PrebillReviewerRights.NotPermitted,
            (string)(await PostAsync(carla, $"/api/prebills/{prebill}/sections/{s.M3}/previous-reviewer", new { }, HttpStatusCode.Conflict))["code"]!);
        Assert.Equal("Concluded", (string)(await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M1}/conclude", new { }, HttpStatusCode.OK))["review"]!["state"]!);
    }

    /// <summary>The built-in grants of <c>prebills.review-own</c> (§3.13): Sócio revisor, Gerente jurídico, Coordenador; Up and Down twice change nothing more.</summary>
    [Fact(Timeout = 120_000)]
    public async Task Review_own_goes_to_the_reviewing_built_in_Profiles_only()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pr_review_own_grant";
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        async Task<Dictionary<string, string[]>> BuiltInAsync() =>
            (await admin.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!
                .Where(p => (string?)p!["builtInKey"] is not null && !(bool)p!["locked"]!)
                .ToDictionary(p => (string)p!["builtInKey"]!, p => p!["permissions"]!.AsArray().Select(x => (string)x!).ToArray());
        string[] granted = [BuiltInProfiles.Partner, BuiltInProfiles.PracticeGroupLeader, BuiltInProfiles.Coordinator];
        foreach (var (key, permissions) in await BuiltInAsync())
        {
            Assert.True(granted.Contains(key) == permissions.Contains(Permissions.PrebillsReviewOwn), key);
        }

        async Task RunAsync(bool up)
        {
            await using var scope = factory.Services.CreateTenantScope(tenant);
            var db = scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Identity.Infrastructure.IdentityDbContext>();
            var builder = new Microsoft.EntityFrameworkCore.Migrations.MigrationBuilder(db.Database.ProviderName);
            var oracle = database.Provider == LegalDesk.Platform.Tenancy.Contracts.DatabaseProvider.Oracle;
            if (up)
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.PrebillsReviewOwnSeed.Up(builder, oracle);
            }
            else
            {
                LegalDesk.Platform.Identity.Infrastructure.Migrations.PrebillsReviewOwnSeed.Down(builder, oracle);
            }

            foreach (var sql in builder.Operations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(sql.Sql, ct);
            }
        }

        await RunAsync(up: false);
        await RunAsync(up: false);
        Assert.All((await BuiltInAsync()).Values, p => Assert.DoesNotContain(Permissions.PrebillsReviewOwn, p));
        await RunAsync(up: true);
        await RunAsync(up: true);
        foreach (var (key, permissions) in await BuiltInAsync())
        {
            Assert.True(granted.Contains(key) == permissions.Contains(Permissions.PrebillsReviewOwn), key);
        }
    }

    /// <summary>
    /// ADR-0060 §2 (Q4): M4, a child of M1 whose own route (Bruno, an Advogado) gives nobody, takes its parent's route (Carla); M2,
    /// whose route gives nobody either and has no parent, goes to the Client's Responsible Partner (Diego, on no route) before the
    /// firm default. Each section says where its reviewer came from, and the batch counts no section without one. The measured
    /// resolution is the worst case: parents read, and a Client partner not among the people already read.
    /// </summary>
    [Fact(Timeout = 240_000)]
    [QueryBudget("Pre-bill reviewer resolution, per Pre-bill")]
    public async Task Sections_whose_route_cannot_review_go_to_the_parent_then_the_Clients_Responsible_Partner()
    {
        var s = await SetupAsync("pr_reviewer_client", lawyersReview: false);
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var client = Guid.Parse((string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/matters/{s.M2}", ct))!["client"]!["id"]!);
        var m4 = await Id(s.Admin.PostAsJsonAsync("/api/matters", new
        {
            officeId = await StaffReferences.OfficeAsync(s.Admin),
            clientId = client,
            parentMatterId = s.M1,
            title = "Recurso Fictício",
            openedOn = "2026-01-05",
            responsiblePartnerId = s.Bruno,
        }, ct), ct);
        await using (var scope = s.Scope())
        {
            var legal = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Legal.Infrastructure.LegalDbContext>();
            await legal.Clients.Where(c => c.Id == client).ExecuteUpdateAsync(u => u.SetProperty(c => c.ResponsiblePartnerId, Guid.Parse(s.Diego)), ct);
        }

        var prebill = await GenerateAsync(s, [m4]);
        async Task<JsonObject> SectionAsync(string matter) => (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters/{matter}", ct))!;
        var m2 = await SectionAsync(s.M2);
        Assert.Equal("Client", (string)m2["reviewerOrigin"]!);
        Assert.Equal([s.Diego], m2["flow"]!.AsArray().Select(f => (string)f!["professionalId"]!));
        var child = await SectionAsync(m4);
        Assert.Equal("ParentMatter", (string)child["reviewerOrigin"]!);
        Assert.Equal([s.Carla], child["flow"]!.AsArray().Select(f => (string)f!["professionalId"]!));
        Assert.Equal("Matter", (string)(await SectionAsync(s.M1))["reviewerOrigin"]!);
        Assert.Empty(await SectionsAsync(s.Admin, prebill, "?reviewer=none"));
        var batchId = (string)(await s.Admin.GetFromJsonAsync<JsonObject>("/api/prebill-batches?tab=finished&pageSize=5", ct))!["items"]![0]!["id"]!;
        Assert.Equal(0, (int)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batchId}", ct))!["sectionsWithoutReviewer"]!);

        // Resolution is set-based (ADR-0060 §7): a fixed number of commands per Pre-bill, whatever its sections (up to 500 Matters).
        await using (var scope = s.Scope())
        {
            var settings = scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Configuration.Contracts.ITenantSettings>();
            await settings.GetAsync(ct); // cached, as on a unit that already read its settings
            var flows = scope.ServiceProvider.GetRequiredService<PrebillReviewerFlows>();
            var arrangement = Guid.Parse((string)(await s.Admin.OwnArrangementAsync(s.M1, ct))["id"]!); // its list is empty: read, then the Client
            var sections = new[] { s.M1, s.M2, s.M3, m4 }.Select((m, i) => PrebillMatter.Create(prebill, Guid.Parse(m), i + 1, 0m, 0m, 0m, 0, 0, DateTimeOffset.UtcNow)).ToList();
            // The Matters' summaries are read, as on a unit whose emission already read them (the sections' names reuse that read).
            await scope.ServiceProvider.GetRequiredService<UnitMatterSummaries>().GetAsync([.. sections.Select(x => x.MatterId)], ct);
            await QueryBudgets.MeasuredWorkAsync("Pre-bill reviewer resolution, per Pre-bill",
                async () => Assert.Equal(0, await flows.AssignAsync(prebill, arrangement, client, sections, new DateOnly(2026, 10, 31), ct)));
            Assert.Equal([ReviewerOrigin.Matter, ReviewerOrigin.Client, ReviewerOrigin.Matter, ReviewerOrigin.ParentMatter], sections.Select(x => x.ReviewerOrigin));
        }
    }

    /// <summary>
    /// ADR-0060 §2.3 and §4 (Q2): the arrangement's Pre-bill Reviewers take only people who may review, in order; a section whose route
    /// gives nobody (M2: Bruno, an Advogado) goes to that list before the Client's Responsible Partner, replacing the route.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task A_section_whose_route_cannot_review_goes_to_the_arrangements_reviewers()
    {
        var s = await SetupAsync("pr_reviewer_arrangement", lawyersReview: false);
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var arrangement = (string)(await s.Admin.OwnArrangementAsync(s.M1, ct))["id"]!;
        var path = $"/api/billing-arrangements/{arrangement}/prebill-reviewers";
        var empty = (await s.Admin.GetFromJsonAsync<JsonObject>(path, ct))!;
        Assert.Empty(empty["reviewers"]!.AsArray());
        var version = (int)empty["version"]!;

        async Task<List<string>> RefusedAsync(params string[] ids)
        {
            var response = await s.Admin.PutAsJsonAsync(path, new { version, professionalIds = ids }, ct);
            Assert.Equal((HttpStatusCode)422, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]!.AsArray().Select(p => (string)p!["code"]!).ToList();
        }

        Assert.Equal([PrebillReviewerRights.NotPermitted], await RefusedAsync(s.Marina, s.Bruno));
        Assert.Equal(["duplicate-reviewer"], await RefusedAsync(s.Marina, s.Marina));
        Assert.Contains("too-many-reviewers", await RefusedAsync(Enumerable.Repeat(s.Marina, 11).ToArray()));
        Assert.Equal(["not-found"], await RefusedAsync(Guid.NewGuid().ToString()));

        var saved = await PostLikePutAsync(s.Admin, path, new { version, professionalIds = new[] { s.Diego, s.Marina } }, ct);
        Assert.Equal([s.Diego, s.Marina], saved["reviewers"]!.AsArray().Select(r => (string)r!["professionalId"]!));
        Assert.True((int)saved["version"]! > version);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Admin.PutAsJsonAsync(path, new { version, professionalIds = new[] { s.Marina } }, ct)).StatusCode);

        var prebill = await GenerateAsync(s);
        var m2 = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters/{s.M2}", ct))!;
        Assert.Equal("Arrangement", (string)m2["reviewerOrigin"]!);
        Assert.Equal([s.Diego, s.Marina], m2["flow"]!.AsArray().Select(f => (string)f!["professionalId"]!));
        Assert.Equal("Matter", (string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters/{s.M1}", ct))!["reviewerOrigin"]!);

        // Marina loses the Permission: she stays on the list, marked (ADR-0060 §5).
        await WorkGroupTeam.ChangeAsync(s.Admin, BuiltInProfiles.Coordinator, [Permissions.PrebillsView], [Permissions.PrebillsReviewOwn], ct);
        var marked = (await s.Admin.GetFromJsonAsync<JsonObject>(path, ct))!["reviewers"]!.AsArray();
        Assert.Equal([true, false], marked.Select(r => (bool)r!["mayReview"]!));
    }

    private static async Task<JsonObject> PostLikePutAsync(HttpClient client, string path, object body, CancellationToken ct)
    {
        var response = await client.PutAsJsonAsync(path, body, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!;
    }

    /// <summary>
    /// ADR-0060 §3: no Pre-bill Batch before the Default Pre-bill Reviewer is set; it takes only active Professionals with a User who
    /// may review, and refusing the setting changes nothing.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task Batches_wait_for_a_Default_Pre_bill_Reviewer_who_may_review_and_it_is_never_cleared()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pr_default_reviewer";
        await using var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var refused = await PostAsync(admin, "/api/prebill-batches", new { arrangementIds = new[] { Guid.NewGuid() }, feesTo = "2026-10-31" }, (HttpStatusCode)422);
        Assert.Equal(PrebillReviewerSettings.Required, (string)refused["problems"]![0]!["code"]!);

        async Task<string> RefusedAsync(object value)
        {
            var settings = (await admin.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
            var response = await admin.PutAsJsonAsync("/api/configuration/settings", new
            {
                basedOn = (int)settings["version"]!,
                values = new Dictionary<string, object?> { [PrebillReviewerSettings.DefaultReviewer] = value },
            }, ct);
            Assert.Equal((HttpStatusCode)422, response.StatusCode);
            return (string)(await response.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]![0]!["code"]!;
        }

        Assert.Equal("not-found", await RefusedAsync(Guid.NewGuid()));
        var category = await Id(admin.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct), ct);
        var noLogin = await Id(admin.PostAsJsonAsync("/api/professionals", new
        {
            personId = await Id(admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Xavier Fictício", taxId = Cpf(1) }, ct), ct),
            initials = "XV",
            startedOn = "2024-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = true, dailyHours = 8m },
        }, ct), ct);
        Assert.Equal(PrebillReviewerRights.NotPermitted, await RefusedAsync(noLogin));
        Assert.Null((await admin.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!["values"]![PrebillReviewerSettings.DefaultReviewer]);

        async Task<string?> ReadinessAsync() => (string?)(await admin.GetFromJsonAsync<JsonObject>("/api/prebill-batches/readiness", ct))!["refusal"]?["code"];
        Assert.Equal(PrebillReviewerSettings.Required, await ReadinessAsync());

        var reviewer = await PrebillDefaultReviewer.SetAsync(admin, ct);
        Assert.Null(await ReadinessAsync());
        await PostAsync(admin, "/api/prebill-batches", new { arrangementIds = new[] { Guid.NewGuid() }, feesTo = "2026-10-31" }, HttpStatusCode.Accepted);

        // Once set it can be replaced, never cleared.
        Assert.Equal(PrebillReviewerSettings.NotRemovable, await RefusedAsync(null!));

        // A default who can no longer review (here an Advogado now) counts as none: batches are refused up front, with the reason.
        await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.Lawyer, [PrebillDefaultReviewer.Login], ct);
        Assert.Equal(PrebillReviewerSettings.Ineligible, await ReadinessAsync());
        var ineligible = await PostAsync(admin, "/api/prebill-batches", new { arrangementIds = new[] { Guid.NewGuid() }, feesTo = "2026-10-31" }, (HttpStatusCode)422);
        Assert.Equal(PrebillReviewerSettings.Ineligible, (string)ineligible["problems"]![0]!["code"]!);
        Assert.Equal(reviewer, (string?)(await admin.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!["values"]![PrebillReviewerSettings.DefaultReviewer]);
    }

    [Fact(Timeout = 180_000)]
    public async Task Two_last_sections_concluded_at_once_roll_the_Pre_bill_up_exactly_once()
    {
        var s = await SetupAsync("pr_sections_race");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var diego = s.As("diego.billing");
        await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M1}/conclude", new { }, HttpStatusCode.OK);

        // M2's conclusion holds its section's lock, paused before the totals row; M3's conclusion runs whole meanwhile. Neither saw the
        // other at its start (2 open sections each), so neither locked the header: M2 finds out at the totals row that it closed the last
        // section, rolls back and runs again with the header first.
        var m2 = Guid.Parse(s.M2);
        var attempts = await PausedAsync(s.Options, m2, ct,
            () => diego.PostAsJsonAsync($"/api/prebills/{prebill}/sections/{s.M2}/conclude", new { }, ct),
            () => PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M3}/conclude", new { restriction = "Conferir horas" }, HttpStatusCode.OK));
        Assert.Equal([false, true], attempts.Where(a => a.Matter == m2).Select(a => a.WithHeader));
        Assert.Equal("ReviewedWithRestrictions", (string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["state"]!);
        await using var scope = s.Scope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var totals = await db.PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, ct);
        Assert.Equal((0, 1), (totals.OpenSections, totals.RestrictedSections));
        Assert.Equal(1, await db.PrebillEvents.CountAsync(e => e.PrebillId == prebill && e.Kind == PrebillEventKind.RolledUp, ct));
    }

    [Fact(Timeout = 180_000)]
    public async Task A_reopen_racing_the_last_conclusion_takes_the_Pre_bill_back_to_review()
    {
        var s = await SetupAsync("pr_sections_reopen");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var diego = s.As("diego.billing");
        await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M1}/conclude", new { }, HttpStatusCode.OK);
        await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M2}/conclude", new { }, HttpStatusCode.OK);

        // M1's reopen starts while the Pre-bill is in review (no header lock), and pauses before the totals row; the last conclusion
        // (M3) rolls the Pre-bill up and commits meanwhile. The reopen then sees Revisada under the totals row's lock and runs again with
        // the header: the Pre-bill is back in review, never left Revisada with an open section.
        var m1 = Guid.Parse(s.M1);
        var attempts = await PausedAsync(s.Options, m1, ct,
            () => diego.PostAsJsonAsync($"/api/prebills/{prebill}/sections/{s.M1}/reopen", new { }, ct),
            async () =>
            {
                var last = await PostAsync(diego, $"/api/prebills/{prebill}/sections/{s.M3}/conclude", new { }, HttpStatusCode.OK);
                Assert.Equal("Reviewed", (string)last["prebillState"]!);
            });
        Assert.Equal([false, true], attempts.Where(a => a.Matter == m1).Select(a => a.WithHeader));
        Assert.Equal("InReview", (string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["state"]!);
        await using var scope = s.Scope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.Equal(1, (await db.PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, ct)).OpenSections);
        Assert.Equal(2, await db.PrebillEvents.CountAsync(e => e.PrebillId == prebill && e.Kind == PrebillEventKind.RolledUp, ct));
    }

    [Fact(Timeout = 180_000)]
    public async Task A_reviewer_delegated_away_while_writing_an_instruction_is_refused_under_the_lock()
    {
        var s = await SetupAsync("pr_sections_instr");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var bruno = s.As("bruno.lawyer");

        // Bruno's instruction on his M2 passes the unlocked check and waits before the section's lock; meanwhile the admin delegates M2
        // to Carla. Checked again under the lock, the write is refused and nothing is saved.
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Options.BeforeInstructionLock = async _ =>
        {
            reached.TrySetResult();
            await release.Task;
        };
        try
        {
            var write = bruno.PostAsJsonAsync($"/api/prebills/{prebill}/instructions", new { level = "Matter", kind = "Instruction", matterId = s.M2, text = "Conferir" }, ct);
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            s.Options.BeforeInstructionLock = null;
            await PostAsync(s.Admin, $"/api/prebills/{prebill}/sections/{s.M2}/delegate", new { professionalId = s.Carla }, HttpStatusCode.OK);
            release.SetResult();
            Assert.Equal(HttpStatusCode.Forbidden, (await write).StatusCode);
        }
        finally
        {
            release.TrySetResult();
            s.Options.BeforeInstructionLock = null;
        }

        Assert.Empty((await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/instructions?matterId={s.M2}", ct))!["items"]!.AsArray());
    }

    /// <summary>
    /// The names on the sections (prebill-review-ux-v2 §11, step 8b2c): written at generation from the Matter directory and the
    /// Professionals; a reviewer change writes the new reviewer's name in its act; a Matter's title, a Client's code, a Person's name
    /// and a Professional's display name reach the sections through the outbox (<c>matter-changed</c>, <c>person-renamed</c>,
    /// <c>professional-renamed</c>), Person merges included, while the Pre-bill can still be reviewed again (not once invoiced or canceled),
    /// and the navigator sorts and filters by them on the server.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Section_names_are_written_at_generation_and_follow_renames_and_reviewer_changes()
    {
        var s = await SetupAsync("pr_section_names");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var prebill = await GenerateAsync(s);
        var (m1, m2, m3) = (Guid.Parse(s.M1), Guid.Parse(s.M2), Guid.Parse(s.M3));

        async Task<Dictionary<Guid, PrebillMatter>> SectionsOfAsync()
        {
            await using var scope = s.Scope();
            return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillMatters.AsNoTracking().Where(x => x.PrebillId == prebill).ToDictionaryAsync(x => x.MatterId, ct);
        }

        async Task DrainAsync()
        {
            await using var scope = s.Scope();
            var drain = scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Messaging.Contracts.IOutboxDrain>();
            foreach (var kind in new[] { LegalDesk.Modules.Legal.Contracts.MatterChanged.Kind, LegalDesk.Modules.Legal.Contracts.PersonRenamed.Kind, LegalDesk.Modules.TimeExpense.Contracts.ProfessionalRenamed.Kind })
            {
                await drain.DrainAsync(kind, ct);
            }
        }

        // Generation: search keys (upper case, no accents) of the directories' names.
        var sections = await SectionsOfAsync();
        var first = sections[m1];
        Assert.Equal(("EMPRESA FICTICIA LTDA", "CONSULTORIA FICTICIA", Guid.Parse(s.Carla), "CARLA FICTICIA", "CARLA FICTICIA"),
            (first.ClientName, first.MatterTitle, first.ResponsiblePartnerId, first.ResponsiblePartnerName, first.ReviewerName));
        Assert.NotNull(first.ClientId);
        Assert.NotNull(first.ClientCode);
        Assert.NotNull(first.MatterCode);
        Assert.Equal(("BRUNO FICTICIO", "MARINA FICTICIA"), (sections[m3].ResponsiblePartnerName, sections[m3].ReviewerName));
        Assert.True((bool)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["sectionNames"]!);

        // A reviewer change writes the new name in its own act.
        await PostAsync(s.Admin, $"/api/prebills/{prebill}/sections/{s.M3}/delegate", new { professionalId = s.Bruno }, HttpStatusCode.OK);
        Assert.Equal("BRUNO FICTICIO", (await SectionsOfAsync())[m3].ReviewerName);

        // Renames in the registers, saved as their screens save them (the save publishes in its own transaction), then the outbox.
        await using (var scope = s.Scope())
        {
            var legal = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Legal.Infrastructure.LegalDbContext>();
            var matter = await legal.Matters.FirstAsync(m => m.Id == m1, ct);
            legal.Entry(matter).Property(m => m.Title).CurrentValue = "Consultoria Renomeada";
            var carlaPerson = await legal.Persons.FirstAsync(p => p.Name == "Carla Fictícia", ct);
            legal.Entry(carlaPerson).Property(p => p.Name).CurrentValue = "Carla Árvore";
            var client = await legal.Clients.FirstAsync(c => c.Id == first.ClientId, ct);
            legal.Entry(client).Property(c => c.Code).CurrentValue = "ZZ-9";
            await legal.SaveChangesAsync(ct);
            var time = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var bruno = await time.Professionals.FirstAsync(p => p.Id == Guid.Parse(s.Bruno), ct);
            time.Entry(bruno).Property(p => p.DisplayName).CurrentValue = "Dr. Bruno";
            await time.SaveChangesAsync(ct);
        }

        Assert.Equal("CONSULTORIA FICTICIA", (await SectionsOfAsync())[m1].MatterTitle); // nothing yet: the outbox carries it
        await DrainAsync();
        sections = await SectionsOfAsync();
        Assert.Equal(("CONSULTORIA RENOMEADA", "CARLA ARVORE", "CARLA ARVORE", "ZZ-9"),
            (sections[m1].MatterTitle, sections[m1].ResponsiblePartnerName, sections[m1].ReviewerName, sections[m1].ClientCode));
        Assert.Equal(("DR. BRUNO", "DR. BRUNO", "ZZ-9"), (sections[m2].ResponsiblePartnerName, sections[m3].ReviewerName, sections[m3].ClientCode));
        Assert.Equal("CONTENCIOSO FICTICIO", sections[m2].MatterTitle); // the other Matters keep their own titles

        // The navigator by those names, on the server: the reviewer's name descending ("DR. BRUNO" on M2 and M3 before "CARLA ARVORE"),
        // the partner filter as a column, the search over the Matter's title.
        var byReviewer = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/sections/nav?sort=-reviewer", ct))!;
        var order = byReviewer["items"]!.AsArray().Select(x => (string)x!["matterId"]!).ToList();
        Assert.Equal((3, s.M1), (order.Count, order[^1]));
        var ofPartner = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/sections/nav?f=partner:in:{s.Carla}", ct))!;
        Assert.Equal([s.M1], ofPartner["items"]!.AsArray().Select(x => (string)x!["matterId"]!));
        var searched = (await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/sections/nav?q=renomeada", ct))!;
        Assert.Equal([s.M1], searched["items"]!.AsArray().Select(x => (string)x!["matterId"]!));

        // A Person merge: the Client moved to the kept Person shows its name (matter-changed), and so does the Professional moved
        // to it (professional-renamed), both published in the move's own transaction.
        Guid clientPerson, carlaOld;
        await using (var scope = s.Scope())
        {
            var legal = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Legal.Infrastructure.LegalDbContext>();
            clientPerson = (await legal.Clients.AsNoTracking().FirstAsync(c => c.Id == first.ClientId, ct)).PersonId;
            carlaOld = (await legal.Persons.AsNoTracking().FirstAsync(p => p.Name == "Carla Árvore", ct)).Id;
        }

        foreach (var (merged, kind, name, taxId) in new[] { (clientPerson, "Company", "Empresa Unificada", "11.444.777/0001-61"), (carlaOld, "Individual", "Carla Unificada", "529.982.247-25") })
        {
            var kept = await PostAsync(s.Admin, "/api/persons", new { kind, name, taxId }, HttpStatusCode.Created);
            await PostAsync(s.Admin, "/api/persons/merge", new { keepId = (string)kept["id"]!, mergeIds = new[] { merged }, person = new { kind, name, taxId } }, HttpStatusCode.OK);
        }

        await DrainAsync();
        sections = await SectionsOfAsync();
        Assert.Equal(("EMPRESA UNIFICADA", "CARLA UNIFICADA", "CARLA UNIFICADA"), (sections[m1].ClientName, sections[m1].ResponsiblePartnerName, sections[m1].ReviewerName));

        // States: a Minuta emitida can be recalled to review, so it follows; Faturada and Cancelada keep the names they had.
        async Task RetitleAndDrainAsync(PrebillState state, string title)
        {
            await using (var scope = s.Scope())
            {
                var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
                await billing.Prebills.Where(p => p.Id == prebill).ExecuteUpdateAsync(u => u.SetProperty(p => p.State, state), ct);
                var legal = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Legal.Infrastructure.LegalDbContext>();
                var matter = await legal.Matters.FirstAsync(m => m.Id == m2, ct);
                legal.Entry(matter).Property(m => m.Title).CurrentValue = title;
                await legal.SaveChangesAsync(ct);
            }

            await DrainAsync();
        }

        await RetitleAndDrainAsync(PrebillState.DraftIssued, "Contencioso Na Minuta");
        Assert.Equal("CONTENCIOSO NA MINUTA", (await SectionsOfAsync())[m2].MatterTitle);
        await RetitleAndDrainAsync(PrebillState.Invoiced, "Contencioso Faturado");
        Assert.Equal("CONTENCIOSO NA MINUTA", (await SectionsOfAsync())[m2].MatterTitle);
        await RetitleAndDrainAsync(PrebillState.Canceled, "Contencioso Cancelado");
        Assert.Equal("CONTENCIOSO NA MINUTA", (await SectionsOfAsync())[m2].MatterTitle);
    }

    /// <summary>The navigator of <paramref name="prebill"/> as <paramref name="client"/> sees it, within its query budget.</summary>
    private static async Task<JsonObject> NavAsync(HttpClient client, Guid prebill)
    {
        using var response = await client.MeasuredGetAsync("GET /api/prebills/{id}/sections/nav", $"/api/prebills/{prebill}/sections/nav", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
    }

    /// <summary>
    /// Starts <paramref name="paused"/>, holds it inside its transaction (its section locked, before the totals row) until
    /// <paramref name="meanwhile"/> is done, then lets it finish; returns every attempt the section acts made, in order.
    /// </summary>
    private static async Task<List<(Guid Matter, bool WithHeader)>> PausedAsync(
        PrebillReviewOptions options, Guid matter, CancellationToken ct, Func<Task<HttpResponseMessage>> paused, Func<Task> meanwhile)
    {
        var attempts = new List<(Guid Matter, bool WithHeader)>();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        options.BeforeTotals = async (m, withHeader) =>
        {
            lock (attempts)
            {
                attempts.Add((m, withHeader));
            }

            if (m == matter && !withHeader)
            {
                reached.TrySetResult();
                await release.Task;
            }
        };
        try
        {
            var first = paused();
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
            await meanwhile();
            release.SetResult();
            var response = await first;
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        }
        finally
        {
            release.TrySetResult();
            options.BeforeTotals = null;
        }

        lock (attempts)
        {
            return [.. attempts];
        }
    }

    private static async Task<JsonObject> PostAsync(HttpClient client, string path, object body, HttpStatusCode expected, string? budget = null)
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        var response = budget is null ? await client.SendAsync(request, ct) : await client.MeasuredAsync(budget, request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{path}: {(int)response.StatusCode} {text}");
        return string.IsNullOrEmpty(text) ? [] : JsonNode.Parse(text)!.AsObject();
    }

    [Fact]
    public void Resolution_takes_the_first_source_with_someone_who_may_review()
    {
        // ADR-0060 §2, Q2 and Q4: the Matter's route, its parent's, the arrangement's list (in order, replacing the route), the Client's
        // Responsible Partner, the firm default, nobody.
        Guid lawyer = Guid.NewGuid(), partner = Guid.NewGuid(), parentReviewer = Guid.NewGuid(), clientPartner = Guid.NewGuid(), firm = Guid.NewGuid();
        var parent = new MatterReviewers(Guid.NewGuid(), "0001", Guid.NewGuid(), lawyer, parentReviewer, []);
        var child = new MatterReviewers(Guid.NewGuid(), "0001-01", parent.ClientId, lawyer, null, [lawyer], parent.MatterId);
        var routes = new Dictionary<Guid, MatterReviewers> { [parent.MatterId] = parent, [child.MatterId] = child };
        Func<IEnumerable<Guid>, List<Guid>> Who(params Guid[] may) => c => c.Where(may.Contains).ToList();

        Assert.Equal((partner.ToString(), ReviewerOrigin.Matter), Flatten(PrebillReviewerFlows.Resolve(child with { ResponsiblePartnerId = partner }, routes, [], clientPartner, firm, Who(partner, parentReviewer, clientPartner, firm))));
        Assert.Equal((parentReviewer.ToString(), ReviewerOrigin.ParentMatter), Flatten(PrebillReviewerFlows.Resolve(child, routes, [], clientPartner, firm, Who(parentReviewer, clientPartner, firm))));
        Guid listFirst = Guid.NewGuid(), listSecond = Guid.NewGuid();
        Assert.Equal(($"{listSecond},{listFirst}", ReviewerOrigin.Arrangement), Flatten(PrebillReviewerFlows.Resolve(child, routes, [lawyer, listSecond, listFirst], clientPartner, firm, Who(listFirst, listSecond, clientPartner, firm))));
        Assert.Equal((clientPartner.ToString(), ReviewerOrigin.Client), Flatten(PrebillReviewerFlows.Resolve(child, routes, [], clientPartner, firm, Who(clientPartner, firm))));
        Assert.Equal((firm.ToString(), ReviewerOrigin.FirmDefault), Flatten(PrebillReviewerFlows.Resolve(child, routes, [], clientPartner, firm, Who(firm))));
        Assert.Equal((firm.ToString(), ReviewerOrigin.FirmDefault), Flatten(PrebillReviewerFlows.Resolve(null, routes, [], null, firm, Who(firm))));
        Assert.Equal(("", ReviewerOrigin.None), Flatten(PrebillReviewerFlows.Resolve(child, routes, [], clientPartner, firm, Who())));

        static (string, ReviewerOrigin) Flatten((List<Guid> Flow, ReviewerOrigin Origin) r) => (string.Join(',', r.Flow), r.Origin);
    }

    private static async Task<List<JsonObject>> SectionsAsync(HttpClient client, Guid prebill, string query = "") =>
        (await client.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters{query}", TestContext.Current.CancellationToken))!["items"]!.AsArray()
            .Select(x => x!.AsObject()).ToList();

    /// <summary>How many entries of each Matter are Billing-Reviewed.</summary>
    private static async Task<(int, int)> ReviewedAsync(Setup s, string m1, string m2)
    {
        await using var scope = s.Scope();
        var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var reviewed = await db.TimeEntries.AsNoTracking().Where(e => e.BillingReviewStatus == LegalDesk.Modules.TimeExpense.Domain.BillingReviewStatus.Reviewed)
            .GroupBy(e => e.MatterId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(s.Ct);
        return (reviewed.Where(r => r.Key == Guid.Parse(m1)).Sum(r => r.Count), reviewed.Where(r => r.Key == Guid.Parse(m2)).Sum(r => r.Count));
    }

    /// <summary>One arrangement covering M1-M3, two entries on each, and its Pre-bill.</summary>
    /// <param name="extra">Child Matters of M1 to put on the same Pre-bill (billed by their parent's arrangement, rule 16).</param>
    /// <param name="accepted">Runs once the batch is accepted, before its units are generated.</param>
    private static async Task<Guid> GenerateAsync(Setup s, string[]? extra = null, Func<Task>? accepted = null)
    {
        var ct = s.Ct;
        var arrangement = await s.Admin.OwnArrangementAsync(s.M1, ct);
        var id = (string)arrangement["id"]!;
        extra ??= [];
        foreach (var other in new[] { s.M2, s.M3 })
        {
            await s.Admin.PostAsJsonAsync($"/api/matters/{other}/billing-coverage/move", new { itemKind = "Fees", arrangementId = id, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct)
                .OkAsync(ct);
        }

        foreach (var matter in new[] { s.M1, s.M2, s.M3 }.Concat(extra))
        {
            foreach (var day in new[] { "2026-10-05", "2026-10-06" })
            {
                await s.Admin.PostAsJsonAsync("/api/time-entries",
                    new { professionalId = s.Worker, matterId = matter, activityTypeId = s.Activity, workedOn = day, minutes = 60, narrative = "Pesquisa fictícia", billable = true }, ct)
                    .OkAsync(ct, HttpStatusCode.Created);
            }
        }

        var batch = (string)(await s.Admin.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { id }, feesTo = "2026-10-31" }, ct).OkAsync(ct, HttpStatusCode.Accepted))["id"]!;
        if (accepted is not null)
        {
            await accepted();
        }

        var runner = s.Factory.Services.GetRequiredService<JobRunner>();
        for (var pass = 0; pass < 50; pass++)
        {
            await runner.StartDueAsync([s.Tenant], ct);
            await runner.DrainAsync();
            if ((string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", ct))!["state"]! == "Finished")
            {
                return Guid.Parse((string)(await s.Admin.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!["id"]!);
            }

            await Task.Delay(100, ct);
        }

        Assert.Fail($"Batch {batch} did not finish.");
        return default;
    }

    private static async Task<string> Id(Task<HttpResponseMessage> call, CancellationToken ct) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;

    private async Task<Setup> SetupAsync(string tenant, bool lawyersReview = true)
    {
        var ct = TestContext.Current.CancellationToken;
        var baseFactory = new ApiFactory(database);
        var options = new PrebillReviewOptions();
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton(TestJob.Options).AddSingleton(options)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        await PrebillDefaultReviewer.SetAsync(api, ct); // required before a Pre-bill Batch (ADR-0060 §3)
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct), ct);
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct), ct);
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate = 400m } } }, ct).OkAsync(ct);
        var office = await StaffReferences.OfficeAsync(api);
        var group = await StaffReferences.PracticeGroupAsync(api);
        var n = 0;
        async Task<string> ProfessionalAsync(string name, string initials, string? login)
        {
            n++;
            var person = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = Cpf(n) }, ct), ct);
            return await Id(api.PostAsJsonAsync("/api/professionals", new
            {
                personId = person,
                initials,
                startedOn = "2024-01-02",
                login,
                period = new { officeId = office, practiceGroupId = group, categoryId = sr, partner = true, dailyHours = 8m },
            }, ct), ct);
        }

        var worker = await ProfessionalAsync("Carlos Fictício", "CF", null);
        var carla = await ProfessionalAsync("Carla Fictícia", "CA", "carla.partner");
        var bruno = await ProfessionalAsync("Bruno Fictício", "BR", "bruno.lawyer");
        var marina = await ProfessionalAsync("Marina Fictícia", "MA", "marina.manager");
        var xavier = await ProfessionalAsync("Xavier Fictício", "XV", null);
        var diego = await ProfessionalAsync("Diego Fictício", "DG", "diego.billing");
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Partner, ["carla.partner"], ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Coordinator, ["marina.manager"], ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Lawyer, ["bruno.lawyer", "gabi.paralegal"], ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.BillingClerk, ["diego.billing"], ct);
        if (lawyersReview)
        {
            // This firm's lawyers review their Matters on Pre-bills (the built-in Advogado doesn't, owner decision 2026-12-04).
            await WorkGroupTeam.ChangeAsync(api, BuiltInProfiles.Lawyer, [Permissions.PrebillsReviewOwn], null, ct);
        }
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct);
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        var m1 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Consultoria Fictícia", openedOn = "2026-01-05", responsiblePartnerId = carla }, ct), ct);
        var m2 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Contencioso Fictício", openedOn = "2026-01-05", responsiblePartnerId = bruno }, ct), ct);
        var m3 = await Id(api.PostAsJsonAsync("/api/matters", new
        {
            officeId = await StaffReferences.OfficeAsync(api),
            clientId = client,
            title = "Tributário Fictício",
            openedOn = "2026-01-05",
            // Flow (Matter Reviewer, Responsible Partner, Other Reviewers; owner decision 2026-12-05): Marina → Bruno → (Xavier) → Carla.
            responsiblePartnerId = bruno,
            reviewerProfessionalId = marina,
            otherReviewerIds = new[] { xavier, carla },
        }, ct), ct);
        var activity = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct);
        return new Setup(baseFactory, factory, api, ct, tenant, m1, m2, m3, worker, carla, bruno, marina, xavier, diego, activity, options);
    }

    private static string Cpf(int n)
    {
        var digits = $"{n + 300:D3}{n + 410:D3}{n + 520:D3}".Select(c => c - '0').ToList();
        for (var round = 0; round < 2; round++)
        {
            var sum = digits.Select((d, i) => d * (digits.Count + 1 - i)).Sum();
            var check = sum * 10 % 11;
            digits.Add(check == 10 ? 0 : check);
        }

        return string.Concat(digits);
    }

    private sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Admin, CancellationToken Ct, string Tenant, string M1, string M2, string M3,
        string Worker, string Carla, string Bruno, string Marina, string Xavier, string Diego, string Activity, PrebillReviewOptions Options) : IAsyncDisposable
    {
        public AsyncServiceScope Scope() => Factory.Services.CreateTenantScope(Tenant);

        public HttpClient As(string login) => Factory.CreateClient().As(login, Tenant, "user");

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }
}
