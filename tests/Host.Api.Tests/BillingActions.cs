using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// Test seeding through the billing actions (ADR-0053 §7): the Timesheet never makes time non-billable, so a test that needs a
/// non-billable entry records it and then marks it as a Tenant Admin (who holds <c>billing-review-any</c>) would.
/// </summary>
internal static class BillingActions
{
    public static async Task NonBillableAsync(HttpClient admin, string id, CancellationToken ct)
    {
        var entry = (await admin.GetFromJsonAsync<JsonObject>($"/api/time-entries/{id}", ct))!;
        var response = await admin.PostAsJsonAsync("/api/time-entries/billing-review", new
        {
            action = "set-billable",
            items = new[] { new { id, version = (int)entry["version"]!, billable = false } },
        }, ct);
        var body = (await response.Content.ReadFromJsonAsync<JsonObject>(ct))!;
        Assert.True((bool?)body["results"]?[0]?["ok"] == true, body.ToJsonString());
    }
}
