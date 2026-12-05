using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Application.Prebills;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Jobs.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Currency conversion and Monetary Correction in emission (docs/specs/billing-methods-m3b.md §3.3, §3.4, §5 examples 1, 3, 5, 7, 8, 9
/// and 10), on both emission paths: the
/// set-based Item Stage path and the item-by-item one must write the same Pre-bill. The day is fixed (Wednesday 10/03/2027, so the rate
/// is Tuesday's); a typed USD → BRL rate of 5,1234. Synthetic data only.
/// </summary>
[Collection(nameof(PrebillCoreApiTests))]
public sealed class PrebillConversionApiTests(DatabaseFixture database)
{
    private const decimal Rate = 5.1234m;

    [Fact(Timeout = 600_000)]
    [QueryBudget("GET /api/prebills/{id}/exchange-rates")]
    public async Task Hours_minimum_cap_and_Payor_in_another_currency_are_converted_at_the_frozen_rate_on_both_paths()
    {
        await using var w = await World.CreateAsync(database, "pe_conv");
        var ct = TestContext.Current.CancellationToken;

        // No rate yet: missing-exchange-rate naming the pair and the day wanted, on both paths.
        foreach (var itemByItem in new[] { false, true })
        {
            var issues = await w.IssuesAsync(w.Hourly, itemByItem);
            var missing = Assert.Single(issues, i => i.Code == EmissionGenerator.MissingExchangeRate && i.MatterId == Guid.Parse(w.M1) && i.Items > 0);
            Assert.Contains("\"from\":\"USD\"", missing.Detail, StringComparison.Ordinal);
            Assert.Contains("\"date\":\"2027-03-09\"", missing.Detail, StringComparison.Ordinal);
        }

        await w.Api.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "BRL", date = "2027-03-09", rate = Rate }, ct).OkAsync(ct);

        // Each unit by both paths: the same rows.
        foreach (var arrangement in new[] { w.Hourly, w.Minimum, w.Capped })
        {
            var setBased = await w.ProbeAsync(arrangement, itemByItem: false);
            var itemByItem = await w.ProbeAsync(arrangement, itemByItem: true);
            Assert.Equal(setBased, itemByItem);
            Assert.Equal("generated", setBased[0]);
        }

        // Then for real, set-based.
        var prebills = await w.CommitAsync([w.Hourly, w.Minimum, w.Capped]);

        // Example 5: 10 h at USD 400,00 on a BRL arrangement → Round(4.000,00 × 5,1234) = R$ 20.493,60; the lines keep USD and the factor.
        var hourly = await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[w.Hourly]}", ct);
        Assert.Equal(20493.60m, (decimal)hourly!["totals"]!["feesGross"]!);
        Assert.Equal("prebill-math/3", (string)hourly["engineVersion"]!);
        var lines = (await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[w.Hourly]}/lines?pageSize=200", ct))!["items"]!.AsArray();
        Assert.All(lines, l => Assert.Equal((Rate, "USD"), ((decimal)l!["factor"]! / 1.0000000000000000000000000000m, (string)l["rateCurrency"]!)));
        var measured = await w.Api.MeasuredAsync("GET /api/prebills/{id}/exchange-rates", new HttpRequestMessage(HttpMethod.Get, $"/api/prebills/{prebills[w.Hourly]}/exchange-rates"), ct);
        var rates = (await measured.Content.ReadFromJsonAsync<JsonArray>(ct))!;
        static decimal Canonical(decimal d) => d / 1.0000000000000000000000000000m;
        Assert.Equal(["USD>BRL 5.1234 2027-03-09 Tenant", "BRL>USD 0.1951828864 2027-03-09 Tenant"],
            rates.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r!["from"]}>{r["to"]} {Canonical((decimal)r["rate"]!)} {r["rateDate"]} {r["source"]}")).OrderByDescending(x => x, StringComparer.Ordinal));

        // Example 9: the Holding pays half in USD; its net R$ 10.246,80 at 1 / 5,1234 → Round(10.246,80 × 0,1951828864) = USD 2.000,00.
        var payors = (await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[w.Hourly]}/payors", ct))!["items"]!.AsArray();
        var holding = Assert.Single(payors, p => (string?)p!["currency"] == "USD")!;
        Assert.Equal(10246.80m, (decimal)holding["net"]!);
        Assert.Equal(Money.Round(10246.80m * 0.1951828864m), (decimal)holding["netInCurrency"]!);

        // Example 7: a minimum of USD 2.000,00 → M = Round(5,1234 × 2.000,00) = 10.246,80; hours R$ 9.000,00 → top-up 1.246,80.
        var minimum = await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[w.Minimum]}", ct);
        Assert.Equal(10246.80m, (decimal)minimum!["totals"]!["feesGross"]!);
        var adjustment = (await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[w.Minimum]}/lines?kind=MinimumAdjustment", ct))!["items"]!.AsArray();
        Assert.Equal(1246.80m, (decimal)Assert.Single(adjustment)!["value"]!);

        // Example 8: USD 1.000,00 left of the overall cap → R$ 5.123,40; fees R$ 8.000,00 are cut to it and the Cap Ledger reserves
        // USD 1.000,00 exactly (no round-trip cent).
        var capped = await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[w.Capped]}", ct);
        Assert.Equal(5123.40m, (decimal)capped!["totals"]!["feesNet"]!);
        await using (var scope = w.Factory.Services.CreateTenantScope(w.Tenant))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var id = Guid.Parse(prebills[w.Capped]);
            var reserved = await db.CapLedger.AsNoTracking().Where(e => e.PrebillId == id && e.Kind == CapLedgerKind.Reserve).Select(e => new { e.Amount, e.Currency }).SingleAsync(ct);
            Assert.Equal((1000.00m, "USD"), (reserved.Amount, reserved.Currency));
        }
    }

    /// <summary>
    /// Examples 1, 3 and 10 together: a fixed fee of USD 10.000,00 a month on a BRL arrangement, corrected quarterly by the IPCA from a
    /// base date in October 2026. December's instalment is before the first anniversary (USD 10.000,00); January's is at it: 10.000,00 ×
    /// 1,005 × 1,004 × 1,003 = USD 10.120,47, then × 5,1234 = R$ 51.851,02. Without December's value: missing-correction-index naming
    /// the month; once typed, the same Pre-bill on both paths, its lines with the trace and the instalment with what it billed.
    /// </summary>
    [Fact(Timeout = 600_000)]
    public async Task Fixed_fees_are_corrected_by_the_index_then_converted_on_both_paths()
    {
        await using var w = await World.CreateAsync(database, "pe_corr");
        var ct = TestContext.Current.CancellationToken;
        await w.Api.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "BRL", date = "2027-03-09", rate = Rate }, ct).OkAsync(ct);
        var ipca = (string)(await w.Api.GetFromJsonAsync<JsonArray>("/api/correction-indexes", ct))!.Single(i => (string)i!["code"]! == "IPCA")!["id"]!;
        foreach (var (month, value) in new[] { ("2026-10-01", 0.5m), ("2026-11-01", 0.4m) })
        {
            await w.Api.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month, value }, ct).OkAsync(ct);
        }

        foreach (var itemByItem in new[] { false, true })
        {
            var issues = await w.IssuesAsync(w.Fixed, itemByItem);
            var missing = Assert.Single(issues, i => i.Code == EmissionGenerator.MissingCorrectionIndex);
            Assert.Equal("{\"index\":\"IPCA\",\"months\":[\"2026-12\"]}", missing.Detail);
        }

        await w.Api.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month = "2026-12-01", value = 0.3m }, ct).OkAsync(ct);

        // The first instalment came from the previous system already corrected by hand (a migrated VALORATUALIZADO).
        await using (var scope = w.Factory.Services.CreateTenantScope(w.Tenant))
        {
            var arrangementId = Guid.Parse(w.Fixed);
            var first = await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Instalments.Where(i => i.ArrangementId == arrangementId && i.Number == 1).SingleAsync(ct);
            first.ApplyLegacy("rcr.condvencimentos", "fictitious-1", InstalmentStatus.Pending, true, 9999.99m, null);
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().SaveChangesAsync(ct);
        }

        var setBased = await w.ProbeAsync(w.Fixed, itemByItem: false);
        Assert.Equal(setBased, await w.ProbeAsync(w.Fixed, itemByItem: true));
        Assert.Equal("generated", setBased[0]);

        var prebills = await w.CommitAsync([w.Fixed]);
        var prebill = await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[w.Fixed]}", ct);
        Assert.Equal(PrebillConversion.Convert(10000m, Rate) + PrebillConversion.Convert(10120.47m, Rate), (decimal)prebill!["totals"]!["feesGross"]!);
        var lines = (await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[w.Fixed]}/lines?kind=Instalment", ct))!["items"]!.AsArray();
        var january = Assert.Single(lines, l => (decimal)l!["value"]! == 10120.47m)!;
        var trace = JsonNode.Parse((string)january["instalment"]!)!["correction"]!;
        Assert.Equal(("IPCA", 10000m, 1.01204706m, 3), ((string)trace["index"]!, (decimal)trace["base"]!, (decimal)trace["factor"]!, trace["months"]!.AsArray().Count));
        Assert.Equal((Rate, "USD"), ((decimal)january["factor"]! / 1.0000000000000000000000000000m, (string)january["rateCurrency"]!));
        Assert.Contains(lines, l => (decimal)l!["value"]! == 10000m && JsonNode.Parse((string)l["instalment"]!)!["correction"]!["months"]!.AsArray().Count == 0);

        Assert.Equal([10000m, 10120.47m], await w.CorrectedValuesAsync(w.Fixed));

        // Cancelled: each instalment gets back what it held before this Pre-bill, the migrated value included (never wiped).
        await w.Api.PostAsJsonAsync($"/api/prebills/{prebills[w.Fixed]}/cancel", new { version = (int)prebill["version"]!, reason = "Teste fictício" }, ct).OkAsync(ct);
        Assert.Equal([9999.99m, null], await w.CorrectedValuesAsync(w.Fixed));
    }

    /// <summary>
    /// The Valor mínimo's minimum and a Misto allowance given as a value, corrected to their period's last month (billing-methods-m3b.md
    /// §3.3): R$ 1.000,00 from 15/10/2026, quarterly by the IPCA (0,5 %, 0,4 %, 0,3 %), for February 2027 → R$ 1.012,05. And a fixed fee
    /// corrected by the USD → BRL pair: base 5,0000 (30/11/2026); January's target 5,2500 (29/01, the look-back from Saturday 30/01) →
    /// R$ 1.050,00; February's 5,5000 → R$ 1.100,00; March's reference ends after the day the unit runs (10/03/2027), so it isn't
    /// corrected yet: R$ 1.000,00. Both emission paths write the same Pre-bills.
    /// </summary>
    [Fact(Timeout = 600_000)]
    public async Task The_minimum_the_allowance_and_a_fixed_fee_by_exchange_rate_are_corrected_on_both_paths()
    {
        await using var w = await World.CreateAsync(database, "pe_corr2");
        var ct = TestContext.Current.CancellationToken;
        var ipca = (string)(await w.Api.GetFromJsonAsync<JsonArray>("/api/correction-indexes", ct))!.Single(i => (string)i!["code"]! == "IPCA")!["id"]!;
        foreach (var (month, value) in new[] { ("2026-10-01", 0.5m), ("2026-11-01", 0.4m), ("2026-12-01", 0.3m) })
        {
            await w.Api.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month, value }, ct).OkAsync(ct);
        }

        foreach (var (date, rate) in new[] { ("2026-11-30", 5.0m), ("2027-01-29", 5.25m), ("2027-02-26", 5.5m) })
        {
            await w.Api.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "BRL", date, rate }, ct).OkAsync(ct);
        }

        foreach (var arrangement in new[] { w.CorrectedMinimum, w.CorrectedMixed, w.ByRate })
        {
            var setBased = await w.ProbeAsync(arrangement, itemByItem: false);
            Assert.Equal(setBased, await w.ProbeAsync(arrangement, itemByItem: true));
            Assert.Equal("generated", setBased[0]);
        }

        var prebills = await w.CommitAsync([w.CorrectedMinimum, w.CorrectedMixed, w.ByRate]);
        async Task<JsonObject> TotalsAsync(string arrangement) => (await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[arrangement]}", ct))!["totals"]!.AsObject();
        async Task<JsonArray> LinesAsync(string arrangement, string kind) =>
            (await w.Api.GetFromJsonAsync<JsonObject>($"/api/prebills/{prebills[arrangement]}/lines?kind={kind}", ct))!["items"]!.AsArray();

        // Valor mínimo with no hours: the corrected minimum, its trace on the line.
        Assert.Equal(1012.05m, (decimal)(await TotalsAsync(w.CorrectedMinimum))["feesGross"]!);
        var minimum = Assert.Single(await LinesAsync(w.CorrectedMinimum, "MinimumAdjustment"))!;
        var trace = JsonNode.Parse((string)minimum["instalment"]!)!["correction"]!;
        Assert.Equal((1000m, 1012.05m, "BRL", 3), ((decimal)trace["base"]!, (decimal)trace["corrected"]!, (string)trace["currency"]!, trace["months"]!.AsArray().Count));

        // Misto: 10 h at R$ 400,00 above an allowance of R$ 1.012,05.
        Assert.Equal(4000m - 1012.05m, (decimal)(await TotalsAsync(w.CorrectedMixed))["feesGross"]!);
        Assert.Equal(-1012.05m, (decimal)Assert.Single(await LinesAsync(w.CorrectedMixed, "ExcessAllowance"))!["value"]!);

        // By exchange rate, March not yet.
        var byRate = (await LinesAsync(w.ByRate, "Instalment")).Select(l => ((decimal)l!["value"]!, (decimal)JsonNode.Parse((string)l["instalment"]!)!["correction"]!["factor"]!)).Order().ToList();
        Assert.Equal([(1000m, 1m), (1050m, 1.05m), (1100m, 1.1m)], byRate);
        Assert.Equal(3150m, (decimal)(await TotalsAsync(w.ByRate))["feesGross"]!);
    }

    /// <summary>
    /// The arrangement's correction and "Data do câmbio" fields as the API takes them (billing-methods-m3b.md §3.3; prebill-review §3.10):
    /// an unknown index, an inactive one, the pair kind without its pair, the same currency twice; the date saved and read back.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task Correction_terms_and_the_exchange_rate_date_are_checked_and_kept()
    {
        await using var w = await World.CreateAsync(database, "pe_corr_api");
        var ct = TestContext.Current.CancellationToken;
        async Task<string> ProblemAsync(JsonObject fixedFee)
        {
            var a = (await w.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{w.CorrectedMinimum}", ct))!;
            var response = await w.Api.PutAsJsonAsync($"/api/billing-arrangements/{w.CorrectedMinimum}", w.Body(a, b => b["fixedFee"] = fixedFee), ct);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            return string.Join(",", (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!["problems"]!.AsArray().Select(p => $"{p!["path"]}:{p["code"]}"));
        }

        JsonObject Terms(Action<JsonObject> change)
        {
            var t = new JsonObject
            {
                ["currency"] = "BRL",
                ["baseValue"] = 1000m,
                ["baseDate"] = "2026-12-01",
                ["periodicityMonths"] = 1,
                ["referenceStart"] = "2027-01-01",
                ["referenceEnd"] = "2027-04-30",
                ["firstDueDate"] = "2027-02-05",
            };
            change(t);
            return t;
        }

        Assert.Equal("fixedFee.correctionIndex:correction-index-unknown", await ProblemAsync(Terms(t => { t["correction"] = "Index"; t["correctionIndex"] = "XYZ"; t["correctionPeriodicityMonths"] = 12; })));
        Assert.Equal("fixedFee.correctionRateFrom:required", await ProblemAsync(Terms(t => { t["correction"] = "ConversionTable"; t["correctionRateFrom"] = "USD"; })));
        Assert.Equal("fixedFee.correctionRateTo:same-currency", await ProblemAsync(Terms(t => { t["correction"] = "ConversionTable"; t["correctionRateFrom"] = "USD"; t["correctionRateTo"] = "USD"; })));

        // An inactive index can't be chosen (one the arrangement already holds stays).
        var inpc = (await w.Api.GetFromJsonAsync<JsonArray>("/api/correction-indexes", ct))!.Single(i => (string)i!["code"]! == "INPC")!;
        await w.Api.PutAsJsonAsync($"/api/correction-indexes/{inpc["id"]}", new { version = (int)inpc["version"]!, name = (string)inpc["name"]!, kind = (string)inpc["kind"]!, active = false }, ct).OkAsync(ct);
        Assert.Equal("fixedFee.correctionIndex:correction-index-inactive", await ProblemAsync(Terms(t => { t["correction"] = "Index"; t["correctionIndex"] = "INPC"; t["correctionPeriodicityMonths"] = 12; })));

        var before = (await w.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{w.Capped}", ct))!;
        Assert.Equal("IssueDate", (string)before["exchangeRateDate"]!);
        await w.Api.PutAsJsonAsync($"/api/billing-arrangements/{w.Capped}", w.Body(before, b => b["exchangeRateDate"] = "PrebillDate"), ct).OkAsync(ct);
        Assert.Equal("PrebillDate", (string)(await w.Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{w.Capped}", ct))!["exchangeRateDate"]!);
    }

    /// <summary>A firm with a USD Rate Table and four BRL arrangements (hourly with a USD Payor, a USD minimum, a USD cap, a corrected USD fixed fee).</summary>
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
        public string M1 { get; private set; } = "";
        public string Hourly { get; private set; } = "";
        public string Minimum { get; private set; } = "";
        public string Capped { get; private set; } = "";
        public string Fixed { get; private set; } = "";
        public string CorrectedMinimum { get; private set; } = "";
        public string CorrectedMixed { get; private set; } = "";
        public string ByRate { get; private set; } = "";

        /// <summary>An arrangement's instalments' corrected values, by number.</summary>
        public async Task<List<decimal?>> CorrectedValuesAsync(string arrangement)
        {
            await using var scope = Factory.Services.CreateTenantScope(Tenant);
            var id = Guid.Parse(arrangement);
            return await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Instalments.AsNoTracking()
                .Where(i => i.ArrangementId == id).OrderBy(i => i.Number).Select(i => i.CorrectedValue).ToListAsync(Ct);
        }

        public static async Task<World> CreateAsync(DatabaseFixture database, string tenant)
        {
            var ct = TestContext.Current.CancellationToken;
            var options = new EmissionOptions();
            var baseFactory = new ApiFactory(database);
            // Wednesday 10/03/2027 in Brasília.
            var clock = new FixedTime(new DateTimeOffset(2027, 3, 10, 15, 0, 0, TimeSpan.Zero));
            var factory = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            {
                services.AddSingleton(TestJob.Options);
                services.AddSingleton(options);
                services.AddSingleton<TimeProvider>(clock);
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
            async Task<string> TableAsync(string code, string currency, decimal rate)
            {
                var table = await Id(Api.PostAsJsonAsync("/api/rate-tables", new { code, name = code, currency, effectiveFrom = "2026-01-01" }, Ct));
                var created = (await Api.GetFromJsonAsync<JsonObject>($"/api/rate-tables/{table}", Ct))!;
                await Api.PutAsJsonAsync($"/api/rate-tables/{table}/versions/2026-01", new { version = (int)created["version"]!, rates = new[] { new { categoryId = sr, rate } } }, Ct).OkAsync(Ct);
                return table;
            }

            var pad = await TableAsync("PAD", "BRL", 400m);
            var usd = await TableAsync("USD", "USD", 400m);
            var cf = await Id(Api.PostAsJsonAsync("/api/professionals", new
            {
                personId = await Id(Api.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Carlos Fictício", taxId = "11144477735" }, Ct)),
                initials = "CF",
                startedOn = "2024-01-02",
                period = new { officeId = await StaffReferences.OfficeAsync(Api), practiceGroupId = await StaffReferences.PracticeGroupAsync(Api), categoryId = sr, partner = false, dailyHours = 8m },
            }, Ct));
            var client = await Id(Api.PostAsJsonAsync("/api/clients", new
            {
                person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
            }, Ct));
            await Api.PutAsJsonAsync($"/api/clients/{client}/rate-default", new { version = 0, rateTableId = pad }, Ct).OkAsync(Ct);
            var matters = new List<string>();
            for (var i = 1; i <= 7; i++)
            {
                matters.Add(await Id(Api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(Api), clientId = client, title = $"Caso Fictício {i}", openedOn = "2026-01-05" }, Ct)));
            }

            M1 = matters[0];
            var activity = await Id(Api.PostAsJsonAsync("/api/activity-types", new { name = "Pesquisa" }, Ct));
            var holding = await Id(Api.PostAsJsonAsync("/api/persons", new { kind = "Company", name = "Fictícia Holding S.A.", taxId = "45.997.418/0001-53" }, Ct));
            var types = (await Api.GetFromJsonAsync<JsonArray>("/api/fee-types", Ct))!;
            string Type(string code) => (string)types.Single(t => (string)t!["code"]! == code)!["id"]!;

            // M1: valued on the USD table; half paid by the Holding, in USD.
            var terms = (await Api.GetFromJsonAsync<JsonObject>($"/api/matters/{M1}/rate-terms", Ct))!["terms"]!.AsArray().Single()!;
            await Api.PutAsJsonAsync($"/api/matters/{M1}/rate-terms", new
            {
                terms = new[] { new { id = (string)terms["id"]!, version = (int)terms["version"]!, effectiveFrom = (string)terms["effectiveFrom"]!, rateTableId = usd, inheritParentRules = true } },
            }, Ct).OkAsync(Ct);
            Hourly = await PutAsync(M1, null, b =>
            {
                var owner = (string)b["payors"]![0]!["personId"]!;
                b["payors"] = new JsonArray(
                    new JsonObject { ["personId"] = owner, ["share"] = 50m },
                    new JsonObject { ["personId"] = holding, ["share"] = 50m, ["overrides"] = new JsonObject { ["currency"] = "USD" } });
            });

            // M2: Valor mínimo of USD 2.000,00 a month from February 2027.
            Minimum = await PutAsync(matters[1], Type("MINIMO"), b =>
                b["fixedFee"] = new JsonObject { ["currency"] = "USD", ["baseValue"] = 2000m, ["periodicityMonths"] = 1, ["referenceStart"] = "2027-02-01", ["correction"] = "None" });

            // M3: an overall cap of USD 3.000,00 with USD 2.000,00 consumed before.
            Capped = await PutAsync(matters[2], Type("HORA-LG"), b => b["caps"] = new JsonObject { ["currency"] = "USD", ["overallAmount"] = 3000m, ["openingConsumed"] = 2000m });

            // M4: USD 10.000,00 a month due on the 5th from January 2027, corrected quarterly by the IPCA from 15/10/2026.
            Fixed = await PutAsync(matters[3], Type("FIXO"), b =>
            {
                b["fixedFee"] = new JsonObject
                {
                    ["currency"] = "USD",
                    ["baseValue"] = 10000m,
                    ["baseDate"] = "2026-10-15",
                    ["periodicityMonths"] = 1,
                    ["referenceStart"] = "2026-12-01",
                    ["referenceEnd"] = "2027-02-28",
                    ["firstDueDate"] = "2027-01-05",
                    ["correction"] = "Index",
                    ["correctionIndex"] = "IPCA",
                    ["correctionPeriodicityMonths"] = 3,
                };
                b["instalmentsNeedApproval"] = false;
            });
            var fixedArrangement = (await Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{Fixed}", Ct))!;
            await Api.PostAsJsonAsync($"/api/billing-arrangements/{Fixed}/instalments/generate", new { version = (int)fixedArrangement["version"]! }, Ct).OkAsync(Ct);

            // M5: Valor mínimo R$ 1.000,00 a month from February 2027, corrected quarterly by the IPCA from 15/10/2026.
            JsonObject Corrected(decimal value, string firstDue) => new()
            {
                ["currency"] = "BRL",
                ["baseValue"] = value,
                ["baseDate"] = "2026-10-15",
                ["periodicityMonths"] = 1,
                ["referenceStart"] = "2027-02-01",
                ["referenceEnd"] = "2027-12-31",
                ["firstDueDate"] = firstDue,
                ["correction"] = "Index",
                ["correctionIndex"] = "IPCA",
                ["correctionPeriodicityMonths"] = 3,
            };
            CorrectedMinimum = await PutAsync(matters[4], Type("MINIMO"), b => b["fixedFee"] = Corrected(1000m, "2027-03-05"));

            // M6: Misto, R$ 500,00 a month (first due in June: none in the batch) and a monthly allowance of R$ 1.000,00, corrected the same way.
            CorrectedMixed = await PutAsync(matters[5], Type("MISTO"), b =>
            {
                b["fixedFee"] = Corrected(500m, "2027-06-05");
                b["excess"] = new JsonObject { ["frequencyMonths"] = 1, ["allowanceKind"] = "Value", ["allowanceValue"] = 1000m };
            });

            // M7: R$ 1.000,00 a month due on the 5th from February 2027, corrected by the USD → BRL rate from 01/12/2026; due dates up to
            // 60 days after the batch are billed (so March's, whose reference ends after the day the unit runs, is on it).
            ByRate = await PutAsync(matters[6], Type("FIXO"), b =>
            {
                b["fixedFee"] = new JsonObject
                {
                    ["currency"] = "BRL",
                    ["baseValue"] = 1000m,
                    ["baseDate"] = "2026-12-01",
                    ["periodicityMonths"] = 1,
                    ["referenceStart"] = "2027-01-01",
                    ["referenceEnd"] = "2027-04-30",
                    ["firstDueDate"] = "2027-02-05",
                    ["correction"] = "ConversionTable",
                    ["correctionRateFrom"] = "USD",
                    ["correctionRateTo"] = "BRL",
                };
                b["instalmentsNeedApproval"] = false;
            });
            var byRate = (await Api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{ByRate}", Ct))!;
            await Api.PostAsJsonAsync($"/api/billing-arrangements/{ByRate}/instalments/generate", new { version = (int)byRate["version"]! }, Ct).OkAsync(Ct);
            var settings = (await Api.GetFromJsonAsync<JsonObject>("/api/configuration/settings", Ct))!;
            await Api.PutAsJsonAsync("/api/configuration/settings", new { basedOn = (int)settings["version"]!, values = new Dictionary<string, object> { ["billing.instalmentLeadDays"] = 60 } }, Ct).OkAsync(Ct);

            // February's time: 10 h on M1 (USD 4.000,00); 22,5 h on M2 (R$ 9.000,00); 20 h on M3 (R$ 8.000,00); 10 h on M6 (R$ 4.000,00), from the 10th.
            async Task EntriesAsync(string matter, int minutes, int firstDay = 1)
            {
                for (var day = firstDay; minutes > 0; day++)
                {
                    var today = Math.Min(minutes, 300);
                    await Api.PostAsJsonAsync("/api/time-entries", new
                    {
                        professionalId = cf,
                        matterId = matter,
                        activityTypeId = activity,
                        workedOn = $"2027-02-{day:00}",
                        minutes = today,
                        narrative = "Pesquisa fictícia",
                        billable = true,
                    }, Ct).OkAsync(Ct, HttpStatusCode.Created);
                    minutes -= today;
                }
            }

            await EntriesAsync(M1, 600);
            await EntriesAsync(matters[1], 1350);
            await EntriesAsync(matters[2], 1200);
            await EntriesAsync(matters[5], 600, firstDay: 10);
        }

        /// <summary>The arrangement as a save body: its name, Fee Type, currency, language and Payors (shares only), then <paramref name="change"/>.</summary>
        public JsonObject Body(JsonObject a, Action<JsonObject> change)
        {
            var body = new JsonObject
            {
                ["version"] = (int)a["version"]!,
                ["name"] = (string)a["name"]!,
                ["feeTypeId"] = (string?)a["feeType"]?["id"],
                ["currency"] = "BRL",
                ["invoiceLanguage"] = (string)a["invoiceLanguage"]!,
                ["payors"] = new JsonArray([.. a["payors"]!.AsArray().Select(p => (JsonNode)new JsonObject { ["personId"] = (string)p!["personId"]!, ["share"] = (decimal)p["share"]! })]),
            };
            change(body);
            return body;
        }

        private async Task<string> PutAsync(string matter, string? feeType, Action<JsonObject> terms)
        {
            var a = await Api.OwnArrangementAsync(matter, Ct);
            var body = new JsonObject
            {
                ["version"] = (int)a["version"]!,
                ["name"] = (string)a["name"]!,
                ["feeTypeId"] = feeType ?? (string?)a["feeType"]?["id"],
                ["currency"] = "BRL",
                ["invoiceLanguage"] = (string)a["invoiceLanguage"]!,
                ["payors"] = new JsonArray([.. a["payors"]!.AsArray().Select(p => (JsonNode)new JsonObject { ["personId"] = (string)p!["personId"]!, ["share"] = (decimal)p["share"]! })]),
            };
            terms(body);
            var saved = await Api.PutAsJsonAsync($"/api/billing-arrangements/{a["id"]}", body, Ct).OkAsync(Ct);
            Assert.Equal("Ready", (string)saved["status"]!);
            return (string)a["id"]!;
        }

        public async Task<IReadOnlyList<EmissionIssue>> IssuesAsync(string arrangement, bool itemByItem)
        {
            IReadOnlyList<EmissionIssue> issues = [];
            await RunBatchAsync([arrangement], async units =>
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

        /// <summary>What one arrangement's unit writes by one path, as sorted text, rolled back.</summary>
        public async Task<List<string>> ProbeAsync(string arrangement, bool itemByItem)
        {
            List<string> read = [];
            await RunBatchAsync([arrangement], async units =>
            {
                options.ItemByItem = itemByItem;
                options.BeforeCommit = async (db, result, prebill, ct) =>
                {
                    read = await ReadAsync(db, result, prebill, ct);
                    throw new RolledBack();
                };
                await RunUnitAsync(units.Single());
                return true;
            });
            return read;
        }

        /// <summary>A batch run for real (set-based): each arrangement's Pre-bill id.</summary>
        public async Task<Dictionary<string, string>> CommitAsync(IReadOnlyList<string> arrangements)
        {
            var written = new Dictionary<string, string>();
            options.ItemByItem = false;
            options.BeforeCommit = async (db, _, prebill, ct) =>
            {
                if (prebill is { } id)
                {
                    written[(await db.Prebills.AsNoTracking().SingleAsync(p => p.Id == id, ct)).ArrangementId.ToString()] = id.ToString();
                }
            };
            await RunBatchAsync(arrangements, async units =>
            {
                foreach (var unit in units)
                {
                    await RunUnitAsync(unit);
                }

                return false;
            });
            Assert.Equal(arrangements.Count, written.Count);
            return written;
        }

        private async Task RunBatchAsync(IReadOnlyList<string> arrangements, Func<IReadOnlyList<Guid>, Task<bool>> work)
        {
            await using (var scope = Factory.Services.CreateTenantScope(Tenant))
            {
                await scope.ServiceProvider.GetRequiredService<LegalDesk.Platform.Messaging.Contracts.IOutboxDrain>().DrainAsync("valuation", Ct);
            }

            var batch = (string)(await Api.PostAsJsonAsync("/api/prebill-batches", new { arrangementIds = arrangements, feesFrom = "2027-02-01", feesTo = "2027-02-28" }, Ct)
                .OkAsync(Ct, HttpStatusCode.Accepted))["id"]!;
            await RunAsync("prebill-batch", Guid.Parse(batch));
            var units = (await Api.GetFromJsonAsync<JsonObject>($"/api/prebill-batches/{batch}/units?pageSize=100", Ct))!["items"]!.AsArray()
                .Select(u => Guid.Parse((string)u!["id"]!)).ToList();
            try
            {
                if (await work(units))
                {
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

        private static async Task<List<string>> ReadAsync(BillingDbContext db, PrebillUnitResult result, Guid? prebillId, CancellationToken ct)
        {
            if (result is PrebillIssuesFound found)
            {
                return ["issues", .. found.Issues.Select(i => $"issue {i.Code} {i.MatterId} {i.Items} {i.Detail}").Order(StringComparer.Ordinal)];
            }

            if (prebillId is null)
            {
                return [$"other {result.GetType().Name}"];
            }

            var p = await db.Prebills.AsNoTracking().SingleAsync(x => x.Id == prebillId, ct);
            var read = new List<string> { "generated", $"prebill {p.FeesGross} {p.Discounts} {p.FeesNet} {p.LineCount} {p.Minutes} {p.MathTerms}" };
            read.AddRange((await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == p.Id).ToListAsync(ct))
                .Select(l => $"line {l.MatterPosition}#{l.LineOrdinal} {l.Kind} {(l.Kind == PrebillLineKind.Time ? l.SourceId : "")} {l.Day} {l.Value} {l.Minutes} {l.Rate} {l.RateCurrency} {l.Factor} {l.Instalment}")
                .Order(StringComparer.Ordinal));
            read.AddRange((await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == p.Id).ToListAsync(ct))
                .Select(s => $"section {s.Position} {s.FeesGross} {s.Discounts} {s.FeesNet} {s.Lines} {s.Minutes}").Order(StringComparer.Ordinal));
            read.AddRange((await db.PrebillPayorTotals.AsNoTracking().Where(t => t.PrebillId == p.Id).ToListAsync(ct))
                .Select(t => $"payor {t.PayorPosition} {t.Gross} {t.Discounts} {t.Net} {t.PayorCurrency} {t.PayorRate}").Order(StringComparer.Ordinal));
            read.AddRange((await db.PrebillGroups.AsNoTracking().Where(g => g.PrebillId == p.Id).ToListAsync(ct))
                .Select(g => $"group {g.GroupKey} {g.Lines} {g.Minutes} {g.ValueSum} {g.Amount}").Order(StringComparer.Ordinal));
            read.AddRange((await db.PrebillExchangeRates.AsNoTracking().Where(r => r.PrebillId == p.Id).ToListAsync(ct))
                .Select(r => $"rate {r.FromCurrency} {r.ToCurrency} {r.Rate} {r.RateDate} {r.Source}").Order(StringComparer.Ordinal));
            read.AddRange((await db.CapLedger.AsNoTracking().Where(e => e.PrebillId == p.Id).ToListAsync(ct))
                .Select(e => $"cap {e.Kind} {e.Amount} {e.Currency}").Order(StringComparer.Ordinal));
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

        private sealed class FixedTime(DateTimeOffset now) : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => now;
        }
    }
}
