using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Pre-bill read side at scale (docs/specs/prebill-review.md §3.14, §4; plan step 3): one synthetic Pre-bill of 300 sections,
/// 300 Payors (each with two Invoice Contacts in the snapshot, every tenth with its own discount), 6,000 lines and 120 events,
/// written straight to the tables. Every read endpoint runs within its query budget and answers within its size budget
/// (uncompressed), so their cost is bounded by the page, not by the Pre-bill; asked with <c>Accept-Encoding: br</c> the JSON comes
/// compressed. Synthetic data only.
/// </summary>
public sealed class PrebillReadScaleTests(DatabaseFixture database)
{
    private const int Sections = 300;
    private const int Payors = 300;
    private const int LinesPerSection = 20;
    private const int Events = 120;

    /// <summary>Response size budgets in bytes, uncompressed (spec §4 "Responses"; the section and Professionals pages are ours).</summary>
    private static readonly Dictionary<string, int> Bytes = new(StringComparer.Ordinal)
    {
        ["summary"] = 50_000,
        ["matters"] = 45_000, // 100 rows with their review (state, reviewer, flow position): prebill-review §8 step 7
        ["section"] = 30_000,
        ["section-payors"] = 30_000,
        ["lines"] = 80_000,
        ["payors"] = 15_000,
        ["payor-matters"] = 15_000,
        ["professionals"] = 25_000, // 50 rows with Category, Worked Time, both values and share, and the totals (prebill-review-ux-v2 §11)
        ["history"] = 30_000,
        ["lines-summary"] = 20_000, // a row count per section (≈ 30 B each, ≤ 500 sections)
        ["edit-choices"] = 150_000, // ≤ 200 Activity Types and ≤ 2,000 Professionals (prebill-review-ux-v2 §11 "Browser memory")
        ["nav"] = 100_000, // one page of ≤ 400 sections (prebill-review-ux-v2 §11: ≈ 190 B a section before the names, ≤ 100 KB)
    };

    [Fact(Timeout = 300_000)]
    [QueryBudget("GET /api/prebills/{id}")]
    [QueryBudget("GET /api/prebills/{id}/matters")]
    [QueryBudget("GET /api/prebills/{id}/matters/{matterId}")]
    [QueryBudget("GET /api/prebills/{id}/matters/{matterId}/payors")]
    [QueryBudget("GET /api/prebills/{id}/lines")]
    [QueryBudget("GET /api/prebills/{id}/payors")]
    [QueryBudget("GET /api/prebills/{id}/payors/{position}/matters")]
    [QueryBudget("GET /api/prebills/{id}/professionals")]
    [QueryBudget("GET /api/prebills/{id}/history")]
    [QueryBudget("GET /api/prebills/{id}/sections/nav")]
    [QueryBudget("GET /api/prebills/{id}/lines/summary")]
    [QueryBudget("GET /api/prebills/{id}/edit-choices")]
    [QueryBudget("GET /api/prebills/{id}/edit-choices (cached)")]
    public async Task Every_read_of_a_large_Pre_bill_is_one_bounded_page()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pb_scale";
        await using var api = new ApiFactory(database);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia em Escala", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await admin.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(admin), clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2026-01-05" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await admin.OwnArrangementAsync((string)matter["id"]!, ct);
        var id = await SeedAsync(api, tenant, Guid.Parse((string)client["id"]!), Guid.Parse((string)arrangement["id"]!), ct);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/me/access", ct)).StatusCode); // the access snapshot is cached before measuring

        var summary = await MeasureAsync(admin, "GET /api/prebills/{id}", "summary", $"/api/prebills/{id}", ct);
        Assert.Equal((Sections, Payors, 10), ((int)summary["matters"]!, (int)summary["payors"]!, summary["topPayors"]!.AsArray().Count));
        Assert.Null(summary["snapshot"]!["coverage"]);
        Assert.True((decimal)summary["topPayors"]![0]!["net"]! >= (decimal)summary["topPayors"]![9]!["net"]!);

        // Sections: a page of 50 by position, then by net descending through two pages.
        var sections = await MeasureAsync(admin, "GET /api/prebills/{id}/matters", "matters", $"/api/prebills/{id}/matters", ct);
        Assert.Equal(50, sections["items"]!.AsArray().Count);
        var byNet = await MeasureAsync(admin, "GET /api/prebills/{id}/matters", "matters", $"/api/prebills/{id}/matters?sort=net&dir=desc&pageSize=100", ct);
        var nextByNet = await MeasureAsync(admin, "GET /api/prebills/{id}/matters", "matters", $"/api/prebills/{id}/matters?sort=net&dir=desc&pageSize=100&after={byNet["next"]}", ct);
        var nets = byNet["items"]!.AsArray().Concat(nextByNet["items"]!.AsArray()).Select(s => (decimal)s!["feesNet"]!).ToList();
        Assert.Equal(200, nets.Count);
        Assert.Equal(nets.OrderDescending(), nets);
        var last = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/matters?dir=desc&pageSize=25", ct))!["items"]![0]!;
        Assert.Equal(Sections, (int)last["position"]!);

        // The navigator: all 300 sections in one answer (one page: no next), in position order, with the counts, a fixed number of queries.
        var nav = await MeasureAsync(admin, "GET /api/prebills/{id}/sections/nav", "nav", $"/api/prebills/{id}/sections/nav", ct);
        Assert.Equal(Enumerable.Range(1, Sections), nav["items"]!.AsArray().Select(s => (int)s!["position"]!));
        Assert.NotNull(nav["items"]![0]!["net"]);
        Assert.Null((int?)nav["next"]);
        Assert.Equal((Sections, Sections, 0), ((int)nav["counts"]!["all"]!, (int)nav["counts"]!["open"]!, (int)nav["counts"]!["done"]!));

        // The lines grid's totals row with no filter: the stored totals and each section's rows, two queries for 300 sections or a few.
        var all = await MeasureAsync(admin, "GET /api/prebills/{id}/lines/summary", "lines-summary", $"/api/prebills/{id}/lines/summary", ct);
        Assert.Equal((Sections * LinesPerSection, Sections * LinesPerSection, Sections * LinesPerSection * 60), ((int)all["rows"]!, (int)all["lines"]!, (int)all["minutes"]!));
        Assert.Equal(Enumerable.Range(1, Sections), all["sections"]!.AsArray().Select(s => (int)s!["position"]!));
        Assert.All(all["sections"]!.AsArray(), s => Assert.Equal(LinesPerSection, (int)s!["rows"]!));
        Assert.NotNull(all["value"]);
        var some = await MeasureAsync(admin, "GET /api/prebills/{id}/lines/summary", "lines-summary", $"/api/prebills/{id}/lines/summary?positions=3,1,{Sections}", ct);
        Assert.Equal(new[] { 1, 3, Sections }, some["sections"]!.AsArray().Select(s => (int)s!["position"]!));
        Assert.Equal(3 * LinesPerSection, (int)some["rows"]!);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/prebills/{id}/lines/summary?positions=1,x", ct)).StatusCode);

        // The grid's combobox choices: read once, then from the cache per Pre-bill (only the visibility check and the Pre-bill's month).
        var choices = await MeasureAsync(admin, "GET /api/prebills/{id}/edit-choices", "edit-choices", $"/api/prebills/{id}/edit-choices", ct);
        Assert.NotNull(choices["activityTypes"]);
        Assert.NotNull(choices["professionals"]);
        await MeasureAsync(admin, "GET /api/prebills/{id}/edit-choices (cached)", "edit-choices", $"/api/prebills/{id}/edit-choices", ct);

        // The last section, its Payors split on read, page by page.
        var matterId = (string)last["matterId"]!;
        var section = await MeasureAsync(admin, "GET /api/prebills/{id}/matters/{matterId}", "section", $"/api/prebills/{id}/matters/{matterId}", ct);
        Assert.Equal(50, section["payors"]!["items"]!.AsArray().Count);
        var more = await MeasureAsync(admin, "GET /api/prebills/{id}/matters/{matterId}/payors", "section-payors", $"/api/prebills/{id}/matters/{matterId}/payors?after={section["payors"]!["next"]}", ct);
        Assert.Equal(51, (int)more["items"]![0]!["position"]!);
        // The Caso tab's Payors sorted (ux-v2 §6 "Other grids"): every Payor in memory, the same budget; the cursor goes on in that order.
        var byShare = await MeasureAsync(admin, "GET /api/prebills/{id}/matters/{matterId}/payors", "section-payors", $"/api/prebills/{id}/matters/{matterId}/payors?sort=-net,payor", ct);
        var byShareRest = await MeasureAsync(admin, "GET /api/prebills/{id}/matters/{matterId}/payors", "section-payors", $"/api/prebills/{id}/matters/{matterId}/payors?sort=-net,payor&after={byShare["next"]}", ct);
        var payorNets = byShare["items"]!.AsArray().Concat(byShareRest["items"]!.AsArray()).Select(p => (decimal)p!["net"]!).ToList();
        Assert.Equal(100, payorNets.Count);
        Assert.Equal(payorNets.OrderDescending(), payorNets);
        var shareFrom = (decimal)byShare["items"]![0]!["share"]!;
        var sharing = await MeasureAsync(admin, "GET /api/prebills/{id}/matters/{matterId}/payors", "section-payors", $"/api/prebills/{id}/matters/{matterId}/payors?f=share:gte:{shareFrom.ToString(System.Globalization.CultureInfo.InvariantCulture)}", ct);
        Assert.All(sharing["items"]!.AsArray(), p => Assert.True((decimal)p!["share"]! >= shareFrom));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/matters/{matterId}/payors?f=position:eq:1", ct)).StatusCode); // not a Payor field
        var own = section["payors"]!["items"]!.AsArray().Single(p => (int)p!["position"]! == 10)!;
        Assert.Equal(20m, (decimal)own["ownDiscountPercent"]!);
        Assert.Single(own["discountLines"]!.AsArray());

        // Its lines: one range of the index, 100 a page.
        var lines = await MeasureAsync(admin, "GET /api/prebills/{id}/lines", "lines", $"/api/prebills/{id}/lines?matterPosition={Sections}&pageSize=100", ct);
        // A scrollbar jump lands where the keyset walk does.
        var walked = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterPosition={Sections}&pageSize=5", ct))!;
        walked = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterPosition={Sections}&pageSize=5&after={walked["next"]}", ct))!;
        var jumped = await MeasureAsync(admin, "GET /api/prebills/{id}/lines", "lines", $"/api/prebills/{id}/lines?matterPosition={Sections}&pageSize=5&at=5", ct);
        Assert.Equal(walked["items"]!.AsArray().Select(l => (string)l!["id"]!), jumped["items"]!.AsArray().Select(l => (string)l!["id"]!));
        Assert.Equal(LinesPerSection, lines["items"]!.AsArray().Count);
        Assert.All(lines["items"]!.AsArray(), l => Assert.Equal(Sections, (int)l!["matterPosition"]!));
        // By Matter id (the position looked up first: one query more, outside the budget the page uses).
        Assert.Equal(LinesPerSection, (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterId={matterId}&pageSize=100", ct))!["items"]!.AsArray().Count);
        var everything = await MeasureAsync(admin, "GET /api/prebills/{id}/lines", "lines", $"/api/prebills/{id}/lines?pageSize=100", ct);
        Assert.NotNull(everything["next"]);

        // Payors: totals by net, and one Payor's part of each Matter, computed on read.
        var payors = await MeasureAsync(admin, "GET /api/prebills/{id}/payors", "payors", $"/api/prebills/{id}/payors?sort=net&dir=desc", ct);
        Assert.Equal(50, payors["items"]!.AsArray().Count);
        await MeasureAsync(admin, "GET /api/prebills/{id}/payors", "payors", $"/api/prebills/{id}/payors?sort=net&dir=desc&after={payors["next"]}", ct);
        var payorMatters = await MeasureAsync(admin, "GET /api/prebills/{id}/payors/{position}/matters", "payor-matters", $"/api/prebills/{id}/payors/10/matters", ct);
        Assert.Equal(50, payorMatters["items"]!.AsArray().Count);
        await MeasureAsync(admin, "GET /api/prebills/{id}/payors/{position}/matters", "payor-matters", $"/api/prebills/{id}/payors/10/matters?after={payorMatters["next"]}", ct);
        // The Pagadores tab's sort and filter (ux-v2 §6, step 8c): every Payor in memory, within the same budget; the next page goes on
        // in that order, with no Payor twice.
        var tabShare = await MeasureAsync(admin, "GET /api/prebills/{id}/payors", "payors", $"/api/prebills/{id}/payors?sort=-share,payor", ct);
        var tabShareRest = await MeasureAsync(admin, "GET /api/prebills/{id}/payors", "payors", $"/api/prebills/{id}/payors?sort=-share,payor&after={tabShare["next"]}", ct);
        var shares = tabShare["items"]!.AsArray().Concat(tabShareRest["items"]!.AsArray()).Select(p => (decimal?)p!["share"] ?? 0m).ToList();
        Assert.Equal(100, shares.Count);
        Assert.Equal(shares.OrderByDescending(x => x), shares);
        Assert.Equal(100, tabShare["items"]!.AsArray().Concat(tabShareRest["items"]!.AsArray()).Select(p => (int)p!["position"]!).Distinct().Count());
        var bigShare = shares[10];
        var big = await MeasureAsync(admin, "GET /api/prebills/{id}/payors", "payors",
            $"/api/prebills/{id}/payors?f=share:gte:{bigShare.ToString(System.Globalization.CultureInfo.InvariantCulture)}", ct);
        Assert.All(big["items"]!.AsArray(), p => Assert.True((decimal)p!["share"]! >= bigShare));
        Assert.True((int)big["rows"]! >= 11);
        Assert.Equal(Payors, (int)(await MeasureAsync(admin, "GET /api/prebills/{id}/payors", "payors", $"/api/prebills/{id}/payors?sort=-net", ct))["rows"]!);
        // The cursor keeps its sort: one written for another sort is refused (400). When its Payor no longer meets the filter (a
        // review edit changed its net), the page goes on with the next Payor in that order that does, never ends early.
        var ten = await MeasureAsync(admin, "GET /api/prebills/{id}/payors", "payors", $"/api/prebills/{id}/payors?sort=-net&pageSize=10", ct);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/payors?sort=-share,payor&after={ten["next"]}", ct)).StatusCode);
        var tenthNet = ((decimal)ten["items"]![9]!["net"]!).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var goesOn = await MeasureAsync(admin, "GET /api/prebills/{id}/payors", "payors", $"/api/prebills/{id}/payors?sort=-net&pageSize=10&f=net:lt:{tenthNet}&after={ten["next"]}", ct);
        var twenty = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/payors?sort=-net&pageSize=20", ct))!;
        Assert.Equal(twenty["items"]!.AsArray().Skip(10).Select(p => (int)p!["position"]!), goesOn["items"]!.AsArray().Select(p => (int)p!["position"]!));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/payors?f=position:eq:1", ct)).StatusCode);
        var detail = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/payors/10", ct))!;
        Assert.Equal(2, detail["contacts"]!.AsArray().Count);

        // Professionals: with amounts one row per Professional and rate (80), 50 a page; the cursor is opaque and carries no rate.
        var professionals = await MeasureAsync(admin, "GET /api/prebills/{id}/professionals", "professionals", $"/api/prebills/{id}/professionals", ct);
        var rest = await MeasureAsync(admin, "GET /api/prebills/{id}/professionals", "professionals", $"/api/prebills/{id}/professionals?after={professionals["next"]}", ct);
        Assert.Equal((50, 30), (professionals["items"]!.AsArray().Count, rest["items"]!.AsArray().Count));
        Assert.Equal(Sections * LinesPerSection, professionals["items"]!.AsArray().Concat(rest["items"]!.AsArray()).Sum(p => (int)p!["lines"]!));
        AssertNoAmount((string)professionals["next"]!);
        // The totals of every row on each page: Billable and Worked Time, billed value (400 and 350 alternate) and the worked value at the
        // same rates; the shares add up to about 100.
        var totals = professionals["totals"]!;
        var billed = Sections * (LinesPerSection / 2 * 400m + (LinesPerSection - (LinesPerSection / 2)) * 350m);
        Assert.Equal((Sections * LinesPerSection * 60, Sections * LinesPerSection * 75, billed, billed * 75 / 60),
            ((int)totals["minutes"]!, (int)totals["workedMinutes"]!, (decimal)totals["value"]!, (decimal)totals["workedValue"]!));
        Assert.Equal(JsonSerializer.Serialize(totals), JsonSerializer.Serialize(rest["totals"]));
        Assert.InRange(professionals["items"]!.AsArray().Concat(rest["items"]!.AsArray()).Sum(p => (decimal)p!["share"]!), 99.5m, 100.5m);

        // Sorted and filtered (ux-v2 §6 "Other grids"): in memory over the same rows, no query more; the cursor walks the sorted rows,
        // and a filter's totals are the kept rows' (their shares summed).
        var byValue = await MeasureAsync(admin, "GET /api/prebills/{id}/professionals", "professionals", $"/api/prebills/{id}/professionals?sort=-value,professional", ct);
        var byValueRest = await MeasureAsync(admin, "GET /api/prebills/{id}/professionals", "professionals", $"/api/prebills/{id}/professionals?sort=-value,professional&after={byValue["next"]}", ct);
        var values = byValue["items"]!.AsArray().Concat(byValueRest["items"]!.AsArray()).Select(p => (decimal)p!["value"]!).ToList();
        Assert.Equal(80, values.Count);
        Assert.Equal(values.OrderDescending(), values);
        var dear = await MeasureAsync(admin, "GET /api/prebills/{id}/professionals", "professionals", $"/api/prebills/{id}/professionals?f=rate:gt:375", ct);
        Assert.All(dear["items"]!.AsArray(), p => Assert.Equal(400m, (decimal)p!["rate"]!));
        Assert.Equal((40, dear["items"]!.AsArray().Sum(p => (int)p!["minutes"]!)), ((int)dear["totals"]!["rows"]!, (int)dear["totals"]!["minutes"]!));
        Assert.Equal(dear["items"]!.AsArray().Sum(p => (decimal)p!["share"]!), (decimal)dear["totals"]!["share"]!);
        Assert.Null(dear["next"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/professionals?sort=nonsense", ct)).StatusCode);
        // A cursor written for another sort names a place in another order: refused, never read as a place in this one.
        var otherSort = await admin.GetAsync($"/api/prebills/{id}/professionals?sort=professional&after={byValue["next"]}", ct);
        Assert.Equal(HttpStatusCode.BadRequest, otherSort.StatusCode);
        Assert.Contains("invalid-cursor", await otherSort.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // The totals row's summary: a User who may not see the Pre-bill gets 403 (no count gives it away)...
        var stranger = api.CreateClient().As("bruno.lawyer", tenant, "user");
        var refusedSummary = await stranger.GetAsync($"/api/prebills/{id}/lines/summary", ct);
        Assert.Equal(HttpStatusCode.Forbidden, refusedSummary.StatusCode);
        Assert.Contains("prebill-not-visible", await refusedSummary.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        // ...nor through an Export: the Pre-bill's lines, its per-Professional summary, or a batch's lines (exports follow the screens).
        foreach (var (list, query) in new[] { ("prebill-lines", $"prebillId={id}"), ("prebill-professionals", $"prebillId={id}"), ("prebill-lines", $"batchId={Guid.NewGuid()}") })
        {
            var refusedExport = await stranger.PostAsJsonAsync("/api/exports", new { list, query }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, refusedExport.StatusCode);
            Assert.Contains("prebill-not-visible", await refusedExport.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        // Without billing.view-amounts: one row per Professional (40), no rate anywhere, the cursor neither.
        var lawyer = await WithoutAmountsAsync(api, tenant, ct);

        // ...and one who sees it without billing.view-amounts gets the counts and the time, never the value.
        var noValue = (await lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines/summary", ct))!;
        Assert.Null((decimal?)noValue["value"]);
        Assert.Equal((Sections * LinesPerSection, Sections * LinesPerSection * 60, Sections), ((int)noValue["rows"]!, (int)noValue["minutes"]!, noValue["sections"]!.AsArray().Count));
        var hidden = (await lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/professionals?pageSize=25", ct))!;
        Assert.Equal(25, hidden["items"]!.AsArray().Count);
        Assert.All(hidden["items"]!.AsArray(), p => Assert.Equal((null, null, null), ((decimal?)p!["rate"], (decimal?)p["value"], (decimal?)p["workedValue"])));
        Assert.Equal((null, null), ((decimal?)hidden["totals"]!["value"], (decimal?)hidden["totals"]!["workedValue"]));
        Assert.All(hidden["items"]!.AsArray(), p => Assert.NotNull((decimal?)p!["share"])); // of the hours: tells no amount
        AssertNoAmount((string)hidden["next"]!);
        // Nor may they sort or filter by an amount: the fields aren't theirs (a 400, not an order that would tell the amounts).
        foreach (var path in new[] { "professionals?sort=-value", "professionals?f=rate:gt:375", "sections/nav?sort=net", $"matters/{matterId}/payors?sort=net", "payors?sort=-net", "payors?f=gross:gt:0" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await lawyer.GetAsync($"/api/prebills/{id}/{path}", ct)).StatusCode);
        }

        var hiddenRest = (await lawyer.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/professionals?pageSize=25&after={hidden["next"]}", ct))!;
        Assert.Equal((15, (string?)null), (hiddenRest["items"]!.AsArray().Count, (string?)hiddenRest["next"]));
        Assert.Equal(40, hidden["items"]!.AsArray().Concat(hiddenRest["items"]!.AsArray()).Select(p => (string)p!["professionalId"]!).Distinct().Count());

        // A page link the server didn't write, or that names no row: 400 invalid-cursor, never a silent restart.
        foreach (var path in new[] { "professionals", "matters", "payors", "history", "lines", "payors/10/matters", $"matters/{matterId}/payors" })
        {
            var refused = await admin.GetAsync($"/api/prebills/{id}/{path}?after=not-a-cursor", ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("invalid-cursor", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }

        var unknown = Microsoft.AspNetCore.WebUtilities.Base64UrlTextEncoder.Encode(System.Text.Encoding.UTF8.GetBytes($"{Guid.NewGuid():N}.0"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/professionals?after={unknown}", ct)).StatusCode);

        var history = await MeasureAsync(admin, "GET /api/prebills/{id}/history", "history", $"/api/prebills/{id}/history", ct);
        Assert.Equal(50, history["items"]!.AsArray().Count);
        await MeasureAsync(admin, "GET /api/prebills/{id}/history", "history", $"/api/prebills/{id}/history?after={history["next"]}", ct);
        // The Histórico tab's sort and filter (step 8c): oldest first by keyset, and by kind, in the same budget.
        var oldest = await MeasureAsync(admin, "GET /api/prebills/{id}/history", "history", $"/api/prebills/{id}/history?sort=at", ct);
        var older = await MeasureAsync(admin, "GET /api/prebills/{id}/history", "history", $"/api/prebills/{id}/history?sort=at&after={oldest["next"]}", ct);
        var times = oldest["items"]!.AsArray().Concat(older["items"]!.AsArray()).Select(e => (DateTimeOffset)e!["at"]!).ToList();
        Assert.Equal(times.Order(), times);
        // Every event once, ties included (three events share each second): the oldest-first walk is the newest-first walk reversed,
        // compared by event id.
        async Task<List<(string Id, DateTimeOffset At)>> WalkAsync(string query)
        {
            var seen = new List<(string, DateTimeOffset)>();
            string? next = null;
            do
            {
                var page = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/history?{query}{(next is null ? "" : $"&after={Uri.EscapeDataString(next)}")}", ct))!;
                seen.AddRange(page["items"]!.AsArray().Select(e => ((string)e!["id"]!, (DateTimeOffset)e["at"]!)));
                next = (string?)page["next"];
            }
            while (next is not null);
            return seen;
        }

        var ascending = await WalkAsync("sort=at&pageSize=7");
        var descending = await WalkAsync("pageSize=7");
        Assert.Equal(ascending.Count, ascending.Select(e => e.Id).Distinct().Count());
        Assert.True(ascending.Count >= Events, $"{ascending.Count} events");
        Assert.Equal(descending.Select(e => e.Id).OrderBy(x => x, StringComparer.Ordinal), ascending.Select(e => e.Id).OrderBy(x => x, StringComparer.Ordinal));
        Assert.Equal(ascending.Select(e => e.At).Order(), ascending.Select(e => e.At));
        var kind = (string)oldest["items"]![0]!["kind"]!;
        var ofKind = await MeasureAsync(admin, "GET /api/prebills/{id}/history", "history", $"/api/prebills/{id}/history?f=kind:in:{kind}", ct);
        Assert.Equal([kind], ofKind["items"]!.AsArray().Select(e => (string)e!["kind"]!).Distinct());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/history?f=reason:eq:x", ct)).StatusCode);

        // Response compression: Brotli when asked, several times smaller.
        using var compressed = new HttpRequestMessage(HttpMethod.Get, $"/api/prebills/{id}/matters?pageSize=100");
        compressed.Headers.AcceptEncoding.ParseAdd("br");
        using var response = await admin.SendAsync(compressed, ct);
        Assert.Equal(["br"], response.Content.Headers.ContentEncoding);
        var brotli = (await response.Content.ReadAsByteArrayAsync(ct)).Length;
        var plain = (await admin.GetByteArrayAsync($"/api/prebills/{id}/matters?pageSize=100", ct)).Length;
        TestContext.Current.TestOutputHelper?.WriteLine($"sections page of 100: {plain:N0} B, {brotli:N0} B with Brotli");
        Assert.True(brotli * 2 < plain, $"{brotli} B compressed vs {plain} B");
    }

    /// <summary>
    /// The navigator of a Pre-bill larger than one page (prebill-review-ux-v2 §11; an arrangement over thousands of Matters):
    /// 1,200 sections come in keyset pages of 400 by position, each within the same query budget and size budget as a small
    /// Pre-bill; the first page counts the whole Pre-bill; a segment and a search are answered by the server, page by page.
    /// </summary>
    [Fact(Timeout = 300_000)]
    [QueryBudget("GET /api/prebills/{id}/sections/nav")]
    public async Task The_navigator_of_a_Pre_bill_over_400_sections_comes_in_keyset_pages()
    {
        const int Many = 1_200;
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pb_scale_nav";
        await using var api = new ApiFactory(database);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia de Massa", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await admin.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(admin), clientId = (string)client["id"]!, title = "Contencioso de Massa Fictício", openedOn = "2026-01-05" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await admin.OwnArrangementAsync((string)matter["id"]!, ct);
        var now = DateTimeOffset.UtcNow;
        Guid id;
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var prebill = Prebill.Generate(990003, Guid.Parse((string)arrangement["id"]!), Guid.Parse((string)client["id"]!), null, new DateOnly(2026, 10, 31), "Fees", "BRL",
                null, null, "{}", "prebill-math/2", null, null, "ana.admin", now);
            // Section 700 is a real Matter, so the Client filter (through the Matter directory) has one to find.
            var real = Guid.Parse((string)matter["id"]!);
            var sections = Enumerable.Range(1, Many).Select(n => PrebillMatter.Create(prebill.Id, n == 700 ? real : Guid.NewGuid(), n, 1000m + n, 0m, 0m, 1, 60, now)).ToList();
            prebill.Totals(sections, Many, Many * 60);
            db.Prebills.Add(prebill);
            db.PrebillMatters.AddRange(sections);
            await db.SaveChangesAsync(ct);
            id = prebill.Id;
            // First as a Pre-bill generated before the sections carried names (step 8b2c): the directory scan below.
            await db.Prebills.Where(p => p.Id == id).ExecuteUpdateAsync(u => u.SetProperty(p => p.SectionNames, false), ct);
        }

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/me/access", ct)).StatusCode);
        const string key = "GET /api/prebills/{id}/sections/nav";
        var positions = new List<int>();
        var first = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav", ct);
        Assert.Equal((Many, Many, 0, 0), ((int)first["counts"]!["all"]!, (int)first["counts"]!["open"]!, (int)first["counts"]!["done"]!, (int)first["counts"]!["mine"]!));
        var page = first;
        while (true)
        {
            var items = page["items"]!.AsArray();
            Assert.InRange(items.Count, 1, PrebillNavPage);
            positions.AddRange(items.Select(s => (int)s!["position"]!));
            if ((int?)page["next"] is not { } next)
            {
                break;
            }

            Assert.Equal(positions[^1], next);
            page = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?after={next}", ct);
            Assert.Null(page["counts"]); // only the first page counts
        }

        Assert.Equal(Enumerable.Range(1, Many), positions);
        Assert.Equal(PrebillNavPage, first["items"]!.AsArray().Count);

        // A segment the server filters: nothing concluded yet; the open ones page the same way.
        var done = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?segment=done", ct);
        Assert.Empty(done["items"]!.AsArray());
        Assert.Null((int?)done["next"]);
        var open = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?segment=open&after=1000", ct);
        Assert.Equal(Enumerable.Range(1001, 200), open["items"]!.AsArray().Select(s => (int)s!["position"]!));

        // A search reads the Matters' names 400 sections at a time and answers with one page at most (no Matter here matches).
        var searched = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/sections/nav?q=inexistente", ct))!;
        Assert.Empty(searched["items"]!.AsArray());
        Assert.Null((int?)searched["next"]);

        // Sorted by the server (ux-v2 §6 "Other grids", §11): keyset pages in the requested order through the cursor, each in the budget.
        var sorted = new List<int>();
        var byNet = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?sort=-net", ct);
        var ofNet = (string?)byNet["cursor"];
        while (true)
        {
            sorted.AddRange(byNet["items"]!.AsArray().Select(s => (int)s!["position"]!));
            Assert.Null((int?)byNet["next"]);
            if ((string?)byNet["cursor"] is not { } cursor)
            {
                break;
            }

            byNet = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?sort=-net&cursor={cursor}", ct);
        }

        Assert.Equal(Enumerable.Range(1, Many).Reverse(), sorted);
        // Tied values (every section has one line and is Pending): the keyset goes on by position inside the tie, never repeating or
        // skipping a section across pages.
        foreach (var tied in new[] { "lines", "-state" })
        {
            var walk = new List<int>();
            var tiedPage = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?sort={tied}", ct);
            while (true)
            {
                walk.AddRange(tiedPage["items"]!.AsArray().Select(s => (int)s!["position"]!));
                if ((string?)tiedPage["cursor"] is not { } cursor)
                {
                    break;
                }

                tiedPage = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?sort={tied}&cursor={cursor}", ct);
            }

            Assert.Equal(Enumerable.Range(1, Many), walk);
        }

        // Filtered on its columns: one page, in the order asked.
        var dear = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?f=net:gt:2000&f=state:in:Pending&sort=-lines,position", ct);
        Assert.Equal(Enumerable.Range(1001, 200), dear["items"]!.AsArray().Select(s => (int)s!["position"]!));
        Assert.Null((string?)dear["cursor"]);
        // The Client through the Matter directory: the sections are read 400 at a time until the page is full or the scan cap.
        var clientId = (string)client["id"]!;
        var ofClient = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/sections/nav?f=client:in:{clientId}", ct))!;
        var found = Assert.Single(ofClient["items"]!.AsArray())!;
        Assert.Equal((700, clientId), ((int)found["position"]!, (string)found["clientId"]!));
        Assert.Equal("Empresa Fictícia de Massa", (string)Assert.Single(ofClient["clients"]!.AsArray())!["name"]!);
        Assert.Null((string?)ofClient["cursor"]);
        // The other sections name no Matter here (synthetic ids), so nothing else matches: the scan reads all 1,200 and ends.
        var others = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/sections/nav?f=client:notIn:{clientId}&sort=-net", ct))!;
        Assert.Empty(others["items"]!.AsArray());
        Assert.Null((string?)others["cursor"]);
        // The Client and partner scan's cost on a Pre-bill without names, outside the page budget but bounded: one chunk (sections 1,001–1,200) against three (all
        // 1,200) gives the commands per 400 sections read; at the scan cap (5,000 sections, 13 chunks) it stays within 8 + 2 per chunk.
        var (oneChunk, ofOne) = await admin.CountedGetAsync($"/api/prebills/{id}/sections/nav?f=client:notIn:{clientId}&f=net:gt:2000", ct);
        var (threeChunks, ofThree) = await admin.CountedGetAsync($"/api/prebills/{id}/sections/nav?f=client:notIn:{clientId}", ct);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (oneChunk.StatusCode, threeChunks.StatusCode));
        oneChunk.Dispose();
        threeChunks.Dispose();
        var perChunk = (ofThree - ofOne) / 2;
        var chunksAtCap = (PrebillService.NavSearchScan + PrebillNavPage - 1) / PrebillNavPage;
        var atCap = ofOne + (chunksAtCap - 1) * perChunk;
        TestContext.Current.TestOutputHelper?.WriteLine($"Client scan: {ofOne} commands for 1 chunk, {ofThree} for 3, {perChunk} per chunk, {atCap} at the cap");
        Assert.Equal(ofThree - ofOne, 2 * perChunk); // linear in the sections read: nothing per row
        Assert.InRange(perChunk, 1, 2);
        // + 2: on a Pre-bill without names, the column query and the flag read that find none come first (step 8b2c).
        Assert.True(atCap <= QueryBudgets.Of(key) + 2 + 2 * chunksAtCap, $"The Client scan at its cap would run {atCap} commands.");
        // Refused: a sort by name on a Pre-bill without the names (422 section-names-missing), a cursor of another order, an unknown field.
        using (var byName = await admin.GetAsync($"/api/prebills/{id}/sections/nav?sort=reviewer", ct))
        {
            Assert.Equal((HttpStatusCode)422, byName.StatusCode);
            Assert.Contains(PrebillService.SectionNamesMissing, await byName.Content.ReadAsStringAsync(ct));
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/sections/nav?sort=lines&cursor={(string)ofNet!}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/sections/nav?f=client:in:x", ct)).StatusCode);

        // The same Pre-bill with the names on its sections (step 8b2c): six reviewers' names in turn, section 700 naming the real Matter
        // and Client. The name sort walks every section by keyset, and the Client filter and the search are one page query each.
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.Prebills.Where(p => p.Id == id).ExecuteUpdateAsync(u => u.SetProperty(p => p.SectionNames, true), ct);
            for (var k = 0; k < 6; k++)
            {
                var name = $"REVISOR {k}";
                await db.PrebillMatters.Where(x => x.PrebillId == id && x.Position % 6 == k).ExecuteUpdateAsync(u => u.SetProperty(x => x.ReviewerName, name), ct);
            }

            var real = Guid.Parse((string)matter["id"]!);
            Guid? clientGuid = Guid.Parse(clientId);
            await db.PrebillMatters.Where(x => x.PrebillId == id && x.MatterId == real).ExecuteUpdateAsync(u => u
                .SetProperty(x => x.ClientId, clientGuid).SetProperty(x => x.ClientName, "EMPRESA FICTICIA DE MASSA").SetProperty(x => x.MatterTitle, "CONTENCIOSO DE MASSA FICTICIO"), ct);
        }

        var byReviewer = new List<int>();
        var reviewerPage = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?sort=reviewer", ct);
        while (true)
        {
            byReviewer.AddRange(reviewerPage["items"]!.AsArray().Select(x => (int)x!["position"]!));
            if ((string?)reviewerPage["cursor"] is not { } cursor)
            {
                break;
            }

            reviewerPage = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?sort=reviewer&cursor={cursor}", ct);
        }

        Assert.Equal(Enumerable.Range(0, 6).SelectMany(k => Enumerable.Range(1, Many).Where(n => n % 6 == k)), byReviewer);
        var named = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?f=client:in:{clientId}&sort=-net", ct);
        Assert.Equal(700, (int)Assert.Single(named["items"]!.AsArray())!["position"]!);
        Assert.Null((string?)named["cursor"]);
        var massa = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?q=massa", ct);
        Assert.Equal(700, (int)Assert.Single(massa["items"]!.AsArray())!["position"]!);
        Assert.Null((int?)massa["next"]);
        var none = await MeasureAsync(admin, key, "nav", $"/api/prebills/{id}/sections/nav?q=inexistente", ct);
        Assert.Empty(none["items"]!.AsArray());
    }

    /// <summary>
    /// The navigator's sorts and filters without an index per column (prebill-review-ux-v2 §11 "Sort and filter of the other grids";
    /// owner's question 2026-12-05): a Pre-bill of 20,000 sections with mixed states, line counts, amounts and reviewers, each sort
    /// both ways, its first page and a page 10,000 sections deep by the cursor, and the reviewer filter. Every page stays within the
    /// navigator's query budget and its p95 time within <see cref="NavSortP95"/>; the numbers are written out for the Spec.
    /// </summary>
    [Fact(Timeout = 900_000)]
    [QueryBudget("GET /api/prebills/{id}/sections/nav")]
    public async Task The_navigator_sorts_and_filters_20000_sections_without_an_index_per_column()
    {
        const int Many = 20_000;
        const int Deep = 25; // pages of 400 before the deep one: 10,000 sections in
        const int Runs = 20;
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pb_scale_navsort";
        await using var api = new ApiFactory(database);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia de Volume", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await admin.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(admin), clientId = (string)client["id"]!, title = "Contencioso de Volume Fictício", openedOn = "2026-01-05" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await admin.OwnArrangementAsync((string)matter["id"]!, ct);
        var reviewers = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid()).ToArray();
        var now = DateTimeOffset.UtcNow;
        Guid id;
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var prebill = Prebill.Generate(990004, Guid.Parse((string)arrangement["id"]!), Guid.Parse((string)client["id"]!), null, new DateOnly(2026, 10, 31), "Fees", "BRL",
                null, null, "{}", "prebill-math/2", null, null, "ana.admin", now);
            db.Prebills.Add(prebill);
            await db.SaveChangesAsync(ct);
            id = prebill.Id;
            // Amounts and line counts scattered over the positions (a multiplicative hash), so no sort follows the Pre-bill's order.
            foreach (var chunk in Enumerable.Range(1, Many).Chunk(2_000))
            {
                db.PrebillMatters.AddRange(chunk.Select(n => PrebillMatter.Create(id, Guid.NewGuid(), n, 100m + (n * 7_919L % 50_000) / 4m, 0m, 0m, 1 + (n * 31 % 500), 60, now)));
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }

            // Five states and eight reviewers in turn; a ninth of the sections with nobody.
            var states = Enum.GetValues<PrebillSectionState>();
            for (var k = 0; k < states.Length; k++)
            {
                var state = states[k];
                await db.PrebillMatters.Where(s => s.PrebillId == id && s.Position % states.Length == k).ExecuteUpdateAsync(u => u.SetProperty(s => s.State, state), ct);
            }

            for (var k = 0; k < reviewers.Length; k++)
            {
                Guid? reviewer = reviewers[k];
                var name = $"REVISOR {(k * 5) % 8}"; // names in another order than the ids
                await db.PrebillMatters.Where(s => s.PrebillId == id && s.Position % 9 == k)
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.ReviewerProfessionalId, reviewer).SetProperty(s => s.ReviewerName, name), ct);
            }

            // The names mirrored for the navigator (step 8b2c): 40 Clients' codes and 12 Responsible Partners' names, scattered.
            for (var k = 0; k < 40; k++)
            {
                Guid? clientOf = Guid.NewGuid();
                var code = $"{(k * 17) % 40:D4}";
                await db.PrebillMatters.Where(s => s.PrebillId == id && s.Position % 40 == k)
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.ClientId, clientOf).SetProperty(s => s.ClientCode, code), ct);
            }

            for (var k = 0; k < 12; k++)
            {
                Guid? partner = Guid.NewGuid();
                var name = $"SOCIO {(k * 7) % 12:D2}";
                await db.PrebillMatters.Where(s => s.PrebillId == id && s.Position % 13 == k)
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.ResponsiblePartnerId, partner).SetProperty(s => s.ResponsiblePartnerName, name), ct);
            }
        }

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/me/access", ct)).StatusCode);
        const string key = "GET /api/prebills/{id}/sections/nav";
        var report = new List<string>();
        async Task<(JsonObject Page, double P95, double Median)> TimeAsync(string path)
        {
            // In the budget, and warms the plan; the size is the 1,200-section test's (these rows name reviewers: ≈ 135 KB, §11).
            JsonObject page;
            using (var measured = await admin.MeasuredGetAsync(key, path, ct))
            {
                Assert.Equal(HttpStatusCode.OK, measured.StatusCode);
                page = JsonNode.Parse(await measured.Content.ReadAsByteArrayAsync(ct))!.AsObject();
            }

            var times = new List<double>();
            for (var run = 0; run < Runs; run++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                using var response = await admin.GetAsync(path, ct);
                await response.Content.ReadAsByteArrayAsync(ct);
                times.Add(watch.Elapsed.TotalMilliseconds);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }

            times.Sort();
            return (page, times[(int)Math.Ceiling(0.95 * Runs) - 1], times[Runs / 2]);
        }

        foreach (var sort in new[] { "state", "-state", "lines", "-lines", "net", "-net", "editedLines", "-editedLines", "reviewer", "-reviewer", "partner", "-partner", "client", "-client" })
        {
            var (first, firstP95, firstMedian) = await TimeAsync($"/api/prebills/{id}/sections/nav?sort={sort}");
            Assert.Equal(PrebillNavPage, first["items"]!.AsArray().Count);
            var cursor = (string)first["cursor"]!;
            for (var n = 1; n < Deep; n++)
            {
                var walked = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/sections/nav?sort={sort}&cursor={cursor}", ct))!;
                cursor = (string)walked["cursor"]!;
            }

            var (deep, deepP95, deepMedian) = await TimeAsync($"/api/prebills/{id}/sections/nav?sort={sort}&cursor={cursor}");
            Assert.Equal(PrebillNavPage, deep["items"]!.AsArray().Count);
            report.Add($"sort={sort}: first page median {firstMedian:F0} ms, p95 {firstP95:F0} ms; page {Deep + 1} median {deepMedian:F0} ms, p95 {deepP95:F0} ms");
            Assert.True(firstP95 < NavSortP95 && deepP95 < NavSortP95, $"sort={sort}: p95 {firstP95:F0} / {deepP95:F0} ms over {NavSortP95} ms.");
        }

        // The reviewer filter (a column condition), sorted by amount.
        var (ofReviewer, reviewerP95, reviewerMedian) = await TimeAsync($"/api/prebills/{id}/sections/nav?f=reviewer:in:{reviewers[3]}&sort=-net");
        Assert.Equal(PrebillNavPage, ofReviewer["items"]!.AsArray().Count);
        Assert.All(ofReviewer["items"]!.AsArray(), x => Assert.Equal(reviewers[3].ToString(), (string?)x!["reviewerId"]));
        report.Add($"f=reviewer:in:x&sort=-net: median {reviewerMedian:F0} ms, p95 {reviewerP95:F0} ms");
        Assert.True(reviewerP95 < NavSortP95, $"reviewer filter: p95 {reviewerP95:F0} ms over {NavSortP95} ms.");
        foreach (var line in report)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(line);
        }
    }

    /// <summary>
    /// The navigator's p95 bound per sorted page of 400 sections over 20,000, measured end to end in-process (HTTP, access, the page
    /// query, the Matter directory, JSON), on CI's shared runners for both databases.
    /// </summary>
    private const double NavSortP95 = 150;

    /// <summary>
    /// The advanced filter of entries (prebill-review-ux-v2 §6, §11, step 8b1): every condition kind over one section's range in the
    /// lines' budget, E and OU, a view sort walked by keyset, and the filtered totals over every section in one aggregate, kept until
    /// a line act bumps a section's version.
    /// </summary>
    [Fact(Timeout = 300_000)]
    [QueryBudget("GET /api/prebills/{id}/lines")]
    [QueryBudget("GET /api/prebills/{id}/lines/summary (filtered)")]
    public async Task Filtered_lines_and_their_totals_stay_inside_the_sections_ranges()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pb_scale_filter";
        await using var api = new ApiFactory(database);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Filtrada", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await admin.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(admin), clientId = (string)client["id"]!, title = "Consultoria Fictícia Filtrada", openedOn = "2026-01-05" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await admin.OwnArrangementAsync((string)matter["id"]!, ct);
        var id = await SeedAsync(api, tenant, Guid.Parse((string)client["id"]!), Guid.Parse((string)arrangement["id"]!), ct);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/me/access", ct)).StatusCode);
        const string lines = "GET /api/prebills/{id}/lines";
        const string totals = "GET /api/prebills/{id}/lines/summary (filtered)";
        static List<int> Days(JsonObject page) => [.. page["items"]!.AsArray().Select(l => DateOnly.Parse((string)l!["day"]!, System.Globalization.CultureInfo.InvariantCulture).Day)];

        // Each section has 20 lines: rates 400 and 350 alternate (the even places are 400), day n on the n-th, 60 minutes billed of 75 worked.
        var dear = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=1&pageSize=100&f=value:gt:375", ct);
        Assert.Equal(Enumerable.Range(0, 10).Select(n => (n * 2) + 1), Days(dear));
        Assert.Null((string?)dear["next"]);
        var either = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=1&f=day:eq:2026-10-01&f=day:eq:2026-10-02&join=or", ct);
        Assert.Equal([1, 2], Days(either));
        var both = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=1&f=day:eq:2026-10-01&f=day:eq:2026-10-02", ct);
        Assert.Empty(Days(both));
        // The other kinds: a bit test of the edited fields, an EXISTS over the instructions, a comparison of two columns, the state.
        foreach (var (filter, count) in new[] { ("changedFields:notIn:day,narrative", 20), ("changedFields:in:day,narrative", 0), ("instruction:eq:false", 20), ("aboveWorked:eq:true", 0), ("state:in:Billable", 20), ("edited:eq:true", 0), ("billableMinutes:between:60,60", 20) })
        {
            var page = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=2&pageSize=100&f={filter}", ct);
            Assert.True(count == page["items"]!.AsArray().Count, filter);
            if (count == 0)
            {
                Assert.Null((string?)page["next"]); // a filter nothing meets ends at once, no cursor
            }
        }

        // A view sort: keyset pages of 5 by day descending (each line of the section has its own day), every line once.
        var walked = new List<(string Day, string Id)>();

        string? after = null;
        do
        {
            var page = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=3&pageSize=5&sort=-day{(after is null ? "" : $"&after={after}")}", ct);
            walked.AddRange(page["items"]!.AsArray().Select(l => ((string)l!["day"]!, (string)l["id"]!)));
            after = (string?)page["next"];
        }
        while (after is not null);
        Assert.Equal(20, walked.Select(w => w.Id).Distinct().Count());
        Assert.Equal(walked.Select(w => w.Day).OrderDescending(StringComparer.Ordinal), walked.Select(w => w.Day));

        // Sorts with ties (#327 review): the value (400 and 350 alternate: a decimal cursor), the state and the edited flag (all one
        // value: a text and a boolean key), each walked in pages of 3; the line's place breaks the ties, so every line comes once.
        foreach (var (sort, key) in new[] { ("value", "value"), ("-value", "value"), ("state", "state"), ("-edited", "edited") })
        {
            var seen = new List<(string Key, string Id)>();
            string? next = null;
            do
            {
                var page = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=4&pageSize=3&sort={sort}{(next is null ? "" : $"&after={Uri.EscapeDataString(next)}")}", ct);
                seen.AddRange(page["items"]!.AsArray().Select(l => (l![key]!.ToJsonString(), (string)l["id"]!)));
                next = (string?)page["next"];
            }
            while (next is not null);
            Assert.True(seen.Select(w => w.Id).Distinct().Count() == 20, sort);
            if (key == "value")
            {
                var values = seen.Select(w => decimal.Parse(w.Key, System.Globalization.CultureInfo.InvariantCulture)).ToList();
                Assert.Equal(sort[0] == '-' ? values.OrderDescending() : values.Order(), values);
                Assert.Equal(2, values.Distinct().Count());
            }
            else
            {
                Assert.Single(seen.Select(w => w.Key).Distinct()); // one tie over the whole section
            }
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1&f=changedFields:in:nonsense", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1&f=changedFields:eq:day", ct)).StatusCode);

        // Refused: an unknown field, a join that is neither, a filter without a section, a cursor of another order.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1&f=nonsense:contains:x", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1&f=edited:eq:true&join=xor", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/prebills/{id}/lines?f=edited:eq:true", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1&sort=day&after=not-a-cursor", ct)).StatusCode);

        // The totals over every section: one aggregate, then the cache (one query for the versions).
        var all = await MeasureAsync(admin, totals, "lines-summary", $"/api/prebills/{id}/lines/summary?f=value:gt:375", ct);
        Assert.Equal((Sections * 10, Sections * 10, Sections * 10 * 60, Sections * 10 * 400m, Sections),
            ((int)all["rows"]!, (int)all["lines"]!, (int)all["minutes"]!, (decimal)all["value"]!, all["sections"]!.AsArray().Count));
        var again = await MeasureAsync(admin, totals, "lines-summary", $"/api/prebills/{id}/lines/summary?f=value:gt:375", ct);
        Assert.Equal(JsonSerializer.Serialize(all), JsonSerializer.Serialize(again));
        var one = await MeasureAsync(admin, totals, "lines-summary", $"/api/prebills/{id}/lines/summary?positions=1&f=value:gt:375", ct);
        Assert.Equal((10, 1), ((int)one["rows"]!, one["sections"]!.AsArray().Count));

        // A line act bumps its section's version in its own transaction: the next totals read the lines again.
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.PrebillLines.Where(l => l.PrebillId == id && l.MatterPosition == 1 && l.LineOrdinal == 1).ExecuteUpdateAsync(u => u.SetProperty(l => l.Minutes, 120), ct);
            await db.PrebillMatters.Where(s => s.PrebillId == id && s.Position == 1).ExecuteUpdateAsync(u => u.SetProperty(s => s.ContentVersion, s => s.ContentVersion + 1), ct);
        }

        var changed = await MeasureAsync(admin, totals, "lines-summary", $"/api/prebills/{id}/lines/summary?f=value:gt:375", ct);
        Assert.Equal((Sections * 10 * 60) + 60, (int)changed["minutes"]!);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines/summary?f=nonsense:eq:1", ct)).StatusCode);

        // The timeout path: totals that take longer than their limit answer "unavailable" (200), and the answer is kept briefly, so
        // asking again doesn't run the aggregate again; never kept as totals.
        // On a host of its own whose limit is one tick, so no other test's totals are touched.
        await using (var slowHost = api.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton(new PrebillLineFilterOptions { Timeout = TimeSpan.FromTicks(1) }))))
        {
            var slowAdmin = slowHost.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
            Assert.Equal(HttpStatusCode.OK, (await slowAdmin.GetAsync("/api/me/access", ct)).StatusCode);
            var slow = (await slowAdmin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines/summary?f=value:lt:375", ct))!;
            Assert.True((bool)slow["unavailable"]!);
            var (repeat, commands) = await slowAdmin.CountedGetAsync($"/api/prebills/{id}/lines/summary?f=value:lt:375", ct);
            using (repeat)
            {
                Assert.True((bool)JsonNode.Parse(await repeat.Content.ReadAsStringAsync(ct))!["unavailable"]!);
            }

            Assert.True(commands <= 2, $"A kept 'unavailable' ran {commands} commands.");
        }

        // The entry's facts mirrored on the lines (step 8b2a; #331 review): each field in the lines' budget, a keyset walk by
        // Productive Time, and the filtered totals in theirs, the facts flag read with the versions. Section 6 per place l (0..19):
        // Productive Time 45/60/75 in turn, every fourth reviewed, the next Recusado, Activity Types alternating, one Professional each.
        Guid worker;
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            worker = (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().PrebillLines.AsNoTracking()
                .Where(l => l.PrebillId == id && l.MatterPosition == 6 && l.LineOrdinal == 1).Select(l => l.WorkedById).FirstAsync(ct))!.Value;
        }

        foreach (var (filter, count) in new[]
        {
            ($"workedBy:in:{worker}", 1), ($"activityType:in:{ScaleActivityTypes[0]}", 10), ("productiveMinutes:gt:60", 6), ("productiveMinutes:between:45,45", 7),
            ("billingReviewed:eq:true", 5), ("billingReviewed:eq:false", 15), ("approval:in:Rejected", 5), ("approval:notIn:Rejected", 15),
        })
        {
            var page = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=6&pageSize=100&f={filter}", ct);
            Assert.True(count == page["items"]!.AsArray().Count, filter);
        }

        foreach (var sort in new[] { "productiveMinutes", "-productiveMinutes" })
        {
            var seen = new List<string>();
            string? next = null;
            do
            {
                var page = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=6&pageSize=3&sort={sort}{(next is null ? "" : $"&after={Uri.EscapeDataString(next)}")}", ct);
                seen.AddRange(page["items"]!.AsArray().Select(l => (string)l!["id"]!));
                next = (string?)page["next"];
            }
            while (next is not null);
            Assert.True(seen.Distinct().Count() == 20, sort);
        }

        var facts = await MeasureAsync(admin, totals, "lines-summary", $"/api/prebills/{id}/lines/summary?f=approval:in:Rejected&f=billingReviewed:eq:false&f=productiveMinutes:gt:0", ct);
        Assert.Equal(Sections * 5, (int)facts["rows"]!);

        // A line that isn't time has no review state: "Não revisados" never lists it (#331 review). Section 7's last line becomes an
        // instalment, as a fixed fee's would be.
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.PrebillLines.Where(l => l.PrebillId == id && l.MatterPosition == 7 && l.LineOrdinal == LinesPerSection)
                .ExecuteUpdateAsync(u => u.SetProperty(l => l.Kind, PrebillLineKind.Instalment).SetProperty(l => l.ReviewState, (string?)null).SetProperty(l => l.ProductiveMinutes, (int?)null), ct);
            await db.PrebillMatters.Where(s => s.PrebillId == id && s.Position == 7).ExecuteUpdateAsync(u => u.SetProperty(s => s.ContentVersion, s => s.ContentVersion + 1), ct);
        }

        var notReviewed = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=7&pageSize=100&f=billingReviewed:eq:false", ct);
        Assert.Equal(14, notReviewed["items"]!.AsArray().Count);
        Assert.Equal(14, (int)(await MeasureAsync(admin, totals, "lines-summary", $"/api/prebills/{id}/lines/summary?positions=7&f=billingReviewed:eq:false", ct))["rows"]!);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1&f=billingReviewed:ne:true", ct)).StatusCode);

        // "Última página" (step 8b2b): the last lines read from the end, then the pages before them backwards, in the view's order;
        // the same lines as the forward walk, for a view sort and for the invoice order under a filter.
        foreach (var (view, expected) in new[] { ("sort=-day", walked.Select(w => w.Id).ToList()), ("f=value:gt:0", null) })
        {
            var forward = expected ?? (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterPosition=3&pageSize=100&{view}", ct))!["items"]!
                .AsArray().Select(l => (string)l!["id"]!).ToList();
            var tail = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=3&last=6&{view}", ct);
            var backward = tail["items"]!.AsArray().Select(l => (string)l!["id"]!).ToList();
            Assert.Null((string?)tail["next"]);
            var previous = (string?)tail["previous"];
            while (previous is not null)
            {
                var page = await MeasureAsync(admin, lines, "lines", $"/api/prebills/{id}/lines?matterPosition=3&pageSize=5&before={Uri.EscapeDataString(previous)}&{view}", ct);
                backward.InsertRange(0, page["items"]!.AsArray().Select(l => (string)l!["id"]!));
                Assert.NotNull((string?)page["next"]); // the forward cursor after a backward page
                previous = (string?)page["previous"];
            }

            Assert.Equal(forward, backward);
            Assert.Equal(forward.Skip(14).Take(6), tail["items"]!.AsArray().Select(l => (string)l!["id"]!));
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=3&last=5", ct)).StatusCode); // no view
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=3&last=500&sort=day", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=3&before=not-a-cursor&sort=day", ct)).StatusCode);

        // "Editado no campo" counts toward the cap of 20 conditions.
        var many = string.Concat(Enumerable.Range(0, 20).Select(n => "&f=edited:eq:true")) + "&f=changedFields:in:day";
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1{many}", ct)).StatusCode);
    }

    /// <summary>
    /// Descrição (step 8b2b, ux-v2 §11) in one section of 100,000 lines over real Time Entries: Billing walks the lines in chunks of
    /// 1,000 and asks Time &amp; Expense which Narratives match, 2 queries a chunk; by its budget it answers <c>partial</c> with the
    /// cursor to go on, and its totals come in parts that add up to the whole. Escritório and Grupo jurídico follow the worker's
    /// Professional Period of the line's month, in one query more than the lines' and the totals' budgets.
    /// </summary>
    [Fact(Timeout = 1_200_000)]
    [QueryBudget("GET /api/prebills/{id}/lines (Escritório/Grupo)")]
    [QueryBudget("GET /api/prebills/{id}/lines/summary (filtered, Escritório/Grupo)")]
    public async Task Descricao_walks_a_section_of_100000_lines_in_chunks_and_Escritorio_follows_the_period()
    {
        const int Lines = 100_000;
        const int Every = 1_000; // one Narrative in 1,000 has the words searched: 100 matches, one per chunk
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pb_scale_narrative";
        await using var api = new ApiFactory(database);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Descrita", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var officeA = await StaffReferences.OfficeAsync(admin);
        var group = await StaffReferences.PracticeGroupAsync(admin);
        var officeB = (string)(await admin.PostAsJsonAsync("/api/reference-lists/offices", new { code = "TST-OFF2", name = "Segunda unidade de teste" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var matter = await admin.PostAsJsonAsync("/api/matters", new { officeId = officeA, clientId = (string)client["id"]!, title = "Contencioso Fictício Descrito", openedOn = "2026-01-05" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await admin.OwnArrangementAsync((string)matter["id"]!, ct);
        var category = (string)(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var activity = (string)(await admin.PostAsJsonAsync("/api/activity-types", new { name = "Reunião fictícia" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;

        // Two Professionals: the first always in office A; the second in office B, then in office A from February 2027.
        async Task<JsonObject> ProfessionalAsync(string name, string cpf, string initials, string office)
        {
            var person = (string)(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId = cpf }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
            return await admin.PostAsJsonAsync("/api/professionals", new
            {
                personId = person,
                initials,
                startedOn = "2024-01-02",
                period = new { officeId = office, practiceGroupId = group, categoryId = category, partner = false, dailyHours = 8m },
            }, ct).OkAsync(ct, HttpStatusCode.Created);
        }

        var first = Guid.Parse((string)(await ProfessionalAsync("Ana Fictícia", "11144477735", "AF", officeA))["id"]!);
        var moving = await ProfessionalAsync("Bia Fictícia", "52998224725", "BF", officeB);
        var second = Guid.Parse((string)moving["id"]!);
        await admin.PutAsJsonAsync($"/api/professionals/{second}", new
        {
            version = (int)moving["version"]!,
            initials = "BF",
            reviewer = false,
            startedOn = "2024-01-02",
            period = new { categoryId = category, partner = false, dailyHours = 8m, effectiveFrom = "2027-02-01", officeId = officeA, practiceGroupId = group },
        }, ct).OkAsync(ct);

        // 100,000 Time Entries written directly (the API would take an hour): the even ones the first Professional's, the odd the
        // second's; January 2027 for the first half, February for the second. Every 1,000th Narrative says "Audiência única".
        var now = DateTimeOffset.UtcNow;
        var matterId = Guid.Parse((string)matter["id"]!);
        static DateOnly Day(int n) => new(2027, 1 + (n * 2 / Lines), 1 + (n % 28));
        Guid Worker(int n) => n % 2 == 0 ? first : second;
        var entries = new Guid[Lines];
        for (var start = 0; start < Lines; start += 5000)
        {
            await using var scope = api.Services.CreateTenantScope(tenant);
            var te = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.TimeExpense.Infrastructure.TimeExpenseDbContext>();
            for (var n = start; n < start + 5000; n++)
            {
                var entry = LegalDesk.Modules.TimeExpense.Domain.TimeEntry.Create(new LegalDesk.Modules.TimeExpense.Domain.TimeEntryData(
                    Worker(n), matterId, Guid.Parse(activity), Day(n), 60, n % Every == 0 ? $"Audiência ÚNICA {n}" : $"Reunião de rotina {n}", null, true), "test", now);
                entries[n] = entry.Id;
                te.TimeEntries.Add(entry);
            }

            await te.SaveChangesAsync(ct);
        }

        Guid id;
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var prebill = Prebill.Generate(990004, Guid.Parse((string)arrangement["id"]!), Guid.Parse((string)client["id"]!), null, new DateOnly(2027, 2, 28), "Fees", "BRL",
                null, null, "{}", "prebill-math/2", null, null, "ana.admin", now);
            var section = PrebillMatter.Create(prebill.Id, matterId, 1, Lines * 400m, 0m, 0m, Lines, Lines * 60, now);
            prebill.Totals([section], Lines, Lines * 60);
            db.Prebills.Add(prebill);
            db.PrebillMatters.Add(section);
            await db.SaveChangesAsync(ct);
            id = prebill.Id;
            for (var start = 0; start < Lines; start += 5000)
            {
                db.ChangeTracker.Clear();
                db.PrebillLines.AddRange(Enumerable.Range(start, 5000).Select(n => PrebillLine.Create(id, 1, n + 1, new PrebillDraftLine(
                    PrebillLineKind.Time, entries[n], matterId, Day(n), 400m, Minutes: 60, Rate: 400m, RateCurrency: "BRL", BilledAsId: Worker(n),
                    ReviewState: "Approved/Pending", WorkedMinutes: 60, WorkedById: Worker(n), ActivityTypeId: Guid.Parse(activity), ProductiveMinutes: 60), now)));
                await db.SaveChangesAsync(ct);
            }
        }

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/me/access", ct)).StatusCode);
        var matches = Enumerable.Range(0, Lines / Every).Select(k => entries[k * Every].ToString()).ToList();
        const string search = "f=narrative:contains:audiencia%20unica";

        // The walk over the whole section: ≤ 2 queries a chunk of 1,000 lines, plus each request's page lines, their views and access.
        // A slow runner may reach the 5 s budget first: the request then answers partial with where to go on, and the next request
        // goes on from there, so the walk is followed to its end and its cost bounded per chunk plus per request.
        var walked = new List<string>();
        var (commands, walks) = (0, 0);
        string? from = null;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            var (response, used) = await admin.CountedGetAsync(
                $"/api/prebills/{id}/lines?matterPosition=1&pageSize=200&{search}{(from is null ? "" : $"&after={Uri.EscapeDataString(from)}")}", ct);
            using (response)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var page = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
                walked.AddRange(page["items"]!.AsArray().Select(l => (string)l!["sourceId"]!));
                from = (string?)page["next"];
            }

            (commands, walks) = (commands + used, walks + 1);
        }
        while (from is not null && walks < 50);
        Assert.Equal(matches, walked);

        TestContext.Current.TestOutputHelper?.WriteLine($"Descrição over {Lines:N0} lines: {commands} commands in {walks} request(s), {watch.Elapsed.TotalSeconds:N1} s, {Lines / watch.Elapsed.TotalSeconds:N0} lines/s");
        Assert.True(commands <= (2 * Lines / PrebillService.NarrativeChunk) + walks * (2 + QueryBudgets.Of("GET /api/prebills/{id}/lines")), $"The walk ran {commands} commands in {walks} requests.");

        // Pages of 30 by keyset, in a view sort too: every match once, in that order.
        foreach (var sort in new[] { "", "&sort=-day" })
        {
            var seen = new List<string>();
            string? after = null;
            do
            {
                var page = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterPosition=1&pageSize=30&{search}{sort}{(after is null ? "" : $"&after={Uri.EscapeDataString(after)}")}", ct))!;
                seen.AddRange(page["items"]!.AsArray().Select(l => (string)l!["sourceId"]!));
                after = (string?)page["next"];
            }
            while (after is not null);
            Assert.Equal(sort == "" ? matches : matches.OrderByDescending(m => Day(Array.IndexOf(entries, Guid.Parse(m)))).ThenBy(m => Array.IndexOf(entries, Guid.Parse(m))).ToList(), seen);
        }

        // The totals: every match counted, never cached; followed part by part when a slow runner reaches the budget.
        var (foundRows, foundMinutes, foundValue) = (0, 0, 0m);
        string? fromPart = null;
        var parts = 0;
        do
        {
            var summary = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines/summary?positions=1&{search}{(fromPart is null ? "" : $"&after={Uri.EscapeDataString(fromPart)}")}", ct))!;
            (foundRows, foundMinutes) = (foundRows + (int)summary["rows"]!, foundMinutes + (int)summary["minutes"]!);
            foundValue = (decimal)summary["value"]!; // the whole walk's so far, rounded once by the server
            fromPart = (string?)summary["walk"]!["after"];
            parts++;
        }
        while (fromPart is not null && parts < 50);
        Assert.Equal((Lines / Every, Lines / Every * 60, Lines / Every * 400m), (foundRows, foundMinutes, foundValue));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/prebills/{id}/lines/summary?{search}", ct)).StatusCode); // no single section
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1&{search}&f=edited:eq:true&join=or", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1&{search}&last=10", ct)).StatusCode);

        // By its budget: on a host whose budget is one tick, each request reads one chunk and answers partial with where to go on;
        // the pages and the totals' parts add up to the whole.
        await using (var slowHost = api.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton(new PrebillLineFilterOptions { NarrativeBudget = TimeSpan.FromTicks(1) }))))
        {
            var slow = slowHost.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
            Assert.Equal(HttpStatusCode.OK, (await slow.GetAsync("/api/me/access", ct)).StatusCode);
            var seen = new List<string>();
            string? after = null;
            var requests = 0;
            do
            {
                var page = (await slow.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterPosition=1&pageSize=100&{search}{(after is null ? "" : $"&after={Uri.EscapeDataString(after)}")}", ct))!;
                seen.AddRange(page["items"]!.AsArray().Select(l => (string)l!["sourceId"]!));
                after = (string?)page["next"];
                Assert.True(after is null || (bool)page["partial"]!);
                requests++;
            }
            while (after is not null);
            Assert.Equal(matches, seen);
            Assert.Equal(Lines / PrebillService.NarrativeChunk, requests);

            // Each match worth half a cent more than 400: one part per match, so rounding each part would give 400.01 × 100; the
            // server carries the exact sum in the cursor and rounds the whole once, 40,000.50 (half away from zero).
            await using (var scope = api.Services.CreateTenantScope(tenant))
            {
                var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
                var matched = matches.Select(Guid.Parse).ToList();
                await db.PrebillLines.Where(l => l.PrebillId == id && matched.Contains(l.SourceId)).ExecuteUpdateAsync(u => u.SetProperty(l => l.Value, 400.005m), ct);
            }

            var (rows, value) = (0, 0m);
            string? part = null;
            requests = 0;
            do
            {
                var answer = (await slow.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines/summary?positions=1&{search}{(part is null ? "" : $"&after={Uri.EscapeDataString(part)}")}", ct))!;
                rows += (int)answer["rows"]!;
                value = (decimal)answer["value"]!;
                Assert.Null(answer["walk"]!["value"]); // the browser never adds money
                part = (string?)answer["walk"]!["after"];
                requests++;
            }
            while (part is not null);
            Assert.Equal((Lines / Every, 40_000.50m), (rows, value));
            Assert.Equal(Lines / PrebillService.NarrativeChunk, requests);

            // A cursor that is not the walk's own is refused.
            Assert.Equal(HttpStatusCode.BadRequest, (await slow.GetAsync($"/api/prebills/{id}/lines/summary?positions=1&{search}&after=bm90LWEtY3Vyc29y", ct)).StatusCode);
        }

        // Escritório: office A is the first Professional's always and the second's from February: half of January, all of February.
        // One query more than the lines' budget (the Periods), and than the filtered totals'.
        var inA = await MeasureAsync(admin, "GET /api/prebills/{id}/lines (Escritório/Grupo)", "lines", $"/api/prebills/{id}/lines?matterPosition=1&pageSize=50&last=50&f=office:in:{officeA}", ct);
        Assert.All(inA["items"]!.AsArray(), l => Assert.StartsWith("2027-02", (string)l!["day"]!, StringComparison.Ordinal));
        var totalsKey = "GET /api/prebills/{id}/lines/summary (filtered, Escritório/Grupo)";
        var a = await MeasureAsync(admin, totalsKey, "lines-summary", $"/api/prebills/{id}/lines/summary?f=office:in:{officeA}", ct);
        var b = await MeasureAsync(admin, totalsKey, "lines-summary", $"/api/prebills/{id}/lines/summary?f=office:in:{officeB}", ct);
        var notA = await MeasureAsync(admin, totalsKey, "lines-summary", $"/api/prebills/{id}/lines/summary?f=office:notIn:{officeA}", ct);
        Assert.Equal((Lines * 3 / 4, Lines / 4, Lines / 4), ((int)a["rows"]!, (int)b["rows"]!, (int)notA["rows"]!));
        var inGroup = await MeasureAsync(admin, totalsKey, "lines-summary", $"/api/prebills/{id}/lines/summary?f=practiceGroup:in:{group}&f=office:in:{officeB}", ct);
        Assert.Equal(Lines / 4, (int)inGroup["rows"]!);
        var firstPage = await MeasureAsync(admin, "GET /api/prebills/{id}/lines (Escritório/Grupo)", "lines", $"/api/prebills/{id}/lines?matterPosition=1&pageSize=50&f=office:in:{officeB}", ct);
        Assert.All(firstPage["items"]!.AsArray(), l => Assert.Equal(second.ToString(), (string)l!["billedAsId"]!)); // billed as who worked, here
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/prebills/{id}/lines?matterPosition=1&f=office:eq:{officeA}", ct)).StatusCode);
    }

    /// <summary>The seeded lines' mirrored Activity Types (step 8b2a): the even places have the first, the odd the second.</summary>
    private static readonly Guid[] ScaleActivityTypes = [Guid.Parse("0193a000-0000-7000-8000-00000000a001"), Guid.Parse("0193a000-0000-7000-8000-00000000a002")];

    /// <summary>The seeded lines' review state: every fourth Reviewed, the next Recusado, the rest Approved and not yet reviewed.</summary>
    private static string ScaleReviewState(int place) => (place % 4) switch
    {
        0 => "Approved/Reviewed",
        1 => "Rejected/Pending",
        _ => "Approved/Pending",
    };

    private const int PrebillNavPage = 400;

    /// <summary>
    /// A scrollbar jump into one section of 100,000 lines (a single-Matter Pre-bill, prebill-review §3.15): one seek on
    /// (prebill_id, matter_position, line_ordinal), never OFFSET, so the page at line 90,000 costs what the first page costs, and it
    /// continues by keyset exactly where the walk would.
    /// </summary>
    [Fact(Timeout = 600_000)]
    [QueryBudget("GET /api/prebills/{id}/lines (jump in a 100,000-line section)")]
    public async Task A_jump_deep_into_a_section_of_100000_lines_is_one_seek()
    {
        const int Lines = 100_000;
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pb_scale_jump";
        await using var api = new ApiFactory(database);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia de Um Caso", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await admin.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(admin), clientId = (string)client["id"]!, title = "Contencioso Fictício", openedOn = "2026-01-05" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await admin.OwnArrangementAsync((string)matter["id"]!, ct);
        var now = DateTimeOffset.UtcNow;
        var matterId = Guid.Parse((string)matter["id"]!);
        var professional = Guid.NewGuid();
        Guid id;
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var prebill = Prebill.Generate(990002, Guid.Parse((string)arrangement["id"]!), Guid.Parse((string)client["id"]!), null, new DateOnly(2026, 10, 31), "Fees", "BRL",
                null, null, "{}", "prebill-math/2", null, null, "ana.admin", now);
            var section = PrebillMatter.Create(prebill.Id, matterId, 1, Lines * 400m, 0m, 0m, Lines, Lines * 60, now);
            prebill.Totals([section], Lines, Lines * 60);
            db.Prebills.Add(prebill);
            db.PrebillMatters.Add(section);
            await db.SaveChangesAsync(ct);
            id = prebill.Id;
            for (var start = 0; start < Lines; start += 5000)
            {
                db.ChangeTracker.Clear();
                db.PrebillLines.AddRange(Enumerable.Range(start, 5000).Select(n => PrebillLine.Create(id, 1, n + 1, new PrebillDraftLine(
                    PrebillLineKind.Time, Guid.NewGuid(), matterId, new DateOnly(2026, 10, 1 + (n * 28 / Lines)), 400m, Minutes: 60, Rate: 400m, RateCurrency: "BRL",
                    BilledAsId: professional), now)));
                await db.SaveChangesAsync(ct);
            }
        }

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/me/access", ct)).StatusCode);
        var first = await MeasureAsync(admin, "GET /api/prebills/{id}/lines (jump in a 100,000-line section)", "lines", $"/api/prebills/{id}/lines?matterPosition=1&pageSize=100", ct);
        var deep = await MeasureAsync(admin, "GET /api/prebills/{id}/lines (jump in a 100,000-line section)", "lines", $"/api/prebills/{id}/lines?matterPosition=1&pageSize=100&at=90000", ct);
        Assert.Equal(100, first["items"]!.AsArray().Count);
        Assert.Equal(100, deep["items"]!.AsArray().Count);
        var after = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterPosition=1&pageSize=100&after={deep["next"]}", ct))!;
        var jumped = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterPosition=1&pageSize=100&at=90100", ct))!;
        Assert.Equal(after["items"]!.AsArray().Select(l => (string)l!["id"]!), jumped["items"]!.AsArray().Select(l => (string)l!["id"]!));
        Assert.Empty((await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterPosition=1&at={Lines}", ct))!["items"]!.AsArray());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/prebills/{id}/lines?at=5", ct)).StatusCode);
    }

    [Fact(Timeout = 300_000)]
    public async Task Removed_lines_leave_no_gap_so_a_jump_reads_exactly_the_lines_the_grid_counts()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "pb_ordinals";
        await using var api = new ApiFactory(database);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var client = await admin.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Numerada", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await admin.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Consultoria Numerada", openedOn = "2026-01-05" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await admin.OwnArrangementAsync((string)matter["id"]!, ct);
        var matterId = Guid.Parse((string)matter["id"]!);
        var now = DateTimeOffset.UtcNow;
        var sizes = new Dictionary<int, int> { [1] = 350, [2] = 120 };
        var ids = sizes.ToDictionary(s => s.Key, s => Enumerable.Range(0, s.Value).Select(_ => Guid.NewGuid()).ToList());
        Guid id;
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var prebill = Prebill.Generate(990003, Guid.Parse((string)arrangement["id"]!), Guid.Parse((string)client["id"]!), null, new DateOnly(2026, 10, 31), "Fees", "BRL",
                null, null, "{}", "prebill-math/2", null, null, "ana.admin", now);
            var sections = sizes.Select(s => PrebillMatter.Create(prebill.Id, matterId, s.Key, s.Value * 400m, 0m, 0m, s.Value, s.Value * 60, now)).ToList();
            prebill.Totals(sections, sizes.Values.Sum(), sizes.Values.Sum() * 60);
            db.Prebills.Add(prebill);
            db.PrebillMatters.AddRange(sections);
            foreach (var (position, lines) in ids)
            {
                db.PrebillLines.AddRange(lines.Select((source, n) => PrebillLine.Create(prebill.Id, position, n + 1, new PrebillDraftLine(
                    PrebillLineKind.Time, source, matterId, new DateOnly(2026, 10, 1), 400m, Minutes: 60, Rate: 400m, RateCurrency: "BRL"), now)));
            }

            await db.SaveChangesAsync(ct);
            id = prebill.Id;

            // Section 1, as a respread leaves it: lines 50, 120 and 121 removed, then the gaps closed from the first one.
            int[] removed = [50, 120, 121];
            await db.PrebillLines.Where(l => l.PrebillId == id && l.MatterPosition == 1 && removed.Contains(l.LineOrdinal)).ExecuteDeleteAsync(ct);
            await LegalDesk.Modules.Billing.Application.Prebills.LineOrdinals.CloseGapsAsync(db, id, 1, removed.Min(), ct);
            ids[1] = ids[1].Where((_, n) => !removed.Contains(n + 1)).ToList();

            // Section 2, as an older respread left it: the migration renumbers it (and leaves section 1, already 1..n, alone).
            await db.PrebillLines.Where(l => l.PrebillId == id && l.MatterPosition == 2 && (l.LineOrdinal == 10 || l.LineOrdinal == 11)).ExecuteDeleteAsync(ct);
            ids[2] = ids[2].Where((_, n) => n + 1 != 10 && n + 1 != 11).ToList();
            var migration = new Microsoft.EntityFrameworkCore.Migrations.MigrationBuilder(db.Database.ProviderName);
            LegalDesk.Modules.Billing.Infrastructure.Migrations.PrebillLineOrdinalsDenseSql.Up(migration, db.IsOracle());
            foreach (var operation in migration.Operations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>())
            {
                await db.Database.ExecuteSqlRawAsync(operation.Sql, ct);
            }

            foreach (var (position, lines) in ids)
            {
                var stored = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && l.MatterPosition == position)
                    .OrderBy(l => l.LineOrdinal).Select(l => new { l.LineOrdinal, l.SourceId }).ToListAsync(ct);
                Assert.Equal(Enumerable.Range(1, lines.Count), stored.Select(l => l.LineOrdinal)); // 1..n, no gap
                Assert.Equal(lines, stored.Select(l => l.SourceId)); // in the order they had
            }
        }

        // Page 2 and "Ir para a linha" 301 read exactly the lines the grid places there, and a cursor page goes on from a jump.
        async Task<List<Guid>> SourcesAsync(string query) =>
            (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?{query}", ct))!["items"]!.AsArray().Select(l => Guid.Parse((string)l!["sourceId"]!)).ToList();
        Assert.Equal(ids[1].Skip(100).Take(100), await SourcesAsync("matterPosition=1&pageSize=100&at=100"));
        Assert.Equal(ids[1].Skip(300), await SourcesAsync("matterPosition=1&pageSize=100&at=300"));
        Assert.Equal(ids[2].Skip(100), await SourcesAsync("matterPosition=2&pageSize=100&at=100"));
        // Todos os casos reads small sections together: from a section's first line on, across sections, by the same keyset.
        Assert.Equal(ids[2].Take(100), await SourcesAsync("fromPosition=2&pageSize=100"));
        Assert.Equal(ids[1].Take(200), await SourcesAsync("fromPosition=1&pageSize=200"));
        var tail = await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines?matterPosition=1&pageSize=100&at=300", ct);
        Assert.Null((string?)tail!["next"]); // the section's last page
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/prebills/{id}/lines?fromPosition=1&matterPosition=1", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.GetAsync($"/api/prebills/{id}/lines?fromPosition=0", ct)).StatusCode);
        var summary = (await admin.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}/lines/summary", ct))!;
        Assert.Equal(new[] { ids[1].Count, ids[2].Count }, summary["sections"]!.AsArray().Select(s => (int)s!["rows"]!));
    }

    /// <summary>A cursor decodes to a Professional, a Category (or "-") and an ordinal: neither rate is in it.</summary>
    private static void AssertNoAmount(string cursor)
    {
        var text = System.Text.Encoding.UTF8.GetString(Microsoft.AspNetCore.WebUtilities.Base64UrlTextEncoder.Decode(cursor));
        // Two ids, a position and the sort's field names, nothing else; the amounts (rates 400 and 350) could only hide in the position
        // part, never in the ids' hex, which may contain any digits.
        var match = System.Text.RegularExpressions.Regex.Match(text, "^[0-9a-f]{32}\\.(?:[0-9a-f]{32}|-)\\.([0-9]+)\\.[A-Za-z,-]*$");
        Assert.True(match.Success, text);
        Assert.DoesNotContain("400", match.Groups[1].Value, StringComparison.Ordinal);
        Assert.DoesNotContain("350", match.Groups[1].Value, StringComparison.Ordinal);
    }

    /// <summary>Bruno (Advogado) given prebills.view and nothing else: no billing.view-amounts (as PrebillCoreApiTests does).</summary>
    private static async Task<HttpClient> WithoutAmountsAsync(ApiFactory api, string tenant, CancellationToken ct)
    {
        var lawyer = api.CreateClient().As("bruno.lawyer", tenant, "user");
        var profile = Guid.Parse((string)(await lawyer.GetFromJsonAsync<JsonObject>("/api/me/access", ct))!["activeProfile"]!["id"]!);
        await using var scope = api.Services.CreateTenantScope(tenant);
        var identity = scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Identity.Infrastructure.IdentityDbContext>();
        var sql = identity.Database.ProviderName?.Contains("Oracle", StringComparison.Ordinal) == true
            ? "INSERT INTO PROFILE_PERMISSION (PROFILE_ID, PERMISSION) VALUES ({0}, 'prebills.view')"
            : "INSERT INTO profile_permission (profile_id, permission) VALUES ({0}, 'prebills.view')";
        await identity.Database.ExecuteSqlRawAsync(sql, [profile], ct);
        await identity.Database.ExecuteSqlRawAsync("UPDATE access_generation SET generation = generation + 1", ct);
        return lawyer;
    }

    private static async Task<JsonObject> MeasureAsync(HttpClient api, string key, string size, string path, CancellationToken ct)
    {
        using var response = await api.MeasuredGetAsync(key, path, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        TestContext.Current.TestOutputHelper?.WriteLine($"{path}: {bytes.Length:N0} B (budget {Bytes[size]:N0})");
        Assert.True(bytes.Length <= Bytes[size], $"{path} answered {bytes.Length:N0} bytes; the budget is {Bytes[size]:N0}.");
        return JsonNode.Parse(bytes)!.AsObject();
    }

    /// <summary>
    /// The synthetic Pre-bill: sections with growing amounts, a 10% arrangement discount line each, Payor totals for 300 Payors with
    /// equal shares (every tenth with its own 20% and its own discount line on every section), lines over 40 billed-as Professionals at two rates each.
    /// </summary>
    private static async Task<Guid> SeedAsync(ApiFactory api, string tenant, Guid clientId, Guid arrangementId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var payorIds = Enumerable.Range(0, Payors).Select(_ => Guid.NewGuid()).ToList();
        var shares = Enumerable.Range(0, Payors).Select(p => p == Payors - 1 ? 100m - (0.33m * (Payors - 1)) : 0.33m).ToList();
        var snapshot = JsonSerializer.Serialize(new
        {
            arrangementId,
            code = "ARR-ESCALA",
            name = "Contrato fictício em escala",
            currency = "BRL",
            payors = payorIds.Select((payorId, p) => new
            {
                payorId,
                personId = Guid.NewGuid(),
                position = p + 1,
                share = shares[p],
                poNumber = $"PO-{p + 1:00000}",
                overrides = new
                {
                    currency = new { origin = "Arrangement", currencyCode = "BRL" },
                    invoiceLanguage = new { origin = "Arrangement", language = "pt-BR" },
                    coverLetterLanguage = new { origin = "Arrangement", language = "pt-BR" },
                    discount = (p + 1) % 10 == 0 ? new { origin = "Payor", percent = (decimal?)20m } : new { origin = "Arrangement", percent = (decimal?)10m },
                },
                invoiceContacts = new[] { new { contactId = Guid.NewGuid(), primary = true, personId = Guid.NewGuid() }, new { contactId = Guid.NewGuid(), primary = false, personId = Guid.NewGuid() } },
            }),
            discounts = new[] { new { discountId = Guid.NewGuid(), label = "Desconto contratual", kind = "Percentage", percent = 10m, @base = "Gross", order = 1, itemised = false } },
            coverage = Enumerable.Range(0, Sections).Select(_ => new { matterId = Guid.NewGuid(), itemKind = "Fees", fromMonth = "2026-01-01", toMonth = (string?)null, percent = (decimal?)null }),
        });
        var professionals = Enumerable.Range(0, 40).Select(_ => Guid.NewGuid()).ToList();
        var categories = new[] { Guid.NewGuid(), Guid.NewGuid() }; // one per Professional, so the rows stay one per Professional and rate

        await using var scope = api.Services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var prebill = Prebill.Generate(990001, arrangementId, clientId, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), "Fees", "BRL", null, null, snapshot,
            "prebill-math/2", null, null, "ana.admin", now);
        var sections = new List<PrebillMatter>();
        var amounts = new List<PrebillDraftPayorAmount>();
        for (var m = 0; m < Sections; m++)
        {
            var matterId = Guid.NewGuid();
            var gross = 1000m + (m * 7.31m);
            var discount = Math.Round(gross * 0.1m, 2, MidpointRounding.AwayFromZero);
            sections.Add(PrebillMatter.Create(prebill.Id, matterId, m + 1, gross, discount, 0m, LinesPerSection, LinesPerSection * 60, now));
            db.PrebillDiscounts.Add(PrebillDiscount.Create(prebill.Id, new PrebillDraftDiscount(matterId, null, "arrangement", null, "Desconto contratual", 10m, gross, discount, false, 1), now));
            for (var p = 9; p < Payors; p += 10)
            {
                var part = Math.Round(gross * shares[p] / 100m, 2, MidpointRounding.AwayFromZero);
                db.PrebillDiscounts.Add(PrebillDiscount.Create(prebill.Id,
                    new PrebillDraftDiscount(matterId, payorIds[p], "payor", null, "Payor", 20m, part, Math.Round(part * 0.2m, 2, MidpointRounding.AwayFromZero), false, 2), now));
            }

            var groups = new Dictionary<PrebillGroupKey, (int Lines, decimal Value)>();
            for (var l = 0; l < LinesPerSection; l++)
            {
                var rate = l % 2 == 0 ? 400m : 350m;
                var billedAs = professionals[(m + l) % professionals.Count];
                db.PrebillLines.Add(PrebillLine.Create(prebill.Id, m + 1, l + 1, new PrebillDraftLine(
                    PrebillLineKind.Time, Guid.NewGuid(), matterId, new DateOnly(2026, 10, 1 + (l % 28)), rate, Minutes: 60, Rate: rate, RateCurrency: "BRL",
                    BilledAsId: billedAs, CategoryId: categories[(m + l) % professionals.Count % 2], ReviewState: ScaleReviewState(l), WorkedMinutes: 75,
                    WorkedById: billedAs, ActivityTypeId: ScaleActivityTypes[l % 2], ProductiveMinutes: 45 + (l % 3 * 15)), now));
                var key = new PrebillGroupKey(matterId, billedAs, rate, null, "BRL", 1m, new DateOnly(2026, 10, 1), null);
                var sum = groups.GetValueOrDefault(key);
                groups[key] = (sum.Lines + 1, sum.Value + rate);
            }

            // Its rounding groups, as emission stores them (the Professionals tab reads these, spec §4).
            db.PrebillGroups.AddRange(groups.Select(g => PrebillGroup.Create(prebill.Id, m + 1, new StoredGroup(g.Key, g.Value.Lines, g.Value.Lines * 60, g.Value.Value), g.Value.Value, now)));
        }

        // One amount row per Payor: the totals are what matters here (each Matter's split is computed on read).
        for (var p = 0; p < Payors; p++)
        {
            amounts.Add(new PrebillDraftPayorAmount(payorIds[p], p + 1, sections[0].MatterId, "Fees", 3000m + p, 300m));
        }

        prebill.Totals(sections, Sections * LinesPerSection, Sections * LinesPerSection * 60);
        db.Prebills.Add(prebill);
        db.PrebillMatters.AddRange(sections);
        db.PrebillPayorTotals.AddRange(PrebillPayorTotal.Of(prebill.Id, amounts, PrebillSnapshot.Payors(snapshot), now));
        for (var e = 0; e < Events; e++)
        {
            db.PrebillEvents.Add(PrebillEvent.Record(prebill.Id, PrebillEventKind.ValuesChanged, "ana.admin", now.AddSeconds(e / 3), 1, null, """{"lines":2,"before":-40.00,"after":-55.10}"""));
        }

        await db.SaveChangesAsync(ct);
        await ProfessionalTotalWrites.RebuildAsync(db, prebill.Id, ct); // as generation stores them (ux-v2 §3.1)
        return prebill.Id;
    }
}
