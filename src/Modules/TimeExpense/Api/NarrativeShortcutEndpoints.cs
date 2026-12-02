using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>Narrative Shortcuts (docs/specs/timesheet-productivity.md §3.8): read by every User, changed with <c>configuration.manage</c>.</summary>
internal static class NarrativeShortcutEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var shortcuts = endpoints.MapGroup("/api/narrative-shortcuts").RequireAuthorization().WithTags("Time entries");
        var admin = endpoints.MapGroup("/api/narrative-shortcuts").RequirePermission(Permissions.ConfigurationManage).WithTags("Time entries");
        // Every active shortcut, for the Narrative field.
        shortcuts.MapGet("/active", async (NarrativeShortcutService service, CancellationToken ct) =>
            Results.Ok((await service.ActiveAsync(ct)).Select(NarrativeShortcutResponse.From)));
        // The admin list: filter and sort (sort, f, as in /api/clients), a page of 50 after the cursor.
        admin.MapGet("/", async (string? sort, string[]? f, string? after, NarrativeShortcutService service, CancellationToken ct) =>
            NarrativeShortcutService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(NarrativeShortcutPageResponse.From(await service.ListAsync(criteria, after, ct)))
                : ListResults.Problems(problems));
        shortcuts.MapGet("/{id:guid}", async (Guid id, NarrativeShortcutService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } s ? Results.Ok(NarrativeShortcutResponse.From(s)) : Results.NotFound());
        admin.MapPost("/", async (NarrativeShortcutRequest request, NarrativeShortcutService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToInput(), Actor(http), ct), created: true));
        admin.MapPut("/{id:guid}", async (Guid id, NarrativeShortcutRequest request, NarrativeShortcutService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToInput(), Actor(http), ct)));
    }

    private static Actor Actor(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList());

    private static IResult ToHttp(Outcome<NarrativeShortcut> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This shortcut changed since you loaded it. Reload it and try again." }),
        { Value: { } s } => created ? Results.Created($"/api/narrative-shortcuts/{s.Id}", NarrativeShortcutResponse.From(s)) : Results.Ok(NarrativeShortcutResponse.From(s)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record NarrativeShortcutRequest(int? Version, string? Abbreviation, string? Expansion, bool? Active)
{
    public NarrativeShortcutInput ToInput() => new(Abbreviation, Expansion, Active);
}

internal sealed record NarrativeShortcutPageResponse(IReadOnlyList<NarrativeShortcutResponse> Items, int? Total, string? Next)
{
    public static NarrativeShortcutPageResponse From(NarrativeShortcutPage page) => new(page.Items.Select(NarrativeShortcutResponse.From).ToList(), page.Total, page.Next);
}

internal sealed record NarrativeShortcutResponse(Guid Id, int Version, string Abbreviation, string Expansion, bool Active, string? LegacyId)
{
    public static NarrativeShortcutResponse From(NarrativeShortcut s) => new(s.Id, s.Version, s.Abbreviation, s.Expansion, s.Active, s.LegacyId);
}
