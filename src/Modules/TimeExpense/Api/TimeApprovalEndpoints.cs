using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>
/// Time Approval (ADR-0042 §5; docs/specs/timesheet-policies.md): the review list, approve / reject / undo one entry or up to
/// 500, an entry's approval history, and the Rejection Reasons (read by anyone signed in, changed with <c>configuration.manage</c>).
/// Who may approve is checked per entry by <see cref="TimeApprovalService"/>.
/// </summary>
internal static class TimeApprovalEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var entries = endpoints.MapGroup("/api/time-entries").RequireAuthorization().WithTags("Time approval");

        entries.MapGet("/review", async (ApprovalStatus? status, DateOnly? from, DateOnly? to, Guid? professionalId, Guid? matterId, Guid? clientId, bool? withResponse, string? after,
            int? pageSize, TimeApprovalService service, IMatterDirectory matters, HttpContext http, CancellationToken ct) =>
        {
            var clientMatters = clientId is { } c ? await matters.IdsOfClientAsync(c, ct) : null;
            var query = new ReviewQuery(status ?? ApprovalStatus.Pending, from, to, professionalId, matterId, clientMatters, after, pageSize ?? 50, withResponse ?? false);
            return ToHttp(await service.ReviewAsync(query, await ActorOfAsync(http), ct));
        });

        entries.MapPost("/{id:guid}/approval", async (Guid id, ApprovalRequest request, TimeApprovalService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.ActAsync(id, new ApprovalInput(request.Action, request.Version, request.ReasonIds, request.Note), await ActorOfAsync(http), ct)));

        entries.MapPost("/approval", async (BulkApprovalRequest request, TimeApprovalService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.ActOnAsync(request.Items ?? [], new ApprovalInput(request.Action, null, request.ReasonIds, request.Note), await ActorOfAsync(http), ct)));

        // Revisão por caso (docs/specs/time-review-by-matter.md §3.8, §3.9): level 1 (Matters of the route) and level 2 (a Matter's entries).
        entries.MapGet("/matter-review/matters", async (DateOnly? from, DateOnly? to, BillingReviewStatus? status, Guid? clientId, Guid? matterId, Guid? professionalId,
            ApprovalStatus? approvalStatus, bool? onlyResponsible, string? after, int? pageSize, MatterReviewQueries service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.MattersAsync(new MatterReviewQuery(from, to, status, clientId, matterId, professionalId, approvalStatus, onlyResponsible ?? false, after, pageSize ?? 50),
                await ActorOfAsync(http), ct)));
        entries.MapGet("/matter-review/entries", async (Guid matterId, DateOnly? from, DateOnly? to, BillingReviewStatus? status, Guid? professionalId,
            ApprovalStatus? approvalStatus, string? after, int? pageSize, MatterReviewQueries service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.EntriesAsync(new MatterEntriesQuery(matterId, from, to, status, professionalId, approvalStatus, after, pageSize ?? 50), await ActorOfAsync(http), ct)));

        // Billing Review and the billing actions (ADR-0053; docs/specs/time-review-by-matter.md §3.4, §3.9).
        entries.MapPost("/billing-review", async (BillingReviewInput request, TimeReviewService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.ActAsync(request, await ActorOfAsync(http), ct)));
        // Review edits on the Matter route (§3.6): transfer to another Matter (≤ 500) and change an entry's day.
        entries.MapPost("/transfer", async (TransferInput request, TimeReviewService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.TransferAsync(request, await ActorOfAsync(http), ct)));
        entries.MapPost("/{id:guid}/review-edit", async (Guid id, ReviewEditRequest request, TimeReviewService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.EditDayAsync(id, request.Version, request.WorkedOn, await ActorOfAsync(http), ct)));
        entries.MapPost("/billing-review/matter", async (MatterWideInput request, TimeReviewService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.MarkMatterAsync(request, await ActorOfAsync(http), ct)));

        entries.MapGet("/{id:guid}/approval-history", async (Guid id, TimeApprovalService service, HttpContext http, CancellationToken ct) =>
            await service.HistoryAsync(id, await ActorOfAsync(http), ct) is { } history ? Results.Ok(history) : Results.NotFound());

        var reasons = endpoints.MapGroup("/api/rejection-reasons").RequireAuthorization().WithTags("Time approval");
        var reasonsAdmin = endpoints.MapGroup("/api/rejection-reasons").RequirePermission(Permissions.ConfigurationManage).WithTags("Time approval");
        reasons.MapGet("/", async (bool? active, RejectionReasonService service, CancellationToken ct) =>
            Results.Ok((await service.ListAsync(active, ct)).Select(RejectionReasonResponse.From)));
        reasons.MapGet("/{id:guid}", async (Guid id, RejectionReasonService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } reason ? Results.Ok(RejectionReasonResponse.From(reason)) : Results.NotFound());
        reasonsAdmin.MapPost("/", async (RejectionReasonRequest request, RejectionReasonService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.Name, request.Active, await ActorOfAsync(http), ct), created: true));
        reasonsAdmin.MapPut("/{id:guid}", async (Guid id, RejectionReasonRequest request, RejectionReasonService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.Name, request.Active, await ActorOfAsync(http), ct)));
    }

    private static async Task<Actor> ActorOfAsync(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList(), (await http.AccessAsync()).Permissions);

    private static IResult ToHttp<T>(Outcome<T> outcome) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "This time entry changed since you loaded it. Reload it and try again.", problems = outcome.Problems }),
        { Forbidden: true } => Results.Json(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "Your profile doesn't allow this.", problems = outcome.Problems }, statusCode: StatusCodes.Status403Forbidden),
        { Value: { } value } => Results.Ok(value),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };

    private static IResult ToHttp(Outcome<RejectionReason> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This rejection reason changed since you loaded it. Reload it and try again." }),
        { Value: { } r } => created ? Results.Created($"/api/rejection-reasons/{r.Id}", RejectionReasonResponse.From(r)) : Results.Ok(RejectionReasonResponse.From(r)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>One entry's approval: <c>Approve</c>, <c>Reject</c> (with <see cref="ReasonIds"/>, at least one, and an optional note) or <c>Undo</c>, with the version read.</summary>
internal sealed record ApprovalRequest(ApprovalAction? Action, int? Version, IReadOnlyList<Guid>? ReasonIds, string? Note);

/// <summary>A review edit of one entry's day, with the version read.</summary>
internal sealed record ReviewEditRequest(int? Version, DateOnly? WorkedOn);

/// <summary>Up to 500 entries, each with the version read.</summary>
internal sealed record BulkApprovalRequest(ApprovalAction? Action, IReadOnlyList<ApprovalItem>? Items, IReadOnlyList<Guid>? ReasonIds, string? Note);

internal sealed record RejectionReasonRequest(int? Version, string? Name, bool? Active);

internal sealed record RejectionReasonResponse(Guid Id, int Version, string Name, bool Active, string? LegacyId)
{
    public static RejectionReasonResponse From(RejectionReason r) => new(r.Id, r.Version, r.Name, r.Active, r.LegacyId);
}
