using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Billing Arrangements, Acceptance Examples 1-6, 9 and 15 of docs/specs/billing-arrangements.md (ADR-0045). Synthetic data only.</summary>
public sealed class BillingArrangementApiTests(DatabaseFixture database)
{
    private static readonly string ThisMonth = FirmClock.ThisMonth().ToString("yyyy-MM-01");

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
        Assert.Equal("coverage-overlap", (string)problem["code"]!);
        Assert.Contains("1 – Consultoria Fictícia", (string)problem["message"]!);
        Assert.Contains("2026-12", (string)problem["message"]!);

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
                await export.WriteAsync(stream, null, ct);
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
        var (factory, api, ct) = await ApiAsync("ba_migrate");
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
        // Its stored status was computed by the migration for this month (the list counts it as ready).
        var listed = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements?clientId={client["id"]}&status=Ready", ct))!;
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
        var other = await api.PostAsJsonAsync("/api/billing-arrangements", new { clientId = (string)client["id"]!, name = "Mensal", feeTypeId = await FeeTypeAsync(api, "HORA", ct) }, ct)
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

    [Fact]
    public async Task A_Matter_left_without_its_arrangement_gets_it_back_and_concurrent_moves_never_overlap()
    {
        var (factory, api, ct) = await ApiAsync("ba_repair");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var matter = await MatterAsync(api, client, "Consultoria", ct);
        var matterId = Guid.Parse((string)matter["id"]!);

        // A Matter's last coverage row can't be removed (it can be ended).
        var own = await api.OwnArrangementAsync(matterId.ToString(), ct);
        var emptied = await api.PutAsJsonAsync($"/api/billing-arrangements/{own["id"]}/coverage", new { version = (int)own["version"]!, coverage = Array.Empty<object>() }, ct);
        Assert.Equal("coverage:last-coverage", Path(await ProblemAsync(emptied, ct)));

        // As if the Matter's creation had failed after saving the Matter: reading its Billing card changes nothing, and the
        // Coverage Check makes its own arrangement again, with an issue saying so.
        await using (var scope = factory.Services.CreateTenantScope("ba_repair"))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await db.Coverage.Where(c => c.MatterId == matterId).ExecuteDeleteAsync(ct);
        }

        Assert.Empty((await api.GetFromJsonAsync<JsonObject>($"/api/matters/{matterId}/billing-coverage", ct))!["rows"]!.AsArray());
        await using (var scope = factory.Services.CreateTenantScope("ba_repair"))
        {
            await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
            {
                await using var parallel = factory.Services.CreateTenantScope("ba_repair");
                await LegalDesk.Modules.Billing.BillingModule.RunCoverageCheckAsync(parallel.ServiceProvider, ct);
            }));
        }

        var repaired = await api.OwnArrangementAsync(matterId.ToString(), ct);
        Assert.Equal(4, repaired["coverage"]!.AsArray().Count);
        var repairedIssue = Assert.Single((await api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?matterId={matterId}", ct))!["items"]!.AsArray(),
            i => (string)i!["code"]! == "arrangement-repaired")!;
        Assert.Equal((string)repaired["id"]!, (string)repairedIssue["arrangement"]!["id"]!);
        Assert.Equal((string)client["id"]!, (string)repairedIssue["client"]!["id"]!);

        // Saving the repaired arrangement is reviewing it: its issue is resolved (spec §13a).
        await api.PutPayorsAsync(repaired, [.. repaired["payors"]!.AsArray().Select(p => (object)new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! })], ct).OkAsync(ct);
        Assert.Equal("Resolved", (string)(await api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?arrangementId={repaired["id"]}", ct))!["items"]![0]!["state"]!);

        // Two Users move the Matter's expenses to two arrangements at once: one wins, and coverage never overlaps.
        var targets = new List<string>();
        foreach (var name in new[] { "Despesas A", "Despesas B" })
        {
            targets.Add((string)(await api.PostAsJsonAsync("/api/billing-arrangements", new { clientId = (string)client["id"]!, name, feeTypeId = await FeeTypeAsync(api, "HORA", ct) }, ct)
                .OkAsync(ct, HttpStatusCode.Created))["id"]!);
        }

        await Task.WhenAll(targets.Select(t => factory.CreateClient().As("ana.admin", "ba_repair", "tenant-admin", "user")
            .PostAsJsonAsync($"/api/matters/{matterId}/billing-coverage/move", new { itemKind = "Expenses", arrangementId = t, fromMonth = ThisMonth, reason = "Corrida" }, ct)));
        await using (var scope = factory.Services.CreateTenantScope("ba_repair"))
        {
            var rows = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Coverage.AsNoTracking()
                .Where(c => c.MatterId == matterId && c.ItemKind == ItemKind.Expenses).ToListAsync(ct);
            Assert.All(rows, r => Assert.DoesNotContain(rows, o => o != r && o.Overlaps(r.FromMonth, r.ToMonth)));
            Assert.Single(rows, r => r.ToMonth is null);
        }
    }

    [Fact]
    public async Task The_list_counts_statuses_from_a_stored_column_over_a_large_Tenant()
    {
        var (factory, api, ct) = await ApiAsync("ba_large");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        await MatterAsync(api, client, "Consultoria", ct);
        const int Rows = 20_000;
        await using (var scope = factory.Services.CreateTenantScope("ba_large"))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var clientLit = Literal(db, Guid.Parse((string)client["id"]!));
            var insert = db.IsOracle()
                ? $"INSERT INTO BILLING_ARRANGEMENT (ID, CODE, NAME, NAME_KEY, NAME_SEARCH, CLIENT_ID, CURRENCY, INVOICE_LANGUAGE, ACTIVE, STATUS, STATUS_MONTH, PAYORS_CHANGED_BY_USER, CREATED_BY, CREATED_AT, UPDATED_BY, UPDATED_AT, VERSION) " +
                  $"SELECT SYS_GUID(), 'L' || LEVEL, 'Lote ' || LEVEL, 'lote ' || LEVEL, 'LOTE ' || LEVEL, {clientLit}, 'BRL', 'pt-BR', CASE WHEN MOD(LEVEL, 10) = 0 THEN 0 ELSE 1 END, 'Ready', '0001-01-01', 0, 't', SYSTIMESTAMP, 't', SYSTIMESTAMP, 0 FROM DUAL CONNECT BY LEVEL <= {Rows}"
                : $"INSERT INTO billing_arrangement (id, code, name, name_key, name_search, client_id, currency, invoice_language, active, status, status_month, payors_changed_by_user, created_by, created_at, updated_by, updated_at, version) " +
                  $"SELECT gen_random_uuid(), 'L' || n, 'Lote ' || n, 'lote ' || n, 'LOTE ' || n, {clientLit}, 'BRL', 'pt-BR', n % 10 <> 0, 'Ready', DATE '0001-01-01', FALSE, 't', now(), 't', now(), 0 FROM generate_series(1, {Rows}) n";
            await db.Database.ExecuteSqlRawAsync(insert, ct); // synthetic rows, literals only
        }

        // The nightly job makes the stale statuses this month's in three set-based updates; the list's counts are one grouped query.
        var started = System.Diagnostics.Stopwatch.StartNew();
        await using (var scope = factory.Services.CreateTenantScope("ba_large"))
        {
            await LegalDesk.Modules.Billing.BillingModule.RunCoverageCheckAsync(scope.ServiceProvider, ct);
        }

        var list = (await api.GetFromJsonAsync<JsonObject>("/api/billing-arrangements?pageSize=10", ct))!;
        var first = started.Elapsed;
        Assert.Equal((1, Rows * 9 / 10, Rows / 10), ((int)list["counts"]!["ready"]!, (int)list["counts"]!["incomplete"]!, (int)list["counts"]!["inactive"]!));
        started.Restart();
        await api.GetFromJsonAsync<JsonObject>("/api/billing-arrangements?pageSize=10&status=Incomplete", ct);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10) && first < TimeSpan.FromSeconds(60), $"first {first}, then {started.Elapsed}");
    }

    [Fact]
    public async Task Payor_candidates_are_for_those_who_edit_arrangements_and_mask_CPFs_without_the_export_Permission()
    {
        var (factory, api, ct) = await ApiAsync("ba_candidates");
        await using var _ = factory;
        await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Pessoa Candidata", taxId = "39053344705" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var lawyer = factory.CreateClient().As("bruno.lawyer", "ba_candidates", "user");
        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.GetAsync("/api/billing-arrangements/payor-candidates?search=Candidata", ct)).StatusCode);
        Assert.Equal("39053344705", (string)(await api.GetFromJsonAsync<JsonArray>("/api/billing-arrangements/payor-candidates?search=Candidata", ct))![0]!["taxId"]!);

        var profiles = (await api.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!;
        var custom = await api.PostAsJsonAsync("/api/access/profiles", new { name = "Regras sem CPF", permissions = new[] { "billing-arrangements.edit" } }, ct).OkAsync(ct, HttpStatusCode.Created);
        await api.PutAsJsonAsync("/api/access/users/carla.regras/profiles", new { profileIds = new[] { (string)custom["id"]! } }, ct).OkAsync(ct);
        var carla = factory.CreateClient().As("carla.regras", "ba_candidates", "user");
        Assert.Equal("***.533.447-**", (string)(await carla.GetFromJsonAsync<JsonArray>("/api/billing-arrangements/payor-candidates?search=Candidata", ct))![0]!["taxId"]!);

        // The built-in Faturista edits arrangements too (owner decision 2026-11-30).
        var clerk = profiles.Single(p => (string?)p!["builtInKey"] == "billing-clerk")!;
        Assert.Contains("billing-arrangements.edit", clerk["permissions"]!.AsArray().Select(p => (string)p!));
    }

    [Fact]
    public async Task The_data_migration_runs_again_after_failing_at_any_step()
    {
        var (factory, api, ct) = await ApiAsync("ba_rerun");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var matter = await MatterAsync(api, client, "Consultoria", ct, openedOn: "2025-03-17");
        var matterId = matter["id"]!.ToString();
        var payorId = (string)(await api.OwnArrangementAsync(matterId, ct))["payors"]![0]!["id"]!;
        await using var scope = factory.Services.CreateTenantScope("ba_rerun");
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var oracle = db.IsOracle();
        var statements = LegalDesk.Modules.Billing.Infrastructure.Migrations.PayorsToArrangementsSql.UpStatements(oracle);

        // A run that stopped after k statements (committed, as Oracle commits DDL), then the migration run again from the start.
        foreach (var k in new[] { 1, 4, 6, 8, statements.Count - 1, statements.Count })
        {
            await db.GetService<IMigrator>().MigrateAsync("BillingArrangements", ct);
            foreach (var statement in statements.Take(k))
            {
                await db.Database.ExecuteSqlRawAsync(statement, ct); // the migration's own frozen SQL
            }

            await db.GetService<IMigrator>().MigrateAsync(null, ct);
            db.ChangeTracker.Clear();
            var arrangement = await db.Arrangements.AsNoTracking().Include(a => a.Coverage).SingleAsync(a => a.Id == Guid.Parse(matterId), ct);
            Assert.Equal((4, payorId), (arrangement.Coverage.Count, Assert.Single(arrangement.Payors).Id.ToString()));
        }

        // The Oracle schema statements are guarded too: run again over the finished schema, they change nothing.
        if (oracle)
        {
            foreach (var statement in LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle.OracleBillingArrangementsDdl.Statements)
            {
                await db.Database.ExecuteSqlRawAsync(LegalDesk.Modules.Billing.Infrastructure.Migrations.PayorsToArrangementsSql.Guarded(statement, -955, -2260, -2261, -2264, -2275, -1408), ct);
            }
        }
    }

    [Fact]
    public async Task The_Matters_list_shows_filters_and_exports_the_arrangements_that_bill_each_Matter_only_with_billing_arrangements_view()
    {
        var (factory, api, ct) = await ApiAsync("ba_list");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var m1 = await MatterAsync(api, client, "Consultoria Fictícia", ct);
        var m2 = await MatterAsync(api, client, "Contencioso Fictício", ct);
        var own2 = await api.OwnArrangementAsync((string)m2["id"]!, ct);
        // m1's expenses go to a shared arrangement from this month: its row lists both, each with its kinds.
        var shared = await api.PostAsJsonAsync("/api/billing-arrangements", new
        {
            clientId = (string)client["id"]!,
            name = "Despesas juntas",
            feeTypeId = await FeeTypeAsync(api, "HORA", ct),
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        await api.PostAsJsonAsync($"/api/matters/{m1["id"]}/billing-coverage/move", new
        {
            itemKind = "Expenses",
            arrangementId = (string)shared["id"]!,
            fromMonth = TenantMonth(),
            reason = "Despesas faturadas juntas",
        }, ct).OkAsync(ct);

        var page = (await api.GetFromJsonAsync<JsonObject>("/api/matters?sort=title", ct))!["items"]!.AsArray();
        var row1 = page.Single(i => (string)i!["id"]! == (string)m1["id"]!)!;
        Assert.Equal(
            ["1 – Consultoria Fictícia:Fees,Services,SuccessFees", "Despesas juntas:Expenses"],
            row1["billingArrangements"]!.AsArray().Select(a => $"{a!["name"]}:{string.Join(',', a["kinds"]!.AsArray().Select(k => (string)k!))}").ToArray());
        var row2 = page.Single(i => (string)i!["id"]! == (string)m2["id"]!)!;
        Assert.Equal((string)own2["id"]!, (string)Assert.Single(row2["billingArrangements"]!.AsArray())!["id"]!);

        // The filter: the Matters the arrangement bills this month (in), or the others (notIn).
        async Task<string[]> TitlesAsync(HttpClient who, string filter) =>
            (await who.GetFromJsonAsync<JsonObject>($"/api/matters?sort=title&f={Uri.EscapeDataString(filter)}", ct))!["items"]!.AsArray()
                .Select(i => (string)i!["title"]!).ToArray();
        Assert.Equal(["Consultoria Fictícia"], await TitlesAsync(api, $"billingArrangementId:in:{shared["id"]}"));
        Assert.Equal(["Contencioso Fictício"], await TitlesAsync(api, $"billingArrangementId:notIn:{shared["id"]}"));
        Assert.Equal(["Consultoria Fictícia", "Contencioso Fictício"], await TitlesAsync(api, $"billingArrangementId:in:{shared["id"]},{own2["id"]}"));
        Assert.Equal(HttpStatusCode.BadRequest, (await api.GetAsync("/api/matters?f=billingArrangementId:eq:x", ct)).StatusCode);

        // The export: codes and names, the kinds when several arrangements bill the Matter.
        async Task<string> CsvAsync(params string[] permissions)
        {
            await using var scope = factory.Services.CreateTenantScope("ba_list");
            var source = scope.ServiceProvider.GetServices<IListExportSource>().Single(x => x.Key == "matters");
            var plan = await source.PrepareAsync("sort=title", new ExportActor("ana.admin", permissions.ToHashSet()), ct);
            using var file = new MemoryStream();
            await plan.Export!.WriteAsync(file, null, ct);
            return System.Text.Encoding.UTF8.GetString(file.ToArray());
        }

        var csv = await CsvAsync(Permissions.BillingArrangementsView);
        Assert.Contains("billing_arrangements", csv, StringComparison.Ordinal);
        Assert.Contains("1 – Consultoria Fictícia (Fees, Services, SuccessFees); Despesas juntas (Expenses)", csv, StringComparison.Ordinal);

        // Without billing-arrangements.view (Advogado): no arrangements in the rows, the filter refused.
        await api.PutAsJsonAsync("/api/access/users/bruno.lawyer/profiles", new { profileIds = new[] { await ProfileIdAsync(api, "lawyer", ct) } }, ct).OkAsync(ct);
        var lawyer = factory.CreateClient().As("bruno.lawyer", "ba_list", "user");
        var theirs = (await lawyer.GetFromJsonAsync<JsonObject>("/api/matters?sort=title", ct))!["items"]!.AsArray();
        Assert.Equal(2, theirs.Count);
        Assert.All(theirs, i => Assert.Null(i!["billingArrangements"]));
        var refused = await lawyer.GetAsync($"/api/matters?f=billingArrangementId:in:{shared["id"]}", ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("field-not-permitted", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.DoesNotContain("billing_arrangements", await CsvAsync(), StringComparison.Ordinal);
    }

    /// <summary>This month in the Tenant's time zone, as the server's clock reads "this month" (not UTC: they differ for 3 hours a month).</summary>
    [Fact]
    public async Task Rule_16_a_child_Matter_rides_its_parents_arrangements()
    {
        var (factory, api, ct) = await ApiAsync("ba_child");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var parent = await MatterAsync(api, client, "Contrato principal fictício", ct, openedOn: "2026-11-03");
        var parentId = (string)parent["id"]!;
        var parentOwn = await api.OwnArrangementAsync(parentId, ct);
        var month = FirmClock.ThisMonth().ToString("yyyy-MM-01");

        // A new child gets no arrangement of its own: each kind joins the parent's arrangement from its opening month.
        var child = await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Filho fictício", openedOn = "2026-11-10", parentMatterId = parentId }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var childId = (string)child["id"]!;
        var card = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{childId}/billing-coverage", ct))!;
        Assert.All(card["kinds"]!.AsArray(), k => Assert.Equal((string)parentOwn["id"]!, (string)k!["arrangement"]!["id"]!));
        Assert.Single((await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements?clientId={client["id"]}&pageSize=100", ct))!["items"]!.AsArray());

        // Moving a kind of the child elsewhere is refused, naming the parent's arrangement; moving the parent's own is allowed.
        var other = await api.PostAsJsonAsync("/api/billing-arrangements", new { clientId = (string)client["id"]!, name = "Outra regra", feeTypeId = await FeeTypeAsync(api, "HORA", ct) }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var refused = await api.PostAsJsonAsync($"/api/matters/{childId}/billing-coverage/move", new { itemKind = "Expenses", arrangementId = (string)other["id"]!, fromMonth = month, reason = "Teste" }, ct);
        Assert.Equal("arrangementId:child-matter-rides-parent", Path(await ProblemAsync(refused, ct)));

        // Adding the child to another arrangement's coverage is refused too.
        other = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{other["id"]}", ct))!;
        var adding = await api.PutAsJsonAsync($"/api/billing-arrangements/{other["id"]}/coverage", new
        {
            version = (int)other["version"]!,
            coverage = new[] { new { matterId = childId, itemKind = "Services", fromMonth = "2027-06-01" } },
        }, ct);
        Assert.Equal("coverage[0].matterId:child-matter-rides-parent", Path(await ProblemAsync(adding, ct)));

        // An existing Matter on its own arrangement can't become a child until its coverage rides the parent; moving each kind there
        // (as the editor does after asking) lets the save through.
        var loose = await MatterAsync(api, client, "Caso solto fictício", ct, openedOn: "2026-11-04");
        var looseId = (string)loose["id"]!;
        loose = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{looseId}", ct))!;
        object Body(JsonObject m) => new { version = (int)m["version"]!, title = (string)m["title"]!, openedOn = (string)m["openedOn"]!, confidential = false, parentMatterId = parentId };
        var becoming = await api.PutAsJsonAsync($"/api/matters/{looseId}", Body(loose), ct);
        Assert.Equal("parentMatterId:child-matter-rides-parent", Path(await ProblemAsync(becoming, ct)));
        foreach (var kind in new[] { "Fees", "Services", "Expenses", "SuccessFees" })
        {
            await api.PostAsJsonAsync($"/api/matters/{looseId}/billing-coverage/move", new { itemKind = kind, arrangementId = (string)parentOwn["id"]!, fromMonth = month, reason = "Caso filho" }, ct).OkAsync(ct);
        }

        await api.PutAsJsonAsync($"/api/matters/{looseId}", Body(loose), ct).OkAsync(ct);

        // The Matters list shows and filters by the parent; the export carries its code.
        var children = (await api.GetFromJsonAsync<JsonObject>($"/api/matters?f=parentMatterId:in:{parentId}&pageSize=100", ct))!["items"]!.AsArray();
        Assert.Equal(["Caso solto fictício", "Filho fictício"], children.Select(c => (string)c!["title"]!).Order(StringComparer.Ordinal));
        Assert.All(children, c => Assert.Equal((string)parent["code"]!, (string)c!["parentMatter"]!["code"]!));
        var roots = (await api.GetFromJsonAsync<JsonObject>("/api/matters?f=parentMatterId:empty&pageSize=100", ct))!["items"]!.AsArray();
        Assert.Equal(["Contrato principal fictício"], roots.Select(c => (string)c!["title"]!));

        // When the parent's kind moves, its children move with it, in the same action.
        await api.PostAsJsonAsync($"/api/matters/{parentId}/billing-coverage/move", new { itemKind = "Expenses", arrangementId = (string)other["id"]!, fromMonth = month, reason = "Despesas juntas" }, ct).OkAsync(ct);
        foreach (var id in new[] { childId, looseId })
        {
            var kinds = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{id}/billing-coverage", ct))!["kinds"]!.AsArray();
            Assert.Equal((string)other["id"]!, (string)kinds.Single(k => (string)k!["itemKind"]! == "Expenses")!["arrangement"]!["id"]!);
            Assert.Equal((string)parentOwn["id"]!, (string)kinds.Single(k => (string)k!["itemKind"]! == "Fees")!["arrangement"]!["id"]!);
        }

        // A coverage save that gives the parent's services to another arrangement from 2027-03 takes the children's along.
        other = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{other["id"]}", ct))!;
        var services = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{parentOwn["id"]}", ct))!;
        await api.PutAsJsonAsync($"/api/billing-arrangements/{services["id"]}/coverage", new
        {
            version = (int)services["version"]!,
            coverage = services["coverage"]!.AsArray().Select(c => new
            {
                matterId = (string)c!["matterId"]!,
                itemKind = (string)c["itemKind"]!,
                fromMonth = (string)c["fromMonth"]!,
                toMonth = (string)c["matterId"]! == parentId && (string)c["itemKind"]! == "Services" ? "2027-02-01" : (string?)c["toMonth"],
            }),
        }, ct).OkAsync(ct);
        var later = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{other["id"]}", ct))!;
        await api.PutAsJsonAsync($"/api/billing-arrangements/{other["id"]}/coverage", new
        {
            version = (int)later["version"]!,
            coverage = later["coverage"]!.AsArray().Select(c => new { matterId = (string)c!["matterId"]!, itemKind = (string)c["itemKind"]!, fromMonth = (string)c["fromMonth"]!, toMonth = (string?)c["toMonth"] })
                .Append(new { matterId = parentId, itemKind = "Services", fromMonth = "2027-03-01", toMonth = (string?)null }),
        }, ct).OkAsync(ct);
        var march = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{childId}/billing-coverage?month=2027-03-01", ct))!["kinds"]!.AsArray();
        Assert.Equal((string)other["id"]!, (string)march.Single(k => (string)k!["itemKind"]! == "Services")!["arrangement"]!["id"]!);

        // Three levels: a grandchild joins the top arrangement, and follows when the top Matter's success fees move.
        var grandchild = (string)(await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Neto fictício", openedOn = "2026-11-12", parentMatterId = childId }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        async Task<string> KindOn(string matter, string kind, string onMonth) =>
            (string)(await api.GetFromJsonAsync<JsonObject>($"/api/matters/{matter}/billing-coverage?month={onMonth}", ct))!["kinds"]!.AsArray()
                .Single(k => (string)k!["itemKind"]! == kind)!["arrangement"]!["id"]!;
        Assert.Equal((string)parentOwn["id"]!, await KindOn(grandchild, "Fees", month));

        // A move dated in the past: the children follow from the current month only; their past months keep their arrangement.
        await api.PostAsJsonAsync($"/api/matters/{parentId}/billing-coverage/move", new { itemKind = "SuccessFees", arrangementId = (string)other["id"]!, fromMonth = "2026-11-01", reason = "Êxito junto" }, ct).OkAsync(ct);
        foreach (var id in new[] { childId, grandchild })
        {
            Assert.Equal((string)other["id"]!, await KindOn(id, "SuccessFees", month));
            if (string.CompareOrdinal(month, "2026-12-01") >= 0)
            {
                Assert.Equal((string)parentOwn["id"]!, await KindOn(id, "SuccessFees", "2026-11-01"));
            }
        }

        // A backdated child copies the parent's coverage segment by segment: the expenses moved this month, so before it they were
        // billed by the parent's own arrangement and from it by the other.
        var backdated = (string)(await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Filho retroativo", openedOn = "2026-11-04", parentMatterId = parentId }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        Assert.Equal((string)other["id"]!, await KindOn(backdated, "Expenses", month));
        if (string.CompareOrdinal(month, "2026-12-01") >= 0)
        {
            Assert.Equal((string)parentOwn["id"]!, await KindOn(backdated, "Expenses", "2026-11-01"));
        }
    }

    [Fact]
    public async Task Rule_16_re_parenting_takes_sub_Matters_along_compares_month_by_month_and_the_nightly_check_repairs_a_child()
    {
        var (factory, api, ct) = await ApiAsync("ba_child_repair");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var month = FirmClock.ThisMonth().ToString("yyyy-MM-01");
        var top = await MatterAsync(api, client, "Principal fictício", ct, openedOn: "2026-11-02");
        var topOwn = await api.OwnArrangementAsync((string)top["id"]!, ct);

        // A Matter with its own child: moving both kinds onto the top arrangement, then making it a child of the top Matter.
        var middle = await MatterAsync(api, client, "Intermediário fictício", ct, openedOn: "2026-11-03");
        var middleId = (string)middle["id"]!;
        var below = (string)(await api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title = "Neto fictício", openedOn = "2026-11-04", parentMatterId = middleId }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
        foreach (var kind in new[] { "Fees", "Services", "Expenses", "SuccessFees" })
        {
            // Two moves on the same arrangement leave two rows; month by month they still equal the top's one row.
            await api.PostAsJsonAsync($"/api/matters/{middleId}/billing-coverage/move", new { itemKind = kind, arrangementId = (string)topOwn["id"]!, fromMonth = month, reason = "Junto" }, ct).OkAsync(ct);
        }

        middle = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{middleId}", ct))!;
        await api.PutAsJsonAsync($"/api/matters/{middleId}", new { version = (int)middle["version"]!, title = (string)middle["title"]!, openedOn = (string)middle["openedOn"]!, confidential = false, parentMatterId = (string)top["id"]! }, ct)
            .OkAsync(ct);
        async Task<string> FeesOf(string matter) =>
            (string)(await api.GetFromJsonAsync<JsonObject>($"/api/matters/{matter}/billing-coverage", ct))!["kinds"]!.AsArray()
                .Single(k => (string)k!["itemKind"]! == "Fees")!["arrangement"]!["id"]!;
        Assert.Equal((string)topOwn["id"]!, await FeesOf(below)); // the sub-Matter followed

        // A child left elsewhere (a follow that failed after Legal's save): the nightly check moves it back and resolves its issue.
        var stray = await api.PostAsJsonAsync("/api/billing-arrangements", new { clientId = (string)client["id"]!, name = "Avulsa", feeTypeId = await FeeTypeAsync(api, "HORA", ct) }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        await using (var scope = factory.Services.CreateTenantScope("ba_child_repair"))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var belowId = Guid.Parse(below);
            var strayId = Guid.Parse((string)stray["id"]!);
            await db.Coverage.Where(c => c.MatterId == belowId && c.ItemKind == ItemKind.Fees).ExecuteUpdateAsync(u => u.SetProperty(c => c.ArrangementId, strayId), ct);
            db.Issues.Add(LegalDesk.Modules.Billing.Domain.BillingIssue.Open("child-not-on-parent", belowId, Guid.Parse((string)client["id"]!), ItemKind.Expenses,
                FirmClock.ThisMonth(), "test", DateTimeOffset.UtcNow, FirmClock.ThisMonth()));
            await db.SaveChangesAsync(ct);
        }

        Assert.Equal((string)stray["id"]!, await FeesOf(below));
        await using (var scope = factory.Services.CreateTenantScope("ba_child_repair"))
        {
            await LegalDesk.Modules.Billing.BillingModule.RunCoverageCheckAsync(scope.ServiceProvider, ct);
        }

        Assert.Equal((string)topOwn["id"]!, await FeesOf(below));
        var issues = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?matterId={below}&code=child-not-on-parent", ct))!["items"]!.AsArray();
        Assert.Equal("Resolved", (string)Assert.Single(issues)!["state"]!);

        // A month already on a Pre-bill of the stray arrangement can't move: the child stays there and the issue opens for its fees.
        var belowGuid = Guid.Parse(below);
        await using (var scope = factory.Services.CreateTenantScope("ba_child_repair"))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var strayId = Guid.Parse((string)stray["id"]!);
            await db.Coverage.Where(c => c.MatterId == belowGuid && c.ItemKind == ItemKind.Fees).ExecuteUpdateAsync(u => u.SetProperty(c => c.ArrangementId, strayId), ct);
            db.Prebills.Add(LegalDesk.Modules.Billing.Domain.Prebill.Generate(990001, strayId, Guid.Parse((string)client["id"]!), null, FirmClock.ThisMonth().AddMonths(1).AddDays(-1),
                "Fees", "BRL", null, null, "{}", "test", null, null, "test", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        await using (var scope = factory.Services.CreateTenantScope("ba_child_repair"))
        {
            await LegalDesk.Modules.Billing.BillingModule.RunCoverageCheckAsync(scope.ServiceProvider, ct);
        }

        Assert.Equal((string)stray["id"]!, await FeesOf(below));
        var blocked = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?matterId={below}&code=child-not-on-parent&state=Open", ct))!["items"]!.AsArray();
        Assert.Equal("Fees", (string)Assert.Single(blocked)!["itemKind"]!);

        // No longer a child: the next check resolves its issue.
        var belowMatter = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{below}", ct))!;
        await api.PutAsJsonAsync($"/api/matters/{below}", new { version = (int)belowMatter["version"]!, title = (string)belowMatter["title"]!, openedOn = (string)belowMatter["openedOn"]!, confidential = false, parentMatterId = (string?)null }, ct)
            .OkAsync(ct);
        await using (var scope = factory.Services.CreateTenantScope("ba_child_repair"))
        {
            await LegalDesk.Modules.Billing.BillingModule.RunCoverageCheckAsync(scope.ServiceProvider, ct);
        }

        Assert.Empty((await api.GetFromJsonAsync<JsonObject>($"/api/billing-issues?matterId={below}&code=child-not-on-parent&state=Open", ct))!["items"]!.AsArray());
    }

    private static string TenantMonth() =>
        TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, LegalDesk.Platform.Calendar.Contracts.BusinessCalendar.DefaultTimeZone).ToString("yyyy-MM-01", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<string> ProfileIdAsync(HttpClient api, string builtInKey, CancellationToken ct) =>
        (string)(await api.GetFromJsonAsync<JsonArray>("/api/access/profiles", ct))!.Single(p => (string?)p!["builtInKey"] == builtInKey)!["id"]!;

    private static async Task<string> OwnProfessionalAsync(HttpClient api, CancellationToken ct)
    {
        var category = (string)(await api.PostAsJsonAsync("/api/professional-categories", new { code = "ADV", name = "Advogado" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        var person = (string)(await api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Ana Fictícia", taxId = "11144477735" }, ct).OkAsync(ct, HttpStatusCode.Created))["id"]!;
        return (string)(await api.PostAsJsonAsync("/api/professionals",
            new { personId = person, initials = "AF", startedOn = "2024-01-02", login = "ana.admin", period = new { officeId = await StaffReferences.OfficeAsync(api), practiceGroupId = await StaffReferences.PracticeGroupAsync(api), categoryId = category, partner = false, dailyHours = 8m } }, ct)
            .OkAsync(ct, HttpStatusCode.Created))["id"]!;
    }

    private static string Literal(DbContext db, Guid id) => db.IsOracle() ? $"HEXTORAW('{Convert.ToHexString(id.ToByteArray())}')" : $"'{id}'";

    private static string Path(JsonObject problem) => $"{problem["path"]}:{problem["code"]}";

    private static async Task<JsonObject> ProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{(int)response.StatusCode}: {body}");
        return JsonNode.Parse(body)!["problems"]!.AsArray().First()!.AsObject();
    }

    private static async Task<string> FeeTypeAsync(HttpClient api, string code, CancellationToken ct) =>
        (string)(await api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == code)!["id"]!;

    private static Task<JsonObject> ClientAsync(HttpClient api, string cnpj, CancellationToken ct) =>
        api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa " + cnpj, taxId = cnpj, addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);

    private static Task<JsonObject> MatterAsync(HttpClient api, JsonObject client, string title, CancellationToken ct, string? openedOn = null) =>
        api.PostAsJsonAsync("/api/matters", new { clientId = (string)client["id"]!, title, openedOn }, ct).OkAsync(ct, HttpStatusCode.Created);

    private async Task<(ApiFactory Factory, HttpClient Api, CancellationToken Ct)> ApiAsync(string tenant)
    {
        var factory = new ApiFactory(database);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, TestContext.Current.CancellationToken);
        }

        return (factory, factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user"), TestContext.Current.CancellationToken);
    }
}
