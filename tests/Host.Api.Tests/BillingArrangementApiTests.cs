using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Billing Arrangements, Acceptance Examples 1-6, 9 and 15 of docs/specs/billing-arrangements.md (ADR-0045), and the Misto, Valor mínimo and cap terms. Synthetic data only.</summary>
public sealed class BillingArrangementApiTests(DatabaseFixture database) : BillingArrangementApiTestBase(database)
{
    [Fact]
    public async Task Example_1_a_new_Matter_gets_its_own_arrangement_covering_every_kind_from_its_opening_month()
    {
        var (factory, api, ct) = await ApiAsync("ba_own");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var matter = await MatterAsync(api, client, "Consultoria Fictícia", ct, openedOn: "2026-11-03");

        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        Assert.Equal("1 – Consultoria Fictícia", (string)arrangement["name"]!);
        Assert.Equal(("HORA", "BRL", "pt-BR"), ((string)arrangement["feeType"]!["code"]!, (string)arrangement["currency"]!, (string)arrangement["invoiceLanguage"]!));
        Assert.Equal(
            ["Fees:2026-11-01", "Services:2026-11-01", "Expenses:2026-11-01", "SuccessFees:2026-11-01"],
            arrangement["coverage"]!.AsArray().Select(c => $"{c!["itemKind"]}:{c["fromMonth"]}").ToArray());
        Assert.All(arrangement["coverage"]!.AsArray(), c => Assert.Null(c!["toMonth"]?.GetValue<string>()));
        var payor = Assert.Single(arrangement["payors"]!.AsArray())!;
        Assert.Equal(((string)client["person"]!["id"]!, (string)client["person"]!["addresses"]![0]!["id"]!, 100m),
            ((string)payor["personId"]!, (string)payor["addressId"]!, (decimal)payor["share"]!));
        Assert.Equal("Ready", (string)arrangement["status"]!);
    }

    [Fact]
    [QueryBudget("GET /api/billing-arrangements (a later page)")]
    public async Task The_list_pages_by_keyset_in_every_order_without_gaps_or_repeats_across_ties()
    {
        var (factory, api, ct) = await ApiAsync("ba_keyset");
        await using var _ = factory;
        // Two Clients with the same three Matter titles: their arrangements' names ("1 – Consultoria") tie in pairs, as do fee types,
        // currencies and statuses; only the id tells most rows apart (ADR-0048: keyset pages, never OFFSET).
        foreach (var taxId in new[] { "11.222.333/0001-81", "12.ABC.345/01DE-35" })
        {
            var client = await ClientAsync(api, taxId, ct);
            foreach (var title in new[] { "Consultoria", "Auditoria", "Contencioso" })
            {
                await MatterAsync(api, client, title, ct);
            }
        }

        foreach (var sort in new[] { "", "-name", "code", "exchangeRateDate,-code", "-active,currency", "-fixedFirstDueDate,name" })
        {
            Assert.Equal(6, await KeysetWalk.AssertAsync(api, $"/api/billing-arrangements?sort={sort}", ct));
        }

        var first = (await api.GetFromJsonAsync<JsonObject>("/api/billing-arrangements?pageSize=2", ct))!;
        var cursor = Uri.EscapeDataString((string)first["next"]!);
        var second = await api.MeasuredGetAsync("GET /api/billing-arrangements (a later page)", $"/api/billing-arrangements?pageSize=2&after={cursor}", ct).OkAsync(ct);
        Assert.Null(second["total"]); // a later page: the client keeps the first page's total and counts
        Assert.Null(second["counts"]);
        Assert.All(second["items"]!.AsArray(), a => Assert.Equal(1, (int)a!["matters"]!)); // the page reads its rows' coverage
        await KeysetWalk.AssertRefusedAsync(api, $"/api/billing-arrangements?sort=code&after={cursor}", ct);
    }

    [Fact]
    public async Task The_billing_office_is_required_defaults_to_the_Matters_Office_and_is_listed_filtered_and_exported()
    {
        var (factory, api, ct) = await ApiAsync("ba_office");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var office = await StaffReferences.OfficeAsync(api);
        var hourly = await FeeTypeAsync(api, "HORA", ct);

        // A new Matter's own arrangement bills from the Matter's Office (spec §1.3).
        var inOffice = await MatterAsync(api, client, "Consultoria Fictícia", ct, openedOn: "2026-11-03");
        var own = await api.OwnArrangementAsync((string)inOffice["id"]!, ct);
        Assert.Equal((office, "Ready"), ((string)own["billingOffice"]!["id"]!, (string)own["status"]!));

        // A Matter with no Office: its arrangement has none, so it is incomplete and won't bill until a User chooses one.
        var noOffice = await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Sem unidade", openedOn = "2026-11-03" }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var bare = await api.OwnArrangementAsync((string)noOffice["id"]!, ct);
        Assert.Null(bare["billingOffice"]);
        Assert.Equal("Incomplete", (string)bare["status"]!);
        Assert.Equal(["billing-office"], bare["missing"]!.AsArray().Select(m => (string)m!).ToArray());
        var payors = bare["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }).ToList();
        var kept = await api.PutAsJsonAsync($"/api/billing-arrangements/{bare["id"]}", new
        {
            version = (int)bare["version"]!,
            name = (string)bare["name"]!,
            feeTypeId = hourly,
            currency = "BRL",
            invoiceLanguage = "pt-BR",
            payors,
        }, ct).OkAsync(ct);
        Assert.Equal("Incomplete", (string)kept["status"]!); // a save that doesn't send it keeps none
        var set = await api.PutAsJsonAsync($"/api/billing-arrangements/{bare["id"]}", new
        {
            version = (int)kept["version"]!,
            name = (string)bare["name"]!,
            feeTypeId = hourly,
            currency = "BRL",
            invoiceLanguage = "pt-BR",
            payors,
            billingOfficeId = office,
        }, ct).OkAsync(ct);
        Assert.Equal((office, "Ready"), ((string)set["billingOffice"]!["id"]!, (string)set["status"]!));

        // A new arrangement must name an existing office.
        Assert.Equal("billingOfficeId:required", Path(await ProblemAsync(await api.PostAsJsonAsync("/api/billing-arrangements",
            new { clientId = (string)client["id"]!, name = "Sem escritório", feeTypeId = hourly }, ct), ct)));
        Assert.Equal("billingOfficeId:not-found", Path(await ProblemAsync(await api.PostAsJsonAsync("/api/billing-arrangements",
            new { clientId = (string)client["id"]!, name = "Escritório inexistente", feeTypeId = hourly, billingOfficeId = Guid.NewGuid() }, ct), ct)));

        // Listed, filtered and exported with its code and name.
        var listed = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements?f=billingOfficeId:in:{office}", ct))!["items"]!.AsArray();
        Assert.Equal(2, listed.Count);
        Assert.All(listed, a => Assert.Equal(office, (string)a!["billingOffice"]!["id"]!));
        await using var scope = factory.Services.CreateTenantScope("ba_office");
        var source = scope.ServiceProvider.GetServices<IListExportSource>().Single(x => x.Key == "billing-arrangements");
        var export = (await source.PrepareAsync("", new ExportActor("t", new HashSet<string> { "billing-arrangements.edit" }), ct)).Export!;
        using var stream = new MemoryStream();
        await export.WriteAsync(stream, null, LegalDesk.Platform.Tenancy.Contracts.Lists.ListCsvLanguage.Machine, ct);
        var csv = System.Text.Encoding.UTF8.GetString(stream.ToArray());
        Assert.Contains("billing_office_code", csv.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains("TST-OFF", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Examples_2_to_5_coverage_routes_each_kind_by_month_never_overlaps_and_stays_within_the_Client()
    {
        var (factory, api, ct) = await ApiAsync("ba_cover");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var other = await ClientAsync(api, "12.ABC.345/01DE-35", ct);
        var m1 = await MatterAsync(api, client, "Consultoria Fictícia", ct, openedOn: "2026-11-03");
        var m2 = await MatterAsync(api, client, "Contencioso Fictício", ct, openedOn: "2026-11-05");
        var foreign = await MatterAsync(api, other, "Outro cliente", ct);
        var own1 = await api.OwnArrangementAsync((string)m1["id"]!, ct);

        // Example 2: "Despesas trimestrais" bills the expenses of both Matters from 2027-01.
        var quarterly = await api.PostAsJsonAsync("/api/billing-arrangements", new
        {
            billingOfficeId = await StaffReferences.OfficeAsync(api),
            clientId = (string)client["id"]!,
            name = "Despesas trimestrais",
            feeTypeId = await FeeTypeAsync(api, "HORA", ct),
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal("Incomplete", (string)quarterly["status"]!); // nothing covered yet
        Assert.Equal(["coverage"], quarterly["missing"]!.AsArray().Select(m => (string)m!).ToArray());
        foreach (var m in new[] { m1, m2 })
        {
            await api.PostAsJsonAsync($"/api/matters/{m["id"]}/billing-coverage/move", new
            {
                itemKind = "Expenses",
                arrangementId = (string)quarterly["id"]!,
                fromMonth = "2027-01-01",
                reason = "Despesas faturadas por trimestre",
            }, ct).OkAsync(ct);
        }

        await using (var scope = factory.Services.CreateTenantScope("ba_cover"))
        {
            var routing = scope.ServiceProvider.GetRequiredService<IBillingCoverage>();
            var m1Id = Guid.Parse((string)m1["id"]!);
            Assert.Equal((string)own1["id"]!, (await routing.ArrangementForAsync(m1Id, ItemKind.Expenses, new DateOnly(2026, 12, 20), ct))!.Id.ToString());
            Assert.Equal((string)quarterly["id"]!, (await routing.ArrangementForAsync(m1Id, ItemKind.Expenses, new DateOnly(2027, 1, 5), ct))!.Id.ToString());
            Assert.Equal((string)own1["id"]!, (await routing.ArrangementForAsync(m1Id, ItemKind.Fees, new DateOnly(2027, 1, 5), ct))!.Id.ToString());
            // Example 4: before the opening month nothing covers it, so nothing would bill it.
            Assert.Null(await routing.ArrangementForAsync(m1Id, ItemKind.Expenses, new DateOnly(2026, 10, 31), ct));
        }

        own1 = await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{own1["id"]}", ct) ?? throw new InvalidOperationException();
        Assert.Equal("2026-12-01", (string)own1["coverage"]!.AsArray().Single(c => (string)c!["itemKind"]! == "Expenses")!["toMonth"]!);
        var history = (await api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{own1["id"]}/history", ct))!;
        Assert.Contains(history, h => (string)h!["kind"]! == "CoverageMovedOut" && (string)h["reason"]! == "Despesas faturadas por trimestre");

        // Example 3: covering 0001's expenses from 2026-12 again, while its own arrangement covers them, is refused.
        quarterly = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{quarterly["id"]}", ct))!;
        var rows = quarterly["coverage"]!.AsArray().Select(c => new { matterId = (string)c!["matterId"]!, itemKind = (string)c["itemKind"]!, fromMonth = (string)c["fromMonth"]! }).ToList();
        var overlap = await api.PutAsJsonAsync($"/api/billing-arrangements/{quarterly["id"]}/coverage", new
        {
            version = (int)quarterly["version"]!,
            coverage = rows.Select(r => r.matterId == (string)m1["id"]! ? r with { fromMonth = "2026-12-01" } : r),
        }, ct);
        var problem = await ProblemAsync(overlap, ct);
        Assert.Equal("coverage-overlap-until", (string)problem["code"]!); // the other row has a last month (I-03)
        Assert.Contains("1 – Consultoria Fictícia", (string)problem["message"]!);
        Assert.Contains("2026-12", (string)problem["message"]!);
        Assert.Equal(("2026-12", "2026-12"), ((string)problem["params"]!["until"]!, (string)problem["params"]!["first"]!));
        Assert.EndsWith("1 – Consultoria Fictícia", (string)problem["params"]!["arrangement"]!, StringComparison.Ordinal);

        // Two rows of this arrangement on the same months say which row (I-11).
        var twin = rows[0];
        var twins = await api.PutAsJsonAsync($"/api/billing-arrangements/{quarterly["id"]}/coverage", new
        {
            version = (int)quarterly["version"]!,
            coverage = rows.Append(twin),
        }, ct);
        var twinProblem = await ProblemAsync(twins, ct);
        Assert.Equal("coverage-overlap-row", (string)twinProblem["code"]!);
        Assert.Equal("1", (string)twinProblem["params"]!["row"]!);

        // The history keeps coverage changes as data the screen words in the User's language (I-04).
        var movedIn = (await api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{quarterly["id"]}/history", ct))!
            .First(h => (string)h!["kind"]! == "CoverageMovedIn")!;
        var item = JsonNode.Parse((string)movedIn["detail"]!)!["items"]![0]!;
        Assert.Equal(("coverage", "Expenses"), ((string)item["field"]!, (string)item["kind"]!));
        Assert.Null(item["before"]);
        Assert.Equal("2027-01", (string)item["after"]!["from"]!);

        // Example 5: another Client's Matter is refused.
        var mismatch = await api.PutAsJsonAsync($"/api/billing-arrangements/{quarterly["id"]}/coverage", new
        {
            version = (int)quarterly["version"]!,
            coverage = rows.Append(new { matterId = (string)foreign["id"]!, itemKind = "Fees", fromMonth = "2027-01-01" }),
        }, ct);
        Assert.Equal("arrangement-client-mismatch", (string)(await ProblemAsync(mismatch, ct))["code"]!);

        // The Matter's Billing card says which arrangement bills each kind in a month.
        var card = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{m2["id"]}/billing-coverage?month=2027-02-01", ct))!;
        Assert.Equal("Despesas trimestrais", (string)card["kinds"]!.AsArray().Single(k => (string)k!["itemKind"]! == "Expenses")!["arrangement"]!["name"]!);

        // The list: filtered by Client, with counts per status.
        var list = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements?clientId={client["id"]}&sort=name", ct))!;
        Assert.Equal(3, (int)list["total"]!);
        // "Despesas trimestrais" covers nothing this month yet, so it is not ready to bill (spec §2 rule 7).
        Assert.Equal((2, 1, 0), ((int)list["counts"]!["ready"]!, (int)list["counts"]!["incomplete"]!, (int)list["counts"]!["inactive"]!));
        Assert.Equal(["1 – Consultoria Fictícia", "2 – Contencioso Fictício", "Despesas trimestrais"], list["items"]!.AsArray().Select(i => (string)i!["name"]!).ToArray());
    }

    [Fact]
    public async Task Example_6_Payor_shares_add_up_to_100_with_each_Person_once()
    {
        var (factory, api, ct) = await ApiAsync("ba_shares");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var second = await ClientAsync(api, "12.ABC.345/01DE-35", ct);
        string a = (string)client["person"]!["id"]!, b = (string)second["person"]!["id"]!;
        var arrangement = await api.OwnArrangementAsync((string)(await MatterAsync(api, client, "Divisão", ct))["id"]!, ct);

        Assert.Equal("payors:payor-shares-not-100", Path(await ProblemAsync(await api.PutPayorsAsync(arrangement, [new { personId = a, share = 60m }, new { personId = b, share = 30m }], ct), ct)));
        Assert.Equal("payors[1].personId:payor-duplicate", Path(await ProblemAsync(await api.PutPayorsAsync(arrangement, [new { personId = a, share = 50m }, new { personId = a, share = 50m }], ct), ct)));
        Assert.Equal("payors[0].share:invalid-share", Path(await ProblemAsync(await api.PutPayorsAsync(arrangement, [new { personId = a, share = 33.333m }, new { personId = b, share = 66.67m }], ct), ct)));
        var saved = await api.PutPayorsAsync(arrangement, [new { personId = a, share = 60m }, new { personId = b, share = 40m, poNumber = "PO-123" }], ct).OkAsync(ct);
        Assert.Equal([60m, 40m], saved["payors"]!.AsArray().Select(p => (decimal)p!["share"]!).ToArray());
        Assert.Equal((string)second["person"]!["addresses"]![0]!["id"]!, (string)saved["payors"]![1]!["addressId"]!); // the main address by default
        var history = (await api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{arrangement["id"]}/history", ct))!;
        Assert.Contains("60.00%", (string)history.First(h => (string)h!["kind"]! == "Updated")!["detail"]!);
    }

    [Fact]
    public async Task Example_9_an_arrangement_whose_Fee_Type_needs_terms_saves_but_is_incomplete_and_deactivating_ends_its_coverage()
    {
        var (factory, api, ct) = await ApiAsync("ba_status");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var matter = await MatterAsync(api, client, "Consultoria", ct);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);

        var mixed = await api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = await FeeTypeAsync(api, "MISTO", ct),
            currency = "usd",
            invoiceLanguage = "en",
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
        }, ct).OkAsync(ct);
        Assert.Equal(("Incomplete", "USD"), ((string)mixed["status"]!, (string)mixed["currency"]!));
        Assert.Equal(["fixed-fee", "excess-terms"], mixed["missing"]!.AsArray().Select(m => (string)m!).ToArray());
        var incomplete = (await api.GetFromJsonAsync<JsonObject>("/api/billing-arrangements?status=Incomplete", ct))!;
        Assert.Equal((1, 0), ((int)incomplete["total"]!, (int)incomplete["counts"]!["ready"]!));

        Assert.Equal("reason:reason-required", Path(await ProblemAsync(await api.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/deactivate", new { lastMonth = ThisMonth }, ct), ct)));
        var inactive = await api.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/deactivate", new { lastMonth = ThisMonth, reason = "Contrato encerrado" }, ct).OkAsync(ct);
        Assert.Equal("Inactive", (string)inactive["status"]!);
        Assert.All(inactive["coverage"]!.AsArray(), c => Assert.Equal(ThisMonth, (string)c!["toMonth"]!));
        Assert.Equal("Contrato encerrado", (string)inactive["inactiveReason"]!);
    }

    [Fact]
    [QueryBudget("GET /api/billing-arrangements/{id}/cap-ledger")]
    public async Task Mixed_minimum_and_cap_terms_are_kept_for_their_method_only_and_the_cap_ledger_pages_newest_first()
    {
        // billing-methods-m3.md §3.6-3.8: each method keeps only its own terms; what is missing keeps the arrangement incomplete.
        var (factory, api, ct) = await ApiAsync("ba_m3");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var matter = await MatterAsync(api, client, "Consultoria", ct);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        var id = (string)arrangement["id"]!;
        var payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }).ToList();
        object Body(JsonObject a, string feeType, object? excess = null, object? minimum = null, object? caps = null) => new
        {
            version = (int)a["version"]!,
            name = (string)a["name"]!,
            feeTypeId = feeType,
            currency = "BRL",
            invoiceLanguage = "pt-BR",
            payors,
            excess,
            minimum,
            caps,
        };

        var misto = await FeeTypeAsync(api, "MISTO", ct);
        Assert.Equal("excess.allowanceValue:invalid-value", Path(await ProblemAsync(await api.PutAsJsonAsync($"/api/billing-arrangements/{id}",
            Body(arrangement, misto, excess: new { frequencyMonths = 3, allowanceKind = "Value", allowanceValue = -1m }), ct), ct)));
        var mixed = await api.PutAsJsonAsync($"/api/billing-arrangements/{id}",
            Body(arrangement, misto, excess: new { frequencyMonths = 3, allowanceKind = "Hours", allowanceHours = 60m, allowanceValue = 30000m }), ct).OkAsync(ct);
        Assert.Equal((3, "Hours", 60m), ((int)mixed["excess"]!["frequencyMonths"]!, (string)mixed["excess"]!["allowanceKind"]!, (decimal)mixed["excess"]!["allowanceHours"]!));
        Assert.Null(mixed["excess"]!["allowanceValue"]); // the other kind's value isn't kept
        Assert.Equal(["fixed-fee"], mixed["missing"]!.AsArray().Select(m => (string)m!).ToArray());

        // Changing to minimum value clears the excess terms and starts plain.
        var minimum = await api.PutAsJsonAsync($"/api/billing-arrangements/{id}", Body(mixed, await FeeTypeAsync(api, "MINIMO", ct)), ct).OkAsync(ct);
        Assert.Null(minimum["excess"]!["frequencyMonths"]);
        Assert.Equal("Plain", (string)minimum["minimum"]!["variant"]!);
        Assert.DoesNotContain("minimum-terms", minimum["missing"]!.AsArray().Select(m => (string)m!));
        var discounted = await api.PutAsJsonAsync($"/api/billing-arrangements/{id}", Body(minimum, (string)minimum["feeType"]!["id"]!,
            minimum: new { variant = "MinimumDiscount" }), ct).OkAsync(ct);
        Assert.Contains("minimum-terms", discounted["missing"]!.AsArray().Select(m => (string)m!)); // a discount without its percentage

        // Caps: the overall cap with what was used before; the remaining is computed.
        var capped = await api.PutAsJsonAsync($"/api/billing-arrangements/{id}", Body(discounted, await FeeTypeAsync(api, "HORA-LG", ct),
            caps: new { currency = "usd", overallAmount = 50000m, openingConsumed = 45000m }), ct).OkAsync(ct);
        Assert.Equal(("USD", 50000m, 45000m), ((string)capped["caps"]!["currency"]!, (decimal)capped["caps"]!["overallAmount"]!, (decimal)capped["caps"]!["openingConsumed"]!));
        Assert.Equal((5000m, 0m, 0m), ((decimal)capped["capState"]!["remaining"]!, (decimal)capped["capState"]!["reserved"]!, (decimal)capped["capState"]!["carriedBalance"]!));
        Assert.Null(capped["minimum"]!["variant"]);
        Assert.Equal("Ready", (string)capped["status"]!);

        // The Cap Ledger: newest first, keyset; amounts need billing.view-amounts.
        await using (var scope = factory.Services.CreateTenantScope("ba_m3"))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var start = DateTimeOffset.UtcNow.AddMinutes(-10);
            for (var i = 0; i < 3; i++)
            {
                db.CapLedger.Add(LegalDesk.Modules.Billing.Domain.CapLedgerEntry.Create(Guid.Parse(id), null, LegalDesk.Modules.Billing.Domain.CapLedgerKind.Reserve,
                    1000m * (i + 1), "USD", "t", start.AddMinutes(i)));
            }

            await db.SaveChangesAsync(ct);
        }

        var page = await api.MeasuredGetAsync("GET /api/billing-arrangements/{id}/cap-ledger", $"/api/billing-arrangements/{id}/cap-ledger?pageSize=2", ct).OkAsync(ct);
        Assert.Equal([3000m, 2000m], page["items"]!.AsArray().Select(e => (decimal)e!["amount"]!).ToArray());
        var next = page["next"]!;
        var rest = await api.GetFromJsonAsync<JsonObject>(
            $"/api/billing-arrangements/{id}/cap-ledger?pageSize=2&beforeAt={Uri.EscapeDataString((string)next["beforeAt"]!)}&beforeId={next["beforeId"]}", ct);
        Assert.Equal([1000m], rest!["items"]!.AsArray().Select(e => (decimal)e!["amount"]!).ToArray());
        Assert.Null(rest["next"]);
        // Without billing.view-amounts (billing-methods-m3.md §3.8): an editor sees the terms without amounts, can't sort or filter by one,
        // exports without their columns, and a save keeps the amounts it never saw.
        var custom = await api.PostAsJsonAsync("/api/access/profiles", new { name = "Regras sem valores", permissions = new[] { "billing-arrangements.edit" } }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        await api.PutAsJsonAsync("/api/access/users/carla.regras/profiles", new { profileIds = new[] { (string)custom["id"]! } }, ct).OkAsync(ct);
        var noAmounts = factory.CreateClient().As("carla.regras", "ba_m3", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await noAmounts.GetAsync($"/api/billing-arrangements/{id}/cap-ledger", ct)).StatusCode);
        var hidden = (await noAmounts.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{id}", ct))!;
        Assert.True((bool)hidden["amountsHidden"]!);
        Assert.Equal(("USD", null, null), ((string)hidden["caps"]!["currency"]!, (decimal?)hidden["caps"]!["overallAmount"], (decimal?)hidden["capState"]));
        var saved = await noAmounts.PutAsJsonAsync($"/api/billing-arrangements/{id}", new
        {
            version = (int)hidden["version"]!,
            name = "Renomeada",
            feeTypeId = (string)hidden["feeType"]!["id"]!,
            currency = "BRL",
            invoiceLanguage = "pt-BR",
            payors,
            caps = new { currency = "USD", overallAmount = (decimal?)null, openingConsumed = (decimal?)null, invoiceAmount = (decimal?)null },
        }, ct).OkAsync(ct);
        Assert.Null(saved["capState"]);
        var kept = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{id}", ct))!;
        Assert.Equal(("Renomeada", 50000m, 45000m), ((string)kept["name"]!, (decimal)kept["caps"]!["overallAmount"]!, (decimal)kept["caps"]!["openingConsumed"]!));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await noAmounts.GetAsync("/api/billing-arrangements?sort=-carriedBalance", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await noAmounts.GetAsync("/api/billing-arrangements?f=capReserved:gt:0", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/billing-arrangements?sort=-carriedBalance", ct)).StatusCode);
        await using (var scope = factory.Services.CreateTenantScope("ba_m3"))
        {
            var source = scope.ServiceProvider.GetServices<IListExportSource>().Single(x => x.Key == "billing-arrangements");
            async Task<string> HeaderAsync(params string[] permissions)
            {
                var export = (await source.PrepareAsync("", new ExportActor("t", permissions.ToHashSet()), ct)).Export!;
                using var stream = new MemoryStream();
                await export.WriteAsync(stream, null, LegalDesk.Platform.Tenancy.Contracts.Lists.ListCsvLanguage.Machine, ct);
                return System.Text.Encoding.UTF8.GetString(stream.ToArray()).Split('\n')[0];
            }

            var withoutAmounts = await HeaderAsync("billing-arrangements.edit");
            Assert.DoesNotContain("fixed_base_value", withoutAmounts, StringComparison.Ordinal);
            Assert.DoesNotContain("cap_overall_amount", withoutAmounts, StringComparison.Ordinal);
            Assert.Contains("cap_currency", withoutAmounts, StringComparison.Ordinal);
            Assert.Contains("cap_overall_amount", await HeaderAsync("billing-arrangements.edit", Permissions.BillingViewAmounts), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Only_Profiles_with_billing_arrangements_edit_change_arrangements_and_the_Billing_administrator_has_it()
    {
        var (factory, api, ct) = await ApiAsync("ba_perm");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        // A User whose Profile may create Matters but not change arrangements creates one; its own arrangement comes with it, and
        // they can read but not change it.
        var matters = await api.PostAsJsonAsync("/api/access/profiles", new { name = "Só casos", permissions = new[] { "matters.edit" } }, ct).OkAsync(ct, HttpStatusCode.Created);
        await api.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles", new { profileIds = new[] { (string)matters["id"]! } }, ct).OkAsync(ct);
        var lawyer = factory.CreateClient().As("bruno.lawyer", "ba_perm", "user");
        var matter = await lawyer.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Pelo advogado" }, ct).OkAsync(ct, HttpStatusCode.Created);
        // Reading the arrangement needs billing-arrangements.view (docs/specs/access-by-permission.md §3.3): the Tenant Admin reads it.
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync($"/api/matters/{(string)matter["id"]!}/billing-coverage", ct)).StatusCode);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PutPayorsAsync(arrangement, [new { personId = (string)client["person"]!["id"]!, share = 100m }], ct)).StatusCode);

        var profiles = (await api.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var billingAdmin = profiles.Single(p => (string?)p!["builtInKey"] == "billing-admin")!;
        Assert.Contains("billing-arrangements.edit", billingAdmin["permissions"]!.AsArray().Select(p => (string)p!));
    }

    [Fact]
    public async Task The_migration_moves_every_Matter_Payor_row_as_it_is_keeps_the_legacy_key_and_its_Down_restores_Legals_schema()
    {
        var (factory, api, ct) = await ApiAsync("ba_migrate", realMigrations: true);
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var matter = await MatterAsync(api, client, "Antes da regra", ct, openedOn: "2025-03-17");
        var matterId = Guid.Parse((string)matter["id"]!);
        var own = await api.OwnArrangementAsync(matterId.ToString(), ct);
        var ownPayor = Guid.Parse((string)own["payors"]![0]!["id"]!);

        // Back to the Payors on the Matter (before Billing Arrangements): the Payor row comes back with its id.
        Guid duplicateId = Guid.CreateVersion7();
        await using (var scope = factory.Services.CreateTenantScope("ba_migrate"))
        {
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await billing.GetService<IMigrator>().MigrateAsync("FeeTypes", ct);
            var legal = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var lit = (Guid id) => Literal(legal, id);
            var restored = legal.IsOracle() ? $"SELECT COUNT(*) AS \"Value\" FROM MATTER_PAYOR WHERE ID = {lit(ownPayor)}" : $"SELECT COUNT(*) AS \"Value\" FROM matter_payor WHERE id = {lit(ownPayor)}";
            Assert.Equal(1, (await legal.Database.SqlQueryRaw<int>(restored).ToListAsync(ct)).Single());

            // A migrated Matter (legacy key) that the legacy has paid twice by the same Person: 60% + 40%.
            var personId = Guid.Parse((string)client["person"]!["id"]!);
            var key = $"UPDATE matter SET legacy_source = 'ldesk.cad_caso', legacy_id = 'm-77' WHERE id = {lit(matterId)}";
            var share = $"UPDATE matter_payor SET share_percent = 60 WHERE id = {lit(ownPayor)}";
            var twice = $"INSERT INTO matter_payor (id, matter_id, person_id, address_id, share_percent) VALUES ({lit(duplicateId)}, {lit(matterId)}, {lit(personId)}, NULL, 40)";
            foreach (var statement in new[] { key, share, twice })
            {
                await legal.Database.ExecuteSqlRawAsync(statement, ct); // ids as literals only
            }

            await billing.GetService<IMigrator>().MigrateAsync(null, ct);
        }

        var arrangement = await api.OwnArrangementAsync(matterId.ToString(), ct);
        Assert.Equal((matterId.ToString(), "m-77"), ((string)arrangement["id"]!, (string)arrangement["legacyId"]!));
        Assert.Equal(
            new[] { $"{duplicateId}:40.00", $"{ownPayor}:60.00" }.Order(StringComparer.Ordinal).ToArray(),
            arrangement["payors"]!.AsArray().Select(p => $"{p!["id"]}:{(decimal)p["share"]!:0.00}").Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(4, arrangement["coverage"]!.AsArray().Count(c => (string)c!["fromMonth"]! == "2025-03-01"));
        // Its stored status was computed by the migration for this month. Brought by the Pre-load (a legacy key), it took no billing office
        // from its Matter (the legacy Caso's own office, not the one it was billed in; ArrangementBillingOffice): Incomplete until the
        // next Pre-load run sets it.
        Assert.Null(arrangement["billingOffice"]);
        var listed = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements?clientId={client["id"]}&status=Incomplete", ct))!;
        Assert.Contains(listed["items"]!.AsArray(), i => (string)i!["id"]! == matterId.ToString());
        await using (var scope = factory.Services.CreateTenantScope("ba_migrate"))
        {
            var issues = await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.DataIssues.Contracts.IDataIssues>().ForRecordAsync("matter", matterId, ct);
            var duplicate = Assert.Single(issues, i => i.Code == "payor-duplicate");
            Assert.True(duplicate.LegacyValue!.Contains(ownPayor.ToString(), StringComparison.OrdinalIgnoreCase)
                || duplicate.LegacyValue.Contains(Convert.ToHexString(ownPayor.ToByteArray()), StringComparison.OrdinalIgnoreCase), duplicate.LegacyValue);
        }

        // A Pre-load run now leaves the migrated split as it is: those Payors weren't one Payor at 100%, so they count as the Tenant's.
        await using (var scope = factory.Services.CreateTenantScope("ba_migrate"))
        {
            var setup = scope.ServiceProvider.GetRequiredService<LegalDesk.Modules.Legal.Contracts.IMatterBillingSetup>();
            await setup.SyncMigratedMattersAsync([new LegalDesk.Modules.Legal.Contracts.MigratedMatter(matterId, "1", "Antes da regra", new DateOnly(2025, 3, 17),
                Guid.Parse((string)client["id"]!), "ldesk.cad_caso", "m-77", Guid.Parse((string)client["person"]!["id"]!), null)], ct);
        }

        var afterPreload = await api.OwnArrangementAsync(matterId.ToString(), ct);
        Assert.Equal(2, afterPreload["payors"]!.AsArray().Count);

        // Saving refuses the duplicate until the Tenant fixes it; one Payor at 100% saves.
        Assert.Equal("payors[1].personId:payor-duplicate", Path(await ProblemAsync(await api.PutPayorsAsync(arrangement,
            [new { personId = (string)client["person"]!["id"]!, share = 60m }, new { personId = (string)client["person"]!["id"]!, share = 40m }], ct), ct)));
        await api.PutPayorsAsync(arrangement, [new { personId = (string)client["person"]!["id"]!, share = 100m }], ct).OkAsync(ct);

        // New arrangements continue the code sequence.
        var next = await MatterAsync(api, client, "Depois da regra", ct);
        Assert.NotEqual((string)arrangement["code"]!, (string)(await api.OwnArrangementAsync((string)next["id"]!, ct))["code"]!);

        // Down again, then Legal's older Downs (which drop matter_payor's keys and check) still run.
        await using (var scope = factory.Services.CreateTenantScope("ba_migrate"))
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().GetService<IMigrator>().MigrateAsync("FeeTypes", ct);
            // Calendar's one-Office holidays reference Legal's office (ADR-0054): undone first, as modules are migrated in order.
            await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Calendar.Infrastructure.CalendarDbContext>().GetService<IMigrator>().MigrateAsync("FirmHolidays", ct);
            await scope.ServiceProvider.GetRequiredService<LegalDbContext>().GetService<IMigrator>().MigrateAsync("LegacyKeys", ct);
        }
    }

    [Fact]
    public async Task Coverage_never_ends_where_unbilled_time_would_be_left_without_an_arrangement_and_uncovered_time_warns_and_opens_a_Billing_Issue()
    {
        var (factory, api, ct) = await ApiAsync("ba_safety");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var matter = await MatterAsync(api, client, "Consultoria", ct, openedOn: "2026-09-01");
        var matterId = (string)matter["id"]!;
        var own = await api.OwnArrangementAsync(matterId, ct);

        // The fees coverage starts in 2026-11 instead (no time recorded yet, so nothing is left uncovered).
        own = await api.PutAsJsonAsync($"/api/billing-arrangements/{own["id"]}/coverage", new
        {
            version = (int)own["version"]!,
            coverage = own["coverage"]!.AsArray().Select(c => new
            {
                matterId = (string)c!["matterId"]!,
                itemKind = (string)c["itemKind"]!,
                fromMonth = (string)c["itemKind"]! == "Fees" ? "2026-11-01" : (string)c["fromMonth"]!,
            }),
        }, ct).OkAsync(ct);

        var professional = await OwnProfessionalAsync(api, ct);
        var type = (string)(await api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        object Entry(string day) => new { professionalId = professional, matterId, activityTypeId = type, workedOn = day, minutes = 60, narrative = "Pesquisa fictícia", billable = true };

        // Covered: no warning. Not covered (2026-10), twice at once: both saved with a warning, and one Billing Issue opened.
        var covered = await api.PostAsJsonAsync("/api/time-entries", Entry("2026-11-10"), ct).OkAsync(ct, HttpStatusCode.Created);
        Assert.True(covered["warnings"] is null || covered["warnings"]!.AsArray().Count == 0);
        var both = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            factory.CreateClient().As("ana.admin", "ba_safety", "tenant-admin", "user").PostAsJsonAsync("/api/time-entries", Entry("2026-10-15"), ct).OkAsync(ct, HttpStatusCode.Created)));
        Assert.All(both, saved => Assert.Equal(["not-covered"], saved["warnings"]!.AsArray().Select(w => (string)w!).ToArray()));
        var uncovered = both[0];
        var issues = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?matterId={matterId}&state=Open", ct))!["items"]!.AsArray();
        var issue = Assert.Single(issues)!;
        Assert.Equal(("not-covered", "Fees", "2026-10-01"), ((string)issue["code"]!, (string)issue["itemKind"]!, (string)issue["month"]!));

        // The second entry leaves October (moved to a covered day): the issue counts one item, then none when the other moves too.
        var moved = await api.PutAsJsonAsync($"/api/time-entries/{both[1]["id"]}", new
        {
            version = (int)both[1]["version"]!,
            professionalId = professional,
            matterId,
            activityTypeId = type,
            workedOn = "2026-11-12",
            minutes = 60,
            narrative = "Pesquisa fictícia",
            billable = true,
        }, ct).OkAsync(ct);
        Assert.True(moved["warnings"] is null || moved["warnings"]!.AsArray().Count == 0);
        Assert.Equal(1, (int)(await api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?matterId={matterId}&state=Open", ct))!["items"]!.AsArray()[0]!["items"]!);
        var card = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{matterId}/billing-coverage", ct))!;
        Assert.Single(card["uncovered"]!.AsArray());

        // Ending the coverage that bills 2026-11's time is refused; so is deactivating before it.
        own = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{own["id"]}", ct))!;
        var ending = await api.PutAsJsonAsync($"/api/billing-arrangements/{own["id"]}/coverage", new
        {
            version = (int)own["version"]!,
            coverage = own["coverage"]!.AsArray().Where(c => (string)c!["itemKind"]! != "Fees")
                .Select(c => new { matterId = (string)c!["matterId"]!, itemKind = (string)c["itemKind"]!, fromMonth = (string)c["fromMonth"]! }),
        }, ct);
        Assert.Equal("coverage:would-leave-items-uncovered", Path(await ProblemAsync(ending, ct)));
        var deactivating = await api.PostAsJsonAsync($"/api/billing-arrangements/{own["id"]}/deactivate", new { lastMonth = "2026-10-01", reason = "Fim" }, ct);
        Assert.Equal("lastMonth:would-leave-items-uncovered", Path(await ProblemAsync(deactivating, ct)));

        // Another arrangement takes the fees from 2026-10 in one action: allowed, and the issue is resolved by itself.
        var other = await api.PostAsJsonAsync("/api/billing-arrangements", new { billingOfficeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, name = "Mensal", feeTypeId = await FeeTypeAsync(api, "HORA", ct) }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        await api.PostAsJsonAsync($"/api/matters/{matterId}/billing-coverage/move", new { itemKind = "Fees", arrangementId = (string)other["id"]!, fromMonth = "2026-10-01", reason = "Mensal" }, ct).OkAsync(ct);
        Assert.Empty((await api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?matterId={matterId}&state=Open", ct))!["items"]!.AsArray());

        // A check asked for on screen is queued for the Worker, which finds nothing left uncovered.
        var request = await api.PostAsJsonAsync("/api/billing-issues/coverage-check", new { }, ct).OkAsync(ct, HttpStatusCode.Accepted);
        await using (var scope = factory.Services.CreateTenantScope("ba_safety"))
        {
            Assert.Equal(1, await LegalDesk.Modules.Billing.BillingModule.RunRequestedCoverageChecksAsync(scope.ServiceProvider, ct));
        }

        var done = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-issues/coverage-check/{request["id"]}", ct))!;
        Assert.Equal(0, (int)done["openIssues"]!);
        Assert.NotNull((string?)done["finishedAt"]);
    }
}
