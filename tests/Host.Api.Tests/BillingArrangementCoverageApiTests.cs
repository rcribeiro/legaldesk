using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Infrastructure;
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

/// <summary>Billing Arrangements: coverage repair, the child-Matter rule (rule 16), the data migration, the list over a large Tenant and Payor candidates (docs/specs/billing-arrangements.md, ADR-0045). Synthetic data only.</summary>
public sealed class BillingArrangementCoverageApiTests(DatabaseFixture database) : BillingArrangementApiTestBase(database)
{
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
            targets.Add((string)(await api.PostAsJsonAsync("/api/billing-arrangements", new { billingOfficeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, name, feeTypeId = await FeeTypeAsync(api, "HORA", ct) }, ct)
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
        var (factory, api, ct) = await ApiAsync("ba_rerun", realMigrations: true);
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
            billingOfficeId = await StaffReferences.OfficeAsync(api),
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
            await plan.Export!.WriteAsync(file, null, LegalDesk.Platform.Tenancy.Contracts.Lists.ListCsvLanguage.Machine, ct);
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
        var child = await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title = "Filho fictício", openedOn = "2026-11-10", parentMatterId = parentId }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        var childId = (string)child["id"]!;
        var card = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{childId}/billing-coverage", ct))!;
        Assert.All(card["kinds"]!.AsArray(), k => Assert.Equal((string)parentOwn["id"]!, (string)k!["arrangement"]!["id"]!));
        Assert.Single((await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements?clientId={client["id"]}&pageSize=100", ct))!["items"]!.AsArray());

        // Moving a kind of the child elsewhere is refused, naming the parent's arrangement; moving the parent's own is allowed.
        var other = await api.PostAsJsonAsync("/api/billing-arrangements", new { billingOfficeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, name = "Outra regra", feeTypeId = await FeeTypeAsync(api, "HORA", ct) }, ct)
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
        var grandchild = (string)(await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title = "Neto fictício", openedOn = "2026-11-12", parentMatterId = childId }, ct)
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
        var backdated = (string)(await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title = "Filho retroativo", openedOn = "2026-11-04", parentMatterId = parentId }, ct)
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
        var below = (string)(await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title = "Neto fictício", openedOn = "2026-11-04", parentMatterId = middleId }, ct)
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
        var stray = await api.PostAsJsonAsync("/api/billing-arrangements", new { billingOfficeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, name = "Avulsa", feeTypeId = await FeeTypeAsync(api, "HORA", ct) }, ct)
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
}
