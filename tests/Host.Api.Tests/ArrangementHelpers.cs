using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace LegalDesk.Host.Api.Tests;

/// <summary>A Matter's own Billing Arrangement (ADR-0045 §2) and its Payors, through the API.</summary>
internal static class ArrangementHelpers
{
    /// <summary>The arrangement covering the Matter's fees (its own one, unless moved), in full.</summary>
    public static async Task<JsonObject> OwnArrangementAsync(this HttpClient api, string matterId, CancellationToken ct)
    {
        var coverage = (await api.GetFromJsonAsync<JsonObject>($"/api/matters/{matterId}/billing-coverage", ct))!;
        var fees = coverage["kinds"]!.AsArray().Single(k => (string)k!["itemKind"]! == "Fees")!;
        return (await api.GetFromJsonAsync<JsonObject>($"/api/billing-arrangements/{(string)fees["arrangement"]!["id"]!}", ct))!;
    }

    /// <summary>Saves the arrangement with these Payors, keeping every other setting.</summary>
    public static Task<HttpResponseMessage> PutPayorsAsync(this HttpClient api, JsonObject arrangement, object[] payors, CancellationToken ct) =>
        api.PutAsJsonAsync($"/api/billing-arrangements/{arrangement["id"]}", new
        {
            version = (int)arrangement["version"]!,
            name = (string)arrangement["name"]!,
            feeTypeId = (string?)arrangement["feeType"]?["id"],
            currency = (string)arrangement["currency"]!,
            invoiceLanguage = (string)arrangement["invoiceLanguage"]!,
            payors,
        }, ct);

    public static async Task<JsonObject> OkAsync(this Task<HttpResponseMessage> call, CancellationToken ct, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await call;
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode}: {body}");
        return JsonNode.Parse(body)!.AsObject();
    }
}
