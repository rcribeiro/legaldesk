using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Indicators.Application;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Domain;
using LegalDesk.Platform.Indicators.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Currencies, Exchange Rates and Correction Indexes (docs/specs/billing-methods-m3b.md §3.4-3.5): the rate rule (day before,
/// look-back, inverse, source order), the Tenant's typed rates and index values, and the PTAX/SGS import against a fake Banco
/// Central that answers in its JSON shapes. Synthetic values only; no network.
/// </summary>
public sealed class IndicatorsApiTests(DatabaseFixture database)
{
    [Fact]
    [QueryBudget("GET /api/exchange-rates/rate")]
    [QueryBudget("GET /api/exchange-rates")]
    public async Task The_rate_of_the_day_before_or_the_latest_business_day_direct_before_inverse_typed_before_PTAX()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await ProvisionAsync(factory, "ind_rates", ct);
        var admin = factory.CreateClient().As("ana.admin", "ind_rates", "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", "ind_rates", "user");
        await admin.GetAsync("/api/me/access", ct); // the User is known once the app has opened (ADR-0036 §9)

        // Seeded: BRL, USD and EUR active; the four SGS indices.
        var currencies = (await lawyer.GetFromJsonAsync<JsonArray>("/api/currencies", ct))!;
        Assert.Equal(["BRL", "EUR", "USD"], currencies.Where(c => (bool)c!["active"]!).Select(c => (string)c!["code"]!));
        var indexes = (await lawyer.GetFromJsonAsync<JsonArray>("/api/correction-indexes", ct))!;
        Assert.Equal(["IGPDI", "IGPM", "INPC", "IPCA"], indexes.Select(i => (string)i!["code"]!));

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "BRL", date = "2027-03-09", rate = 5.1234m }, ct)).StatusCode);
        await JsonAsync(await admin.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "BRL", date = "2027-03-09", rate = 5.1234m }, ct), ct);
        await JsonAsync(await admin.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "BRL", date = "2027-03-05", rate = 5.0500m }, ct), ct);
        await ProblemAsync(admin.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "BRL", date = "2027-03-10", rate = 0m }, ct), "not-positive", ct);
        await ProblemAsync(admin.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "BRL", date = "2027-03-10", rate = 5.12345678901m }, ct), "too-precise", ct);
        await ProblemAsync(admin.PutAsJsonAsync("/api/exchange-rates", new { from = "USD", to = "USD", date = "2027-03-10", rate = 1m }, ct), "same-currency", ct);
        await ProblemAsync(admin.PutAsJsonAsync("/api/exchange-rates", new { from = "XYZ", to = "BRL", date = "2027-03-10", rate = 1m }, ct), "unknown-currency", ct);

        // Wednesday 10/03/2027: the rate of Tuesday 09/03 (spec §5 example 9).
        var wednesday = await RateAsync(lawyer, "USD", "BRL", "2027-03-10", ct);
        Assert.Equal((5.1234m, "2027-03-09", 0, false), (Rate(wednesday), (string)wednesday["rateDate"]!, (int)wednesday["lookbackBusinessDays"]!, (bool)wednesday["inverted"]!));

        // Monday 08/03: no rate on Sunday 07/03, so Friday 05/03, one Business Day back (example 10).
        var monday = await RateAsync(lawyer, "USD", "BRL", "2027-03-08", ct);
        Assert.Equal((5.05m, "2027-03-05", 1), (Rate(monday), (string)monday["rateDate"]!, (int)monday["lookbackBusinessDays"]!));

        // The inverse pair, at full precision; the same currency is 1; nothing within the look-back is missing.
        var inverse = await RateAsync(lawyer, "BRL", "USD", "2027-03-10", ct);
        Assert.Equal((1m / 5.1234m, true), (Rate(inverse), (bool)inverse["inverted"]!));
        Assert.Equal(1m, Rate(await RateAsync(lawyer, "EUR", "EUR", "2027-03-10", ct)));
        var missing = await JsonAsync(await lawyer.GetAsync("/api/exchange-rates/rate?from=EUR&to=BRL&date=2027-03-10", ct), ct);
        Assert.Null(missing["found"]);

        // Two sources on one day: the Tenant's typed rate wins by default (§7 question 12); PTAX with ptaxFirst.
        await using (var scope = factory.Services.CreateTenantScope("ind_rates"))
        {
            var db = scope.ServiceProvider.GetRequiredService<IndicatorsDbContext>();
            db.ExchangeRates.Add(ExchangeRate.Create("USD", "BRL", new DateOnly(2027, 3, 9), 5.2000m, ExchangeRateSource.Ptax, "Fechamento PTAX", null, "system", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        Assert.Equal(5.1234m, Rate(await RateAsync(lawyer, "USD", "BRL", "2027-03-10", ct)));
        var settings = await JsonAsync(await admin.GetAsync("/api/configuration/settings", ct), ct);
        await JsonAsync(await admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?> { [IndicatorsSettings.ExchangeRateSource] = IndicatorsSettings.PtaxFirst },
        }, ct), ct);
        Assert.Equal(5.2m, Rate(await RateAsync(lawyer, "USD", "BRL", "2027-03-10", ct)));

        // Measured: the rule (settings, calendar and one range read) and one list page.
        var measured = await lawyer.MeasuredAsync("GET /api/exchange-rates/rate", new HttpRequestMessage(HttpMethod.Get, "/api/exchange-rates/rate?from=USD&to=BRL&date=2027-03-10"), ct);
        Assert.Equal(HttpStatusCode.OK, measured.StatusCode);
        var list = await JsonAsync(await lawyer.MeasuredAsync("GET /api/exchange-rates", new HttpRequestMessage(HttpMethod.Get, "/api/exchange-rates?from=BRL&to=USD"), ct), ct);
        Assert.Equal(["2027-03-09", "2027-03-09", "2027-03-05"], list["items"]!.AsArray().Select(r => (string)r!["date"]!));
        Assert.Null(list["next"]);

        // A typed rate is deleted; an imported one is the record of what was used and stays.
        var items = list["items"]!.AsArray();
        var ptax = items.Single(r => (string)r!["source"]! == "Ptax")!;
        await ProblemAsync(admin.DeleteAsync($"/api/exchange-rates/{(string)ptax["id"]!}", ct), "not-tenant-rate", ct);
        var typed = items.First(r => (string)r!["source"]! == "Tenant")!;
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/exchange-rates/{(string)typed["id"]!}", ct)).StatusCode);
    }

    [Fact]
    public async Task The_list_pages_newest_first_by_keyset()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await ProvisionAsync(factory, "ind_pages", ct);
        await using (var scope = factory.Services.CreateTenantScope("ind_pages"))
        {
            var db = scope.ServiceProvider.GetRequiredService<IndicatorsDbContext>();
            for (var i = 0; i < ExchangeRateService.PageSize + 5; i++)
            {
                db.ExchangeRates.Add(ExchangeRate.Create("EUR", "BRL", new DateOnly(2026, 1, 1).AddDays(i), 6m + i / 1000m, ExchangeRateSource.Legacy, null, null, "system", DateTimeOffset.UtcNow));
            }

            await db.SaveChangesAsync(ct);
        }

        var lawyer = factory.CreateClient().As("bruno.lawyer", "ind_pages", "user");
        var first = await JsonAsync(await lawyer.GetAsync("/api/exchange-rates?from=EUR", ct), ct);
        Assert.Equal(ExchangeRateService.PageSize, first["items"]!.AsArray().Count);
        Assert.Equal("2026-04-15", (string)first["items"]![0]!["date"]!);
        var second = await JsonAsync(await lawyer.GetAsync($"/api/exchange-rates?from=EUR&after={Uri.EscapeDataString((string)first["next"]!)}", ct), ct);
        Assert.Equal(["2026-01-05", "2026-01-04", "2026-01-03", "2026-01-02", "2026-01-01"], second["items"]!.AsArray().Select(r => (string)r!["date"]!));
        Assert.Null(second["next"]);
    }

    [Fact]
    [QueryBudget("GET /api/correction-indexes/{id}/values")]
    public async Task The_Tenant_types_index_values_and_keeps_its_own_indexes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await ProvisionAsync(factory, "ind_values", ct);
        var admin = factory.CreateClient().As("ana.admin", "ind_values", "tenant-admin", "user");
        var lawyer = factory.CreateClient().As("bruno.lawyer", "ind_values", "user");
        var ipca = (string)(await lawyer.GetFromJsonAsync<JsonArray>("/api/correction-indexes", ct))!.Single(i => (string)i!["code"]! == "IPCA")!["id"]!;

        Assert.Equal(HttpStatusCode.Forbidden, (await lawyer.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month = "2026-12-01", value = 0.4m }, ct)).StatusCode);
        for (var m = 1; m <= 11; m++)
        {
            await JsonAsync(await admin.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month = $"2026-{m:00}-15", value = 0.4m }, ct), ct);
        }

        var values = (await (await lawyer.MeasuredAsync("GET /api/correction-indexes/{id}/values", new HttpRequestMessage(HttpMethod.Get, $"/api/correction-indexes/{ipca}/values?year=2026"), ct))
            .Content.ReadFromJsonAsync<JsonArray>(ct))!;
        Assert.Equal(11, values.Count);
        Assert.Equal("2026-01-01", (string)values[0]!["month"]!); // stored on the month's first day

        // December missing: the series says so (emission raises missing-correction-index, spec §3.3; example 7).
        await using (var scope = factory.Services.CreateTenantScope("ind_values"))
        {
            var series = await scope.ServiceProvider.GetRequiredService<ICorrectionIndexes>().SeriesAsync("IPCA", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 1), ct);
            Assert.Equal([new DateOnly(2026, 12, 1)], series!.MissingMonths(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 1)));
            Assert.Equal(0.4m, series.MonthlyRate(new DateOnly(2026, 6, 1)));
            Assert.Null(await scope.ServiceProvider.GetRequiredService<ICorrectionIndexes>().SeriesAsync("NOPE", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), ct));
        }

        // An imported (or migrated) month is the record of what was published: the firm can't overwrite or delete it.
        await using (var scope = factory.Services.CreateTenantScope("ind_values"))
        {
            var db = scope.ServiceProvider.GetRequiredService<IndicatorsDbContext>();
            db.CorrectionIndexValues.Add(CorrectionIndexValue.Create(Guid.Parse(ipca), new DateOnly(2026, 12, 1), 0.52m, "sgs", null, "system", DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        await ProblemAsync(admin.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month = "2026-12-01", value = 0.6m }, ct), CorrectionIndexService.NotFirmValue, ct);
        await ProblemAsync(admin.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month = "2026-12-01", delete = true }, ct), CorrectionIndexService.NotFirmValue, ct);
        Assert.Equal((0.52m, "sgs"), (await lawyer.GetFromJsonAsync<JsonArray>($"/api/correction-indexes/{ipca}/values?year=2026", ct))!
            .Where(v => (string)v!["month"]! == "2026-12-01").Select(v => ((decimal)v!["value"]!, (string)v["origin"]!)).Single());

        // A value is replaced and deleted with history; an imported index keeps its kind.
        await JsonAsync(await admin.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month = "2026-11-01", value = 0.39m, note = "revisado" }, ct), ct);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month = "2026-10-01", delete = true }, ct)).StatusCode);
        Assert.Equal(11, (await lawyer.GetFromJsonAsync<JsonArray>($"/api/correction-indexes/{ipca}/values?year=2026", ct))!.Count); // 10 typed + December's imported one
        await ProblemAsync(admin.PutAsJsonAsync($"/api/correction-indexes/{ipca}", new { version = 0, name = "IPCA", kind = "Factor" }, ct), "imported-kind", ct);

        // The Tenant's own index (a court table kept as a level), and its code is unique.
        var tj = await JsonAsync(await admin.PostAsJsonAsync("/api/correction-indexes", new { code = "tjsp", name = "Tabela Prática TJSP (fictícia)", kind = "Factor" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(("TJSP", "Tenant"), ((string)tj["code"]!, (string)tj["source"]!));
        await ProblemAsync(admin.PostAsJsonAsync("/api/correction-indexes", new { code = "IPCA", name = "Outro" }, ct), "duplicate-code", ct);
        await using (var scope = factory.Services.CreateTenantScope("ind_values"))
        {
            Assert.Equal(14, await IndicatorChanges.VersionAsync(scope.ServiceProvider.GetRequiredService<IndicatorsDbContext>(), ct)); // one bump per change
        }
    }

    [Fact]
    public async Task A_currency_is_added_and_changed_with_its_ISO_code()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory(database);
        await ProvisionAsync(factory, "ind_currency", ct);
        var admin = factory.CreateClient().As("ana.admin", "ind_currency", "tenant-admin", "user");
        var created = await JsonAsync(await admin.PostAsJsonAsync("/api/currencies", new { code = "US", isoCode = "usd", name = "Dólar (código antigo)" }, ct), ct, HttpStatusCode.Created);
        Assert.Equal(("USD", 2, true), ((string)created["isoCode"]!, (int)created["decimals"]!, (bool)created["active"]!));
        await ProblemAsync(admin.PostAsJsonAsync("/api/currencies", new { code = "US", name = "De novo" }, ct), "duplicate-code", ct);
        await ProblemAsync(admin.PostAsJsonAsync("/api/currencies", new { code = "XX", isoCode = "X1", name = "Inválida" }, ct), "invalid-iso", ct);
        var changed = await JsonAsync(await admin.PutAsJsonAsync("/api/currencies/US", new { version = (int)created["version"]!, isoCode = "USD", name = "Dólar", active = false }, ct), ct);
        Assert.False((bool)changed["active"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync("/api/currencies/US", new { version = 0, name = "X" }, ct)).StatusCode);
    }

    [Fact]
    public async Task The_import_reads_PTAX_closings_and_SGS_months_once_and_never_overwrites_a_typed_value()
    {
        var ct = TestContext.Current.CancellationToken;
        var bcb = new FakeBcb();
        await using var factory = new ApiFactory(database).WithWebHostBuilder(b =>
        {
            b.UseSetting("Indicators:Bcb:Enabled", "true");
            b.ConfigureTestServices(services => services.AddHttpClient(BcbClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => bcb));
        });
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync("ind_import", "Synthetic Firm ind_import", ct);
        }

        var admin = factory.CreateClient().As("ana.admin", "ind_import", "tenant-admin", "user");
        var ipca = (string)(await admin.GetFromJsonAsync<JsonArray>("/api/correction-indexes", ct))!.Single(i => (string)i!["code"]! == "IPCA")!["id"]!;

        var first = await JsonAsync(await admin.PostAsync("/api/indicators/import", null, ct), ct);
        // USD and EUR: the closing of each of the window's business days the fake publishes (3 each); 4 indices × 24 months.
        Assert.Equal((6, 4 * 24, 0), ((int)first["ratesAdded"]!, (int)first["valuesAdded"]!, (int)first["valuesChanged"]!));
        Assert.Empty(first["failed"]!.AsArray());
        var rates = await JsonAsync(await admin.GetAsync("/api/exchange-rates?from=USD&to=BRL", ct), ct);
        Assert.All(rates["items"]!.AsArray(), r => Assert.Equal(("Ptax", "Fechamento PTAX"), ((string)r!["source"]!, (string)r["bulletin"]!)));
        Assert.Equal(FakeBcb.Closing, (decimal)rates["items"]![0]!["rate"]!); // the closing bulletin's sell rate, never the opening's

        // The Tenant types the current month (not published yet; imported months can't be typed over); SGS then revises every
        // month it published by 0,01: imported months change (with history), the typed one stays.
        var month = FakeBcb.FirstMonthOf(DateOnly.FromDateTime(DateTime.UtcNow));
        await JsonAsync(await admin.PutAsJsonAsync($"/api/correction-indexes/{ipca}/values", new { month = month.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), value = 9.99m }, ct), ct);
        bcb.Revision = 0.01m;

        var second = await JsonAsync(await admin.PostAsync("/api/indicators/import", null, ct), ct);
        Assert.Equal(0, (int)second["ratesAdded"]!); // PTAX published nothing after the days already there
        Assert.Equal(4 * 24, (int)second["valuesChanged"]!);
        var year = (await admin.GetFromJsonAsync<JsonArray>($"/api/correction-indexes/{ipca}/values?year={month.Year}", ct))!;
        Assert.Equal((9.99m, "tenant"), year.Where(v => (string)v!["month"]! == month.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            .Select(v => ((decimal)v!["value"]!, (string)v["origin"]!)).Single());

        // Offline: after two failures in a row the run stops calling and reports the rest as skipped (spec §4: never minutes of timeouts).
        bcb.FailSgs = true;
        var calls = bcb.Calls;
        var third = await JsonAsync(await admin.PostAsync("/api/indicators/import", null, ct), ct);
        Assert.Equal(["sgs:IGPDI", "sgs:IGPM", "skipped:sgs:INPC", "skipped:sgs:IPCA"], third["failed"]!.AsArray().Select(f => (string)f!).Where(f => f.Contains("sgs", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Equal(calls + 2 + 2, bcb.Calls); // two PTAX windows (nothing new), two SGS failures, no more

        // Off (an installation without internet): nothing is called.
        await using var offline = new ApiFactory(database).WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddHttpClient(BcbClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => bcb)));
        calls = bcb.Calls;
        var none = await JsonAsync(await offline.CreateClient().As("ana.admin", "ind_import", "tenant-admin", "user").PostAsync("/api/indicators/import", null, ct), ct);
        Assert.Equal((0, 0, calls), ((int)none["ratesAdded"]!, (int)none["valuesAdded"]!, bcb.Calls));
    }

    [Fact]
    public void Each_index_kind_gives_the_month_rate_SISJURI_derived_from_its_codes()
    {
        static IndexSeries Series(CorrectionIndexKind kind, params (int Month, decimal Value)[] values) =>
            new(Guid.Empty, "X", "X", kind, values.ToDictionary(v => new DateOnly(2026, v.Month, 1), v => v.Value));

        var june = new DateOnly(2026, 6, 1);
        Assert.Equal(0.45m, Series(CorrectionIndexKind.MonthlyPercent, (6, 0.45m)).MonthlyRate(june));
        Assert.Equal(0.9m, Series(CorrectionIndexKind.AccumulatedDecreasing, (5, 10.5m), (6, 9.6m)).MonthlyRate(june)); // SELIC: A(p−1) − A(p)
        Assert.Equal(0.9m, Series(CorrectionIndexKind.AccumulatedIncreasing, (5, 9.6m), (6, 10.5m)).MonthlyRate(june)); // TJ: A(p) − A(p−1)
        Assert.Equal(1m, Series(CorrectionIndexKind.Factor, (5, 2m), (6, 2.02m)).MonthlyRate(june)); // (F(p)/F(p−1) − 1) × 100
        Assert.Null(Series(CorrectionIndexKind.Factor, (6, 2.02m)).MonthlyRate(june)); // never 0 % for a missing month
        Assert.Equal([june], Series(CorrectionIndexKind.MonthlyPercent, (5, 0.1m)).MissingMonths(new DateOnly(2026, 5, 20), june));
    }

    private static async Task ProvisionAsync(ApiFactory factory, string tenant, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, $"Synthetic Firm {tenant}", ct);
    }

    private static async Task<JsonObject> RateAsync(HttpClient client, string from, string to, string date, CancellationToken ct) =>
        (await JsonAsync(await client.GetAsync($"/api/exchange-rates/rate?from={from}&to={to}&date={date}", ct), ct))["found"]!.AsObject();

    private static decimal Rate(JsonObject found) => (decimal)found["rate"]!;

    private static async Task ProblemAsync(Task<HttpResponseMessage> request, string code, CancellationToken ct)
    {
        var body = await JsonAsync(await request, ct, HttpStatusCode.UnprocessableEntity);
        Assert.Contains(code, body["problems"]!.AsArray().Select(p => (string)p!["code"]!));
    }

    private static async Task<JsonObject> JsonAsync(HttpResponseMessage response, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }

    /// <summary>
    /// The Banco Central's two services, answering in their JSON shapes (PTAX OData <c>value</c> rows with three bulletins a day;
    /// SGS <c>data</c>/<c>valor</c> rows with text values) for whatever window is asked, so the test never ages.
    /// </summary>
    private sealed class FakeBcb : HttpMessageHandler
    {
        public const decimal Closing = 5.1234m;

        public decimal Revision { get; set; }

        public bool FailSgs { get; set; }

        public int Calls { get; private set; }

        /// <summary>The last day PTAX has published: three business days after the first window asked.</summary>
        private DateOnly? publishedUntil;

        public static DateOnly FirstMonthOf(DateOnly day) => new(day.Year, day.Month, 1);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var url = Uri.UnescapeDataString(request.RequestUri!.ToString());
            string json;
            if (url.Contains("CotacaoMoedaPeriodo", StringComparison.Ordinal))
            {
                var start = DateOnly.ParseExact(Between(url, "@dataInicial='", "'"), "MM-dd-yyyy", CultureInfo.InvariantCulture);
                var days = Enumerable.Range(0, 20).Select(start.AddDays).Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).Take(3).ToList();
                publishedUntil ??= days[^1];
                days = days.Where(d => d <= publishedUntil).ToList();
                json = "{\"@odata.context\":\"x\",\"value\":[" + string.Join(",", days.SelectMany(d => new[]
                {
                    Row(5.0001m, d, "10:08:28.411", "Abertura"), Row(5.0002m, d, "11:04:27.402", "Intermediário"), Row(Closing, d, "13:03:32.115", "Fechamento PTAX"),
                })) + "]}";
            }
            else
            {
                if (FailSgs)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }

                var start = DateOnly.ParseExact(Between(url, "dataInicial=", "&"), "dd/MM/yyyy", CultureInfo.InvariantCulture);
                json = "[" + string.Join(",", Enumerable.Range(0, 24).Select(i =>
                    $"{{\"data\":\"{start.AddMonths(i):dd/MM/yyyy}\",\"valor\":\"{(0.33m + Revision).ToString(CultureInfo.InvariantCulture)}\"}}")) + "]";
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

            static string Row(decimal sell, DateOnly day, string time, string bulletin) =>
                $"{{\"cotacaoVenda\":{sell.ToString(CultureInfo.InvariantCulture)},\"dataHoraCotacao\":\"{day:yyyy-MM-dd} {time}\",\"tipoBoletim\":\"{bulletin}\"}}";

            static string Between(string text, string before, string after)
            {
                var i = text.IndexOf(before, StringComparison.Ordinal) + before.Length;
                return text[i..text.IndexOf(after, i, StringComparison.Ordinal)];
            }
        }
    }
}
