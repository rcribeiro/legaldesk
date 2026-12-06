using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The Default Pre-bill Reviewer (ADR-0060 §3; prebill-review.md §3.2.1) a Tenant must name before its first Pre-bill Batch. Test
/// setups call <see cref="SetAsync"/> once: it creates a synthetic Professional "Revisor Padrão Fictício" with the User
/// <c>revisor.padrao</c> (Sócio revisor, so they may review) unless <paramref name="professionalId"/> names one, and saves the setting
/// as a Tenant Admin does. Returns the Professional's id.
/// </summary>
internal static class PrebillDefaultReviewer
{
    public const string Login = "revisor.padrao";

    public static async Task<string> SetAsync(HttpClient admin, CancellationToken ct, string? professionalId = null)
    {
        if (professionalId is null)
        {
            var category = (string)(await admin.PostAsJsonAsync("/api/professional-categories", new { code = "RPD", name = "Revisor padrão" }, ct).OkAsync(ct, System.Net.HttpStatusCode.Created))["id"]!;
            var person = (string)(await admin.PostAsJsonAsync("/api/persons", new { kind = "Individual", name = "Revisor Padrão Fictício", taxId = "84621357964" }, ct)
                .OkAsync(ct, System.Net.HttpStatusCode.Created))["id"]!;
            professionalId = (string)(await admin.PostAsJsonAsync("/api/professionals", new
            {
                personId = person,
                initials = "RPD",
                login = Login,
                startedOn = "2020-01-02",
                period = new { officeId = await StaffReferences.OfficeAsync(admin), practiceGroupId = await StaffReferences.PracticeGroupAsync(admin), categoryId = category, partner = true, dailyHours = 8m },
            }, ct).OkAsync(ct, System.Net.HttpStatusCode.Created))["id"]!;
            await WorkGroupTeam.GiveAsync(admin, BuiltInProfiles.Partner, [Login], ct);
        }

        var settings = (await admin.GetFromJsonAsync<JsonObject>("/api/configuration/settings", ct))!;
        await admin.PutAsJsonAsync("/api/configuration/settings", new
        {
            basedOn = (int)settings["version"]!,
            values = new Dictionary<string, object?> { ["billing.defaultPrebillReviewerId"] = professionalId },
        }, ct).OkAsync(ct);
        return professionalId;
    }
}
