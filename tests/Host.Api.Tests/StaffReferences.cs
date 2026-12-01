using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Office and Practice Group every Professional Period needs (owner, 2026-12-01; ADR-0054 §4), for tests that aren't about
/// them: one synthetic entry of each per Tenant, created by the client's Tenant Admin on first use.
/// </summary>
internal static class StaffReferences
{
    public static Task<string> OfficeAsync(HttpClient admin) => EnsureAsync(admin, "offices", "TST-OFF", "Unidade de teste");

    public static Task<string> PracticeGroupAsync(HttpClient admin) => EnsureAsync(admin, "practice-groups", "TST-GRP", "Grupo de teste");

    private static async Task<string> EnsureAsync(HttpClient admin, string list, string code, string name)
    {
        var found = await admin.GetFromJsonAsync<JsonObject>($"/api/reference-lists/{list}?search={code}");
        if (found?["items"]?.AsArray().FirstOrDefault(e => (string?)e?["code"] == code) is { } entry)
        {
            return (string)entry["id"]!;
        }

        var response = await admin.PostAsJsonAsync($"/api/reference-lists/{list}", new { code, name });
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            // Another test of the same Tenant created it meanwhile.
            found = await admin.GetFromJsonAsync<JsonObject>($"/api/reference-lists/{list}?search={code}");
            return (string)found!["items"]!.AsArray().First(e => (string?)e?["code"] == code)!["id"]!;
        }

        return (string)JsonNode.Parse(body)!["id"]!;
    }
}
