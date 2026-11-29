using System.Text;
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

        api.MapGet("/record/{entity}/{recordId:guid}", async (string entity, Guid recordId, IDataIssues issues, CancellationToken ct) =>
            TypedResults.Ok(await issues.ForRecordAsync(entity, recordId, ct)));

        var admin = api.MapGroup("").RequirePermission(Permissions.DataIssuesManage);

        // status: Open (default), Resolved, Accepted or All.
        // sort and f as in /api/clients (docs/ux/list-parity.md).
        admin.MapGet("/", async (string? entity, string? code, string? status, int? page, int? pageSize, string? sort, string[]? f, DataIssueService service, CancellationToken ct) =>
            DataIssueService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(new DataIssueQuery(entity, code, StatusOf(status), page ?? 1, pageSize ?? 50, criteria), ct))
                : ListResults.Problems(problems));

        admin.MapGet("/export", async (string? entity, string? code, string? status, string? sort, string[]? f, DataIssueService service, CancellationToken ct) =>
            DataIssueService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.File(
                    Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(await service.ExportCsvAsync(
                        new DataIssueQuery(entity, code, string.IsNullOrEmpty(status) ? null : StatusOf(status), Criteria: criteria), ct))).ToArray(), // everything unless filtered
                    "text/csv; charset=utf-8", "pendencias.csv")
                : ListResults.Problems(problems));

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
