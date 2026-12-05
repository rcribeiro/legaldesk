using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Configuration.WorkflowTemplates;

/// <summary>
/// Workflow Templates API (ADR-0059; docs/specs/workflow-templates.md §3.5). Needs both <c>profiles.manage</c> and
/// <c>configuration.manage</c>: a template changes Profiles and Settings.
/// </summary>
internal static class WorkflowTemplateEndpoints
{
    /// <summary>The released files, parsed once per process; preview and apply per request.</summary>
    public static IServiceCollection AddWorkflowTemplates(this IServiceCollection services)
    {
        services.TryAddSingleton(_ => new WorkflowTemplateCatalog(WorkflowTemplateCatalog.EmbeddedFiles()));
        services.TryAddSingleton(_ => new WorkflowTemplateInterview(WorkflowTemplateInterview.Embedded()));
        services.AddScoped<WorkflowTemplateService>();
        return services;
    }

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/workflow-templates").WithTags("Workflow Templates")
            .RequirePermission(Permissions.ProfilesManage)
            .RequirePermission(Permissions.ConfigurationManage);

        api.MapGet("", async (WorkflowTemplateService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(await ActorAsync(http), ct)));

        // after: the page before's "next" (keyset, newest first, ADR-0048); a cursor that isn't one is 400 invalid-cursor.
        api.MapGet("/applications", async (string? after, WorkflowTemplateService service, CancellationToken ct) =>
            await service.ApplicationsAsync(after, ct) is { } page
                ? Results.Ok(page)
                : Results.BadRequest(new { message = "The page position is not valid.", problems = new[] { new { path = "after", code = "invalid-cursor", message = "Start from the first page." } } }));

        // The interview (§3.10): its questions, and the plan its answers give.
        api.MapGet("/interview", (WorkflowTemplateService service) => Results.Ok(service.Interview()));
        api.MapPost("/interview/plan", (InterviewAnswers request, WorkflowTemplateService service) =>
            service.Plan(request, out var plan) is { } refusal
                ? Refused(refusal)
                : Results.Ok(new { templateKey = plan!.TemplateKey, permissions = plan.Permissions, adjustments = plan.Adjustments }));

        // The preview of a template as the interview's answers adjust it; the server plans, the client sends only the answers.
        api.MapPost("/{key}/preview", async (string key, InterviewAnswers request, WorkflowTemplateService service, HttpContext http, CancellationToken ct) =>
        {
            var (preview, refusal) = await service.PreviewAsync(key, request, await ActorAsync(http), ct);
            return preview is not null ? Results.Ok(preview) : Refused(refusal!);
        });

        api.MapGet("/{key}/preview", async (string key, WorkflowTemplateService service, HttpContext http, CancellationToken ct) =>
            await service.PreviewAsync(key, await ActorAsync(http), ct) is { } preview ? Results.Ok(preview) : Results.NotFound());

        api.MapPost("/{key}/apply", async (string key, ApplyRequest request, WorkflowTemplateService service, HttpContext http, CancellationToken ct) =>
        {
            var idempotencyKey = http.Request.Headers.TryGetValue("Idempotency-Key", out var header) && header.ToString().Trim() is { Length: > 0 } k ? k : null;
            var result = await service.ApplyAsync(key, request, await ActorAsync(http), idempotencyKey, ct);
            return result.Outcome == ApplyOutcome.Applied ? Results.Ok(result) : Refused(result);
        });
    }

    /// <summary>A refusal as HTTP: 404, 409 <c>stale</c>, 403 <c>administrator-only</c> or 422 with its problems.</summary>
    private static IResult Refused(ApplyResult result) => result.Outcome switch
    {
        ApplyOutcome.NotFound => Results.NotFound(),
        ApplyOutcome.Stale => Results.Conflict(new { code = "stale", message = result.Message ?? "The profiles or settings changed since the preview. Preview again." }),
        ApplyOutcome.AdministratorOnly => Results.Json(
            new { code = "administrator-only", message = result.Message, problems = new[] { new { path = "selectedItemIds", code = "administrator-only", message = result.Message } } },
            statusCode: StatusCodes.Status403Forbidden),
        _ => Results.UnprocessableEntity(new { message = result.Message ?? "Some items need attention.", problems = result.Problems }),
    };

    private static async Task<ProfileGrantsActor> ActorAsync(HttpContext http) => ProfileGrantsActor.From(await http.AccessAsync());
}
