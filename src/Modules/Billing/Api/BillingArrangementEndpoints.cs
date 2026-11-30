using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// Billing Arrangements API (docs/specs/billing-arrangements.md §7). Any signed-in User reads; changes need
/// <c>billing-arrangements.edit</c> (ADR-0036 §10).
/// </summary>
internal static class BillingArrangementEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var read = endpoints.MapGroup("/api/billing-arrangements").RequireAuthorization().WithTags("Billing arrangements");
        var edit = endpoints.MapGroup("/api/billing-arrangements").RequirePermission(Permissions.BillingArrangementsEdit).WithTags("Billing arrangements");

        // sort and f as in /api/clients (docs/ux/list-parity.md).
        read.MapGet("/", async (Guid? clientId, Guid? feeTypeId, Guid? matterId, string? search, ArrangementStatus? status, int? page, int? pageSize,
            string? sort, string[]? f, BillingArrangementService service, CancellationToken ct) =>
            BillingArrangementService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(new ArrangementQuery(clientId, feeTypeId, matterId, search, status, page ?? 1, pageSize ?? 25), criteria, ct))
                : ListResults.Problems(problems));

        read.MapGet("/export", async (Guid? clientId, Guid? feeTypeId, Guid? matterId, string? search, ArrangementStatus? status,
            string? sort, string[]? f, BillingArrangementService service, BillingClock clock, CancellationToken ct) =>
            BillingArrangementService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? ListResults.Export(await service.ExportAsync(new ArrangementQuery(clientId, feeTypeId, matterId, search, status, 1, 1), criteria, ct),
                    ListCsv.FileName("regras-de-faturamento", clock.Today), ct)
                : ListResults.Problems(problems));

        // Only for those who choose Payors; CPFs masked as in the Clients export (ADR-0036 §8 amendment).
        edit.MapGet("/payor-candidates", async (string? search, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.PayorCandidatesAsync(search ?? "", await ActorAsync(http), ct)));

        read.MapGet("/{id:guid}", async (Guid id, BillingArrangementService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } arrangement ? Results.Ok(arrangement) : Results.NotFound());

        read.MapGet("/{id:guid}/history", async (Guid id, BillingArrangementService service, CancellationToken ct) =>
            Results.Ok(await service.HistoryAsync(id, ct)));

        edit.MapPost("/", async (CreateArrangementRequest request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ClientId ?? Guid.Empty, request.ToData(), request.Payors?.Select(p => p.ToData()).ToList(), FeeTypeEndpoints.ActorOf(http), ct), created: true));

        edit.MapPut("/{id:guid}", async (Guid id, UpdateArrangementRequest request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToData(), (request.Payors ?? []).Select(p => p.ToData()).ToList(), FeeTypeEndpoints.ActorOf(http), ct)));

        edit.MapPut("/{id:guid}/coverage", async (Guid id, CoverageRequest request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.SetCoverageAsync(id, request.Version ?? 0, request.Coverage ?? [], request.Reason, FeeTypeEndpoints.ActorOf(http), ct)));

        edit.MapPost("/{id:guid}/deactivate", async (Guid id, DeactivateRequest request, BillingArrangementService service, BillingClock clock, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.DeactivateAsync(id, request.LastMonth ?? clock.Today, request.Reason, FeeTypeEndpoints.ActorOf(http), ct)));

        edit.MapPost("/{id:guid}/activate", async (Guid id, ReasonRequest? request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.ActivateAsync(id, request?.Reason, FeeTypeEndpoints.ActorOf(http), ct)));

        // A Matter's Billing card and "Change arrangement…" (spec §7).
        var matters = endpoints.MapGroup("/api/matters/{matterId:guid}/billing-coverage").WithTags("Billing arrangements");
        matters.MapGet("/", async (Guid matterId, DateOnly? month, BillingArrangementService service, BillingClock clock, CancellationToken ct) =>
            Results.Ok(await service.MatterCoverageAsync(matterId, month ?? clock.Today, ct))).RequireAuthorization();

        // Billing Issues "not covered" (ADR-0045 §2, Coverage Check): the list, and a check run now.
        var issues = endpoints.MapGroup("/api/billing-issues").RequireAuthorization().WithTags("Billing arrangements");
        issues.MapGet("/", async (BillingIssueState? state, Guid? matterId, BillingDbContext db, CancellationToken ct) =>
        {
            var query = db.Issues.AsNoTracking();
            if (state is { } s)
            {
                query = query.Where(i => i.State == s);
            }

            if (matterId is { } m)
            {
                query = query.Where(i => i.MatterId == m);
            }

            return Results.Ok(await query.OrderByDescending(i => i.Month).ThenBy(i => i.MatterId).Take(500).ToListAsync(ct));
        });
        // Queued for the Worker, which runs it within a minute: a full check reads every Matter and never runs in a request.
        issues.MapPost("/coverage-check", async (BillingDbContext db, BillingClock clock, HttpContext http, CancellationToken ct) =>
        {
            var request = CoverageCheckRequest.Create(http.User.Identity?.Name ?? CoverageCheck.SystemUser, clock.Now);
            db.CoverageCheckRequests.Add(request);
            await db.SaveChangesAsync(ct);
            return Results.Accepted($"/api/billing-issues/coverage-check/{request.Id}", request);
        }).RequirePermission(Permissions.BillingArrangementsEdit);
        issues.MapGet("/coverage-check/{id:guid}", async (Guid id, BillingDbContext db, CancellationToken ct) =>
            await db.CoverageCheckRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct) is { } request ? Results.Ok(request) : Results.NotFound());

        matters.MapPost("/move", async (Guid matterId, MoveCoverage request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            await service.MoveAsync(matterId, request, FeeTypeEndpoints.ActorOf(http), ct) switch
            {
                { NotFound: true } => Results.NotFound(),
                { Stale: true } => Results.Conflict(new { message = "The coverage changed since you loaded it. Reload and try again." }),
                { Value: { } view } => Results.Ok(view),
                var outcome => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
            }).RequirePermission(Permissions.BillingArrangementsEdit);
    }

    private static async Task<Actor> ActorAsync(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", (await http.AccessAsync()).Permissions);

    private static IResult ToHttp(Outcome<ArrangementView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Billing Arrangement changed since you loaded it. Reload it and try again." }),
        { Value: { } view } => created ? Results.Created($"/api/billing-arrangements/{view.Id}", view) : Results.Ok(view),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>An arrangement's settings as sent. Currency and languages default to the Client's defaults (today BRL and Portuguese).</summary>
internal record ArrangementRequest(string? Name, Guid? FeeTypeId, string? Currency, string? InvoiceLanguage, string? CoverLetterLanguage, string? Narrative, string? Notes)
{
    public ArrangementData ToData() => new(Name ?? "", FeeTypeId, Currency ?? BillingArrangement.DefaultCurrency, InvoiceLanguage ?? BillingArrangement.DefaultLanguage,
        string.IsNullOrWhiteSpace(CoverLetterLanguage) ? null : CoverLetterLanguage, Narrative, Notes);
}

/// <summary><see cref="Payors"/> empty or missing: the Client's Person pays 100% at its main address.</summary>
internal sealed record CreateArrangementRequest(
    Guid? ClientId, string? Name, Guid? FeeTypeId, string? Currency, string? InvoiceLanguage, string? CoverLetterLanguage, string? Narrative, string? Notes,
    IReadOnlyList<PayorRequest>? Payors)
    : ArrangementRequest(Name, FeeTypeId, Currency, InvoiceLanguage, CoverLetterLanguage, Narrative, Notes);

internal sealed record UpdateArrangementRequest(
    int? Version, string? Name, Guid? FeeTypeId, string? Currency, string? InvoiceLanguage, string? CoverLetterLanguage, string? Narrative, string? Notes,
    IReadOnlyList<PayorRequest>? Payors)
    : ArrangementRequest(Name, FeeTypeId, Currency, InvoiceLanguage, CoverLetterLanguage, Narrative, Notes);

/// <summary>A Payor as sent: no address means the Person's main address.</summary>
internal sealed record PayorRequest(Guid PersonId, Guid? AddressId, decimal Share, string? PoNumber)
{
    public PayorData ToData() => new(PersonId, AddressId, Share, PoNumber);
}

internal sealed record CoverageRequest(int? Version, IReadOnlyList<CoverageInput>? Coverage, string? Reason);

internal sealed record DeactivateRequest(DateOnly? LastMonth, string? Reason);

internal sealed record ReasonRequest(string? Reason);
