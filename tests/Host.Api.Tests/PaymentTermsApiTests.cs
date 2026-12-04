using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.TestSupport;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Payment Terms (docs/specs/invoices.md §3.5): a Client's default, copied to each arrangement created for the Client; the arrangement's
/// own and a Payor's override; the arrangements list's hasPaymentTerms field and export column; the Tenant's default days. Synthetic data.
/// </summary>
public sealed class PaymentTermsApiTests(DatabaseFixture database) : BillingArrangementApiTestBase(database)
{
    [Fact]
    public async Task A_Clients_default_terms_are_copied_to_its_new_arrangements_which_keep_their_own_and_their_Payors_overrides()
    {
        var (factory, api, ct) = await ApiAsync("terms_api");
        await using var _ = factory;
        var client = await ClientAsync(api, "11.222.333/0001-81", ct);
        var clientId = (string)client["id"]!;

        var none = await api.GetFromJsonAsync<JsonObject>($"/api/clients/{clientId}/payment-terms", ct);
        Assert.Null(none!["terms"]);
        Assert.Equal((30, 30), ((int)none["tenantDays"]!, (int)none["tenantDaysForeign"]!));

        var both = await api.PutAsJsonAsync($"/api/clients/{clientId}/payment-terms",
            new { version = 0, terms = Terms(10, monthDays: [15], weekdays: ["Friday"]) }, ct);
        Assert.Equal("terms.weekdays:month-days-or-weekdays", Path(await ProblemAsync(both, ct)));

        var saved = await api.PutAsJsonAsync($"/api/clients/{clientId}/payment-terms", new { version = 0, terms = Terms(10, monthDays: [30, 15]) }, ct).OkAsync(ct);
        Assert.Equal([15, 30], saved["terms"]!["monthDays"]!.AsArray().Select(d => (int)d!));
        Assert.Equal(HttpStatusCode.Conflict, (await api.PutAsJsonAsync($"/api/clients/{clientId}/payment-terms", new { version = (int)saved["version"]! + 1, terms = Terms(1) }, ct)).StatusCode);

        // The Client's own days without terms, by the Invoice's currency (§7 D5): 0 to 365, blank = the firm's.
        var tooMany = await api.PutAsJsonAsync($"/api/clients/{clientId}/payment-terms",
            new { version = (int)saved["version"]!, terms = Terms(10, monthDays: [15, 30]), daysNational = 400 }, ct);
        Assert.Equal("daysNational:out-of-range", Path(await ProblemAsync(tooMany, ct)));
        saved = await api.PutAsJsonAsync($"/api/clients/{clientId}/payment-terms",
            new { version = (int)saved["version"]!, terms = Terms(10, monthDays: [15, 30]), daysNational = 10, daysForeign = 60 }, ct).OkAsync(ct);
        Assert.Equal((10, 60), ((int)saved["daysNational"]!, (int)saved["daysForeign"]!));
        var rules = (await api.GetFromJsonAsync<JsonObject>("/api/payment-terms/rules", ct))!;
        Assert.Equal((30, 30, true), ((int)rules["tenantDays"]!, (int)rules["tenantDaysForeign"]!, (bool)rules["moveToBusinessDay"]!));

        // A new Matter's own arrangement, and a new arrangement of the Client, copy the default.
        var matter = await MatterAsync(api, client, "Consultoria Fictícia", ct);
        var own = await api.OwnArrangementAsync((string)matter["id"]!, ct);
        Assert.Equal(10, (int)own["paymentTerms"]!["daysAfterIssue"]!);
        var created = await api.PostAsJsonAsync("/api/billing-arrangements", new { billingOfficeId = await StaffReferences.OfficeAsync(api), clientId, name = "Mensal", feeTypeId = await FeeTypeAsync(api, "HORA", ct) }, ct)
            .OkAsync(ct, HttpStatusCode.Created);
        Assert.Equal([15, 30], created["paymentTerms"]!["monthDays"]!.AsArray().Select(d => (int)d!));

        // The arrangement's own terms, and a Payor's override; changing the Client's default later changes neither.
        var payor = own["payors"]![0]!;
        var changed = await api.PutAsJsonAsync($"/api/billing-arrangements/{own["id"]}", new
        {
            version = (int)own["version"]!,
            name = (string)own["name"]!,
            feeTypeId = (string?)own["feeType"]?["id"],
            currency = (string)own["currency"]!,
            invoiceLanguage = (string)own["invoiceLanguage"]!,
            paymentTerms = Terms(5, businessDays: true, weekdays: ["Friday"], last: true),
            payors = new[]
            {
                new { personId = (string)payor["personId"]!, addressId = (string?)payor["addressId"], share = 100m, overrides = new { paymentTerms = Terms(45) } },
            },
        }, ct).OkAsync(ct);
        Assert.Equal((5, true, "Friday", true), ((int)changed["paymentTerms"]!["daysAfterIssue"]!, (bool)changed["paymentTerms"]!["businessDays"]!,
            (string)changed["paymentTerms"]!["weekdays"]![0]!, (bool)changed["paymentTerms"]!["lastWeekOfMonth"]!));
        Assert.Equal(45, (int)changed["payors"]![0]!["overrides"]!["paymentTerms"]!["daysAfterIssue"]!);

        var daysOnly = await api.PutAsJsonAsync($"/api/clients/{clientId}/payment-terms",
            new { version = (int)saved["version"]!, terms = (object?)null, daysNational = 10, daysForeign = 60 }, ct).OkAsync(ct);
        Assert.Equal((true, 10), (daysOnly["terms"] is null, (int)daysOnly["daysNational"]!)); // the days stay without terms
        var again = (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{own["id"]}", ct))!;
        Assert.Equal(5, (int)again["paymentTerms"]!["daysAfterIssue"]!);

        // Removing the arrangement's terms: the Tenant's default days apply.
        await api.PutAsJsonAsync($"/api/billing-arrangements/{created["id"]}", new
        {
            version = (int)created["version"]!,
            name = (string)created["name"]!,
            feeTypeId = (string?)created["feeType"]?["id"],
            currency = (string)created["currency"]!,
            invoiceLanguage = (string)created["invoiceLanguage"]!,
            clearPaymentTerms = true,
            payors = created["payors"]!.AsArray().Select(p => new { personId = (string)p!["personId"]!, addressId = (string?)p["addressId"], share = (decimal)p["share"]! }).ToArray(),
        }, ct).OkAsync(ct);

        // The list filters by whether an arrangement has terms; the export carries their summary.
        var with = (await api.GetFromJsonAsync<JsonObject>("/api/billing-arrangements?f=hasPaymentTerms:eq:true", ct))!["items"]!.AsArray();
        Assert.Equal((string)own["id"]!, (string)Assert.Single(with)!["id"]!);
        var without = (await api.GetFromJsonAsync<JsonObject>("/api/billing-arrangements?f=hasPaymentTerms:eq:false", ct))!["items"]!.AsArray();
        Assert.Contains(without, a => (string)a!["id"]! == (string)created["id"]!);

        // The editor's example counts on the billing office's calendar: the arrangement's billing office (a new Matter's own arrangement
        // takes the Matter's Office), never another Matter's (§3.5).
        var officeId = await StaffReferences.OfficeAsync(api);
        var inOffice = await api.PostAsJsonAsync("/api/matters", new { clientId, title = "Contencioso Fictício", officeId }, ct).OkAsync(ct, HttpStatusCode.Created);
        var inOfficeOwn = await api.OwnArrangementAsync((string)inOffice["id"]!, ct);
        var officeRules = (await api.GetFromJsonAsync<JsonObject>($"/api/payment-terms/rules?arrangementId={inOfficeOwn["id"]}", ct))!;
        Assert.Equal(officeId, (string?)officeRules["officeId"]);
        Assert.Equal(officeId, (string?)(await api.GetFromJsonAsync<JsonObject>($"/api/payment-terms/rules?arrangementId={created["id"]}", ct))!["officeId"]);
    }

    private static object Terms(int days, bool businessDays = false, int[]? monthDays = null, string[]? weekdays = null, bool last = false) =>
        new { daysAfterIssue = days, businessDays, monthDays = monthDays ?? [], monthDaysBusiness = false, weekdays = weekdays ?? [], lastWeekOfMonth = last };
}
