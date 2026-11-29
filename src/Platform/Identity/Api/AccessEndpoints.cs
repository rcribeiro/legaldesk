using LegalDesk.Platform.Identity.Application;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.Identity.Api;

/// <summary>
/// Profiles API (ADR-0036). Any signed-in User reads their own access and switches between the Profiles they hold;
/// Users whose Active Profile grants <c>profiles.manage</c> manage Profiles and Users' Profiles and read the history.
/// </summary>
internal static class AccessEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var me = endpoints.MapGroup("/api/me").RequireAuthorization().WithTags("Profiles");

        me.MapGet("/access", async (UserProfileService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(AccessResponse.From(await service.MeAsync(http.User, ct))));

        me.MapPut("/active-profile", async (SwitchRequest request, UserProfileService service, HttpContext http, CancellationToken ct) =>
            await service.SwitchAsync(http.User, request.ProfileId ?? Guid.Empty, ct) switch
            {
                { Value: { } snapshot } => Results.Ok(AccessResponse.From(snapshot)),
                var outcome => Results.UnprocessableEntity(new { message = "You don't hold this profile.", problems = outcome.Problems }),
            });

        var admin = endpoints.MapGroup("/api/access").RequirePermission(Permissions.ProfilesManage).WithTags("Profiles");

        admin.MapGet("/permissions", () => Results.Ok(Permissions.All));

        admin.MapGet("/profiles", async (ProfileService service, CancellationToken ct) => Results.Ok(await service.ListAsync(ct)));

        admin.MapGet("/profiles/{id:guid}", async (Guid id, ProfileService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } profile ? Results.Ok(profile) : Results.NotFound());

        admin.MapPost("/profiles", async (ProfileRequest request, ProfileService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToData(), By(http), ct), created: true));

        admin.MapPut("/profiles/{id:guid}", async (Guid id, ProfileRequest request, ProfileService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToData(), By(http), ct)));

        admin.MapDelete("/profiles/{id:guid}", async (Guid id, int? version, ProfileService service, HttpContext http, CancellationToken ct) =>
            await service.DeleteAsync(id, version, By(http), ct) switch
            {
                { Value: not null } => Results.NoContent(),
                var outcome => ToHttp(outcome),
            });

        admin.MapGet("/users", async (string? search, Guid? profileId, int? page, int? pageSize, UserProfileService service, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(search, profileId, page ?? 1, pageSize ?? 50, ct)));

        admin.MapPut("/users/{login}/profiles", async (string login, UserProfilesRequest request, UserProfileService service, HttpContext http, CancellationToken ct) =>
            await service.SetProfilesAsync(login, request.Version, request.ProfileIds ?? [], By(http), ct) switch
            {
                { Stale: true } => Results.Conflict(new { message = "This user's profiles changed since you loaded them. Reload and try again." }),
                { Value: { } user } => Results.Ok(user),
                var outcome => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
            });

        admin.MapGet("/changes", async (int? page, int? pageSize, ProfileService service, CancellationToken ct) =>
            Results.Ok(await service.ChangesAsync(page ?? 1, pageSize ?? 50, ct)));
    }

    private static string By(HttpContext http) => TenantUser.NormalizeLogin(http.User.Identity?.Name) ?? "unknown";

    private static IResult ToHttp(Outcome<ProfileView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This profile changed since you loaded it. Reload it and try again." }),
        { Value: { } profile } => created ? Results.Created($"/api/access/profiles/{profile.Id}", profile) : Results.Ok(profile),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record SwitchRequest(Guid? ProfileId);

internal sealed record ProfileRequest(int? Version, string? Name, string? Description, bool? IsDefault, IReadOnlyList<string>? Permissions)
{
    public ProfileData ToData() => new(Name ?? "", Description, IsDefault ?? false, Permissions ?? []);
}

internal sealed record UserProfilesRequest(int? Version, IReadOnlyList<Guid>? ProfileIds);

/// <summary>The signed-in User's access, for the profile switcher and to show or hide actions in the screens.</summary>
internal sealed record AccessResponse(string Login, ProfileRef? ActiveProfile, IReadOnlyList<ProfileRef> Profiles, IReadOnlyList<string> Permissions, bool DefaultOnly)
{
    public static AccessResponse From(AccessSnapshot s) =>
        new(s.Login, s.ActiveProfile, s.Profiles, s.Permissions.Order(StringComparer.Ordinal).ToList(), s.DefaultOnly);
}
