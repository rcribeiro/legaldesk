using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Migration.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.Migration.Api;

/// <summary>
/// The Migration Report (ADR-0028), for Tenant Admins: the latest run and the history, one run, and the sign-off.
/// Read-only browsing of the Legacy Archive ("Dados do sistema anterior") will also live in this module.
/// </summary>
internal static class MigrationReportEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/migration").RequireAuthorization(p => p.RequireRole(LegalDeskRoles.TenantAdmin)).WithTags("Migration Report");

        api.MapGet("/report", async (MigrationReportService service, CancellationToken ct) => TypedResults.Ok(await service.ReportAsync(ct)));

        api.MapGet("/runs/{id:guid}", async (Guid id, MigrationReportService service, CancellationToken ct) =>
            await service.RunAsync(id, ct) is { } run ? Results.Ok(run) : Results.NotFound());

        api.MapGet("/runs/{id:guid}/problems.csv", async (Guid id, MigrationReportService service, CancellationToken ct) =>
            await service.ProblemsCsvAsync(id, ct) is { } csv
                ? Results.File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray(), "text/csv; charset=utf-8", "registros-para-tras.csv")
                : Results.NotFound());

        // Signs the report of a run: immutable, one per run; there is no endpoint to change or remove it.
        api.MapPost("/runs/{id:guid}/acceptance", async (Guid id, AcceptReport request, MigrationReportService service, HttpContext http, CancellationToken ct) =>
            await service.AcceptAsync(id, request, http.User.Identity?.Name ?? "unknown", ct) switch
            {
                (AcceptOutcome.Accepted, var run) => Results.Ok(run),
                (AcceptOutcome.NotFound, _) => Results.NotFound(),
                (AcceptOutcome.NotAcceptable, var run) => Results.Conflict(new { code = run!.AcceptBlockedBy, message = Explain(run.AcceptBlockedBy) }),
                (AcceptOutcome.TooLong, _) => Results.UnprocessableEntity(new { problems = new[] { new { path = "name", code = "too-long", message = "The name, role or note is too long." } } }),
                _ => Results.UnprocessableEntity(new { problems = new[] { new { path = "name", code = "required", message = "Type your name to accept the report." } } }),
            });
    }

    private static string Explain(string? code) => code switch
    {
        "already-accepted" => "This report has already been accepted.",
        "readiness-scan" => "A Readiness Scan is not accepted; accept the report of a Pre-load.",
        "unfinished" => "This run did not finish.",
        "not-ready" => "Rows were left behind: fix them in the legacy system and run the Pre-load again.",
        "newer-run" => "A newer run exists: accept its report instead.",
        "run-in-progress" => "A newer run started and has not finished: wait for it, or run the Pre-load again.",
        _ => "This run's report can't be accepted.",
    };
}
