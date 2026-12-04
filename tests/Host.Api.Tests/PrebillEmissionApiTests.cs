using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Jobs.Application;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Messaging.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Pre-bill emission for the hourly and fixed-by-instalments methods (docs/specs/prebill-emission.md §3.4-3.9, plan step 7) with the
/// platform's generator: valued lines, rounding groups, discounts and Payor splits by the money function, the snapshot, Billing Issues
/// collected in one pass (missing rate, method not available, the hold setting, instalments needing approval), fixed-fee instalments
/// with the time they consume, and "values changed since generated". Synthetic data only: table PAD (BRL), Professionals CF (SR,
/// 400,00/h) and ES (EST, no rate), Client Empresa Fictícia, Matters M1, M2, M3. October 2026, batch up to 31/10/2026.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillEmissionApiTests(DatabaseFixture database)
{
    [Fact(Timeout = 180_000)]
    public async Task Hourly_time_is_valued_discounted_split_between_Payors_and_kept_against_later_changes()
    {
        var s = await SetupAsync("pe_hourly");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // Example 1 with Payors: M1's arrangement, standard discount 10%, Payors 50/50; CF records 3 × 60 min at 400,00.
        var holding = await Id(s.Api.PostAsJsonAsync("/api/persons", new { kind = "Company", name = "Fictícia Holding S.A.", taxId = "45.997.418/0001-53" }, ct), ct);
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var owner = (string)arrangement["payors"]![0]!["personId"]!;
        arrangement = await PutAsync(s.Api, arrangement, [new { label = "Desconto contratual", kind = "Percentage", value = 10m }],
            [new { personId = owner, share = 50m }, new { personId = holding, share = 50m }], ct).OkAsync(ct);
        var entries = new List<string>();
        foreach (var day in new[] { "2026-10-05", "2026-10-06", "2026-10-07" })
        {
            entries.Add(await s.EntryAsync(s.M1, s.Cf, day, 60));
        }

        await s.BatchAsync(new { arrangementIds = new[] { (string)arrangement["id"]! }, feesTo = "2026-10-31" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement["id"]}", ct))!["items"]![0]!;
        var page = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}", ct))!;
        Assert.Equal((1200.00m, 120.00m, 1080.00m), ((decimal)page["totals"]!["feesGross"]!, (decimal)page["totals"]!["discounts"]!, (decimal)page["totals"]!["total"]!));
        Assert.Equal("prebill-math/3", (string)page["engineVersion"]!);
        var section = await SectionAsync(s.Api, (string)row["id"]!, ct);
        var discount = section["discountLines"]!.AsArray().Single()!;
        Assert.Equal(("Desconto contratual", 10m, 120.00m), ((string)discount["label"]!, (decimal)discount["percent"]!, (decimal)discount["amount"]!));
        var payors = section["payors"]!["items"]!.AsArray();
        Assert.Equal([(600.00m, 60.00m), (600.00m, 60.00m)], payors.Select(p => ((decimal)p!["gross"]!, (decimal)p["discounts"]!)));
        await AssertSplitOnReadAsync(s, (string)row["id"]!, ct);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.All(lines, l => Assert.Equal(("Time", 400m, 400.00m, 60), ((string)l!["kind"]!, (decimal)l["rate"]!, (decimal)l["value"]!, (int)l["minutes"]!)));
        Assert.Equal(entries.Order(), lines.Select(l => (string)l!["sourceId"]!).Order());
        // Read from the entry and the Professional for the page (ADR-0055 §2), never copied onto the line.
        Assert.All(lines, l => Assert.Equal(("Pesquisa fictícia", "Pesquisa"), ((string)l!["narrative"]!, (string)l["activityType"]!)));
        Assert.All(lines, l => Assert.EndsWith("Fictício", (string)l!["billedAs"]!, StringComparison.Ordinal));

        // Exports (ADR-0048): the Pre-bill as the list shows it, and its lines in the page's order with their texts.
        var listCsv = (await s.Api.ExportStringAsync("prebills", $"arrangementId={arrangement["id"]}", ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith(ExportClient.Headers("number", "state", "client_code", "client_name", "arrangement_code"), listCsv[0], StringComparison.Ordinal);
        Assert.Equal(2, listCsv.Length);
        var linesCsv = (await s.Api.ExportStringAsync("prebill-lines", $"prebillId={row["id"]}", ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith(ExportClient.Headers("prebill_number", "matter_code", "matter_title", "day", "kind", "billed_as", "activity_type", "narrative"), linesCsv[0], StringComparison.Ordinal);
        Assert.Equal(lines.Count + 1, linesCsv.Length);
        Assert.All(linesCsv.Skip(1), l => Assert.Contains("\"Pesquisa fictícia\"", l, StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Api.PostAsJsonAsync("/api/exports", new { list = "prebill-lines", query = "" }, ct)).StatusCode);
        Assert.Equal(10m, (decimal)page["snapshot"]!["discounts"]![0]!["percent"]!);

        // Example 12: the arrangement's discount becomes 15%; the Pre-bill keeps the terms it was generated with.
        arrangement = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        await PutAsync(s.Api, arrangement, [new { label = "Desconto contratual", kind = "Percentage", value = 15m }],
            [new { personId = owner, share = 50m }, new { personId = holding, share = 50m }], ct).OkAsync(ct);

        // Example 15: PAD's rate drops to 360,00; the lines keep 400,00 and the header says how much the values changed.
        var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
        await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}/versions/2026-01", new { version = (int)table["version"]!, rates = new[] { new { categoryId = s.Sr, rate = 360m } } }, ct).OkAsync(ct);
        await s.DrainValuationsAsync();
        page = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}", ct))!;
        Assert.Equal((true, -120.00m, 1080.00m, 10m), ((bool)page["valuesChanged"]!, (decimal)page["valuesChangedBy"]!, (decimal)page["totals"]!["total"]!, (decimal)page["snapshot"]!["discounts"]![0]!["percent"]!));
        Assert.Contains((await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/history", ct))!["items"]!.AsArray(), e => (string)e!["kind"]! == "ValuesChanged");
    }

    [Fact(Timeout = 180_000)]
    public async Task A_Payor_with_its_own_discount_gets_it_instead_of_the_arrangements_on_its_part()
    {
        // Example 5: Payors 60/40, the holding with its own discount 20%, the arrangement's standard 10%, gross 1.000,00.
        var s = await SetupAsync("pe_payor");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var holding = await Id(s.Api.PostAsJsonAsync("/api/persons", new { kind = "Company", name = "Fictícia Holding S.A.", taxId = "45.997.418/0001-53" }, ct), ct);
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var owner = (string)arrangement["payors"]![0]!["personId"]!;
        await PutAsync(s.Api, arrangement, [new { label = "Desconto contratual", kind = "Percentage", value = 10m }],
            [new { personId = owner, share = 60m }, (object)new { personId = holding, share = 40m, overrides = new { discount = 20m } }], ct).OkAsync(ct);
        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 150); // 2h30 at 400,00

        await s.BatchAsync(new { arrangementIds = new[] { (string)arrangement["id"]! }, feesTo = "2026-10-31" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement["id"]}", ct))!["items"]![0]!;
        var page = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}", ct))!;
        Assert.Equal((1000.00m, 140.00m), ((decimal)page["totals"]!["feesGross"]!, (decimal)page["totals"]!["discounts"]!));
        // Each Matter's split over its Payors is computed on read (prebill-review §3.8.1), the same as emission stored it.
        var section = await SectionAsync(s.Api, (string)row["id"]!, ct);
        Assert.Equal([(600.00m, 60.00m), (400.00m, 80.00m)],
            section["payors"]!["items"]!.AsArray().Select(p => ((decimal)p!["gross"]!, (decimal)p["discounts"]!)));
        Assert.Equal("Payor", (string)section["payors"]!["items"]![1]!["discountLines"]![0]!["source"]!, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(20m, (decimal)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/payors/2", ct))!["terms"]!["overrides"]!["discount"]!["percent"]!);
        var totals = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/payors?sort=net&dir=desc", ct))!["items"]!.AsArray();
        Assert.Equal([(1, 540.00m), (2, 320.00m)], totals.Select(t => ((int)t!["position"]!, (decimal)t["net"]!)));
        var payorMatters = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/payors/2/matters", ct))!["items"]!.AsArray();
        Assert.Equal((400.00m, 80.00m, 320.00m), ((decimal)payorMatters[0]!["gross"]!, (decimal)payorMatters[0]!["discounts"]!, (decimal)payorMatters[0]!["net"]!));
        await AssertSplitOnReadAsync(s, (string)row["id"]!, ct);

        // As the migration leaves a Pre-bill generated before it (§8 step 3): its Payor × Matter rows stored, its Payor totals marked
        // so and without Person, share or own discount. The after-migration step takes those from the snapshot (never the arrangement,
        // here changed since), then deletes the rows the split on read reproduces; a row it doesn't keeps every row of that Pre-bill,
        // which its pages go on showing, and raises the Billing Issue payor-split-mismatch, without stopping the other Pre-bills.
        var prebillId = Guid.Parse((string)row["id"]!);
        async Task StoreAsync(decimal holdingGross)
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var matter = await db.PrebillMatters.AsNoTracking().SingleAsync(m => m.PrebillId == prebillId, ct);
            foreach (var t in await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == prebillId).ToListAsync(ct))
            {
                db.PrebillPayorAmounts.Add(PrebillPayorAmount.Create(prebillId,
                    new PrebillDraftPayorAmount(t.PayorId, t.PayorPosition, matter.MatterId, "Fees", t.PayorPosition == 2 ? holdingGross : t.Gross, t.Discounts), DateTimeOffset.UtcNow));
            }

            await db.SaveChangesAsync(ct);
            await db.PrebillPayorTotals.Where(t => t.PrebillId == prebillId).ExecuteUpdateAsync(u => u
                .SetProperty(t => t.SplitStored, true).SetProperty(t => t.Share, (decimal?)null).SetProperty(t => t.OwnDiscountPercent, (decimal?)null)
                .SetProperty(t => t.PersonId, (Guid?)null), ct);
        }

        async Task<int> RetireAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await PrebillPayorAmountRetirement.RunAsync(db, ct);
            return await db.PrebillPayorAmounts.CountAsync(a => a.PrebillId == prebillId, ct);
        }

        await PutAsync(s.Api, (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!, [],
            [new { personId = owner, share = 50m }, new { personId = holding, share = 50m }], ct).OkAsync(ct); // the arrangement moves on
        await StoreAsync(400.00m);
        Assert.Equal(0, await RetireAsync());
        var restored = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/payors", ct))!["items"]!.AsArray();
        Assert.Equal([(60m, (decimal?)null, owner), (40m, 20m, holding)],
            restored.Select(p => ((decimal)p!["share"]!, (decimal?)p["ownDiscountPercent"], (string)p["personId"]!)));
        Assert.Empty((await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=payor-split-mismatch", ct))!["items"]!.AsArray());

        await StoreAsync(400.01m);
        Assert.Equal(2, await RetireAsync());
        Assert.Single((await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=payor-split-mismatch", ct))!["items"]!.AsArray());
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var stored = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issues.AsNoTracking().SingleAsync(i => i.Code == "payor-split-mismatch", ct);
            Assert.Contains($"\"prebill\":{(long)row["number"]!}", stored.Detail, StringComparison.Ordinal);
        }
        Assert.Equal(2, await RetireAsync()); // again: the same issue, the rows kept
        Assert.Single((await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=payor-split-mismatch", ct))!["items"]!.AsArray());
        // While the rows are there, the pages read them: the holding's 400,01 as stored, not the 400,00 the split gives.
        Assert.Equal(400.01m, (decimal)(await SectionAsync(s.Api, (string)row["id"]!, ct))["payors"]!["items"]![1]!["gross"]!);
        Assert.Equal(400.01m, (decimal)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/payors/2/matters", ct))!["items"]![0]!["gross"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task A_revaluation_committed_while_a_unit_commits_still_marks_its_Pre_bill()
    {
        var s = await SetupAsync("pe_race");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var arrangement = (string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!;
        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        await s.DrainValuationsAsync();

        // While the unit is about to commit, PAD's rate drops to 360,00 and the worker revalues: it waits for the unit's claim, then
        // finds the committed Pre-bill and marks it.
        Task? revaluation = null;
        PrebillUnitRunner.BeforeCommitForTests = async () =>
        {
            PrebillUnitRunner.BeforeCommitForTests = null;
            var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
            await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}/versions/2026-01", new { version = (int)table["version"]!, rates = new[] { new { categoryId = s.Sr, rate = 360m } } }, ct).OkAsync(ct);
            revaluation = Task.Run(s.DrainValuationsAsync, ct);
            await Task.Delay(1000, ct); // the worker is now waiting on the claim
            Assert.False(revaluation.IsCompleted);
        };
        try
        {
            await s.BatchAsync(new { arrangementIds = new[] { arrangement }, feesTo = "2026-10-31" });
        }
        finally
        {
            PrebillUnitRunner.BeforeCommitForTests = null;
        }

        await revaluation!;
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement}", ct))!["items"]![0]!;
        var page = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}", ct))!;
        Assert.Equal((400.00m, true, -40.00m), ((decimal)page["totals"]!["total"]!, (bool)page["valuesChanged"]!, (decimal)page["valuesChangedBy"]!));
    }

    [Fact(Timeout = 180_000)]
    public async Task A_revaluation_waits_for_a_unit_holding_its_arrangement_even_before_any_claim_exists()
    {
        var s = await SetupAsync("pe_lock");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var arrangement = Guid.Parse((string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!);
        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        await s.DrainValuationsAsync();

        // A unit's transaction holds the arrangement's row (no claim row anywhere); the rate changes; the worker must wait for it.
        await using var unit = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = unit.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Arrangements.Where(a => a.Id == arrangement).ExecuteUpdateAsync(u => u.SetProperty(a => a.UpdatedAt, a => a.UpdatedAt), ct);
            var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
            await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}/versions/2026-01", new { version = (int)table["version"]!, rates = new[] { new { categoryId = s.Sr, rate = 360m } } }, ct).OkAsync(ct);
            var revaluation = Task.Run(s.DrainValuationsAsync, ct);
            await Task.Delay(1000, ct);
            Assert.False(revaluation.IsCompleted);
            await transaction.CommitAsync(ct);
            await revaluation.WaitAsync(TimeSpan.FromSeconds(60), ct);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task Values_changed_stays_while_other_lines_differ_even_when_the_differences_add_up_to_zero()
    {
        var s = await SetupAsync("pe_flag");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var adv = await Id(s.Api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct), ct);
        var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
        async Task RatesAsync(decimal sr, decimal est, decimal advogado)
        {
            table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
            await s.Api.PutAsJsonAsync($"/api/rate-tables/{s.Table}/versions/2026-01", new
            {
                version = (int)table["version"]!,
                rates = new[] { new { categoryId = s.Sr, rate = sr }, new { categoryId = s.Est, rate = est }, new { categoryId = adv, rate = advogado } },
            }, ct).OkAsync(ct);
            await s.DrainValuationsAsync();
        }

        await RatesAsync(400m, 200m, 300m);
        var av = await Id(s.Api.PostAsJsonAsync("/api/professionals", new
        {
            personId = await Id(s.Api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Antônio Fictício", taxId = "39053344705" }, ct), ct),
            initials = "AV",
            startedOn = "2024-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(s.Api), practiceGroupId = await StaffReferences.PracticeGroupAsync(s.Api), categoryId = adv, partner = false, dailyHours = 8m },
        }, ct), ct);
        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        await s.EntryAsync(s.M1, s.Es, "2026-10-05", 60);
        await s.EntryAsync(s.M1, av, "2026-10-05", 60);
        var arrangement = (string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!;
        await s.BatchAsync(new { arrangementIds = new[] { arrangement }, feesTo = "2026-10-31" });
        var id = (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement}", ct))!["items"]![0]!["id"]!;
        async Task<(bool, decimal?)> FlagAsync()
        {
            var page = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}", ct))!;
            return ((bool)page["valuesChanged"]!, (decimal?)page["valuesChangedBy"]);
        }

        await RatesAsync(440m, 160m, 310m); // +40, −40, +10
        Assert.Equal((true, 10.00m), await FlagAsync());
        await RatesAsync(440m, 160m, 300m); // AV's line matches again; CF's and ES's still differ, adding up to 0,00
        Assert.Equal((true, 0.00m), await FlagAsync());
        await RatesAsync(400m, 200m, 300m); // every line matches again
        Assert.Equal((false, (decimal?)null), await FlagAsync());
    }

    [Fact(Timeout = 180_000)]
    public async Task A_Matter_discount_that_changes_between_the_months_billed_applies_per_month()
    {
        var s = await SetupAsync("pe_matter_discount");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var rows = arrangement["coverage"]!.AsArray().SelectMany(c => (string)c!["itemKind"]! == "Fees"
            ? new object[]
            {
                new { matterId = (string)c["matterId"]!, itemKind = "Fees", fromMonth = (string)c["fromMonth"]!, toMonth = (string?)"2026-09-01", matterDiscountPercent = (decimal?)10m },
                new { matterId = (string)c["matterId"]!, itemKind = "Fees", fromMonth = (string)"2026-10-01", toMonth = (string?)c["toMonth"], matterDiscountPercent = (decimal?)5m },
            }
            : [new { matterId = (string)c["matterId"]!, itemKind = (string)c["itemKind"]!, fromMonth = (string)c["fromMonth"]!, toMonth = (string?)c["toMonth"], matterDiscountPercent = (decimal?)null }]).ToList();
        await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/coverage", new { version = (int)arrangement["version"]!, coverage = rows }, ct).OkAsync(ct);
        await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 60);
        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);

        // Owner decision 7C: September's time takes September's Matter discount, October's takes October's (spec §3.6 step 3).
        var batch = await s.BatchAsync(new { arrangementIds = new[] { (string)arrangement["id"]! }, feesTo = "2026-10-31" });
        Assert.Empty((await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch}", ct))!["items"]!.AsArray());
        var id = (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement["id"]}", ct))!["items"]![0]!["id"]!;
        var page = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{id}", ct))!;
        Assert.Equal((800.00m, 60.00m, 740.00m), ((decimal)page["totals"]!["feesGross"]!, (decimal)page["totals"]!["discounts"]!, (decimal)page["totals"]!["total"]!));
        Assert.Equal(
            [("2026-09-01", 10m, 400.00m, 40.00m), ("2026-10-01", 5m, 400.00m, 20.00m)],
            (await SectionAsync(s.Api, id, ct))["discountLines"]!.AsArray().Select(d => ((string)d!["month"]!, (decimal)d["percent"]!, (decimal)d["base"]!, (decimal)d["amount"]!)));
    }

    [Fact(Timeout = 180_000)]
    public async Task Billing_stopped_for_fees_bills_nothing_and_leaves_the_entries_unbilled()
    {
        var s = await SetupAsync("pe_stopped");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // billing-arrangements.md §4.4: M1's fees are stopped with a reason; its October entry is not billed and stays Unbilled.
        var entry = await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        object Body(object stopped) => new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            billingStopped = stopped,
        };
        var refused = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", Body(new { fees = "" }), ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("reason-required", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", Body(new { fees = "Contrato suspenso" }), ct).OkAsync(ct);
        Assert.Equal(("Contrato suspenso", false), ((string)arrangement["billingStopped"]!["fees"]!, (bool)arrangement["billingStoppedFromPreload"]!));

        // The list filters by it, and the export says which kinds are stopped.
        var listed = (await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-arrangements?f=billingStopped:eq:true", ct))!["items"]!.AsArray();
        Assert.Equal((string)arrangement["id"]!, (string)Assert.Single(listed)!["id"]!);
        var csv = (await s.Api.ExportStringAsync("billing-arrangements", "f=billingStopped:eq:true", ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains(ExportClient.H("billing_stopped_fees"), csv[0], StringComparison.Ordinal);

        var batch = await s.BatchAsync(new { arrangementIds = new[] { (string)arrangement["id"]! }, feesTo = "2026-10-31" });
        var unit = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}/units", ct))!["items"]![0]!;
        Assert.Equal("billing-stopped", (string?)unit["note"]);
        Assert.Empty((await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement["id"]}", ct))!["items"]!.AsArray());
        Assert.Equal("Unbilled", (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}", ct))!["billingStatus"]!);

        // Restarted: the next batch bills it.
        arrangement = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", Body(new { }), ct).OkAsync(ct);
        Assert.Null(arrangement["billingStopped"]!["fees"]);
        await s.BatchAsync(new { arrangementIds = new[] { (string)arrangement["id"]! }, feesTo = "2026-10-31" });
        Assert.Single((await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement["id"]}", ct))!["items"]!.AsArray());
    }

    [Fact(Timeout = 180_000)]
    public async Task A_placeholder_currency_from_the_Preload_is_never_billed_until_a_User_confirms_it()
    {
        var s = await SetupAsync("pe_currency");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var id = Guid.Parse((string)arrangement["id"]!);

        // The Pre-load kept the firm's default for a legacy currency with no ISO code (billing-methods-m3b.md §6.1): flagged.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            Assert.True((await db.Arrangements.SingleAsync(a => a.Id == id, ct)).MarkCurrencyUnconfirmed());
            await db.SaveChangesAsync(ct);
        }

        // An unrelated save keeps the flag (BRL is "kept", so the save is valid, but it confirms nothing).
        arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        arrangement = await s.Api.PutPayorsAsync(arrangement, [.. arrangement["payors"]!.AsArray().Select(p => (object)new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! })], ct).OkAsync(ct);
        Assert.Equal("Unconfirmed", (string)arrangement["currencyCheck"]!);

        // Emission refuses it: Billing Issue currency-not-iso, no Pre-bill.
        var batch = await s.BatchAsync(new { arrangementIds = new[] { id.ToString() }, feesTo = "2026-10-31" });
        var issues = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch}", ct))!["items"]!.AsArray();
        Assert.Contains(issues, i => (string)i!["code"]! == "currency-not-iso" && (string)i["arrangement"]!["id"]! == id.ToString());
        Assert.Equal(0, (int?)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", ct))!["outcomes"]!["Generated"] ?? 0);

        // "Confirmar moeda" clears it; then the Rate Table its Matter uses is the one flagged, which blocks it in turn until confirmed.
        var confirmed = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{id}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            confirmCurrency = true,
        }, ct).OkAsync(ct);
        Assert.Equal("Confirmed", (string)confirmed["currencyCheck"]!);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            (await db.RateTables.SingleAsync(t => t.Id == Guid.Parse(s.Table), ct)).MarkCurrencyUnconfirmed();
            await db.SaveChangesAsync(ct);
        }

        batch = await s.BatchAsync(new { arrangementIds = new[] { id.ToString() }, feesTo = "2026-10-31" });
        issues = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch}", ct))!["items"]!.AsArray();
        Assert.Contains(issues, i => (string)i!["code"]! == "currency-not-iso");
        var table = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{s.Table}", ct))!;
        Assert.Equal("Unconfirmed", (string)table["currencyCheck"]!);
        await s.Api.PostAsJsonAsync($"/api/rate-tables/{s.Table}/confirm-currency", new { version = (int)table["version"]!, currency = "BRL" }, ct).OkAsync(ct);

        batch = await s.BatchAsync(new { arrangementIds = new[] { id.ToString() }, feesTo = "2026-10-31" });
        Assert.Equal(1, (int)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", ct))!["outcomes"]!["Generated"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task The_Pre_bill_freezes_its_arrangements_billing_office_and_one_without_an_office_is_refused()
    {
        var s = await SetupAsync("pe_office");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var id = Guid.Parse((string)arrangement["id"]!);
        var office = Guid.Parse((string)arrangement["billingOffice"]!["id"]!);

        // An arrangement that lost its office behind the status it shows (a defensive guard, BA §1): Billing Issue no-billing-office.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.BillingOfficeId, (Guid?)null), ct);
        }

        var batch = await s.BatchAsync(new { arrangementIds = new[] { id.ToString() }, feesTo = "2026-10-31" });
        var issues = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch}", ct))!["items"]!.AsArray();
        Assert.Contains(issues, i => (string)i!["code"]! == "no-billing-office" && (string)i["arrangement"]!["id"]! == id.ToString());
        Assert.Equal(0, (int?)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", ct))!["outcomes"]!["Generated"] ?? 0);

        // With its office back, the Pre-bill freezes it: a later change of the arrangement's office doesn't move it.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.BillingOfficeId, office), ct);
        }

        await s.BatchAsync(new { arrangementIds = new[] { id.ToString() }, feesTo = "2026-10-31" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!;
        Assert.Equal(office.ToString(), (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}", ct))!["billingOfficeId"]!);
        var other = (string)(await s.Api.PostAsJsonAsync("/api/reference-lists/offices", new { code = "TST-RJ", name = "Unidade RJ de teste" }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{id}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            billingOfficeId = other,
        }, ct).OkAsync(ct);
        Assert.Equal(office.ToString(), (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}", ct))!["billingOfficeId"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task Billing_Issues_are_collected_per_arrangement_and_never_stop_the_others()
    {
        var s = await SetupAsync("pe_issues");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // M1: CF's time, generated. M2: ES's time, whose Category has no rate (example 9). M3: a minimum fee corrected by an index with no
        // base date to correct from (fixed-fee-incomplete; corrections bill since billing-methods-m3b.md step 5).
        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        await s.EntryAsync(s.M2, s.Es, "2026-10-05", 30);
        await s.EntryAsync(s.M2, s.Es, "2026-10-06", 30);
        await s.EntryAsync(s.M3, s.Cf, "2026-10-05", 60);
        var m3 = await s.Api.OwnArrangementAsync(s.M3, ct);
        var corrected = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{m3["id"]}", new
        {
            version = (int)m3["version"]!,
            name = (string)m3["name"]!,
            feeTypeId = corrected,
            currency = "BRL",
            invoiceLanguage = (string)m3["invoiceLanguage"]!,
            payors = m3["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-09-01", correction = "Index", correctionIndex = "IPCA" },
        }, ct).OkAsync(ct);

        // Example 11: M3's time valued on a USD table under the BRL arrangement. Every cause is collected: M3 gets both Issues.
        var usd = await Id(s.Api.PostAsJsonAsync("/api/rate-tables", new { code = "USD", name = "Dólar", currency = "USD", effectiveFrom = "2026-01-01" }, ct), ct);
        var usdTable = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{usd}", ct))!;
        await s.Api.PutAsJsonAsync($"/api/rate-tables/{usd}/versions/2026-01", new { version = (int)usdTable["version"]!, rates = new[] { new { categoryId = s.Sr, rate = 100m } } }, ct).OkAsync(ct);
        var m3Terms = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/matters/{s.M3}/rate-terms", ct))!["terms"]!.AsArray().Single()!;
        await s.Api.PutAsJsonAsync($"/api/matters/{s.M3}/rate-terms", new
        {
            terms = new[] { new { id = (string)m3Terms["id"]!, version = (int)m3Terms["version"]!, effectiveFrom = (string)m3Terms["effectiveFrom"]!, rateTableId = usd, inheritParentRules = true } },
        }, ct).OkAsync(ct);
        await s.DrainValuationsAsync();

        var batch = await s.BatchAsync(new { clientIds = new[] { s.Client }, feesTo = "2026-10-31" });
        var issues = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch}", ct))!["items"]!.AsArray();
        Assert.Contains(issues, i => (string)i!["code"]! == "missing-rate" && (string)i["matter"]!["id"]! == s.M2 && (int)i["items"]! == 2);
        Assert.Contains(issues, i => (string)i!["code"]! == "fixed-fee-incomplete" && (string)i["matter"]!["id"]! == s.M3);
        Assert.Contains(issues, i => (string)i!["code"]! == "missing-exchange-rate" && (string)i["matter"]!["id"]! == s.M3);
        var outcomes = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", ct))!["outcomes"]!;
        Assert.Equal((1, 2), ((int)outcomes["Generated"]!, (int)outcomes["BillingIssues"]!));

        // Example 8: the hold setting on, and M1's new entry still pending in Billing Review: M1 waits.
        await s.EntryAsync(s.M1, s.Cf, "2026-10-08", 60);
        var settings = (await s.Api.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        await s.Api.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object> { ["billing.holdPrebillsUntilTimeReviewed"] = true } }, ct).OkAsync(ct);
        var m1 = await s.Api.OwnArrangementAsync(s.M1, ct);
        var held = await s.BatchAsync(new { arrangementIds = new[] { (string)m1["id"]! }, feesTo = "2026-10-31" });
        var hold = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={held}", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal(("time-not-reviewed", s.M1, 1), ((string)hold["code"]!, (string)hold["matter"]!["id"]!, (int)hold["items"]!));
    }

    [Fact(Timeout = 180_000)]
    public async Task A_fixed_fee_instalment_due_in_the_period_is_billed_with_the_time_it_consumes_once_approved()
    {
        var s = await SetupAsync("pe_fixed");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // Example 6/7: M1 on FIXO, R$ 5.000,00 monthly from 09/2026, first due 05/10/2026, instalments need approval.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var fixo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "FIXO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = fixo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 5000m, periodicityMonths = 1, referenceStart = "2026-09-01", referenceEnd = "2027-08-31", firstDueDate = "2026-10-05", correction = "None", description = "Parcela mensal" },
            instalmentsNeedApproval = true,
            discounts = new[] { new { label = "Desconto contratual", kind = "Percentage", value = 10m } },
        }, ct).OkAsync(ct);
        var generated = await s.Api.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/generate", new { version = (int)arrangement["version"]! }, ct).OkAsync(ct);
        var first = generated["items"]!.AsArray().First()!;
        var september = new[] { await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 60), await s.EntryAsync(s.M1, s.Cf, "2026-09-11", 30) };
        var october = await s.EntryAsync(s.M1, s.Cf, "2026-10-12", 60); // after the instalment's reference period: stays unbilled

        // Not approved: no Pre-bill, the Issue names it.
        var batch = await s.BatchAsync(new { arrangementIds = new[] { (string)arrangement["id"]! }, feesTo = "2026-10-31" });
        var issue = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch}", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal("instalment-not-approved", (string)issue["code"]!);

        // Approved: billed on M1 at 5.000,00, September's time on it at 0,00 ("Incluído no honorário fixo"); October's time stays out.
        await s.Api.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/{first["id"]}/approve", new { version = (int)first["version"]! }, ct).OkAsync(ct);
        await s.BatchAsync(new { arrangementIds = new[] { (string)arrangement["id"]! }, feesTo = "2026-10-31" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement["id"]}", ct))!["items"]![0]!;
        Assert.Equal(4500.00m, (decimal)row["total"]!); // example 6: 5.000,00 with the standard discount 10% (500,00)
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["Instalment:5000", "TimeInFixedFee:0", "TimeInFixedFee:0"],
            lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0}").Order(StringComparer.Ordinal));
        Assert.Equal(september.Order(), lines.Where(l => (string)l!["kind"]! == "TimeInFixedFee").Select(l => (string)l!["sourceId"]!).Order());
        // Snapshot and instalment line keys are camelCase throughout.
        var instalment = JsonNode.Parse((string)lines.Single(l => (string)l!["kind"]! == "Instalment")!["instalment"]!)!.AsObject();
        Assert.Equal(["baseValue", "correctedValue", "description", "number", "reference"], instalment.Select(p => p.Key).Order(StringComparer.Ordinal));
        var snapshot = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}", ct))!["snapshot"]!;
        Assert.Equal(["baseValue", "currency", "firstDueDate", "instalmentsNeedApproval", "periodicityMonths"],
            snapshot["fixedFee"]!.AsObject().Select(p => p.Key).Order(StringComparer.Ordinal));
        Assert.True((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{september[0]}", ct))!["locked"]!);
        Assert.False((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{october}", ct))!["locked"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        Assert.Equal(InstalmentStatus.OnPrebill, (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Instalments.AsNoTracking().SingleAsync(i => i.Id == Guid.Parse((string)first["id"]!), ct)).Status);
    }

    [Fact(Timeout = 180_000)]
    public async Task A_minimum_fee_bills_each_ended_period_to_its_minimum_and_a_canceled_Pre_bill_reopens_its_periods()
    {
        var s = await SetupAsync("pe_minimum");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // billing-methods-m3.md §3.3, example 4: M1 on MINIMO, minimum R$ 1.000,00 a month from 09/2026 (plain: the greater of the hours
        // and the minimum), standard discount 10%. CF (400,00/h) records 1 h in September, 4 h in October and 1 h in November.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var minimo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-09-01", correction = "None" },
            discounts = new[] { new { label = "Desconto contratual", kind = "Percentage", value = 10m } },
        }, ct).OkAsync(ct);
        Assert.Equal(("Ready", "Plain"), ((string)arrangement["status"]!, (string)arrangement["minimum"]!["variant"]!));
        var id = (string)arrangement["id"]!;
        await s.EntryAsync(s.M1, s.Cf, "2026-09-02", 30);
        var september = await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 30); // with 02/09's 30 min: 400,00 in September
        var october = new[] { await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 120), await s.EntryAsync(s.M1, s.Cf, "2026-10-06", 120) };
        Assert.Equal(2, october.Distinct().Count());
        var november = await s.EntryAsync(s.M1, s.Cf, "2026-11-03", 60); // its period hasn't ended by 31/10: stays Unbilled

        // September: 400,00 of hours topped up to 1.000,00; October: 1.600,00, above the minimum. Fees 2.600,00, less 10%.
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!;
        Assert.Equal(2340.00m, (decimal)row["total"]!);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["MinimumAdjustment:600.00", "Time:200.00", "Time:200.00", "Time:800.00", "Time:800.00"],
            lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal));
        var adjustment = JsonNode.Parse((string)lines.Single(l => (string)l!["kind"]! == "MinimumAdjustment")!["instalment"]!)!;
        Assert.Equal(("2026-09-01/2026-09-30", "Plain"), ((string)adjustment["period"]!, (string)adjustment["variant"]!));
        Assert.True((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{september}", ct))!["locked"]!);
        Assert.False((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{november}", ct))!["locked"]!);
        async Task<string[]> PeriodsAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            return [.. (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().BillingPeriods.AsNoTracking()
                .Where(p => p.ArrangementId == Guid.Parse(id)).OrderBy(p => p.FromMonth).ToListAsync(ct))
                .Select(p => $"{p.FromMonth:yyyy-MM} {p.State} {p.BilledAmount:0.00}")];
        }

        Assert.Equal(["2026-09 OnPrebill 1000.00", "2026-10 OnPrebill 1600.00"], await PeriodsAsync());

        // A second batch bills nothing more: both periods are on the Pre-bill, November's hasn't ended.
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        Assert.Single((await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray());

        // Canceling the Pre-bill reopens its periods; the next batch bills them again, the same way.
        await s.Api.PostAsJsonAsync($"/api/prebills/{row["id"]}/cancel", new { version = (int)row["version"]!, reason = "Período errado" }, ct).OkAsync(ct);
        Assert.Equal(["2026-09 Open ", "2026-10 Open "], await PeriodsAsync());
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        var again = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray().Single(p => (string)p!["state"]! == "InReview")!;
        Assert.Equal(2340.00m, (decimal)again["total"]!);
        Assert.Equal(5, (int)again["lines"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task A_per_invoice_cap_carries_the_excess_draws_it_later_even_without_time_and_a_cancel_gives_it_back()
    {
        var s = await SetupAsync("pe_cap_invoice");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // billing-methods-m3.md §5 example 7 at 400,00/h: M1 on HORA-LF, per-invoice cap 1.000,00. September 3,5 h = 1.400,00 → 1.000,00,
        // 400,00 carried; October 2 h = 800,00 → 800,00 + 200,00 drawn, 200,00 carried; November no time → 200,00 drawn.
        var id = await CapArrangementAsync(s, "HORA-LF", new { invoiceAmount = 1000m }, ct);
        await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 210);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-09-01", feesTo = "2026-09-30" });
        var september = await LatestAsync(s, id, ct);
        Assert.Equal(1000.00m, (decimal)september["total"]!);
        Assert.Equal(["InvoiceCapExcess:-400.00", "Time:1400.00"], await LineKindsAsync(s, september, ct));
        Assert.Equal((0m, 400.00m), await CapStateAsync(s, id, ct));

        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 120);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-10-01", feesTo = "2026-10-31" });
        var october = await LatestAsync(s, id, ct);
        Assert.Equal(1000.00m, (decimal)october["total"]!);
        Assert.Equal(["CarriedBalanceDraw:200.00", "Time:800.00"], await LineKindsAsync(s, october, ct));
        Assert.Equal((0m, 200.00m), await CapStateAsync(s, id, ct));

        // No time in November: the arrangement still gets a unit and a Pre-bill drawing what is left, on its lead Matter.
        await s.BatchAsync(new { all = true, feesFrom = "2026-11-01", feesTo = "2026-11-30" });
        var november = await LatestAsync(s, id, ct);
        Assert.Equal(200.00m, (decimal)november["total"]!);
        Assert.Equal(["CarriedBalanceDraw:200.00"], await LineKindsAsync(s, november, ct));
        Assert.Equal((0m, 0m), await CapStateAsync(s, id, ct));

        // Cancelling October's Pre-bill gives back its draw (and its entries): 200,00 carried again, written as a reversing ledger row.
        await s.Api.PostAsJsonAsync($"/api/prebills/{october["id"]}/cancel", new { version = (int)october["version"]!, reason = "Revisar" }, ct).OkAsync(ct);
        Assert.Equal((0m, 200.00m), await CapStateAsync(s, id, ct));
        var ledger = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{id}/cap-ledger", ct))!["items"]!.AsArray();
        Assert.Equal(["Carry:400.00", "Draw:-200.00", "Draw:-200.00", "Draw:200.00"],
            ledger.Reverse().Select(e => $"{(string)e!["kind"]!}:{(decimal)e["amount"]!:0.00}"));
    }

    [Fact(Timeout = 180_000)]
    public async Task An_overall_cap_cuts_to_what_is_left_reserves_it_and_once_exhausted_raises_an_Issue_or_bills_at_zero()
    {
        var s = await SetupAsync("pe_cap_overall");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // Example 6 at 400,00/h: M1 on HORA-LG, cap 5.000,00 with 4.500,00 consumed before; a standard discount of 10%. September 2 h on M1
        // and 1 h on M2 (covered by the same arrangement) = 1.200,00 → cut 700,00 spread by fees (466,67 / 233,33), 500,00 billed and
        // reserved, less 10%.
        var id = await CapArrangementAsync(s, "HORA-LG", new { overallAmount = 5000m, openingConsumed = 4500m }, ct, discount: 10m, alsoM2: true);
        await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 120);
        await s.EntryAsync(s.M2, s.Cf, "2026-09-11", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-09-01", feesTo = "2026-09-30" });
        var september = await LatestAsync(s, id, ct);
        var page = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{september["id"]}", ct))!;
        Assert.Equal((500.00m, 50.00m, 450.00m), ((decimal)page["totals"]!["feesGross"]!, (decimal)page["totals"]!["discounts"]!, (decimal)page["totals"]!["total"]!));
        Assert.Equal(["OverallCapExcess:-233.33", "OverallCapExcess:-466.67", "Time:400.00", "Time:800.00"], await LineKindsAsync(s, september, ct));
        Assert.Equal((500.00m, 0m), await CapStateAsync(s, id, ct));

        // Nothing left: the next batch raises cap-exhausted and leaves October's entry Unbilled.
        var entry = await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        var batch = await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-10-01", feesTo = "2026-10-31" });
        Assert.Equal(["cap-exhausted"],
            (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch}", ct))!["items"]!.AsArray().Select(i => (string)i!["code"]!).ToArray());
        Assert.False((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}", ct))!["locked"]!);

        // The Tenant bills an exhausted cap (SISJURI EMIPREFATLIMTOTALEXCEDIDO = S): a Pre-bill at 0,00 that bills the entry, reserving nothing.
        var settings = (await s.Api.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        await s.Api.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object> { ["billing.billWhenCapExhausted"] = true } }, ct).OkAsync(ct);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-10-01", feesTo = "2026-10-31" });
        var october = await LatestAsync(s, id, ct);
        Assert.Equal(0.00m, (decimal)october["total"]!);
        Assert.Equal(["OverallCapExcess:-400.00", "Time:400.00"], await LineKindsAsync(s, october, ct));
        Assert.True((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{entry}", ct))!["locked"]!);
        Assert.Equal((500.00m, 0m), await CapStateAsync(s, id, ct));

        // Cancelling September's Pre-bill gives its 500,00 back to the cap (a Release row).
        await s.Api.PostAsJsonAsync($"/api/prebills/{september["id"]}/cancel", new { version = (int)september["version"]!, reason = "Revisar" }, ct).OkAsync(ct);
        Assert.Equal((0m, 0m), await CapStateAsync(s, id, ct));
        var ledger = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{id}/cap-ledger", ct))!;
        Assert.Equal(["Reserve:500.00", "Release:-500.00"], ledger["items"]!.AsArray().Reverse().Select(e => $"{(string)e!["kind"]!}:{(decimal)e["amount"]!:0.00}"));
        Assert.Equal(500.00m, (decimal)ledger["state"]!["remaining"]!);
    }

    [Fact(Timeout = 180_000)]
    [QueryBudget("Cap Ledger check, a run with nothing to raise")]
    public async Task The_nightly_check_raises_a_Billing_Issue_when_the_cap_amounts_differ_from_the_ledger_and_never_fixes_them()
    {
        var s = await SetupAsync("pe_cap_check");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // A per-invoice cap of 1.000,00 and 1.400,00 of time: 400,00 carried, one Carry row (billing-methods-m3.md §4, nightly recompute).
        var id = await CapArrangementAsync(s, "HORA-LF", new { invoiceAmount = 1000m }, ct);
        await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 210);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-09-01", feesTo = "2026-09-30" });
        async Task<(int Arrangements, int Mismatches)> CheckAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            var result = await LegalDesk.Modules.Billing.BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
            return (result.Arrangements, result.Mismatches);
        }

        async Task<JsonArray> IssuesAsync(string state) =>
            (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?code=cap-ledger-mismatch&state={state}", ct))!["items"]!.AsArray();

        // Everything adds up: nothing raised, four statements (claim the lease, one page of arrangements with their ledger sums, the open mismatches, release).
        Assert.Equal((1, 0), await CheckAsync()); // the Tenant's first check also creates its lease row (more statements, once)
        await QueryBudgets.MeasuredWorkAsync("Cap Ledger check, a run with nothing to raise", async () => Assert.Equal((1, 0), await CheckAsync()));
        Assert.Empty(await IssuesAsync("Open"));

        // The stored balance drifts from the ledger: a Billing Issue on the arrangement with both values; the amount is left as it is.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == Guid.Parse(id))
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, 999m), ct);
        }

        Assert.Equal((1, 1), await CheckAsync());
        Assert.Equal((1, 1), await CheckAsync()); // met again: still one issue
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var stored = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issues.AsNoTracking().Where(i => i.Code == "cap-ledger-mismatch")
                .Select(i => new { i.State, i.Attempts, i.ArrangementId }).ToListAsync(ct);
            Assert.Equal([(BillingIssueState.Open, 2, (Guid?)Guid.Parse(id))], stored.Select(i => (i.State, i.Attempts, i.ArrangementId)));
        }

        var issue = Assert.Single(await IssuesAsync("Open"))!;
        Assert.Equal((id, s.M1), ((string)issue["arrangement"]!["id"]!, (string)issue["matter"]!["id"]!));
        Assert.Equal((0m, 999m), await CapStateAsync(s, id, ct));

        // Put right (by support): the next check resolves it.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == Guid.Parse(id))
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, 400m), ct);
        }

        Assert.Equal((1, 0), await CheckAsync());
        Assert.Empty(await IssuesAsync("Open"));
        Assert.Single(await IssuesAsync("Resolved"));

        // An arrangement that no longer covers any Matter still gets its issue, on a Matter of a Pre-bill its ledger came from.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await billing.Coverage.Where(c => c.ArrangementId == Guid.Parse(id)).ExecuteDeleteAsync(ct);
            await billing.Arrangements.Where(a => a.Id == Guid.Parse(id)).ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, 1m), ct);
        }

        Assert.Equal((1, 1), await CheckAsync());
        Assert.Equal(s.M1, (string)Assert.Single(await IssuesAsync("Open"))!["matter"]!["id"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task Two_arrangements_shown_on_one_Matter_share_one_mismatch_issue_whether_it_is_open_resolved_or_dismissed()
    {
        var s = await SetupAsync("pe_cap_shared");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // A: M1's own arrangement until September; B: a new one billing M1's fees from October. M1 is the lowest Matter of both, so both
        // arrangements' mismatches are shown on M1 (one issue per code, Matter, Item Kind and month).
        var a = (string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!;
        var hourly = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "HORA")!["id"]!;
        var b = (string)(await s.Api.PostAsJsonAsync("/api/billing-arrangements", new { billingOfficeId = await StaffReferences.OfficeAsync(s.Api), clientId = s.Client, name = "Mensal", feeTypeId = hourly }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        await s.Api.PostAsJsonAsync($"/api/matters/{s.M1}/billing-coverage/move", new { itemKind = "Fees", arrangementId = b, fromMonth = "2026-10-01", reason = "Novo contrato" }, ct)
            .OkAsync(ct);
        async Task DriftAsync(decimal carried)
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(x => x.Id == Guid.Parse(a) || x.Id == Guid.Parse(b))
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.CarriedBalance, carried), ct);
        }

        async Task<(int, int)> CheckAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            var result = await LegalDesk.Modules.Billing.BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
            return (result.Arrangements, result.Mismatches);
        }

        async Task<string[]> IssuesAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            return [.. (await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Issues.AsNoTracking().Where(i => i.Code == "cap-ledger-mismatch")
                .ToListAsync(ct)).Select(i => $"{i.State} {(i.MatterId == Guid.Parse(s.M1) ? "M1" : "?")} {(i.ArrangementId == new[] { Guid.Parse(a), Guid.Parse(b) }.Min() ? "lead" : "other")} {JsonNode.Parse(i.Detail!)!["arrangements"]!.AsArray().Count}")];
        }

        // Both drift: one open issue on M1, led by the lower arrangement id, listing both. Again: still one (no second row for the key).
        await DriftAsync(7m);
        Assert.Equal((2, 2), await CheckAsync());
        Assert.Equal((2, 2), await CheckAsync());
        Assert.Equal(["Open M1 lead 2"], await IssuesAsync());

        // Both add up: resolved. Both drift again the same month: the resolved issue reopens, still one.
        await DriftAsync(0m);
        Assert.Equal((0, 0), await CheckAsync());
        Assert.Equal(["Resolved M1 lead 2"], await IssuesAsync());
        await DriftAsync(7m);
        Assert.Equal((2, 2), await CheckAsync());
        Assert.Equal(["Open M1 lead 2"], await IssuesAsync());

        // A User dismisses it: the next check keeps it dismissed (its detail as found), never opens a second one.
        var id = (string)(await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=cap-ledger-mismatch&state=Open", ct))!["items"]![0]!["id"]!;
        await s.Api.PostAsJsonAsync($"/api/billing-issues/{id}/dismiss", new { reason = "Suporte acompanhando" }, ct).OkAsync(ct);
        Assert.Equal((2, 2), await CheckAsync());
        Assert.Equal(["Dismissed M1 lead 2"], await IssuesAsync());
    }

    [Fact(Timeout = 180_000)]
    public async Task The_Cap_Ledger_check_runs_only_with_its_lease_and_releases_it()
    {
        var s = await SetupAsync("pe_cap_lease");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        const string lease = "cap-ledger-check-lease";

        async Task<LegalDesk.Modules.Billing.Application.CapLedgerCheckResult> CheckAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            return await LegalDesk.Modules.Billing.BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
        }

        async Task<long?> LeaseAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Counters.Where(c => c.Key == lease)
                .Select(c => (long?)c.Value).SingleOrDefaultAsync(ct);
        }

        async Task SetAsync(Func<BillingDbContext, Task> change)
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            await change(scope.ServiceProvider.GetRequiredService<BillingDbContext>());
        }

        async Task<int> OpenIssuesAsync() =>
            (await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=cap-ledger-mismatch&state=Open", ct))!["items"]!.AsArray().Count;

        // A first run with no lease row creates it, runs, and releases it (0).
        Assert.Null(await LeaseAsync());
        Assert.False((await CheckAsync()).Skipped);
        Assert.Equal(0L, await LeaseAsync());

        // M1's arrangement drifts. Another Worker holds the lease (it ends in the future): this check skips and raises nothing.
        var a = Guid.Parse((string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!);
        await SetAsync(db => db.Arrangements.Where(x => x.Id == a).ExecuteUpdateAsync(u => u.SetProperty(x => x.CarriedBalance, 7m), ct));
        var held = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds();
        await SetAsync(db => db.Counters.Where(c => c.Key == lease).ExecuteUpdateAsync(u => u.SetProperty(c => c.Value, held), ct));
        Assert.True((await CheckAsync()).Skipped);
        Assert.Equal(0, await OpenIssuesAsync());
        Assert.Equal(held, await LeaseAsync());

        // That Worker died: once its lease has lapsed, the check runs, raises the issue and puts the lease back to 0.
        var lapsed = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds();
        await SetAsync(db => db.Counters.Where(c => c.Key == lease).ExecuteUpdateAsync(u => u.SetProperty(c => c.Value, lapsed), ct));
        var run = await CheckAsync();
        Assert.False(run.Skipped);
        Assert.Equal(1, run.Mismatches);
        Assert.Equal(1, await OpenIssuesAsync());
        Assert.Equal(0L, await LeaseAsync());
    }

    [Fact(Timeout = 180_000)]
    public async Task A_mismatch_whose_arrangement_moved_to_another_Matter_closes_its_old_issue_saying_where_it_went()
    {
        var s = await SetupAsync("pe_cap_moved");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // M1's own arrangement drifts: its issue is on M1.
        var a = (string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!;
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(x => x.Id == Guid.Parse(a))
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.CarriedBalance, 7m), ct);
        }

        async Task CheckAsync()
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            await LegalDesk.Modules.Billing.BillingModule.RunCapLedgerCheckAsync(scope.ServiceProvider, ct);
        }

        await CheckAsync();
        var first = (await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=cap-ledger-mismatch&state=Open", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal(s.M1, (string)first["matter"]!["id"]!);

        // The arrangement now bills M2 and no longer covers M1: still drifting, its issue moves to M2, and M1's says so (not "adds up").
        await s.Api.PostAsJsonAsync($"/api/matters/{s.M2}/billing-coverage/move", new { itemKind = "Fees", arrangementId = a, fromMonth = "2026-01-01", reason = "Mesmo contrato" }, ct)
            .OkAsync(ct);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Coverage.Where(c => c.ArrangementId == Guid.Parse(a) && c.MatterId == Guid.Parse(s.M1))
                .ExecuteDeleteAsync(ct);
        }

        await CheckAsync();
        var now = (await s.Api.GetFromJsonAsync<JsonObject>("/api/billing-issues?code=cap-ledger-mismatch&state=Open", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal(s.M2, (string)now["matter"]!["id"]!);
        var history = (await s.Api.GetFromJsonAsync<JsonArray>($"/api/billing-issues/{first["id"]}/history", ct))!;
        var code = (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/matters/{s.M2}", ct))!["code"]!;
        Assert.Contains(history, e => (string)e!["kind"]! == "Resolved" && (string)e["reason"]! == $"moved to Matter {code}");
    }

    [Fact(Timeout = 180_000)]
    public async Task A_migrated_overall_cap_whose_consumption_is_unknown_is_not_billed()
    {
        var s = await SetupAsync("pe_cap_unknown");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var id = await CapArrangementAsync(s, "HORA-LG", new { overallAmount = 5000m }, ct);
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == Guid.Parse(id))
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.CapsFromPreload, true), ct);
        }

        await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60);
        var batch = await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        Assert.Equal(["cap-consumption-unknown"],
            (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={batch}", ct))!["items"]!.AsArray().Select(i => (string)i!["code"]!).ToArray());
        Assert.Empty((await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray());
    }

    /// <summary>M1's own arrangement on a capped Fee Type with these caps (and M2's fees from September when asked); its id.</summary>
    private static async Task<string> CapArrangementAsync(Setup s, string feeType, object caps, CancellationToken ct, decimal? discount = null, bool alsoM2 = false)
    {
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var type = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == feeType)!["id"]!;
        var id = (string)arrangement["id"]!;
        if (alsoM2)
        {
            var other = await s.Api.OwnArrangementAsync(s.M2, ct);
            await s.Api.PostAsJsonAsync($"/api/matters/{s.M2}/billing-coverage/move", new { itemKind = "Fees", arrangementId = id, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct)
                .OkAsync(ct);
            Assert.NotEqual(id, (string)other["id"]!);
            arrangement = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{id}", ct))!;
        }

        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{id}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = type,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            caps,
            discounts = discount is { } d ? new[] { new { label = "Desconto contratual", kind = "Percentage", value = d } } : [],
        }, ct).OkAsync(ct);
        Assert.Equal("Ready", (string)arrangement["status"]!);
        return id;
    }

    private static async Task<JsonObject> LatestAsync(Setup s, string arrangementId, CancellationToken ct) =>
        (JsonObject)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangementId}", ct))!["items"]!.AsArray()
            .Where(p => (string)p!["state"]! == "InReview").OrderByDescending(p => (long)p!["number"]!).First()!;

    private static async Task<string[]> LineKindsAsync(Setup s, JsonObject prebill, CancellationToken ct) =>
        [.. (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill["id"]}/lines", ct))!["items"]!.AsArray()
            .Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal)];

    /// <summary>The arrangement's running cap amounts: (reserved, carried).</summary>
    private static async Task<(decimal, decimal)> CapStateAsync(Setup s, string arrangementId, CancellationToken ct)
    {
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var a = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.AsNoTracking().SingleAsync(x => x.Id == Guid.Parse(arrangementId), ct);
        return (a.CapReserved, a.CarriedBalance);
    }

    [Fact(Timeout = 180_000)]
    public async Task A_quarterly_minimum_period_is_read_from_its_own_start_when_the_batch_starts_later()
    {
        var s = await SetupAsync("pe_min_quarter");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // Minimum R$ 1.000,00 a quarter from 07/2026. A monthly batch for September ("mês anterior": from 01/09) still bills July to
        // September whole: July's and September's hour (400,00 each) topped up by 200,00. The period is the unit (spec §3.3).
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var minimo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 3, referenceStart = "2026-07-01", correction = "None" },
        }, ct).OkAsync(ct);
        var id = (string)arrangement["id"]!;
        var july = await s.EntryAsync(s.M1, s.Cf, "2026-07-10", 60);
        var september = await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 60);

        // With the hold setting on, the period's whole time waits for its Billing Review: July's entry too, though before the batch's "from".
        async Task HoldAsync(bool on)
        {
            var settings = (await s.Api.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
            await s.Api.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object> { ["billing.holdPrebillsUntilTimeReviewed"] = on } }, ct).OkAsync(ct);
        }

        await HoldAsync(true);
        var held = await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-09-01", feesTo = "2026-09-30" });
        var hold = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={held}", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal(("time-not-reviewed", 2), ((string)hold["code"]!, (int)hold["items"]!));
        await HoldAsync(false);

        await s.BatchAsync(new { arrangementIds = new[] { id }, feesFrom = "2026-09-01", feesTo = "2026-09-30" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!;
        Assert.Equal(1000.00m, (decimal)row["total"]!);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["MinimumAdjustment:200.00", "Time:400.00", "Time:400.00"],
            lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal));
        Assert.Equal(new[] { july, september }.Order(), lines.Where(l => (string)l!["kind"]! == "Time").Select(l => (string)l!["sourceId"]!).Order());
    }

    [Fact(Timeout = 180_000)]
    public async Task More_than_three_minimum_periods_at_once_wait_for_a_User_to_confirm_them()
    {
        var s = await SetupAsync("pe_min_many");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // A new arrangement whose minimum (R$ 100,00 a month) starts in 01/2026: a batch up to 31/10 would bill ten periods at once.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var minimo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 100m, periodicityMonths = 1, referenceStart = "2026-01-01", correction = "None" },
        }, ct).OkAsync(ct);
        var id = (string)arrangement["id"]!;
        Assert.True((int)arrangement["minimumPending"]!["count"]! > 3);

        var held = await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        var issue = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?batchId={held}", ct))!["items"]!.AsArray().Single()!;
        Assert.Equal(("minimum-many-periods", 10), ((string)issue["code"]!, (int)issue["items"]!));
        Assert.Empty((await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray());

        // Before the reference start (no period begins there): refused. Confirmed through the last ended period: the next batch bills all ten.
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await s.Api.PostAsJsonAsync($"/api/billing-arrangements/{id}/minimum-periods/confirm", new { version = (int)arrangement["version"]!, through = "2025-12-01" }, ct)).StatusCode);
        var confirmed = await s.Api.PostAsJsonAsync($"/api/billing-arrangements/{id}/minimum-periods/confirm",
            new { version = (int)arrangement["version"]!, through = (string)arrangement["minimumPending"]!["lastFrom"]! }, ct).OkAsync(ct);
        Assert.Equal((string)arrangement["minimumPending"]!["lastFrom"]!, (string)confirmed["minimumPending"]!["confirmedThrough"]!);
        Assert.Contains((await s.Api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{id}/history", ct))!, c => (string)c!["kind"]! == "MinimumPeriodsConfirmed");

        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-10-31" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!;
        Assert.Equal(1000.00m, (decimal)row["total"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task Late_entries_of_a_billed_minimum_period_bill_the_difference_they_make()
    {
        var s = await SetupAsync("pe_min_late");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // billing-arrangements §4.2 (decided 2026-11-29): minimum R$ 1.000,00 a month from 09/2026; September billed with 1 h (400,00)
        // topped up to 1.000,00.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var minimo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-09-01", correction = "None" },
        }, ct).OkAsync(ct);
        var id = (string)arrangement["id"]!;
        await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        async Task<JsonObject> LatestAsync() => (JsonObject)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray()
            .OrderByDescending(p => (long)p!["number"]!).First()!;
        Assert.Equal(1000.00m, (decimal)(await LatestAsync())["total"]!);

        // A late September hour: 800,00 of hours is still below the 1.000,00 already billed, so it adds nothing.
        var late = await s.EntryAsync(s.M1, s.Cf, "2026-09-20", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        var second = await LatestAsync();
        Assert.Equal(0.00m, (decimal)second["total"]!);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{second["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["MinimumAdjustment:-400.00", "Time:400.00"], lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal));
        Assert.True((bool)JsonNode.Parse((string)lines.Single(l => (string)l!["kind"]! == "MinimumAdjustment")!["instalment"]!)!["late"]!);
        Assert.True((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{late}", ct))!["locked"]!);

        // Another: 1.200,00 of hours now, 200,00 above what was billed (1.000,00 + 0,00).
        await s.EntryAsync(s.M1, s.Cf, "2026-09-25", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        Assert.Equal(200.00m, (decimal)(await LatestAsync())["total"]!);
    }

    [Fact(Timeout = 180_000)]
    public async Task A_line_marked_non_billable_on_a_billed_minimum_period_is_not_counted_as_billed()
    {
        var s = await SetupAsync("pe_min_nonbillable");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // Minimum R$ 1.000,00 a month: September billed with 2 h (800,00) topped up to 1.000,00. The reviewer marks one hour
        // non-billable on that Pre-bill (prebill-review §3.4): it leaves the totals, so the re-spread tops up 600,00.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var minimo = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MINIMO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = minimo,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-09-01", correction = "None" },
        }, ct).OkAsync(ct);
        var id = (string)arrangement["id"]!;
        await s.EntryAsync(s.M1, s.Cf, "2026-09-10", 60);
        await s.EntryAsync(s.M1, s.Cf, "2026-09-11", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        async Task<JsonObject> LatestAsync() => (JsonObject)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]!.AsArray()
            .OrderByDescending(p => (long)p!["number"]!).First()!;
        var first = await LatestAsync();
        Assert.Equal(1000.00m, (decimal)first["total"]!);
        var prebill = (string)first["id"]!;
        var line = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/lines?kind=Time", ct))!["items"]![0]!;
        var section = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}/matters", ct))!["items"]![0]!;
        using (var request = new HttpRequestMessage(HttpMethod.Post, $"/api/prebills/{prebill}/review")
        {
            Content = JsonContent.Create(new
            {
                action = "set-billable",
                lineIds = new[] { (string)line["id"]! },
                sectionVersions = new Dictionary<string, int> { [(string)section["matterId"]!] = (int)section["review"]!["contentVersion"]! },
                billable = false,
            }),
        })
        {
            request.Headers.Add("Idempotency-Key", "nb-1");
            var answer = await s.Api.SendAsync(request, ct).OkAsync(ct);
            Assert.True((bool)answer["results"]![0]!["ok"]!, answer.ToJsonString());
        }

        await s.RunHandlerAsync(LegalDesk.Modules.Billing.Application.Prebills.PrebillRespread.Kind, Guid.Parse(prebill));
        Assert.Equal(1000.00m, (decimal)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebill}", ct))!["totals"]!["total"]!);

        // A late September hour: the billed hours are the one billable hour (400,00), so 800,00 now is still below the 1.000,00 billed
        // and adds nothing. Counting the non-billable hour as billed would make it 1.200,00 against 1.400,00.
        await s.EntryAsync(s.M1, s.Cf, "2026-09-20", 60);
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        var second = await LatestAsync();
        Assert.Equal(0.00m, (decimal)second["total"]!);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{second["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["MinimumAdjustment:-400.00", "Time:400.00"], lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal));
    }

    [Fact(Timeout = 180_000)]
    public async Task A_mixed_fee_bills_its_instalments_and_each_ended_quarters_hours_above_the_allowance()
    {
        var s = await SetupAsync("pe_mixed");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // billing-methods-m3.md §3.2, example 1 at a small scale: M1 on MISTO, R$ 1.000,00 a month (first due 05/08/2026), excess
        // quarterly from 07/2026 over an allowance of R$ 3.000,00. CF (400,00/h) records 10 h in the quarter: 4.000,00.
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var misto = (string)(await s.Api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "MISTO")!["id"]!;
        arrangement = await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = misto,
            currency = "BRL",
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee = new { currency = "BRL", baseValue = 1000m, periodicityMonths = 1, referenceStart = "2026-07-01", referenceEnd = "2027-06-30", firstDueDate = "2026-08-05", correction = "None" },
            excess = new { frequencyMonths = 3, allowanceKind = "Value", allowanceValue = 3000m },
        }, ct).OkAsync(ct);
        Assert.Equal("Ready", (string)arrangement["status"]!);
        var id = (string)arrangement["id"]!;
        await s.Api.PostAsJsonAsync($"/api/billing-arrangements/{id}/instalments/generate", new { version = (int)arrangement["version"]! }, ct).OkAsync(ct);
        foreach (var (day, minutes) in new[] { ("2026-07-10", 240), ("2026-08-10", 180), ("2026-09-10", 180) })
        {
            await s.EntryAsync(s.M1, s.Cf, day, minutes);
        }

        var october = await s.EntryAsync(s.M1, s.Cf, "2026-10-05", 60); // next quarter's: stays Unbilled

        // Up to 30/09: the instalments due 05/08 and 05/09 (2.000,00), the quarter's hours (4.000,00) less the allowance (3.000,00).
        await s.BatchAsync(new { arrangementIds = new[] { id }, feesTo = "2026-09-30" });
        var row = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={id}", ct))!["items"]![0]!;
        Assert.Equal(3000.00m, (decimal)row["total"]!);
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{row["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(["ExcessAllowance:-3000.00", "Instalment:1000.00", "Instalment:1000.00", "Time:1200.00", "Time:1200.00", "Time:1600.00"],
            lines.Select(l => $"{(string)l!["kind"]!}:{(decimal)l["value"]!:0.00}").Order(StringComparer.Ordinal));
        Assert.False((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{october}", ct))!["locked"]!);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var period = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().BillingPeriods.AsNoTracking().SingleAsync(p => p.ArrangementId == Guid.Parse(id), ct);
        Assert.Equal((BillingPeriodKind.Excess, new DateOnly(2026, 7, 1), new DateOnly(2026, 9, 1), 1000.00m), (period.Kind, period.FromMonth, period.ToMonth, period.BilledAmount));
    }

    [Fact(Timeout = 180_000)]
    public async Task Entries_on_an_open_Pre_bill_stay_there_and_a_canceled_one_releases_its_entries_to_the_next()
    {
        var s = await SetupAsync("pe_open");
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;
        var arrangement = (string)(await s.Api.OwnArrangementAsync(s.M1, ct))["id"]!;
        async Task<JsonArray> PrebillsAsync() => (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?arrangementId={arrangement}", ct))!["items"]!.AsArray();

        // Example 13: P1 holds three October entries; two more are recorded; the next batch makes P2 with the two only, P1 unchanged.
        foreach (var day in new[] { "2026-10-05", "2026-10-06", "2026-10-07" })
        {
            await s.EntryAsync(s.M1, s.Cf, day, 60);
        }

        await s.BatchAsync(new { arrangementIds = new[] { arrangement }, feesTo = "2026-10-31" });
        var p1 = (string)(await PrebillsAsync()).Single()!["id"]!;
        var later = new[] { await s.EntryAsync(s.M1, s.Cf, "2026-10-08", 30), await s.EntryAsync(s.M1, s.Cf, "2026-10-09", 30) };
        await s.BatchAsync(new { arrangementIds = new[] { arrangement }, feesTo = "2026-10-31" });
        var p2 = (await PrebillsAsync()).Single(p => (string)p!["id"]! != p1)!;
        Assert.Equal((2, 400.00m), ((int)p2["lines"]!, (decimal)p2["total"]!));
        var first = (await PrebillsAsync()).Single(p => (string)p!["id"]! == p1)!;
        Assert.Equal((3, 1200.00m), ((int)first["lines"]!, (decimal)first["total"]!));

        // Example 14: canceling P2 releases its two entries (editable again); the next batch puts them on P3.
        await s.Api.PostAsJsonAsync($"/api/prebills/{p2["id"]}/cancel", new { version = (int)p2["version"]!, reason = "Gerada com período errado" }, ct).OkAsync(ct);
        foreach (var id in later)
        {
            Assert.False((bool)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/time-entries/{id}", ct))!["locked"]!);
        }

        await s.BatchAsync(new { arrangementIds = new[] { arrangement }, feesTo = "2026-10-31" });
        var p3 = (await PrebillsAsync()).Single(p => (string)p!["state"]! == "InReview" && (string)p["id"]! != p1)!;
        var lines = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{p3["id"]}/lines", ct))!["items"]!.AsArray();
        Assert.Equal(later.Order(), lines.Select(l => (string)l!["sourceId"]!).Order());
    }

    [Fact(Timeout = 900_000)]
    [QueryBudget("Pre-bill emission, per unit")]
    public async Task Emission_of_fifty_thousand_valued_lines_stays_within_the_memory_cap()
    {
        var s = await SetupAsync("pe_volume", routed: true);
        await using var _ = s;
        var ct = TestContext.Current.CancellationToken;

        // 50,000 billable entries of CF on M1, half in September and half in October, written directly (the API would take an hour),
        // valued before measuring. The Matter discount changes in October, so the Pre-bill is split by month (spec §3.6 step 3).
        const int Lines = 50_000;
        var now = DateTimeOffset.UtcNow;
        for (var start = 0; start < Lines; start += 5000)
        {
            await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
            var te = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            for (var i = start; i < start + 5000; i++)
            {
                te.TimeEntries.Add(LegalDesk.Modules.TimeExpense.Domain.TimeEntry.Create(new LegalDesk.Modules.TimeExpense.Domain.TimeEntryData(
                    Guid.Parse(s.Cf), Guid.Parse(s.M1), Guid.Parse(s.Activity), new DateOnly(2026, 9 + (i % 2), 1 + (i % 30)), 6 + (i % 7), "Lançamento sintético", null, true), "test", now));
            }

            await te.SaveChangesAsync(ct);
        }

        // Valued as the worker does it: one pending change on M1, handled.
        await using (var scope = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            var messaging = scope.ServiceProvider.GetRequiredService<MessagingDbContext>();
            messaging.Messages.Add(OutboxMessage.Create(ValuationScope.Kind, new ValuationScope(Matters: [Guid.Parse(s.M1)]).ToJson(), DateTimeOffset.UtcNow));
            await messaging.SaveChangesAsync(ct);
            // The engine's first sight on this Tenant queues "every entry" once; handled here like the rest, not inside the measured unit.
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Billing.Application.ValuationChecks>().SettingsAsync(ct);
        }

        await s.DrainValuationsAsync();

        // The batch alone (this collection runs on its own): the live managed heap after a full collection, every 100 ms; its peak above
        // the baseline is the run's working set, at most 64 MB (spec §4).
        var arrangement = await s.Api.OwnArrangementAsync(s.M1, ct);
        var rows = arrangement["coverage"]!.AsArray().SelectMany(c => (string)c!["itemKind"]! == "Fees"
            ? new object[]
            {
                new { matterId = (string)c["matterId"]!, itemKind = "Fees", fromMonth = (string)c["fromMonth"]!, toMonth = (string?)"2026-09-01", matterDiscountPercent = (decimal?)10m },
                new { matterId = (string)c["matterId"]!, itemKind = "Fees", fromMonth = (string)"2026-10-01", toMonth = (string?)c["toMonth"], matterDiscountPercent = (decimal?)5m },
            }
            : [new { matterId = (string)c["matterId"]!, itemKind = (string)c["itemKind"]!, fromMonth = (string)c["fromMonth"]!, toMonth = (string?)c["toMonth"], matterDiscountPercent = (decimal?)null }]).ToList();
        await s.Api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/coverage", new { version = (int)arrangement["version"]!, coverage = rows }, ct).OkAsync(ct);
        GC.Collect();
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        var peak = baseline;
        using var sampling = new CancellationTokenSource();
        var sampler = Task.Run(async () =>
        {
            while (!sampling.IsCancellationRequested)
            {
                peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true));
                await Task.Delay(100, CancellationToken.None);
            }
        }, CancellationToken.None);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // The unit's own work, measured: its handler run directly (the job runner's lease renewals and cancel checks depend on time,
        // not on lines, and are not the unit's statements).
        var batch = (string)(await s.Api.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = new[] { (string)arrangement["id"]! }, feesTo = "2026-10-31" }, ct)
            .OkAsync(ct, HttpStatusCode.Accepted))["id"]!;
        await s.RunHandlerAsync("prebill-batch", Guid.Parse(batch));
        var unit = (string)(await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}/units", ct))!["items"]![0]!["id"]!;
        // The published configuration (Tenant Settings) is cached for 30 s from when it was read: read it afresh now, so the cached copy
        // outlives the measured unit (a 50,000-line unit takes about 13 s on CI). Read earlier, it could expire in the middle of the unit
        // and be read once more: 38 or 39 commands from run to run, depending only on how long the steps before took.
        s.Factory.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>().Remove($"configuration:published:{LegalDesk.Platform.Tenancy.Contracts.TenantSchema.ForSlug(s.Tenant)}");
        await using (var warm = s.Factory.Services.CreateTenantScope(s.Tenant))
        {
            await warm.ServiceProvider.GetRequiredService<LegalDesk.Platform.Configuration.Contracts.ITenantSettings>().GetAsync(ct);
        }

        await QueryBudgets.MeasuredWorkAsync("Pre-bill emission, per unit", () => s.RunHandlerAsync("prebill-unit", Guid.Parse(unit)));
        clock.Stop();
        await sampling.CancelAsync();
        await sampler;
        var megabytes = (peak - baseline) / 1024.0 / 1024.0;
        TestContext.Current.TestOutputHelper?.WriteLine($"{Lines:N0}-line emission: {clock.ElapsedMilliseconds} ms, peak live heap +{megabytes:F1} MB");
        Assert.True(megabytes < 64, $"peak live heap +{megabytes:F1} MB");
        var prebill = (await s.Api.GetFromJsonAsync<JsonObject>($"/api/prebills?batchId={batch}", ct))!["items"]![0]!;
        Assert.Equal(Lines, (int)prebill["lines"]!);
        Assert.Equal(["2026-09-01", "2026-10-01"], (await SectionAsync(s.Api, (string)prebill["id"]!, ct))["discountLines"]!.AsArray().Select(d => (string)d!["month"]!));
    }

    /// <summary>The Pre-bill's first section as <c>GET /api/prebills/{id}/matters/{matterId}</c> answers it.</summary>
    private static async Task<JsonObject> SectionAsync(HttpClient api, string prebillId, CancellationToken ct)
    {
        var matterId = (string)(await api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebillId}/matters", ct))!["items"]![0]!["matterId"]!;
        return (await api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebillId}/matters/{matterId}", ct))!;
    }

    /// <summary>
    /// Emission stores no Payor × Matter rows (prebill-review §3.8.9); every section's split computed on read, summed per Payor, equals
    /// the stored Payor totals to the cent (correctness rule).
    /// </summary>
    private static async Task AssertSplitOnReadAsync(Setup s, string prebillId, CancellationToken ct)
    {
        var id = Guid.Parse(prebillId);
        await using var scope = s.Factory.Services.CreateTenantScope(s.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.False(await db.PrebillPayorAmounts.AnyAsync(a => a.PrebillId == id, ct));
        var totals = await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == id).OrderBy(t => t.PayorPosition).ToListAsync(ct);
        var sum = new (decimal Gross, decimal Discounts)[totals.Count];
        foreach (var section in await db.PrebillMatters.AsNoTracking().Where(m => m.PrebillId == id).ToListAsync(ct))
        {
            var lines = await db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == id && d.MatterId == section.MatterId).ToListAsync(ct);
            var split = PrebillPayorSplit.Of(section.FeesGross, lines, totals);
            for (var p = 0; p < split.Length; p++)
            {
                sum[p] = (sum[p].Gross + split[p].Gross, sum[p].Discounts + split[p].Discounts);
            }
        }

        Assert.Equal(totals.Select(t => (t.Gross, t.Discounts)), sum);
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient api, JsonObject arrangement, object[] discounts, object[] payors, CancellationToken ct) =>
        api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors,
            discounts,
        }, ct);

    private static async Task<string> Id(Task<HttpResponseMessage> call, CancellationToken ct) => (string)(await call.OkAsync(ct, HttpStatusCode.Created))["id"]!;

    /// <param name="routed">M1 gets a Responsible Partner with a User who may review, so generation reads who may review (prebill-review §3.2).</param>
    private async Task<Setup> SetupAsync(string tenant, bool routed = false)
    {
        var ct = TestContext.Current.CancellationToken;
        var baseFactory = new ApiFactory(database);
        var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddSingleton(TestJob.Options)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
        var sr = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, ct), ct);
        var est = await Id(api.PostAsJsonAsync("/api/professional-categories", new { code = "EST", name = "Estagiário" }, ct), ct);
        var table = await Id(api.PostAsJsonAsync("/api/rate-tables", new { code = "PAD", name = "Padrão", currency = "BRL", effectiveFrom = "2026-01-01" }, ct), ct);
        var created = (await api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", ct))!;
        await api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate = 400m } } }, ct).OkAsync(ct);
        async Task<string> ProfessionalAsync(string name, string taxId, string initials, string category, string? login = null, bool partner = false) => await Id(api.PostAsJsonAsync("/api/professionals", new
        {
            personId = await Id(api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId }, ct), ct),
            initials,
            login,
            startedOn = "2024-01-02",
            period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = category, partner, dailyHours = 8m },
        }, ct), ct);
        var cf = await ProfessionalAsync("Carlos Fictício", "11144477735", "CF", sr);
        var es = await ProfessionalAsync("Estela Fictícia", "52998224725", "ES", est);
        var client = await Id(api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct), ct);
        await api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = table }, ct).OkAsync(ct);
        string? partnerId = null;
        if (routed)
        {
            partnerId = await ProfessionalAsync("Carla Fictícia", "39053344705", "CA", sr, "carla.partner", partner: true);
            await WorkGroupTeam.GiveAsync(api, BuiltInProfiles.Partner, ["carla.partner"], ct);
        }

        var m1 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Consultoria Fictícia", openedOn = "2026-01-05", responsiblePartnerId = partnerId }, ct), ct);
        var m2 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Contencioso Fictício", openedOn = "2026-01-05" }, ct), ct);
        var m3 = await Id(api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = client, title = "Tributário Fictício", openedOn = "2026-01-05" }, ct), ct);
        var activity = await Id(api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct), ct);
        return new Setup(baseFactory, factory, api, ct, tenant, table, client, m1, m2, m3, sr, est, cf, es, activity);
    }

    private sealed record Setup(
        ApiFactory Base, WebApplicationFactory<Program> Factory, HttpClient Api, CancellationToken Ct, string Tenant, string Table, string Client, string M1, string M2,
        string M3, string Sr, string Est, string Cf, string Es, string Activity) : IAsyncDisposable
    {
        public async Task<string> EntryAsync(string matter, string professional, string day, int minutes) =>
            (string)(await Api.PostAsJsonAsync("/api/time-entries",
                new { professionalId = professional, matterId = matter, activityTypeId = Activity, workedOn = day, minutes, narrative = "Pesquisa fictícia", billable = true }, Ct)
                .OkAsync(Ct, HttpStatusCode.Created))["id"]!;

        /// <summary>Starts a batch and runs the worker until it is done; its id.</summary>
        public async Task<string> BatchAsync(object body)
        {
            var batch = (string)(await Api.PostAsJsonAsync("/api/prebill-batches", body, Ct).OkAsync(Ct, HttpStatusCode.Accepted))["id"]!;
            var runner = Factory.Services.GetRequiredService<JobRunner>();
            for (var pass = 0; pass < 50; pass++) // bounded: a unit job may become due a moment after its batch's pass
            {
                await runner.StartDueAsync([Tenant], Ct);
                await runner.DrainAsync();
                if ((string)(await Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}", Ct))!["state"]! == "Finished")
                {
                    return batch;
                }

                await Task.Delay(100, Ct);
            }

            Assert.Fail($"Batch {batch} did not finish.");
            return batch;
        }

        /// <summary>Runs a job's handler directly, outside the queue (the queue's job, if any, finds the work done).</summary>
        public async Task RunHandlerAsync(string kind, Guid subjectId)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            var handler = scope.ServiceProvider.GetServices<IJobHandler>().Single(h => h.Kind == kind);
            await handler.RunAsync(new JobRun(Guid.NewGuid(), subjectId, 1, "ana.admin"), Ct);
        }

        public async Task DrainValuationsAsync()
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Messaging.Contracts.IOutboxDrain>().DrainAsync("valuation", Ct);
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await Base.DisposeAsync();
        }
    }
}
