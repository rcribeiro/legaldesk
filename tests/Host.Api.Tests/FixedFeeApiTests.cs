using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Fixed-fee terms and Fixed-fee Instalments (docs/specs/billing-arrangements.md §4.1, plan step 6; prebill-emission.md §9
/// step 4): generation as SISJURI's "Parcelar", approval, locks, the Fee Type change rule and readiness. Synthetic data only.
/// </summary>
public sealed class FixedFeeApiTests(DatabaseFixture database)
{
    [Fact]
    public void Generation_follows_SISJURI_due_dates_and_reference_periods()
    {
        var terms = new FixedFeeTerms
        {
            Currency = "BRL",
            BaseValue = 5000m,
            PeriodicityMonths = 1,
            ReferenceStart = new DateOnly(2026, 9, 1),
            ReferenceEnd = new DateOnly(2027, 8, 31),
            FirstDueDate = new DateOnly(2026, 10, 5),
            Description = "Honorários mensais",
        };
        var matter = Guid.NewGuid();
        var schedule = FixedFeeSchedule.Generate(terms, matter);
        Assert.Equal(11, schedule.Count); // 05/10/2026 … 05/08/2027
        Assert.Equal((new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30), new DateOnly(2026, 10, 5)), (schedule[0].ReferenceStart, schedule[0].ReferenceEnd, schedule[0].DueDate));
        // Example 6's instalment: reference 11/2026, due 05/12/2026.
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 5)), (schedule[2].ReferenceStart, schedule[2].ReferenceEnd, schedule[2].DueDate));
        Assert.All(schedule, i => Assert.Equal((5000m, matter, "Honorários mensais"), (i.BaseValue, i.MatterId, i.Description)));

        // Quarterly: the first period is the month before the first due date whatever the periodicity and the reference start (SISJURI
        // CasoCondicoesTipoFatFA.pas:204, owner decision 2026-12-02); later ones three months; a due date on the 31st keeps the month's last day.
        var quarterly = FixedFeeSchedule.Generate(terms with { PeriodicityMonths = 3, FirstDueDate = new DateOnly(2026, 10, 31), ReferenceStart = new DateOnly(2026, 7, 1) }, matter);
        Assert.Equal([new DateOnly(2026, 10, 31), new DateOnly(2027, 1, 31), new DateOnly(2027, 4, 30), new DateOnly(2027, 7, 31)], quarterly.Select(i => i.DueDate).ToArray());
        Assert.Equal((new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30)), (quarterly[0].ReferenceStart, quarterly[0].ReferenceEnd));
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31)), (quarterly[1].ReferenceStart, quarterly[1].ReferenceEnd));

        // The reference end filters due dates, as SISJURI's loop (:202): reference Dec–Feb with due dates from 10 January gives two
        // instalments (January's for December, February's for January), not a third due in March.
        var winter = FixedFeeSchedule.Generate(terms with { ReferenceStart = new DateOnly(2026, 12, 1), ReferenceEnd = new DateOnly(2027, 2, 28), FirstDueDate = new DateOnly(2027, 1, 10) }, matter);
        Assert.Equal([(new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 10)), (new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 10))], winter.Select(i => (i.ReferenceStart, i.DueDate)).ToArray());

        Assert.Empty(FixedFeeSchedule.Generate(terms with { BaseValue = null }, matter));
        Assert.Equal(FixedFeeSchedule.MaxInstalments, FixedFeeSchedule.Generate(terms with { ReferenceEnd = new DateOnly(2200, 1, 1) }, matter).Count);
    }

    [Fact]
    public async Task A_fixed_fee_arrangement_is_ready_with_its_terms_and_its_instalments_are_generated_approved_and_locked()
    {
        var (factory, api, ct) = await ApiAsync("ff_flow");
        await using var _ = factory;
        var client = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2026-09-01" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        var fixo = (string)(await api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "FIXO")!["id"]!;

        // Fixed fee type with no terms: incomplete, and "Gerar parcelas" says what is missing.
        arrangement = await PutAsync(api, arrangement, fixo, null, null, ct).OkAsync(ct);
        Assert.Equal(("Incomplete", "fixed-fee"), ((string)arrangement["status"]!, (string)arrangement["missing"]![0]!));
        var incomplete = await api.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/generate", new { version = (int)arrangement["version"]! }, ct);
        Assert.Contains("fixed-fee-incomplete", await incomplete.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        var terms = new
        {
            currency = "brl",
            baseValue = 5000m,
            periodicityMonths = 1,
            referenceStart = "2026-09-01",
            referenceEnd = "2027-08-31",
            firstDueDate = "2026-10-05",
            correction = "None",
            description = "Parcela mensal",
        };
        // The first due date must fall in a month after the reference period's first (code the web translates).
        var sameMonth = await PutAsync(api, arrangement, fixo, terms with { firstDueDate = "2026-09-20" }, true, ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sameMonth.StatusCode);
        Assert.Contains("due-before-reference", await sameMonth.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        arrangement = await PutAsync(api, arrangement, fixo, terms, true, ct).OkAsync(ct);
        Assert.Equal(("Ready", "BRL", true), ((string)arrangement["status"]!, (string)arrangement["fixedFee"]!["currency"]!, (bool)arrangement["instalmentsNeedApproval"]!));

        // Without billing.view-amounts (prebill-emission.md §3.11) the preview and the list show no values.
        var custom = await api.PostAsJsonAsync("/api/access/profiles", new { name = "Parcelas sem valores", permissions = new[] { "billing-arrangements.edit" } }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        await api.PutAsJsonAsync("/api/access/users/carla.parcelas/profiles", new { profileIds = new[] { (string)custom["id"]! } }, ct).OkAsync(ct);
        var noAmounts = factory.CreateClient().As("carla.parcelas", "ff_flow", "user");
        var hiddenPreview = (await noAmounts.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}/instalments/preview", ct))!["items"]!.AsArray();
        Assert.Equal(11, hiddenPreview.Count);
        Assert.All(hiddenPreview, i => Assert.Null((decimal?)i!["value"]));

        // The preview shows what generating would create and writes nothing.
        var preview = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}/instalments/preview", ct))!;
        Assert.Equal((11, 1, "2026-09-01", "2026-10-05"), (preview["items"]!.AsArray().Count, (int)preview["items"]![0]!["number"]!,
            (string)preview["items"]![0]!["referenceStart"]!, (string)preview["items"]![0]!["dueDate"]!));
        Assert.Equal((string)matter["id"]!, (string)preview["matterId"]!);
        Assert.Equal(5000m, (decimal)preview["items"]![0]!["value"]!);
        Assert.Empty((await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}/instalments", ct))!["items"]!.AsArray());

        // Generated by the editor without billing.view-amounts: its response carries no value either.
        var page = await noAmounts.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/generate", new { version = (int)arrangement["version"]! }, ct).OkAsync(ct);
        Assert.All(page["items"]!.AsArray(), i => Assert.Null((decimal?)i!["baseValue"]));
        var items = page["items"]!.AsArray();
        Assert.Equal(11, items.Count);
        Assert.All(items, i => Assert.Equal(((string)matter["id"]!, "Pending", false), ((string)i!["matterId"]!, (string)i["status"]!, (bool)i["approved"]!)));
        Assert.Equal(11, (int)page["counts"]!["Pending"]!);
        // Each instalment names its Matter by its code, as every screen writes it (ADR-0049).
        Assert.All(items, i => Assert.Equal((string)matter["code"]!, (string)i!["matterCode"]!));

        // The preview answers what generating would: pending instalments refuse it too.
        Assert.Contains("pending-instalments", await (await api.GetAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/preview", ct)).Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // Without billing.view-amounts an editor sees the instalments and their dates, never their values (prebill-emission.md §3.11).
        var hidden = (await noAmounts.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}/instalments", ct))!["items"]!.AsArray();
        Assert.Equal(11, hidden.Count);
        Assert.All(hidden, i => Assert.Equal(((decimal?)null, "2026-10-05"), ((decimal?)i!["baseValue"], (string)hidden[0]!["dueDate"]!)));

        // The arrangements list filters by the fixed-fee fields.
        var listed = (await api.GetFromJsonAsync<JsonObject>("/api/billing-arrangements?f=instalmentsNeedApproval:eq:true&f=fixedCurrency:eq:BRL", ct))!;
        Assert.Equal((string)arrangement["id"]!, (string)Assert.Single(listed["items"]!.AsArray())!["id"]!);

        // Generating again while pending ones exist is refused.
        arrangement = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        var again = await api.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/generate", new { version = (int)arrangement["version"]! }, ct);
        Assert.Contains("pending-instalments", await again.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        // Approve the third; change the fourth.
        var third = items[2]!;
        var approved = await api.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/{third["id"]}/approve", new { version = (int)third["version"]! }, ct).OkAsync(ct);
        Assert.Equal((true, "ana.admin"), ((bool)approved["approved"]!, (string)approved["approvedBy"]!));
        var fourth = items[3]!;
        var changed = await api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/{fourth["id"]}", new
        {
            version = (int)fourth["version"]!,
            matterId = (string)matter["id"]!,
            referenceStart = "2026-12-01",
            referenceEnd = "2026-12-31",
            dueDate = "2027-01-10",
            baseValue = 5500m,
        }, ct).OkAsync(ct);
        Assert.Equal((5500m, "2027-01-10"), ((decimal)changed["baseValue"]!, (string)changed["dueDate"]!));

        // The editor without billing.view-amounts approves, unapproves and adds without seeing a value in any response.
        var fifth = items[4]!;
        var unseen = await noAmounts.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/{fifth["id"]}/approve", new { version = (int)fifth["version"]! }, ct).OkAsync(ct);
        Assert.Equal((true, (decimal?)null), ((bool)unseen["approved"]!, (decimal?)unseen["baseValue"]));
        unseen = await noAmounts.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/{fifth["id"]}/unapprove", new { version = (int)unseen["version"]! }, ct).OkAsync(ct);
        Assert.Equal((false, (decimal?)null), ((bool)unseen["approved"]!, (decimal?)unseen["baseValue"]));
        // Adding sets a value it can't see: refused. Changing a due date keeps the stored value, whatever was sent (none is shown back).
        var refusedAdd = await noAmounts.PostAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments", new
        {
            matterId = (string)matter["id"]!,
            referenceStart = "2027-09-01",
            referenceEnd = "2027-09-30",
            dueDate = "2027-10-05",
            baseValue = 1m,
        }, ct);
        Assert.Equal(HttpStatusCode.Forbidden, refusedAdd.StatusCode);
        Assert.Contains("amounts-not-permitted", await refusedAdd.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var moved = await noAmounts.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/{fifth["id"]}", new
        {
            version = (int)unseen["version"]!,
            matterId = (string)matter["id"]!,
            referenceStart = (string)fifth["referenceStart"]!,
            referenceEnd = (string)fifth["referenceEnd"]!,
            dueDate = "2027-02-12",
            baseValue = 1m,
        }, ct).OkAsync(ct);
        Assert.Equal(("2027-02-12", (decimal?)null), ((string)moved["dueDate"]!, (decimal?)moved["baseValue"]));
        var stored = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}/instalments?pageSize=200", ct))!["items"]!.AsArray()
            .Single(i => (string)i!["id"]! == (string)fifth["id"]!)!;
        Assert.Equal(5000m, (decimal)stored["baseValue"]!);

        // On a Pre-bill, an instalment is locked: no change, approval or delete.
        await using (var scope = factory.Services.CreateTenantScope("ff_flow"))
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var row = await db.Instalments.SingleAsync(i => i.Id == Guid.Parse((string)third["id"]!), ct);
            row.MarkOnPrebill("emission", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync(ct);
        }

        var locked = await api.DeleteAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/{third["id"]}?version={(int)approved["version"]!}", ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, locked.StatusCode);
        Assert.Contains("instalment-locked", await locked.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var deleted = await api.DeleteAsync($"/api/billing-arrangements/{arrangement["id"]}/instalments/{items[0]!["id"]}?version={(int)items[0]!["version"]!}", ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        // A Fee Type change is refused while pending instalments exist (spec §2 rule 14).
        arrangement = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        var hora = (string)(await api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "HORA")!["id"]!;
        var refused = await PutAsync(api, arrangement, hora, null, null, ct);
        Assert.Contains("pending-instalments", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);

        var history = (await api.GetFromJsonAsync<JsonArray>($"/api/billing-arrangements/{arrangement["id"]}/history", ct))!.Select(h => (string)h!["kind"]!).ToList();
        Assert.Contains("InstalmentsGenerated", history);
        Assert.Contains("InstalmentApproved", history);
        Assert.Contains("InstalmentDeleted", history);
    }

    [Fact]
    public async Task Two_generations_at_once_number_the_instalments_once()
    {
        var (factory, api, ct) = await ApiAsync("ff_race");
        await using var _ = factory;
        var client = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2026-09-01" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        var fixo = (string)(await api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "FIXO")!["id"]!;
        var terms = new { currency = "BRL", baseValue = 5000m, periodicityMonths = 1, referenceStart = "2026-09-01", referenceEnd = "2027-08-31", firstDueDate = "2026-10-05", correction = "None" };
        arrangement = await PutAsync(api, arrangement, fixo, terms, false, ct).OkAsync(ct);

        var url = $"/api/billing-arrangements/{arrangement["id"]}/instalments/generate";
        var calls = await Task.WhenAll(
            api.PostAsJsonAsync(url, new { version = (int)arrangement["version"]! }, ct),
            api.PostAsJsonAsync(url, new { version = (int)arrangement["version"]! }, ct));
        Assert.Single(calls, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(calls, r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity);
        var page = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}/instalments?pageSize=200", ct))!;
        Assert.Equal(Enumerable.Range(1, 11), page["items"]!.AsArray().Select(i => (int)i!["number"]!));
    }

    [Fact]
    public async Task The_fixed_fee_Tenant_Settings_have_their_defaults()
    {
        var (factory, api, ct) = await ApiAsync("ff_settings");
        await using var _ = factory;
        var settings = (await api.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!["values"]!;
        Assert.Equal((0, 0, true), ((int)settings["billing.instalmentLeadDays"]!, (int)settings["billing.instalmentLeadDaysForeign"]!, (bool)settings["billing.fixedFeeConsumesTime"]!));
    }

    [Fact]
    public async Task Billing_currencies_are_the_Tenants_active_ISO_currencies_and_a_record_keeps_the_one_it_has()
    {
        var (factory, api, ct) = await ApiAsync("ff_currency");
        await using var _ = factory;
        var client = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var matter = await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title = "Consultoria Fictícia", openedOn = "2026-09-01" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        var fixo = (string)(await api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "FIXO")!["id"]!;

        // Three letters are not enough: XYZ is no Tenant currency, GBP is seeded inactive, R$ is a symbol (problem currency-unknown).
        foreach (var refused in new[] { "XYZ", "GBP" })
        {
            arrangement["currency"] = refused;
            Assert.Equal("currency:currency-unknown", await ProblemOfAsync(PutAsync(api, arrangement, fixo, null, null, ct), ct));
        }

        arrangement["currency"] = "usd";
        Assert.Equal("fixedFee.currency:currency-unknown", await ProblemOfAsync(PutAsync(api, arrangement, fixo, new { currency = "R$" }, null, ct), ct));
        arrangement = await PutAsync(api, arrangement, fixo, new { currency = "EUR" }, null, ct).OkAsync(ct);
        Assert.Equal(("USD", "EUR"), ((string)arrangement["currency"]!, (string)arrangement["fixedFee"]!["currency"]!));

        // USD deactivated in Indicators: the arrangement still saves with the USD it holds, but can't choose it again once it changes.
        await api.PutAsJsonAsync("/api/currencies/USD", new { version = 0, isoCode = "USD", name = "Dólar americano", active = false }, ct).OkAsync(ct);
        arrangement["name"] = "Consultoria Fictícia (USD)";
        arrangement = await PutAsync(api, arrangement, fixo, new { currency = "EUR" }, null, ct).OkAsync(ct);
        arrangement["currency"] = "BRL";
        arrangement = await PutAsync(api, arrangement, fixo, new { currency = "EUR" }, null, ct).OkAsync(ct);
        arrangement["currency"] = "USD";
        Assert.Equal("currency:currency-unknown", await ProblemOfAsync(PutAsync(api, arrangement, fixo, new { currency = "EUR" }, null, ct), ct));
    }

    [Fact]
    public async Task Each_placeholder_currency_is_confirmed_only_by_a_choice_in_its_own_field()
    {
        var (factory, api, ct) = await ApiAsync("ff_currency_fields");
        await using var _ = factory;
        var client = await api.PostAsJsonAsync("/api/clients", new
        {
            person = new { kind = "Company", name = "Empresa Fictícia Ltda", taxId = "11.222.333/0001-81", addresses = new[] { new { street = "Rua Exemplo", municipalityCode = "3550308", main = true } } },
        }, ct).OkAsync(ct, HttpStatusCode.Created);
        var capped = (string)(await api.GetFromJsonAsync<JsonArray>("/api/fee-types", ct))!.Single(t => (string)t!["code"]! == "HORA-LG")!["id"]!;

        // Two migrated arrangements whose currency and cap currency are both placeholders (the Pre-load's flags).
        async Task<JsonObject> FlaggedAsync(string title)
        {
            var matter = await api.PostAsJsonAsync("/api/matters", new { officeId = await StaffReferences.OfficeAsync(api), clientId = (string)client["id"]!, title, openedOn = "2026-09-01" }, ct).OkAsync(ct, HttpStatusCode.Created);
            var arrangement = await api.OwnArrangementAsync((string)matter["id"]!, ct);
            arrangement = await SaveAsync(arrangement, "BRL", "USD", null, null).OkAsync(ct);
            await using (var scope = factory.Services.CreateTenantScope("ff_currency_fields"))
            {
                var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
                var stored = await db.Arrangements.SingleAsync(a => a.Id == Guid.Parse((string)arrangement["id"]!), ct);
                stored.MarkCurrencyUnconfirmed(ArrangementCurrencyField.Currency);
                stored.MarkCurrencyUnconfirmed(ArrangementCurrencyField.CapCurrency);
                await db.SaveChangesAsync(ct);
            }

            return (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{arrangement["id"]}", ct))!;
        }

        Task<HttpResponseMessage> SaveAsync(JsonObject a, string currency, string capCurrency, bool? confirm, bool? confirmCap) =>
            api.PutAsJsonAsync($"/api/billing-arrangements/{a["id"]}", new
            {
                version = (int)a["version"]!,
                name = (string)a["name"]!,
                feeTypeId = capped,
                currency,
                invoiceLanguage = (string)a["invoiceLanguage"]!,
                payors = a["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
                caps = new { currency = capCurrency, overallAmount = 1000m },
                confirmCurrency = confirm,
                confirmCapCurrency = confirmCap,
            }, ct);

        static (string, string) Checks(JsonObject a) => ((string)a["currencyCheck"]!, (string)a["capCurrencyCheck"]!);

        // Choosing another cap currency confirms the cap currency only: the arrangement's BRL nobody chose stays a placeholder.
        var first = await FlaggedAsync("Consultoria Fictícia");
        first = await SaveAsync(first, "BRL", "EUR", null, null).OkAsync(ct);
        Assert.Equal(("Unconfirmed", "Confirmed"), Checks(first));
        first = await SaveAsync(first, "BRL", "EUR", true, null).OkAsync(ct); // "Confirmar moeda": now both
        Assert.Equal(("Confirmed", "Confirmed"), Checks(first));

        // And the other way: another currency confirms the currency only; "Confirmar moeda dos limites" the cap currency.
        var second = await FlaggedAsync("Parecer Fictício");
        second = await SaveAsync(second, "EUR", "USD", null, null).OkAsync(ct);
        Assert.Equal(("Confirmed", "Unconfirmed"), Checks(second));
        second = await SaveAsync(second, "EUR", "USD", null, true).OkAsync(ct);
        Assert.Equal(("Confirmed", "Confirmed"), Checks(second));
    }

    private static async Task<string> ProblemOfAsync(Task<HttpResponseMessage> call, CancellationToken ct)
    {
        var response = await call;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!["problems"]![0]!;
        return $"{problem["path"]}:{problem["code"]}";
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient api, JsonObject arrangement, string feeTypeId, object? fixedFee, bool? needApproval, CancellationToken ct) =>
        api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId,
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors = arrangement["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, share = (decimal)p["share"]! }),
            fixedFee,
            instalmentsNeedApproval = needApproval,
        }, ct);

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
