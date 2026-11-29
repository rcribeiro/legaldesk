using LegalDesk.Platform.Configuration.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.Configuration.Api;

/// <summary>
/// The signed-in User's own preferences (Guided Tours seen, menu collapsed...). Every User reads and writes only their
/// own; there is no way to read another User's. A token without a user name gets 403: it must never share a bucket.
/// </summary>
internal static class UserPreferenceEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/me/preferences").RequireAuthorization().WithTags("User preferences");

        api.MapGet("/", async Task<Results<Ok<IReadOnlyDictionary<string, string>>, ForbidHttpResult>> (UserPreferenceService service, HttpContext http, CancellationToken ct) =>
            UserOf(http) is { } user ? TypedResults.Ok(await service.ListAsync(user, ct)) : TypedResults.Forbid());

        api.MapPut("/{name}", async Task<Results<NoContent, ValidationProblem, ForbidHttpResult, Conflict<ProblemMessage>>> (string name, PreferenceRequest request, UserPreferenceService service, HttpContext http, CancellationToken ct) =>
        {
            if (UserOf(http) is not { } user)
            {
                return TypedResults.Forbid();
            }

            if (Invalid(name, request.Value, requireValue: true) is { } problem)
            {
                return problem;
            }

            return await service.SetAsync(user, name, request.Value!, ct)
                ? TypedResults.NoContent()
                : TypedResults.Conflict(new ProblemMessage($"A User keeps at most {UserPreferenceService.MaxPerUser} preferences; remove one first."));
        });

        api.MapDelete("/{name}", async Task<Results<NoContent, ValidationProblem, ForbidHttpResult>> (string name, UserPreferenceService service, HttpContext http, CancellationToken ct) =>
        {
            if (UserOf(http) is not { } user)
            {
                return TypedResults.Forbid();
            }

            if (Invalid(name, null, requireValue: false) is { } problem)
            {
                return problem;
            }

            await service.RemoveAsync(user, name, ct);
            return TypedResults.NoContent();
        });
    }

    private static ValidationProblem? Invalid(string name, string? value, bool requireValue)
    {
        var errors = new Dictionary<string, string[]>();
        if (!UserPreferenceService.IsValidName(name))
        {
            errors["name"] = [$"Use up to {UserPreferenceService.MaxNameLength} lower-case letters, digits, dots, dashes or underscores."];
        }

        // An empty value is refused: Oracle stores '' as NULL, and "no preference" is a DELETE.
        if (requireValue && (string.IsNullOrEmpty(value) || value.Length > UserPreferenceService.MaxValueLength))
        {
            errors["value"] = [$"Send a value of 1 to {UserPreferenceService.MaxValueLength} characters; to clear a preference, delete it."];
        }

        return errors.Count > 0 ? TypedResults.ValidationProblem(errors) : null;
    }

    private static string? UserOf(HttpContext http) =>
        http.User.Identity?.Name is { Length: > 0 } name ? name : null;
}

internal sealed record PreferenceRequest(string? Value);
