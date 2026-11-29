using LegalDesk.Platform.Configuration.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.Configuration.Api;

/// <summary>
/// The signed-in User's own preferences (Guided Tours seen, menu collapsed...). Every User reads and writes only their
/// own; there is no way to read another User's.
/// </summary>
internal static class UserPreferenceEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/me/preferences").RequireAuthorization().WithTags("User preferences");

        api.MapGet("/", async (UserPreferenceService service, HttpContext http, CancellationToken ct) =>
            TypedResults.Ok(await service.ListAsync(UserOf(http), ct)));

        api.MapPut("/{name}", async Task<Results<NoContent, ValidationProblem>> (string name, PreferenceRequest request, UserPreferenceService service, HttpContext http, CancellationToken ct) =>
        {
            if (Invalid(name, request.Value) is { } problem)
            {
                return problem;
            }

            await service.SetAsync(UserOf(http), name, request.Value!, ct);
            return TypedResults.NoContent();
        });

        api.MapDelete("/{name}", async Task<Results<NoContent, ValidationProblem>> (string name, UserPreferenceService service, HttpContext http, CancellationToken ct) =>
        {
            if (Invalid(name, "") is { } problem)
            {
                return problem;
            }

            await service.RemoveAsync(UserOf(http), name, ct);
            return TypedResults.NoContent();
        });
    }

    private static ValidationProblem? Invalid(string name, string? value)
    {
        var errors = new Dictionary<string, string[]>();
        if (!UserPreferenceService.IsValidName(name))
        {
            errors["name"] = [$"Use up to {UserPreferenceService.MaxNameLength} lower-case letters, digits, dots, dashes or underscores."];
        }

        if (value is null || value.Length > UserPreferenceService.MaxValueLength)
        {
            errors["value"] = [$"Send a value of up to {UserPreferenceService.MaxValueLength} characters."];
        }

        return errors.Count > 0 ? TypedResults.ValidationProblem(errors) : null;
    }

    private static string UserOf(HttpContext http) => http.User.Identity?.Name ?? "unknown";
}

internal sealed record PreferenceRequest(string? Value);
