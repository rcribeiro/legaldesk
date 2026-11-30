using LegalDesk.Platform.Notifications.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.Notifications.Api;

/// <summary>The signed-in User's own notifications and notification preferences; nobody reads another User's.</summary>
internal static class NotificationEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/notifications").RequireAuthorization().WithTags("Notifications");

        api.MapGet("/", async (NotificationService service, HttpContext http, CancellationToken ct) =>
            UserOf(http) is { } user ? Results.Ok(await service.BellAsync(user, ct)) : Results.Forbid());

        api.MapGet("/unread-count", async (NotificationService service, HttpContext http, CancellationToken ct) =>
            UserOf(http) is { } user ? Results.Ok(new { unread = await service.UnreadAsync(user, ct) }) : Results.Forbid());

        api.MapPost("/{id:guid}/read", async (Guid id, NotificationService service, HttpContext http, CancellationToken ct) =>
            UserOf(http) is not { } user ? Results.Forbid()
            : await service.MarkReadAsync(user, id, ct) ? Results.NoContent() : Results.NotFound());

        api.MapPost("/read-all", async (NotificationService service, HttpContext http, CancellationToken ct) =>
        {
            if (UserOf(http) is not { } user)
            {
                return Results.Forbid();
            }

            await service.MarkAllReadAsync(user, ct);
            return Results.NoContent();
        });

        api.MapGet("/preferences", async (NotificationService service, HttpContext http, CancellationToken ct) =>
            UserOf(http) is { } user ? Results.Ok(await service.PreferencesAsync(user, ct)) : Results.Forbid());

        api.MapPut("/preferences/{kind}", async (string kind, PreferenceRequest request, NotificationService service, HttpContext http, CancellationToken ct) =>
            UserOf(http) is not { } user ? Results.Forbid()
            : await service.SetPreferenceAsync(user, kind, request.InApp, request.Email, ct) ? Results.NoContent() : Results.NotFound());
    }

    internal sealed record PreferenceRequest(bool InApp, bool Email);

    private static string? UserOf(HttpContext http) => http.User.Identity?.Name is { Length: > 0 } name ? name : null;
}
