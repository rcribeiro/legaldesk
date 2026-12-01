using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>
/// Work Groups API (docs/specs/work-groups.md, "Screens and API"). The list's CSV goes through Exports (ADR-0048,
/// <see cref="WorkGroupExportSource"/>). Any signed-in User reads them (the Professional screen and
/// the pickers show them); only Users whose Active Profile grants <c>work-groups.manage</c> change them (ADR-0043 §6).
/// </summary>
internal static class WorkGroupEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var read = endpoints.MapGroup("/api/work-groups").RequireAuthorization().WithTags("Work groups");
        var admin = endpoints.MapGroup("/api/work-groups").RequirePermission(Permissions.WorkGroupsManage).WithTags("Work groups");

        read.MapGet("/", async (string? search, bool? active, WorkGroupPurpose? purpose, int? page, int? pageSize, string? sort, string[]? f,
            WorkGroupService service, CancellationToken ct) =>
            WorkGroupService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(new WorkGroupQuery(search, active, purpose, page ?? 1, pageSize ?? 25), criteria, ct))
                : ListResults.Problems(problems));

        read.MapGet("/{id:guid}", async (Guid id, WorkGroupService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } group ? Results.Ok(group) : Results.NotFound());

        // Newest first, a page at a time: pass the previous page's `next` as `before`.
        read.MapGet("/{id:guid}/history", async (Guid id, Guid? before, int? pageSize, WorkGroupService service, CancellationToken ct) =>
            Results.Ok(await service.HistoryAsync(id, before, pageSize ?? 50, ct)));

        admin.MapPost("/", async (CreateWorkGroupRequest request, WorkGroupService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToInput(), request.Members, ActorOf(http), ct), created: true));

        admin.MapPut("/{id:guid}", async (Guid id, UpdateWorkGroupRequest request, WorkGroupService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version, request.ToInput(), request.Members, ActorOf(http), ct)));

        admin.MapPut("/{id:guid}/members", async (Guid id, WorkGroupMembersRequest request, WorkGroupService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version, null, request.Members ?? [], ActorOf(http), ct)));

        // Leaders of active time-entries groups whose sign-ins hold no Profile that approves or unlocks their team's time
        // (ADR-0036 §11, docs/specs/access-by-permission.md §3.5): the Profiles screen's banner for Tenant Admins.
        endpoints.MapGet("/api/work-groups/leaders-without-permissions", async (WorkGroupService service, CancellationToken ct) =>
            Results.Ok(await service.LeadersWithoutPermissionsAsync(ct)))
            .RequirePermission(Permissions.ProfilesManage, Permissions.WorkGroupsManage).WithTags("Work groups");

        // The Professionals the User may act for through Work Groups, their own first (the Timesheet's picker and filter).
        // ids: only these (the rights behind the rows a page shows); membersOnly: only the Members the User leads.
        endpoints.MapGet("/api/professionals/managed", async (WorkGroupPurpose? purpose, WorkGroupRight? right, string? search, int? pageSize, Guid[]? ids,
            bool? membersOnly, WorkGroupService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.ManagedAsync(ActorOf(http).Login, purpose ?? WorkGroupPurpose.TimeEntries, right ?? WorkGroupRight.See, search, pageSize ?? 20,
                ids is { Length: > 0 } ? ids : null, membersOnly ?? false, ct)))
            .RequireAuthorization().WithTags("Work groups");

        endpoints.MapGet("/api/professionals/{id:guid}/work-groups", async (Guid id, WorkGroupService service, CancellationToken ct) =>
            Results.Ok(await service.OfProfessionalAsync(id, ct))).RequireAuthorization().WithTags("Work groups");
    }

    private static Actor ActorOf(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList());

    private static IResult ToHttp(Outcome<WorkGroupView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Work Group changed since you loaded it. Reload it and try again." }),
        { Value: { } group } => created ? Results.Created($"/api/work-groups/{group.Id}", group) : Results.Ok(group),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record CreateWorkGroupRequest(
    string? Name, bool? Active, IReadOnlyList<WorkGroupPurpose>? Purposes, IReadOnlyList<WorkGroupRight>? LeadersOverMembers, bool? LeadersSeeLeaders,
    IReadOnlyList<WorkGroupRight>? LeadersOverLeaders, IReadOnlyList<WorkGroupMemberInput>? Members)
{
    public WorkGroupInput ToInput() => new(Name, Active, Purposes, LeadersOverMembers, LeadersSeeLeaders, LeadersOverLeaders);
}

/// <summary>The settings and, when <see cref="Members"/> is sent, the members: saved together or not at all.</summary>
internal sealed record UpdateWorkGroupRequest(
    int? Version, string? Name, bool? Active, IReadOnlyList<WorkGroupPurpose>? Purposes, IReadOnlyList<WorkGroupRight>? LeadersOverMembers,
    bool? LeadersSeeLeaders, IReadOnlyList<WorkGroupRight>? LeadersOverLeaders, IReadOnlyList<WorkGroupMemberInput>? Members = null)
{
    public WorkGroupInput ToInput() => new(Name, Active, Purposes, LeadersOverMembers, LeadersSeeLeaders, LeadersOverLeaders);
}

internal sealed record WorkGroupMembersRequest(int? Version, IReadOnlyList<WorkGroupMemberInput>? Members);
