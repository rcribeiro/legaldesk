using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Set-based emission = item-by-item emission, as a property (docs/specs/prebill-review.md §4 "How it is tested"): seeded random worlds
/// over the method mixes (hourly with percentage and fixed discounts and several Payors, one with its own discount and sometimes invoiced
/// in USD; a per-invoice cap in USD with a Carried Balance; an overall cap; Valor mínimo; Misto in USD with its Excess Periods; fixed
/// instalments; a Matter valued in USD under a BRL arrangement, converted at a typed USD → BRL rate (billing-methods-m3b.md §3.4); a
/// Professional whose Category has no rate), odd minutes, two rates, three Categories, entries over five months,
/// some deferred. Each unit runs by both paths in its own transaction, rolled back after the probe reads what it wrote (every line with
/// its line ordinal, section, discount line, Payor total, rounding group, period, instalment and Cap Ledger row), or the Billing Issues
/// it raised; the two must be equal. Seeds: <c>LEGALDESK_PROPERTY_SEEDS</c> (CI: 300 on PostgreSQL, 100 on Oracle; the weekly suite 1,000). Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillSetBasedPropertyTests(DatabaseFixture database)
{
    /// <summary>300 on PostgreSQL; 100 on Oracle, whose shard would otherwise take 22 minutes for this class alone (measured 2026-12-03).</summary>
    private int Seeds => int.TryParse(Environment.GetEnvironmentVariable("LEGALDESK_PROPERTY_SEEDS"), out var n) ? n : database.Provider == DatabaseProvider.Oracle ? 100 : 300;

    [Fact(Timeout = 3_600_000)]
    public async Task Set_based_and_item_by_item_emission_write_the_same_Pre_bill_for_random_method_mixes()
    {
        await using var w = await World.CreateAsync(database, "pe_setprop");
        Assert.Equal(TestContext.Current.CancellationToken, w.Ct);
        var dayCount = new DateOnly(2026, 11, 30).DayNumber - new DateOnly(2026, 7, 1).DayNumber + 1;
        var compared = new Dictionary<string, int>();
        var recorded = new Dictionary<(string, DateOnly), int>(); // a Professional's day holds at most 24 h
        for (var seed = 1; seed <= Seeds; seed++)
        {
            var rnd = new Random(seed);

            // A few new entries: any Matter, mostly CF (SR, 400,00/h) and PL (250,37/h), sometimes ES (no rate: missing-rate).
            for (var i = rnd.Next(1, 5); i > 0; i--)
            {
                var roll = rnd.Next(10);
                var professional = roll < 6 ? w.Cf : roll < 9 ? w.Pl : w.Es;
                var day = new DateOnly(2026, 7, 1).AddDays(rnd.Next(dayCount));
                var minutes = rnd.Next(1, 300);
                if ((recorded[(professional, day)] = recorded.GetValueOrDefault((professional, day)) + minutes) <= 24 * 60)
                {
                    await w.EntryAsync(w.Matters[rnd.Next(w.Matters.Count)], professional, day, minutes);
                }
            }

            // Sometimes an Unbilled entry is deferred (prebill-review §3.6): picked up by a later batch whatever its "from".
            if (rnd.Next(10) < 3)
            {
                await w.DeferOneAsync(rnd, new DateOnly(2026, rnd.Next(8, 13), 1));
            }

            // Sometimes the hourly arrangement's discounts and Payor shares change.
            if (rnd.Next(2) == 0)
            {
                await w.ReshapeHourlyAsync(rnd);
            }

            var chosen = w.Arrangements.Where(_ => rnd.Next(3) == 0).ToList();
            if (chosen.Count == 0)
            {
                chosen.Add(w.Arrangements[rnd.Next(w.Arrangements.Count)]);
            }

            var to = new DateOnly(2026, rnd.Next(8, 12), 1).AddMonths(1).AddDays(-1);
            DateOnly? from = rnd.Next(2) == 0 ? null : new DateOnly(2026, rnd.Next(7, to.Month + 1), 1);
            foreach (var (outcome, n) in await w.CompareAsync(chosen, from, to, $"seed {seed}"))
            {
                compared[outcome] = compared.GetValueOrDefault(outcome) + n;
            }
        }

        // The seeds reached every kind of result (a generator that only ever raised Issues would prove nothing).
        Assert.True(compared.GetValueOrDefault("generated") >= Seeds / 3, string.Join(", ", compared));
        Assert.True(compared.GetValueOrDefault("issues") > 0, string.Join(", ", compared));
        Assert.True(compared.GetValueOrDefault("converted") > 0, string.Join(", ", compared)); // conversion was compared, not only skipped
    }

    /// <summary>
    /// A deferred entry with the batch's "from" set (prebill-review §3.6): (a) deferred into a month its arrangement covers, picked up
    /// whatever the "from"; (b) deferred, dated in a month another arrangement covered, picked up only by that one; (c) still deferred
    /// (its deferral ends after the batch), picked up by neither. Each is billed exactly once, by the right arrangement, on both paths.
    /// Then a deferred entry dated before a Valor mínimo's reference start: no period can bill it, so a Billing Issue
    /// (deferred-outside-period), never dropped silently; a deferred entry dated in a period already billed bills as a late entry.
    /// </summary>
    [Fact(Timeout = 600_000)]
    public async Task Deferred_entries_are_picked_up_once_by_the_arrangement_that_covers_their_month()
    {
        await using var w = await World.CreateAsync(database, "pe_deferred");
        var ct = TestContext.Current.CancellationToken;

        // M9 was billed by its own arrangement X until August; from September the hourly arrangement H covers it.
        var x = (string)(await w.Api.OwnArrangementAsync(w.M9, ct))["id"]!;
        await w.Api.PostAsJsonAsync($"/api/matters/{w.M9}/billing-coverage/move", new { itemKind = "Fees", arrangementId = w.Hourly, fromMonth = "2026-09-01", reason = "Mesmo contrato" }, ct).OkAsync(ct);
        var covered = await w.EntryAsync(w.M9, w.Cf, new DateOnly(2026, 9, 14), 61);     // (a) H's month, before the batch's "from"
        var otherArrangement = await w.EntryAsync(w.M9, w.Cf, new DateOnly(2026, 8, 20), 47); // (b) X's month
        var notYet = await w.EntryAsync(w.M9, w.Cf, new DateOnly(2026, 9, 3), 30);       // (c) deferred until after the batch
        var current = await w.EntryAsync(w.M9, w.Cf, new DateOnly(2026, 11, 5), 90);     // in the batch's months
        var plain = await w.EntryAsync(w.M9, w.Cf, new DateOnly(2026, 9, 20), 45);       // before "from", not deferred: not picked
        await w.DeferAsync(covered, new DateOnly(2026, 11, 1));
        await w.DeferAsync(otherArrangement, new DateOnly(2026, 11, 1));
        await w.DeferAsync(notYet, new DateOnly(2026, 12, 1));

        var picked = new Dictionary<string, List<string>>();
        foreach (var itemByItem in new[] { false, true })
        {
            var lines = await w.LinesAsync([w.Hourly, x], new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), itemByItem);
            foreach (var (arrangement, sources) in lines)
            {
                picked[$"{itemByItem}:{arrangement}"] = sources;
            }
        }

        foreach (var itemByItem in new[] { false, true })
        {
            var h = picked.GetValueOrDefault($"{itemByItem}:{w.Hourly}") ?? [];
            var xLines = picked.GetValueOrDefault($"{itemByItem}:{x}") ?? [];
            Assert.Contains(covered, h);
            Assert.Contains(current, h);
            Assert.DoesNotContain(otherArrangement, h);
            Assert.Equal([otherArrangement], xLines);
            Assert.DoesNotContain(notYet, h.Concat(xLines));
            Assert.DoesNotContain(plain, h.Concat(xLines));
            Assert.Equal(h.Count, h.Distinct().Count());
        }

        Assert.Equal(picked[$"False:{w.Hourly}"].Order(), picked[$"True:{w.Hourly}"].Order());

        // Valor mínimo from 01/09 (M5): a deferred entry of July can't be placed in any period: deferred-outside-period on both paths.
        var july = await w.EntryAsync(w.M5, w.Cf, new DateOnly(2026, 7, 10), 60);
        await w.DeferAsync(july, new DateOnly(2026, 10, 1));
        foreach (var itemByItem in new[] { false, true })
        {
            var issues = await w.IssuesAsync(w.Minimum, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), itemByItem);
            Assert.Contains(issues, i => i.Code == EmissionGenerator.DeferredOutsidePeriod && i.MatterId == Guid.Parse(w.M5) && i.Items == 1);
        }

        // Once its deferral is cleared it is an ordinary entry before the minimum began: left Unbilled, as before (no Issue).
        await w.DeferAsync(july, null);
        var september = await w.EntryAsync(w.M5, w.Cf, new DateOnly(2026, 9, 10), 60);
        var billed = await w.CommitAsync([w.Minimum], null, new DateOnly(2026, 9, 30));
        Assert.Contains(september, billed);

        // A deferred entry dated in September, a period already billed: a late entry on the next Pre-bill, with the period's adjustment.
        var late = await w.EntryAsync(w.M5, w.Cf, new DateOnly(2026, 9, 25), 30);
        await w.DeferAsync(late, new DateOnly(2026, 10, 1));
        foreach (var itemByItem in new[] { false, true })
        {
            var lines = await w.LinesAsync([w.Minimum], new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), itemByItem);
            Assert.Contains(late, lines[w.Minimum]);
        }
    }

    /// <summary>
    /// Oracle uses IX_TIME_ENTRY_DEFERRED (function-based) only when the deferred pickup filters by the index's own expression: the
    /// index's expression, read back from the data dictionary, is the one StageAsync filters by; and the plan of that filter, on a
    /// Tenant with many entries and few deferred, reads the index. PostgreSQL's index is a plain partial one.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task On_Oracle_the_deferred_pickup_filters_by_the_deferred_index_expression()
    {
        if (database.Provider != DatabaseProvider.Oracle)
        {
            return;
        }

        await using var w = await World.CreateAsync(database, "pe_defidx");
        Assert.Equal(TestContext.Current.CancellationToken, w.Ct);
        await using var scope = w.Factory.Services.CreateTenantScope(w.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(w.Ct);
        await using (var command = connection.CreateCommand())
        {
            // The Tenant's schema is the session's current schema, not its user; COLUMN_EXPRESSION is a LONG (fetched whole).
            command.CommandText = "SELECT COLUMN_EXPRESSION FROM ALL_IND_EXPRESSIONS WHERE INDEX_OWNER = SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA') "
                + "AND INDEX_NAME = 'IX_TIME_ENTRY_DEFERRED' AND COLUMN_POSITION = 1";
            ((dynamic)command).InitialLONGFetchSize = -1;
            var expression = Assert.IsType<string>(await command.ExecuteScalarAsync(w.Ct));
            static string Normal(string sql) => string.Concat(sql.Where(c => !char.IsWhiteSpace(c) && c != '"')).ToUpperInvariant();
            Assert.Equal(Normal(TimeExpenseDbContext.OracleDeferredMatter()), Normal(expression));
        }

        // A Tenant with 20,000 entries, 50 of them deferred, and statistics: the plan the optimiser picks at volume, not on an empty table.
        await w.EntryAsync(w.Matters[0], w.Cf, new DateOnly(2026, 9, 1), 30);
        async Task ExecuteAsync(string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(w.Ct);
        }

        var columns = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT COLUMN_NAME FROM ALL_TAB_COLS WHERE OWNER = SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA') AND TABLE_NAME = 'TIME_ENTRY' "
                + "AND VIRTUAL_COLUMN = 'NO' AND HIDDEN_COLUMN = 'NO' ORDER BY COLUMN_ID";
            await using var reader = await command.ExecuteReaderAsync(w.Ct);
            while (await reader.ReadAsync(w.Ct))
            {
                columns.Add(reader.GetString(0));
            }
        }

        var values = columns.Select(col => col switch { "ID" => "SYS_GUID()", "DEFERRED_UNTIL" => "NULL", _ => "E." + col });
        await ExecuteAsync($"INSERT INTO TIME_ENTRY ({string.Join(", ", columns)}) SELECT {string.Join(", ", values)} FROM TIME_ENTRY E, "
            + "(SELECT LEVEL N FROM DUAL CONNECT BY LEVEL <= 20000) WHERE ROWNUM <= 20000");
        await ExecuteAsync("UPDATE TIME_ENTRY SET DEFERRED_UNTIL = '2026-11-01' WHERE ROWNUM <= 50");
        await ExecuteAsync("BEGIN DBMS_STATS.GATHER_TABLE_STATS(SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA'), 'TIME_ENTRY'); END;");

        // The very statement StageAsync runs for a chunk of 100 Matters' ranges.
        var ranges = Enumerable.Range(0, 100).Select(n => new MatterDays(n == 0 ? Guid.Parse(w.Matters[0]) : Guid.NewGuid(), new DateOnly(2026, 1, 1), new DateOnly(2026, 10, 31))).ToList();
        var (sql, parameters) = LegalDesk.Modules.TimeExpense.Application.PrebillItems.DeferredInsert(db, ranges, new DateOnly(2026, 11, 30));
        await ExecuteAsync("DELETE FROM PLAN_TABLE WHERE STATEMENT_ID = 'deferred'");
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "EXPLAIN PLAN SET STATEMENT_ID = 'deferred' FOR "
                + System.Text.RegularExpressions.Regex.Replace(sql, @"\{(\d+)\}", m => ":p" + m.Groups[1].Value);
            foreach (var value in parameters)
            {
                var parameter = command.CreateParameter();
                parameter.Value = value switch { Guid g => g.ToByteArray(), bool b => b ? 1 : 0, _ => value };
                command.Parameters.Add(parameter);
            }

            await command.ExecuteNonQueryAsync(w.Ct);
        }

        var plan = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT OPERATION || ' ' || OPTIONS || ' ' || OBJECT_NAME FROM PLAN_TABLE WHERE STATEMENT_ID = 'deferred' ORDER BY ID";
            await using var reader = await command.ExecuteReaderAsync(w.Ct);
            while (await reader.ReadAsync(w.Ct))
            {
                plan.Add(reader.GetString(0));
            }
        }

        Assert.True(plan.Any(l => l.Contains("IX_TIME_ENTRY_DEFERRED", StringComparison.Ordinal)), "the deferred pickup does not read IX_TIME_ENTRY_DEFERRED:\n" + string.Join("\n", plan));
        Assert.DoesNotContain(plan, l => l.StartsWith("TABLE ACCESS FULL", StringComparison.Ordinal) && l.EndsWith("TIME_ENTRY", StringComparison.Ordinal));
    }

    /// <summary>
    /// A synthetic firm with one arrangement per billing method (and two that fail on purpose), and the probe that runs a unit by both
    /// paths. Table PAD (BRL): SR 400,00/h, PL 250,37/h; EST has no rate. Table USD for M8.
    /// </summary>
    private sealed class World : IAsyncDisposable
    {
        private readonly ApiFactory baseFactory;
        private readonly EmissionOptions options;

        private World(ApiFactory baseFactory, WebApplicationFactory<Program> factory, EmissionOptions options, HttpClient api, string tenant, CancellationToken ct)
        {
            this.baseFactory = baseFactory;
            Factory = factory;
            this.options = options;
            Api = api;
            Tenant = tenant;
            Ct = ct;
        }

        public WebApplicationFactory<Program> Factory { get; }
        public HttpClient Api { get; }
        public string Tenant { get; }
        public CancellationToken Ct { get; }
        public string Cf { get; private set; } = "";
        public string Pl { get; private set; } = "";
        public string Es { get; private set; } = "";
        public string Activity { get; private set; } = "";
        public string Holding { get; private set; } = "";
        public string Owner { get; private set; } = "";
        public List<string> Matters { get; } = [];
        public string M5 => Matters[4];
        public string M9 { get; private set; } = "";
        public string Hourly { get; private set; } = "";
        public string Minimum { get; private set; } = "";
        public List<string> Arrangements { get; } = [];

        public static async Task<World> CreateAsync(DatabaseFixture database, string tenant)
        {
            var ct = TestContext.Current.CancellationToken;
            var options = new EmissionOptions();
            var baseFactory = new ApiFactory(database);
            var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            {
                services.AddSingleton(TestJob.Options);
                services.AddSingleton(options);
            }));
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
            }

            var api = factory.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
            await PrebillDefaultReviewer.SetAsync(api, ct); // required before a Pre-bill Batch (ADR-0060 §3)
            Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/me/access", ct)).StatusCode);
            var w = new World(baseFactory, factory, options, api, tenant, ct);
            await w.BuildAsync();
            return w;
        }

        private async Task<string> Id(Task<HttpResponseMessage> call) => (string)(await call.OkAsync(Ct, HttpStatusCode.Created))["id"]!;

        private async Task BuildAsync()
        {
            var sr = await Id(Api.PostAsJsonAsync("/api/professional-categories", new { code = "SR", name = "Sócio" }, Ct));
            var pl = await Id(Api.PostAsJsonAsync("/api/professional-categories", new { code = "PL", name = "Pleno" }, Ct));
            var est = await Id(Api.PostAsJsonAsync("/api/professional-categories", new { code = "EST", name = "Estagiário" }, Ct));
            async Task<string> TableAsync(string code, string currency, decimal srRate, decimal plRate)
            {
                var table = await Id(Api.PostAsJsonAsync("/api/rate-tables", new { code, name = code, currency, effectiveFrom = "2026-01-01" }, Ct));
                var created = (await Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", Ct))!;
                await Api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new
                {
                    version = (int)created["version"]!,
                    rates = new[] { new { categoryId = sr, rate = srRate }, new { categoryId = pl, rate = plRate } },
                }, Ct).OkAsync(Ct);
                return table;
            }

            var pad = await TableAsync("PAD", "BRL", 400m, 250.37m);
            var usd = await TableAsync("USD", "USD", 100m, 80m);
            async Task<string> ProfessionalAsync(string name, string taxId, string initials, string category) => await Id(Api.PostAsJsonAsync("/api/professionals", new
            {
                personId = await Id(Api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name, taxId }, Ct)),
                initials,
                startedOn = "2024-01-02",
                period = new { officeId = await StaffReferences.OfficeAsync(Api), practiceGroupId = await StaffReferences.PracticeGroupAsync(Api), categoryId = category, partner = false, dailyHours = 8m },
            }, Ct));
            Cf = await ProfessionalAsync("Carlos Fictício", "11144477735", "CF", sr);
            Pl = await ProfessionalAsync("Paula Fictícia", "39053344705", "PF", pl);
            Es = await ProfessionalAsync("Estela Fictícia", "52998224725", "ES", est);
            var client = await Id(Api.PostAsJsonAsync("/api/clients", new
            {
                person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
            }, Ct));
            await Api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = pad }, Ct).OkAsync(Ct);
            for (var i = 1; i <= 9; i++)
            {
                Matters.Add(await Id(Api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(Api), clientId = client, title = $"Caso Fictício {i}", openedOn = "2026-01-05" }, Ct)));
            }

            M9 = Matters[8];
            Matters.RemoveAt(8); // M9 is the deferral test's own
            Activity = await Id(Api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, Ct));
            Holding = await Id(Api.PostAsJsonAsync("/api/persons", new { kind = "Company", name = "Fictícia Holding S.A.", taxId = "45.997.418/0001-53" }, Ct));
            var types = (await Api.GetFromJsonAsync<JsonArray>("/api/fee-types", Ct))!;
            string Type(string code) => (string)types.Single(t => (string)t!["code"]! == code)!["id"]!;

            // Hourly (M1 + M2): discounts and Payors reshaped by the seeds.
            var hourly = await Api.OwnArrangementAsync(Matters[0], Ct);
            Hourly = (string)hourly["id"]!;
            Owner = (string)hourly["payors"]![0]!["personId"]!;
            await Api.PostAsJsonAsync($"/api/matters/{Matters[1]}/billing-coverage/move", new { itemKind = "Fees", arrangementId = Hourly, fromMonth = "2026-07-01", reason = "Mesmo contrato" }, Ct).OkAsync(Ct);
            await ReshapeHourlyAsync(new Random(0));
            Arrangements.Add(Hourly);

            // A typed USD → BRL rate for every day of the last two weeks, so a unit run today finds the day before's (billing-methods-m3b.md §3.4).
            var today = LegalDesk.Modules.Billing.Application.BillingClock.TodayIn(TimeProvider.System);
            for (var day = today.AddDays(-14); day <= today; day = day.AddDays(1))
            {
                await Api.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "BRL", date = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), rate = 5.1234m }, Ct).OkAsync(Ct);
            }

            // M3: per-invoice cap USD 300,00 with a Carried Balance of USD 60,00 (converted). M4: overall cap 20.000,00 with 15.000,00 consumed before.
            var invoiceCap = await PutAsync(Matters[2], Type("HORA-LF"), b => b["caps"] = new JsonObject { ["currency"] = "USD", ["invoiceAmount"] = 300m });
            await using (var scope = Factory.Services.CreateTenantScope(Tenant))
            {
                var id = Guid.Parse(invoiceCap);
                await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Arrangements.Where(a => a.Id == id)
                    .ExecuteUpdateAsync(u => u.SetProperty(a => a.CarriedBalance, 60m), Ct);
            }

            Arrangements.Add(invoiceCap);
            Arrangements.Add(await PutAsync(Matters[3], Type("HORA-LG"), b => b["caps"] = new JsonObject { ["currency"] = "BRL", ["overallAmount"] = 20000m, ["openingConsumed"] = 15000m }));

            // M5: Valor mínimo 1.000,00 a month from September, 10% off. M6: Misto USD 200,00 a month from July, excess quarterly over
            // USD 600,00 (both converted). M7: fixed 5.000,00 a month from July.
            Minimum = await PutAsync(Matters[4], Type("MINIMO"), b =>
            {
                b["fixedFee"] = new JsonObject { ["currency"] = "BRL", ["baseValue"] = 1000m, ["periodicityMonths"] = 1, ["referenceStart"] = "2026-09-01", ["correction"] = "None" };
                b["discounts"] = new JsonArray(new JsonObject { ["label"] = "Desconto contratual", ["kind"] = "Percentage", ["value"] = 10m });
            });
            Arrangements.Add(Minimum);
            var mixed = await PutAsync(Matters[5], Type("MISTO"), b =>
            {
                b["fixedFee"] = new JsonObject { ["currency"] = "USD", ["baseValue"] = 200m, ["periodicityMonths"] = 1, ["referenceStart"] = "2026-07-01", ["referenceEnd"] = "2027-06-30", ["firstDueDate"] = "2026-08-05", ["correction"] = "None" };
                b["excess"] = new JsonObject { ["frequencyMonths"] = 3, ["allowanceKind"] = "Value", ["allowanceValue"] = 600m };
            });
            await GenerateInstalmentsAsync(mixed);
            Arrangements.Add(mixed);
            var fixedFee = await PutAsync(Matters[6], Type("FIXO"), b =>
            {
                b["fixedFee"] = new JsonObject { ["currency"] = "BRL", ["baseValue"] = 5000m, ["periodicityMonths"] = 1, ["referenceStart"] = "2026-07-01", ["referenceEnd"] = "2027-06-30", ["firstDueDate"] = "2026-08-05", ["correction"] = "None", ["description"] = "Parcela mensal" };
                b["instalmentsNeedApproval"] = false;
            });
            await GenerateInstalmentsAsync(fixedFee);
            Arrangements.Add(fixedFee);

            // M8: valued on the USD table under a BRL arrangement: its time converted at the rate.
            var terms = (await Api.GetFromJsonAsync<JsonObject>($"/api/matters/{Matters[7]}/rate-terms", Ct))!["terms"]!.AsArray().Single()!;
            await Api.PutAsJsonAsync($"/api/matters/{Matters[7]}/rate-terms", new
            {
                terms = new[] { new { id = (string)terms["id"]!, version = (int)terms["version"]!, effectiveFrom = (string)terms["effectiveFrom"]!, rateTableId = usd, inheritParentRules = true } },
            }, Ct).OkAsync(Ct);
            Arrangements.Add((string)(await Api.OwnArrangementAsync(Matters[7], Ct))["id"]!);
        }

        private async Task<string> PutAsync(string matter, string feeType, Action<JsonObject> terms)
        {
            var a = await Api.OwnArrangementAsync(matter, Ct);
            var body = new JsonObject
            {
                ["version"] = (int)a["version"]!,
                ["name"] = (string)a["name"]!,
                ["feeTypeId"] = feeType,
                ["currency"] = "BRL",
                ["invoiceLanguage"] = (string)a["invoiceLanguage"]!,
                ["payors"] = new JsonArray([.. a["payors"]!.AsArray().Select(p => (JsonNode)new JsonObject { ["personId"] = (string)p!["personId"]!, ["share"] = (decimal)p["share"]! })]),
            };
            terms(body);
            var saved = await Api.PutAsJsonAsync($"/api/billing-arrangements/{a["id"]}", body, Ct).OkAsync(Ct);
            Assert.Equal("Ready", (string)saved["status"]!);
            return (string)a["id"]!;
        }

        private async Task GenerateInstalmentsAsync(string id)
        {
            var a = (await Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{id}", Ct))!;
            await Api.PostAsJsonAsync($"/api/billing-arrangements/{id}/instalments/generate", new { version = (int)a["version"]! }, Ct).OkAsync(Ct);
        }

        /// <summary>The hourly arrangement's discounts (a percentage, sometimes a fixed amount) and its two Payors' shares, at random.</summary>
        public async Task ReshapeHourlyAsync(Random rnd)
        {
            var a = (await Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{Hourly}", Ct))!;
            var owner = rnd.Next(1, 20) * 5m;
            var discounts = new List<object> { new { label = "Desconto contratual", kind = "Percentage", value = (decimal)rnd.Next(1, 26) } };
            if (rnd.Next(2) == 0)
            {
                discounts.Add(new { label = "Desconto fixo", kind = "FixedAmount", value = rnd.Next(1, 20000) / 100m });
            }

            await Api.PutAsJsonAsync($"/api/billing-arrangements/{Hourly}", new
            {
                version = (int)a["version"]!,
                name = (string)a["name"]!,
                feeTypeId = (string?)a["feeType"]?["id"],
                currency = "BRL",
                invoiceLanguage = (string)a["invoiceLanguage"]!,
                payors = new object[]
                {
                    new { personId = Owner, share = owner },
                    new { personId = Holding, share = 100m - owner, overrides = new { discount = (decimal)rnd.Next(1, 21), currency = rnd.Next(2) == 0 ? "USD" : (string?)null } },
                },
                discounts,
            }, Ct).OkAsync(Ct);
        }

        public async Task<string> EntryAsync(string matter, string professional, DateOnly day, int minutes) =>
            (string)(await Api.PostAsJsonAsync("/api/time-entries",
                new { professionalId = professional, matterId = matter, activityTypeId = Activity, workedOn = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), minutes, narrative = "Pesquisa fictícia", billable = true }, Ct)
                .OkAsync(Ct, HttpStatusCode.Created))["id"]!;

        public async Task DeferAsync(string entry, DateOnly? until)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            var id = Guid.Parse(entry);
            await scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>().TimeEntries.Where(e => e.Id == id)
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.DeferredUntil, until), Ct);
        }

        public async Task DeferOneAsync(Random rnd, DateOnly until)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
            var ids = await db.TimeEntries.AsNoTracking().Where(e => e.DeferredUntil == null && !e.OnPreBill).OrderBy(e => e.Id).Select(e => e.Id).ToListAsync(Ct);
            if (ids.Count > 0)
            {
                var id = ids[rnd.Next(ids.Count)];
                await db.TimeEntries.Where(e => e.Id == id).ExecuteUpdateAsync(u => u.SetProperty(e => e.DeferredUntil, until), Ct);
            }
        }

        /// <summary>
        /// Starts a batch over <paramref name="arrangements"/> and runs each unit by both paths, each rolled back by the probe after it
        /// read what the unit wrote; asserts the two reads are equal; then cancels the batch (its units end, their claims released).
        /// Returns how many units generated, raised Issues or had nothing to bill.
        /// </summary>
        public async Task<Dictionary<string, int>> CompareAsync(IReadOnlyList<string> arrangements, DateOnly? from, DateOnly to, string label)
        {
            var outcomes = new Dictionary<string, int>();
            await RunBatchAsync(arrangements, from, to, async units =>
            {
                foreach (var unit in units)
                {
                    var setBased = await ProbeAsync(unit, itemByItem: false);
                    var itemByItem = await ProbeAsync(unit, itemByItem: true);
                    Assert.True(setBased.SequenceEqual(itemByItem),
                        $"{label}, unit {unit}: set-based and item-by-item differ.\nset-based only:\n{string.Join("\n", setBased.Except(itemByItem).Take(20))}\nitem-by-item only:\n{string.Join("\n", itemByItem.Except(setBased).Take(20))}");
                    var kind = setBased[0].Split(' ')[0];
                    outcomes[kind] = outcomes.GetValueOrDefault(kind) + 1;
                    if (setBased.Any(r => r.StartsWith("rate USD BRL ", StringComparison.Ordinal)))
                    {
                        outcomes["converted"] = outcomes.GetValueOrDefault("converted") + 1; // a Pre-bill that froze the USD → BRL rate
                    }
                }

                return true;
            });
            return outcomes;
        }

        /// <summary>Each arrangement's time lines (the entries billed), by one path, rolled back.</summary>
        public async Task<Dictionary<string, List<string>>> LinesAsync(IReadOnlyList<string> arrangements, DateOnly? from, DateOnly to, bool itemByItem)
        {
            var lines = new Dictionary<string, List<string>>();
            await RunBatchAsync(arrangements, from, to, async units =>
            {
                foreach (var unit in units)
                {
                    var (arrangement, read) = await ProbeTimeAsync(unit, itemByItem);
                    lines[arrangement] = read;
                }

                return true;
            });
            return lines;
        }

        /// <summary>The Billing Issues one arrangement's unit raises by one path, rolled back.</summary>
        public async Task<IReadOnlyList<EmissionIssue>> IssuesAsync(string arrangement, DateOnly? from, DateOnly to, bool itemByItem)
        {
            IReadOnlyList<EmissionIssue> issues = [];
            await RunBatchAsync([arrangement], from, to, async units =>
            {
                options.ItemByItem = itemByItem;
                options.BeforeCommit = (_, result, _, _) =>
                {
                    issues = result is PrebillIssuesFound found ? found.Issues : [];
                    throw new RolledBack();
                };
                await RunUnitAsync(units.Single());
                return true;
            });
            return issues;
        }

        /// <summary>A batch run for real (set-based, committed): the time entries its Pre-bills billed.</summary>
        public async Task<List<string>> CommitAsync(IReadOnlyList<string> arrangements, DateOnly? from, DateOnly to)
        {
            var billed = new List<string>();
            options.ItemByItem = false;
            options.BeforeCommit = async (db, _, prebill, ct) =>
            {
                if (prebill is { } id)
                {
                    billed.AddRange((await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.TimeInFixedFee)).Select(l => l.SourceId).ToListAsync(ct)).Select(g => g.ToString()));
                }
            };
            await RunBatchAsync(arrangements, from, to, async units =>
            {
                foreach (var unit in units)
                {
                    await RunUnitAsync(unit);
                }

                return false;
            });
            options.BeforeCommit = null;
            return billed;
        }

        private async Task RunBatchAsync(IReadOnlyList<string> arrangements, DateOnly? from, DateOnly to, Func<IReadOnlyList<Guid>, Task<bool>> work)
        {
            await using (var scope = Factory.Services.CreateTenantScope(Tenant))
            {
                await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Messaging.Contracts.IOutboxDrain>().DrainAsync("valuation", Ct);
            }

            var batch = (string)(await Api.PostAsJsonAsync("/api/prebill-batches", new
            {
                arrangementIds = arrangements,
                feesFrom = from?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                feesTo = to.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            }, Ct).OkAsync(Ct, HttpStatusCode.Accepted))["id"]!;
            await RunAsync("prebill-batch", Guid.Parse(batch));
            var units = (await Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}/units?pageSize=100", Ct))!["items"]!.AsArray()
                .Select(u => Guid.Parse((string)u!["id"]!)).ToList();
            try
            {
                if (await work(units))
                {
                    // Rolled back: cancel the batch; each unit then ends Canceled and gives its claim back.
                    await Api.PostAsync($"/api/prebill-batches/{batch}/cancel", null, Ct).OkAsync(Ct);
                    options.BeforeCommit = null;
                    foreach (var unit in units)
                    {
                        await RunAsync("prebill-unit", unit);
                    }
                }
            }
            finally
            {
                options.BeforeCommit = null;
                options.ItemByItem = false;
            }
        }

        private async Task RunAsync(string kind, Guid subject)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            var handler = scope.ServiceProvider.GetServices<IJobHandler>().Single(h => h.Kind == kind);
            await handler.RunAsync(new JobRun(Guid.NewGuid(), subject, 1, "ana.admin"), Ct);
        }

        private async Task RunUnitAsync(Guid unit)
        {
            try
            {
                await RunAsync("prebill-unit", unit);
            }
            catch (RolledBack)
            {
            }
        }

        private async Task<List<string>> ProbeAsync(Guid unit, bool itemByItem)
        {
            List<string> read = [];
            options.ItemByItem = itemByItem;
            options.BeforeCommit = async (db, result, prebill, ct) =>
            {
                read = await ReadAsync(db, result, prebill, ct);
                throw new RolledBack();
            };
            await RunUnitAsync(unit);
            Assert.NotEmpty(read);
            return read;
        }

        private async Task<(string Arrangement, List<string> Lines)> ProbeTimeAsync(Guid unit, bool itemByItem)
        {
            var arrangement = "";
            List<string> lines = [];
            options.ItemByItem = itemByItem;
            options.BeforeCommit = async (db, _, prebill, ct) =>
            {
                if (prebill is { } id)
                {
                    arrangement = (await db.Prebills.AsNoTracking().SingleAsync(p => p.Id == id, ct)).ArrangementId.ToString();
                    lines = (await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.TimeInFixedFee))
                        .Select(l => l.SourceId).ToListAsync(ct)).Select(g => g.ToString()).ToList();
                }

                throw new RolledBack();
            };
            await RunUnitAsync(unit);
            return (arrangement, lines);
        }

        /// <summary>Everything a unit wrote, as sorted text: the result, then the Pre-bill's rows, then its arrangement's money state.</summary>
        private static async Task<List<string>> ReadAsync(BillingDbContext db, PrebillUnitResult result, Guid? prebillId, CancellationToken ct)
        {
            switch (result)
            {
                case PrebillIssuesFound found:
                    return ["issues", .. found.Issues.Select(i => $"issue {i.Code} {i.MatterId} {i.Month} {i.Items} {i.Detail}").Order(StringComparer.Ordinal)];
                case PrebillNothingToBill nothing:
                    return [$"nothing {nothing.Note}"];
                case PrebillGenerated generated when prebillId is null:
                    return [$"not-written {Reconciliation.Check(generated.Draft)}"];
            }

            var p = await db.Prebills.AsNoTracking().SingleAsync(x => x.Id == prebillId, ct);
            var read = new List<string> { "generated", $"prebill {p.ArrangementId} {p.FeesGross} {p.Discounts} {p.FeesNet} {p.LineCount} {p.Minutes} {p.MatterCount} {p.MathTerms}" };
            read.AddRange((await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == p.Id).ToListAsync(ct))
                .Select(l => $"line {l.MatterPosition}#{l.LineOrdinal} {l.Kind} {(l.Kind is PrebillLineKind.Time or PrebillLineKind.TimeInFixedFee or PrebillLineKind.Instalment ? l.SourceId : "(new id)")} {l.MatterId} {l.Day} {l.Value} {l.Minutes} {l.Rate} {l.RateCurrency} {l.CategoryId} {l.InvoiceCategoryId} {l.Factor} {l.Fingerprint} {l.ReviewState} {l.Instalment} {l.WorkedMinutes} {l.WorkedById} {l.ActivityTypeId} {l.ProductiveMinutes}")
                .Order(StringComparer.Ordinal));
            read.AddRange((await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == p.Id).ToListAsync(ct))
                .Select(s => $"section {s.MatterId} {s.Position} {s.FeesGross} {s.Discounts} {s.FeesNet} {s.Lines} {s.Minutes}").Order(StringComparer.Ordinal));
            read.AddRange((await db.PrebillDiscounts.AsNoTracking().Where(d => d.PrebillId == p.Id).ToListAsync(ct))
                .Select(d => $"discount {d.MatterId} {d.PayorId} {d.Source} {d.SourceId} {d.Label} {d.Percent} {d.Base} {d.Amount} {d.Position} {d.Month}").Order(StringComparer.Ordinal));
            read.AddRange((await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == p.Id).ToListAsync(ct))
                .Select(t => $"payor {t.PayorId} {t.PayorPosition} {t.Gross} {t.Discounts} {t.Net} {t.PayorCurrency} {t.PayorRate}").Order(StringComparer.Ordinal));
            read.AddRange((await db.PrebillExchangeRates.AsNoTracking().Where(r => r.PrebillId == p.Id).ToListAsync(ct))
                .Select(r => $"rate {r.FromCurrency} {r.ToCurrency} {r.Rate} {r.ReferenceDate} {r.RateDate} {r.Source} {r.Inverted} {r.LookbackDays}").Order(StringComparer.Ordinal));
            read.AddRange((await db.PrebillGroups.AsNoTracking().Where(g => g.PrebillId == p.Id).ToListAsync(ct))
                .Select(g => $"group {g.GroupKey} {g.MatterPosition} {g.Lines} {g.Minutes} {g.ValueSum} {g.Amount}").Order(StringComparer.Ordinal));
            read.AddRange((await db.BillingPeriods.AsNoTracking().Where(x => x.PrebillId == p.Id).ToListAsync(ct))
                .Select(x => $"period {x.FromMonth} {x.Kind} {x.State} {x.BilledAmount}").Order(StringComparer.Ordinal));
            read.AddRange((await db.Instalments.AsNoTracking().Where(i => i.ArrangementId == p.ArrangementId).ToListAsync(ct))
                .Select(i => $"instalment {i.Number} {i.Status} {i.CorrectedValue}").Order(StringComparer.Ordinal));
            read.AddRange((await db.CapLedger.AsNoTracking().Where(e => e.ArrangementId == p.ArrangementId && e.PrebillId == p.Id).ToListAsync(ct))
                .Select(e => $"cap {e.Kind} {e.Amount} {e.Currency}").Order(StringComparer.Ordinal));
            var a = await db.Arrangements.AsNoTracking().IgnoreAutoIncludes().SingleAsync(x => x.Id == p.ArrangementId, ct);
            read.Add($"arrangement {a.CapReserved} {a.CarriedBalance}");

            // A period the unit opened has a new id on each run: named by its kind and month instead, wherever it appears.
            var periods = await db.BillingPeriods.AsNoTracking().Where(x => x.ArrangementId == p.ArrangementId).Select(x => new { x.Id, x.Kind, x.FromMonth }).ToListAsync(ct);
            return [.. read.Select(r => periods.Aggregate(r, (text, x) => text.Replace(x.Id.ToString(), $"{x.Kind}:{x.FromMonth:yyyy-MM}", StringComparison.OrdinalIgnoreCase)))];
        }

        public async ValueTask DisposeAsync()
        {
            await Factory.DisposeAsync();
            await baseFactory.DisposeAsync();
        }

        private sealed class RolledBack : Exception
        {
        }
    }
}
