using LegalDesk.Platform.DataIssues.Application;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.DataIssues.Api;

/// <summary>
/// Data Issues API (ADR-0028). A record's own issues: anyone signed in who opens the record. The list, the export and
/// accepting an issue: Tenant Admins.
/// </summary>
internal static class DataIssueEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/data-issues").RequireAuthorization().WithTags("Data Issues");

        api.MapGet("/record/{entity}/{recordId:guid}", async (string entity, Guid recordId, DataIssueService service, HttpContext http, CancellationToken ct) =>
        {
            var access = await http.AccessAsync();
            return service.HiddenFor(access.Has).Contains(entity) ? Results.Forbid() : Results.Ok(await service.ForRecordAsync(entity, recordId, access.Has, ct));
        });

        var admin = api.MapGroup("").RequirePermission(Permissions.DataIssuesManage);

        // status: Open (default), Resolved, Accepted or All.
        // sort and f as in /api/clients (docs/ux/list-parity.md).
        admin.MapGet("/", async (string? entity, string? code, string? status, string? after, bool? count, int? pageSize, string? sort, string[]? f, DataIssueService service,
            HttpContext http, CancellationToken ct) =>
        {
            if (!DataIssueService.Fields.TryParse(sort, f, out var criteria, out var problems))
            {
                return ListResults.Problems(problems);
            }

            // after: the cursor of the page before (its "next"), keyset pages in the requested order (ADR-0048). The total and the
            // counts come with the first page only (or with count=true, for a page opened from a link).
            if (criteria.CursorProblems(after) is { Count: > 0 } badCursor)
            {
                return ListResults.Problems(badCursor);
            }

            var access = await http.AccessAsync();
            return service.LegacyValueProblems(criteria, access.Has) is { Count: > 0 } refused
                ? ListResults.Problems(refused)
                : Results.Ok(await service.ListAsync(new DataIssueQuery(entity, code, StatusOf(status), after, pageSize ?? 50, criteria,
                    service.HiddenFor(access.Has), access.Has, count ?? after is null), ct));
        });

        admin.MapPost("/{id:guid}/accept", async (Guid id, AcceptRequest request, DataIssueService service, HttpContext http, CancellationToken ct) =>
            await service.AcceptAsync(id, request.Reason, http.User.Identity?.Name ?? "unknown", ct) switch
            {
                AcceptResult.Accepted => Results.NoContent(),
                AcceptResult.NotFound => Results.NotFound(),
                AcceptResult.NotOpen => Results.Conflict(new { message = "This issue is no longer open." }),
                _ => Results.UnprocessableEntity(new { problems = new[] { new { path = "reason", code = "required", message = "Say why the record is accepted as it is." } } }),
            });
    }

    internal sealed record AcceptRequest(string? Reason);

    private static DataIssueStatus? StatusOf(string? status) =>
        string.IsNullOrEmpty(status) ? DataIssueStatus.Open
        : status.Equals("All", StringComparison.OrdinalIgnoreCase) ? null
        : Enum.TryParse<DataIssueStatus>(status, ignoreCase: true, out var parsed) ? parsed : DataIssueStatus.Open;
}
