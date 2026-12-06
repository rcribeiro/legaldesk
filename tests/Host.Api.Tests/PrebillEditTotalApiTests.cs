using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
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
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Edit Total end to end (docs/specs/prebill-review.md §3.5, §3.8.6, §3.8.7; Examples 1–3). Synthetic data, Billing Increment 6 minutes,
/// BRL, two-decimal valuation: Matter M3 (Carla its Section Reviewer) with A = Ana 120 min at 600,00, B = Bruno 90 min at 400,00 and C =
/// Bruno 60 min at 400,00 of the Activity Type "Reunião com o cliente" flagged <c>protectedFromTotalEdit</c>; Matter M2 with one such meeting
/// only. The preview saves nothing; applying writes the entries (history source <c>edit-total</c>), the lines, groups, per-Professional
/// totals and the totals, which equal a full recompute; a replay answers the same; old versions are <c>stale</c>; undo puts the time back
/// and is refused once a later act changed a line; the direction needs its Permission (the Faturista lowers only).
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillEditTotalApiTests(DatabaseFixture database)
{
    private const string Budget = "POST /api/prebills/{id}/edit-total (one section)";
    private const string CurrentBudget = "POST /api/prebills/{id}/edit-total/current";

    [Fact(Timeout = 240_000)]
    [QueryBudget(Budget)]
    [QueryBudget(CurrentBudget)]
    public async Task Edit_total_spreads_a_target_over_the_billable_time_and_undoes()
    {
        var ct = TestContext.Current.CancellationToken;
        var s = await SetupAsync("pr_edit_total");
        await using var _ = s;
        var prebill = await GenerateAsync(s);
        var carla = s.As("carla.partner");
        var diego = s.As("diego.billing");
        Assert.Equal(2600m, await GrossAsync(s, prebill)); // M3 2.200,00 + M2 400,00

        // Example 1, preview: nothing is saved; the answer shows the shares, the protected line and why, and the versions to apply with.
        var preview = await EditTotalAsync(carla, prebill, new { scope = "section", matterId = s.M3, target = 2000m, preview = true }, HttpStatusCode.OK, budget: Budget);
        Assert.Equal((2200m, 2000m, 0m, 400m, 1800m, "lower", 6), ((decimal)preview["grossBefore"]!, (decimal)preview["grossAfter"]!, (decimal)preview["residue"]!,
            (decimal)preview["protectedAmount"]!, (decimal)preview["adjustableAmount"]!, (string)preview["direction"]!, (int)preview["increment"]!));
        Assert.Equal([(120, 108, 1080m), (90, 78, 520m)], Changes(preview));
        Assert.Equal("activity-protected", (string)Assert.Single(preview["protected"]!.AsArray())!["reason"]!);
        Assert.Equal(2600m, await GrossAsync(s, prebill));
        Assert.Equal([120, 90, 60], await BillableMinutesAsync(s));

        // The dialog opens with the scope's total before any change, from the stored groups: the preview's grossBefore (measured after
        // Carla's first request, which also warms her session's caches).
        Assert.Equal((2200m, 3, false), await CurrentAsync(carla, prebill, new { scope = "section", matterId = s.M3 }));
        Assert.Equal((2600m, 4, false), await CurrentAsync(carla, prebill, new { scope = "prebill" }));

        // Applying: the entries keep the revised time (Worked Time stays), each with a history row naming Edit Total; the layers equal a full run.
        var versions = preview["sectionVersions"]!;
        var applied = await EditTotalAsync(carla, prebill, new { scope = "section", matterId = s.M3, target = 2000m, sectionVersions = versions }, HttpStatusCode.OK, "k-1", Budget);
        Assert.Equal((2000m, 0m), ((decimal)applied["grossAfter"]!, (decimal)applied["residue"]!));
        Assert.Equal(2400m, await GrossAsync(s, prebill));
        Assert.Equal([108, 78, 60], await BillableMinutesAsync(s));
        await using (var scope = s.Scope())
        {
            var te = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var entries = await te.TimeEntries.AsNoTracking().Where(e => e.MatterId == Guid.Parse(s.M3)).OrderByDescending(e => e.WorkedMinutes).ToListAsync(ct);
            Assert.Equal([120, 90, 60], entries.Select(e => e.WorkedMinutes));
            var rows = await te.TimeEntryApprovalChanges.AsNoTracking().Where(c => c.Kind == ReviewKind.Prebill && c.TimeEntryId == entries[0].Id).ToListAsync(ct);
            Assert.Contains("\"edit-total\"", Assert.Single(rows).Changes);
            Assert.Contains("\"billableMinutes\"", rows[0].Changes);
        }

        Assert.False((await DriftAsync(s, prebill)).Any);
        var again = await EditTotalAsync(carla, prebill, new { scope = "section", matterId = s.M3, target = 2000m, sectionVersions = versions }, HttpStatusCode.OK, "k-1");
        Assert.Equal((string)applied["eventId"]!, (string)again["eventId"]!);
        Assert.Equal([108, 78, 60], await BillableMinutesAsync(s));

        // The versions the preview returned are stale now.
        var stale = await EditTotalAsync(carla, prebill, new { scope = "section", matterId = s.M3, target = 2050m, sectionVersions = versions }, HttpStatusCode.Conflict);
        Assert.Equal("stale", (string)stale["code"]!);

        // Undo puts the time back, as a new act.
        await UndoAsync(carla, prebill, (string)applied["eventId"]!, HttpStatusCode.OK);
        Assert.Equal([120, 90, 60], await BillableMinutesAsync(s));
        Assert.Equal(2600m, await GrossAsync(s, prebill));
        Assert.False((await DriftAsync(s, prebill)).Any);

        // Example 2: the residue of whole increments is left, and shown.
        var two = await ApplyAsync(carla, prebill, new { scope = "section", matterId = s.M3, target = 2050m });
        Assert.Equal((2040m, -10m), ((decimal)two["grossAfter"]!, (decimal)two["residue"]!));
        Assert.Equal([108, 84, 60], await BillableMinutesAsync(s));

        // Raising needs prebills.raise-total: the Faturista lowers only; Carla (Sócio revisor) may.
        Assert.Equal("raise-total-not-permitted", (string)(await EditTotalAsync(diego, prebill,
            new { scope = "section", matterId = s.M3, target = 2300m, preview = true }, HttpStatusCode.Forbidden))["code"]!);
        var raised = await ApplyAsync(carla, prebill, new { scope = "section", matterId = s.M3, target = 2300m });
        Assert.Equal("raise", (string)raised["direction"]!);
        // S = 1.900 over V = 1.640: A 1.080 → 1.251,22 → 20,85 increments → 126 min; B 560 → 648,78 → 16,22 → 96 min: exactly 2.300,00.
        Assert.Equal(2300m, (decimal)raised["grossAfter"]!);
        Assert.Equal([126, 96, 60], await BillableMinutesAsync(s));

        // Example 3: below the protected lines, the others go to 0 minutes, never negative; a section of protected lines only has nothing to adjust.
        var low = await ApplyAsync(carla, prebill, new { scope = "section", matterId = s.M3, target = 300m });
        Assert.Equal(400m, (decimal)low["grossAfter"]!);
        Assert.Equal([0, 0, 60], await BillableMinutesAsync(s));
        Assert.Equal("nothing-to-adjust", Problem(await EditTotalAsync(diego, prebill, new { scope = "section", matterId = s.M2, target = 100m, preview = true },
            HttpStatusCode.UnprocessableEntity)));
        Assert.False((await DriftAsync(s, prebill)).Any);
        await UndoAsync(carla, prebill, (string)low["eventId"]!, HttpStatusCode.OK);
        Assert.Equal([126, 96, 60], await BillableMinutesAsync(s));

        // The whole Pre-bill, by the Faturista (prebills.review-edit): M2's meeting is protected too (P = 800); A and B share S = 1.200 of
        // V = 1.900: A 1.260 → 795,79 → 13,26 → 78 min (780,00); B 640 → 404,21 → 10,11 → 60 min (400,00). Reached 1.980,00, residue −20,00.
        var m2Before = await SectionVersionsAsync(s, prebill, s.M2);
        var whole = await ApplyAsync(diego, prebill, new { scope = "prebill", target = 2000m });
        Assert.Equal((2700m, 1980m, -20m), ((decimal)whole["grossBefore"]!, (decimal)whole["grossAfter"]!, (decimal)whole["residue"]!));
        Assert.Equal(2, ((JsonArray)whole["protected"]!).Count);
        Assert.Equal([78, 60, 60], await BillableMinutesAsync(s));
        Assert.Equal(1980m, await GrossAsync(s, prebill));
        Assert.Equal((1980m, 4, false), await CurrentAsync(diego, prebill, new { scope = "prebill" }));
        Assert.Equal((1580m, 3, false), await CurrentAsync(diego, prebill, new { scope = "section", matterId = s.M3 }));

        // M2 was only checked (its meeting fed P): locked and its version compared, but nothing of it written, so other reviewers aren't made stale.
        Assert.Equal(m2Before, await SectionVersionsAsync(s, prebill, s.M2));
        Assert.DoesNotContain(whole["sections"]!.AsArray(), x => (string)x!["matterId"]! == s.M2);
        Assert.False((await DriftAsync(s, prebill)).Any);

        // Every section of the scope is checked on apply, not only those whose lines change: M2 holds only its protected meeting, which fed P.
        var wide = await EditTotalAsync(diego, prebill, new { scope = "prebill", target = 1900m, preview = true }, HttpStatusCode.OK);
        var wideVersions = wide["sectionVersions"]!.AsObject();
        Assert.True(wideVersions.ContainsKey(s.M2));
        Assert.DoesNotContain(wide["changes"]!.AsArray(), c => (string)c!["matterId"]! == s.M2);
        var meetingM2 = (string)wide["protected"]!.AsArray().First(p => (string)p!["matterId"]! == s.M2)!["lineId"]!;
        await ReviewAsync(diego, prebill, new
        {
            action = "edit-narrative",
            lineIds = new[] { meetingM2 },
            sectionVersions = new Dictionary<string, int> { [s.M2] = (int)wideVersions[s.M2]! },
            narrative = "Reunião revista",
        });
        var staleWide = await EditTotalAsync(diego, prebill, new { scope = "prebill", target = 1900m, sectionVersions = wideVersions.DeepClone() }, HttpStatusCode.Conflict);
        Assert.Equal(("stale", s.M2), ((string)staleWide["code"]!, (string)staleWide["matterId"]!));
        Assert.Equal([78, 60, 60], await BillableMinutesAsync(s));

        // Undo is refused once a later act changed one of the act's lines.
        var lineA = (string)whole["changes"]![0]!["lineId"]!;
        var v = (int)whole["sections"]!.AsArray().First(x => (string)x!["matterId"]! == s.M3)!["contentVersion"]!;
        using (var edit = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/review")
        {
            Content = JsonContent.Create(new { action = "set-billable-time", lineIds = new[] { lineA }, sectionVersions = new Dictionary<string, int> { [s.M3] = v }, minutes = 30 }),
        })
        {
            edit.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            await carla.SendAsync(edit, ct).OkAsync(ct);
        }

        var conflict = await UndoAsync(diego, prebill, (string)whole["eventId"]!, HttpStatusCode.Conflict);
        Assert.Equal("undo-conflict", (string)conflict["code"]!);
        Assert.Contains(conflict["lines"]!.AsArray(), l => (string)l!["lineId"]! == lineA);

        // With timeExpense.justifyBillableCuts on, undoing a raise puts time back below the Worked Time without a justification: it only
        // restores the time before the act (§3.8.7). M3 is A 30 min (300,00), B 60 (400,00), C 60 protected (400,00): raising to 1.500,00
        // gives A 300 × 1.100 / 700 → 7,86 increments → 48 min, B 400 × 1.100 / 700 → 15,71 → 96 min.
        var current = (await s.Admin.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        await s.Admin.PutAsJsonAsync("/api/configuration/settings",
            new { basedOn = (int)current["version"]!, values = new Dictionary<string, object?> { ["timeExpense.justifyBillableCuts"] = true } }, ct).OkAsync(ct);
        var up = await ApplyAsync(carla, prebill, new { scope = "section", matterId = s.M3, target = 1500m });
        Assert.Equal([48, 96, 60], await BillableMinutesAsync(s));
        await UndoAsync(carla, prebill, (string)up["eventId"]!, HttpStatusCode.OK);
        Assert.Equal([30, 60, 60], await BillableMinutesAsync(s));

        // A Professional's row (ux-v2 §3.1): Bruno at 400,00 across the Pre-bill, from his professional totals' positions; his two meetings are
        // protected (P = 800), B takes S = 300 of V = 400 → 7,5 increments → 8 → 48 min. At a rate he has no row for, nothing to adjust.
        var bruno = await EditTotalAsync(carla, prebill, new { scope = "professional", professionalId = s.Bruno, rate = 400m, target = 1100m, preview = true }, HttpStatusCode.OK);
        Assert.Equal((1200m, 1120m, 2, true), ((decimal)bruno["grossBefore"]!, (decimal)bruno["grossAfter"]!, ((JsonArray)bruno["protected"]!).Count, (bool)bruno["justificationRequired"]!));
        Assert.Equal([(60, 48, 320m)], Changes(bruno));

        // Every scope opens with the server's figure, the preview's grossBefore: the Professional's row (his 3 lines), one line (A, 30 min
        // at 600,00) and a selection (A and B, 60 min at 400,00), read from their lines and rounded per rounding group as the preview does.
        Assert.Equal((1200m, 3, false), await CurrentAsync(carla, prebill, new { scope = "professional", professionalId = s.Bruno, rate = 400m }));
        var lineB = (string)bruno["changes"]![0]!["lineId"]!;
        Assert.Equal((300m, 1, false), await CurrentAsync(carla, prebill, new { scope = "line", matterId = s.M3, lineIds = new[] { lineA } }));
        Assert.Equal((700m, 2, false), await CurrentAsync(carla, prebill, new { scope = "selection", matterId = s.M3, lineIds = new[] { lineA, lineB } }));
        Assert.Equal("nothing-to-adjust", Problem(await EditTotalAsync(carla, prebill,
            new { scope = "professional", professionalId = s.Bruno, rate = 600m, target = 100m, preview = true }, HttpStatusCode.UnprocessableEntity)));

        // A User who neither sees the Pre-bill nor reviews a section of it can't reach it.
        Assert.Equal("prebill-not-visible", (string)(await EditTotalAsync(s.As("bruno.lawyer"), prebill,
            new { scope = "section", matterId = s.M3, target = 100m, preview = true }, HttpStatusCode.Forbidden))["code"]!);
        Assert.Equal("too-many", Problem(await EditTotalAsync(carla, prebill,
            new { scope = "selection", lineIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray(), target = 1m, preview = true }, HttpStatusCode.UnprocessableEntity)));

        // The current total's refusals: an unknown scope or a missing Matter (422), a Matter not on the Pre-bill (404), more than 500 ids.
        Assert.Equal("invalid-scope", Problem(await CurrentResponseAsync(carla, prebill, new { scope = "matter" }).OkAsync(ct, HttpStatusCode.UnprocessableEntity)));
        Assert.Equal("required", Problem(await CurrentResponseAsync(carla, prebill, new { scope = "section" }).OkAsync(ct, HttpStatusCode.UnprocessableEntity)));
        Assert.Equal(HttpStatusCode.NotFound, (await CurrentResponseAsync(carla, prebill, new { scope = "section", matterId = Guid.NewGuid() })).StatusCode);
        Assert.Equal("too-many", Problem(await CurrentResponseAsync(carla, prebill,
            new { scope = "selection", lineIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray() }).OkAsync(ct, HttpStatusCode.UnprocessableEntity)));

        // A User who sees the Pre-bill but not billing amounts gets no total.
        var profile = await s.Admin.PostAsJsonAsync("/api/access/profiles", new { name = "Pré-faturas sem valores", permissions = new[] { "prebills.view" } }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        await s.Admin.PutAsJsonAsync("/api/access/users/gabi.paralegal/profiles", new { profileIds = new[] { (string)profile["id"]! } }, ct).OkAsync(ct);
        var unseen = await CurrentResponseAsync(s.As("gabi.paralegal"), prebill, new { scope = "prebill" });
        Assert.Equal(HttpStatusCode.Forbidden, unseen.StatusCode);
        Assert.Contains("amounts-not-permitted", await unseen.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // Above the synchronous limit (2 here, 500 in production) a scope answers its count and no gross: Edit Total refuses it anyway.
        await using var limited = s.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton(new EditTotalLimits(2)))));
        var small = limited.CreateClient().As("carla.partner", s.Tenant, "user");
        Assert.Equal(((decimal?)null, 3, true), await CurrentAsync(small, prebill, new { scope = "section", matterId = s.M3 }, measured: false));
        Assert.Equal(((decimal?)null, 4, true), await CurrentAsync(small, prebill, new { scope = "prebill" }, measured: false));
        Assert.Equal(((decimal?)null, 3, true), await CurrentAsync(small, prebill, new { scope = "professional", professionalId = s.Bruno }, measured: false));
        Assert.Equal("too-many-lines", Problem(await EditTotalAsync(small, prebill, new { scope = "section", matterId = s.M3, target = 100m, preview = true }, HttpStatusCode.UnprocessableEntity)));
    }

    /// <summary><c>POST …/edit-total/current</c> under its query budget: the gross, the scope's line count and whether it is too large.</summary>
    private static async Task<(decimal? Gross, int Lines, bool TooMany)> CurrentAsync(HttpClient client, Guid prebill, object body, bool measured = true)
    {
        var ct = TestContext.Current.CancellationToken;
        var answer = await CurrentResponseAsync(client, prebill, body, measured).OkAsync(ct);
        return ((decimal?)answer["gross"], (int)answer["lines"]!, (bool)answer["tooMany"]!);
    }

    private static async Task<HttpResponseMessage> CurrentResponseAsync(HttpClient client, Guid prebill, object body, bool measured = false)
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/edit-total/current") { Content = JsonContent.Create(body) };
        return measured ? await client.MeasuredAsync(CurrentBudget, request, ct) : await client.SendAsync(request, ct);
    }

    private static async Task ReviewAsync(HttpClient client, Guid prebill, object body)
    {
        var ct = TestContext.Current.CancellationToken;
        using var edit = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/review") { Content = JsonContent.Create(body) };
        edit.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await client.SendAsync(edit, ct).OkAsync(ct);
    }

    private static string Problem(JsonObject answer) => (string)answer["problems"]![0]!["code"]!;

    private static List<(int, int, decimal)> Changes(JsonObject answer) =>
        [.. answer["changes"]!.AsArray().Select(c => ((int)c!["minutesBefore"]!, (int)c["minutesAfter"]!, (decimal)c["valueAfter"]!))];

    /// <summary>Preview, then apply with the versions it returned.</summary>
    private static async Task<JsonObject> ApplyAsync(HttpClient client, Guid prebill, object body)
    {
        var json = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(body))!.AsObject();
        json["preview"] = true;
        var preview = await EditTotalAsync(client, prebill, json, HttpStatusCode.OK);
        json["preview"] = false;
        json["sectionVersions"] = preview["sectionVersions"]!.DeepClone();
        return await EditTotalAsync(client, prebill, json, HttpStatusCode.OK);
    }

    private static async Task<JsonObject> EditTotalAsync(HttpClient client, Guid prebill, object body, HttpStatusCode expected, string? key = null, string? budget = null)
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/edit-total") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        var response = budget is null ? await client.SendAsync(request, ct) : await client.MeasuredAsync(budget, request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode} {text}");
        return string.IsNullOrEmpty(text) ? [] : JsonNode.Parse(text)!.AsObject();
    }

    private static async Task<JsonObject> UndoAsync(HttpClient client, Guid prebill, string eventId, HttpStatusCode expected)
    {
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/acts/{eventId}/undo");
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await client.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode} {text}");
        return string.IsNullOrEmpty(text) ? [] : JsonNode.Parse(text)!.AsObject();
    }

    /// <summary>M3's entries' Billable Time: A (120 worked), B (90), C (60).</summary>
    private static async Task<List<int>> BillableMinutesAsync(Setup s)
    {
        await using var scope = s.Scope();
        var entries = await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.AsNoTracking()
            .Where(e => e.MatterId == Guid.Parse(s.M3)).OrderByDescending(e => e.WorkedMinutes).ToListAsync(s.Ct);
        return [.. entries.Select(e => e.BillableMinutes)];
    }

    private static async Task<(int Content, int Amounts, bool SpreadPending)> SectionVersionsAsync(Setup s, Guid prebill, string matterId)
    {
        await using var scope = s.Scope();
        var row = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillMatters.AsNoTracking()
            .FirstAsync(m => m.PrebillId == prebill && m.MatterId == Guid.Parse(matterId), s.Ct);
        return (row.ContentVersion, row.AmountsVersion, row.SpreadPending);
    }

    private static async Task<decimal> GrossAsync(Setup s, Guid prebill)
    {
        await using var scope = s.Scope();
        return (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillTotals.AsNoTracking().FirstAsync(t => t.PrebillId == prebill, s.Ct)).FeesGross;
    }

    private static async Task<LayerDrift> DriftAsync(Setup s, Guid prebillId)
    {
        await using var scope = s.Scope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var header = await db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => new { p.MathTerms, p.ArrangementId }).FirstAsync(s.Ct);
        return await scope.ServiceProvider.GetRequiredService<PrebillLayerWriter>()
            .WriteAsync(prebillId, header.ArrangementId, PrebillMathTerms.FromJson(header.MathTerms!), write: false, "test", DateTimeOffset.UtcNow, s.Ct);
    }

    /// <summary>One arrangement covering M2 and M3, the entries of the examples, and its Pre-bill.</summary>
    private static async Task<Guid> GenerateAsync(Setup s)
    {
        var ct = s.Ct;
        var arrangement = await s.Admin.OwnArrangementAsync(s.M3, ct);
        var id = (string)arrangement["id"]!;
        await s.Admin.PostAsJsonAsync($"/api/matters/{s.M2}/billing-coverage/move", new { itemKind = "Fees", arrangementId = id, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct)
            .OkAsync(ct);
        foreach (var (worker, matter, minutes, activity, day) in new[]
        {
            (s.Ana, s.M3, 120, s.Research, "2026-10-05"), (s.Bruno, s.M3, 90, s.Research, "2026-10-06"), (s.Bruno, s.M3, 60, s.Meeting, "2026-10-07"),
            (s.Bruno, s.M2, 60, s.Meeting, "2026-10-07"),
        })
        {
            await s.Admin.PostAsJsonAsync("/api/time-entries",
                new { professionalId = worker, matterId = matter, activityTypeId = activity, workedOn = day, minutes, narrative = "Trabalho fictício", billable = true }, ct)
                .OkAsync(ct, HttpStatusCode.Created);
        }

        var batch = (string)(await s.Admin.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { id }, feesTo = "2026-10-31" }, ct).OkAsync(ct, HttpStatusCode.Accepted))["id"]!;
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

    private async Task<Setup> SetupAsync(string tenant)
    {
        var ct = TestContext.Current.CancellationToken;
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton(TestJob.Options)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        await PrebillDefaultReviewer.SetAsync(api, ct); // required before a Pre-bill Batch (ADR-0060 §3)
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
        var settings = (await api.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        await api.PutAsJsonAsync("/api/configuration/settings",
            new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object?> { ["timeExpense.billingIncrementMinutes"] = 6 } }, ct).OkAsync(ct);
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct), ct);
        var assoc = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "AS", name = "Associado" }, ct), ct);
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct), ct);
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01",
            new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate = 600m }, new { categoryId = assoc, rate = 400m } } }, ct).OkAsync(ct);
        var office = await StaffReferences.OfficeAsync(api);
        var group = await StaffReferences.PracticeGroupAsync(api);
        var n = 0;
        async Task<string> ProfessionalAsync(string name, string initials, string? login, string category)
        {
            n++;
            var person = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = Cpf(n) }, ct), ct);
            return await Id(api.PostAsJsonAsync("/api/professionals", new
            {
                personId = person,
                initials,
                startedOn = "2024-01-02",
                login,
                period = new { officeId = office, practiceGroupId = group, categoryId = category, partner = category == sr, dailyHours = 8m },
            }, ct), ct);
        }

        var ana = await ProfessionalAsync("Ana Fictícia", "AF", null, sr);
        var bruno = await ProfessionalAsync("Bruno Fictício", "BF", null, assoc);
        var carla = await ProfessionalAsync("Carla Fictícia", "CA", "carla.partner", sr);
        await ProfessionalAsync("Bruno Advogado", "BA", "bruno.lawyer", assoc);
        await ProfessionalAsync("Diego Fictício", "DG", "diego.billing", assoc);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Partner, ["carla.partner"], ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Lawyer, ["bruno.lawyer"], ct);
        await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.BillingClerk, ["diego.billing"], ct);
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct);
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        var m2 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = office, clientId = client, title = "Contencioso Fictício", openedOn = "2026-01-05", responsiblePartnerId = carla }, ct), ct);
        var m3 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = office, clientId = client, title = "Consultoria Fictícia", openedOn = "2026-01-05", responsiblePartnerId = carla }, ct), ct);
        var research = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct);
        var meeting = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Reunião com o cliente", protectedFromTotalEdit = true }, ct), ct);
        Assert.True((bool)(await api.GetFromJsonAsync<JsonObject>($"/api/activity-types/{meeting}", ct))!["protectedFromTotalEdit"]!);
        return new Setup(baseFactory, factory, api, ct, tenant, m2, m3, ana, bruno, research, meeting);
    }

    private static string Cpf(int n)
    {
        var digits = $"{n + 330:D3}{n + 440:D3}{n + 550:D3}".Select(c => c - '0').ToList();
        for (var round = 0; round < 2; round++)
        {
            var sum = digits.Select((d, i) => d * (digits.Count + 1 - i)).Sum();
            var check = sum * 10 % 11;
            digits.Add(check == 10 ? 0 : check);
        }

        return string.Concat(digits);
    }

    private sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Admin, CancellationToken Ct, string Tenant, string M2, string M3, string Ana, string Bruno,
        string Research, string Meeting) : IAsyncDisposable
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
