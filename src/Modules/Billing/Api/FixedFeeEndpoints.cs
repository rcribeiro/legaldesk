using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// An arrangement's Fixed-fee Instalments (spec billing-arrangements.md §4.1). Read like the arrangement; generate, add,
/// change, approve and delete need <c>billing-arrangements.edit</c> (ADR-0036 §10).
/// </summary>
internal static class FixedFeeEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // Billing data: the same read gate as the arrangement (docs/specs/access-by-permission.md §3.3).
        var read = endpoints.MapGroup("/api/billing-arrangements/{id:guid}/instalments").RequirePermission(BillingArrangementEndpoints.ReadPermissions).WithTags("Billing arrangements");
        var edit = endpoints.MapGroup("/api/billing-arrangements/{id:guid}/instalments").RequirePermission(Permissions.BillingArrangementsEdit).WithTags("Billing arrangements");

        // Instalment values are amounts: blank without billing.view-amounts (prebill-emission.md §3.11), like the Pre-bills'.
        read.MapGet("/", async (Guid id, DateOnly? afterDue, int? afterNumber, int? pageSize, FixedFeeService service, HttpContext http, CancellationToken ct) =>
            await service.ListAsync(id, afterDue, afterNumber, pageSize ?? 50, ct) is { } page
                ? Results.Ok(await http.HasPermissionAsync(Permissions.BillingViewAmounts) ? page : page.WithoutAmounts())
                : Results.NotFound());

        // What generating would create, changing nothing (shown before the User confirms).
        edit.MapGet("/preview", async (Guid id, Guid? matterId, FixedFeeService service, HttpContext http, CancellationToken ct) =>
            await service.PreviewAsync(id, matterId, ct) is var outcome && outcome.Value is { } preview && !await http.HasPermissionAsync(Permissions.BillingViewAmounts)
                ? Results.Ok(preview.WithoutAmounts())
                : ToHttp(outcome));

        edit.MapPost("/generate", async (Guid id, GenerateRequest request, FixedFeeService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await GatedAsync(http, await service.GenerateAsync(id, request.Version ?? 0, request.MatterId, FeeTypeEndpoints.ActorOf(http), ct), p => p.WithoutAmounts())));

        // Adding sets a value, which one who can't see amounts can't choose: refused (403 amounts-not-permitted).
        edit.MapPost("/", async (Guid id, InstalmentRequest request, FixedFeeService service, HttpContext http, CancellationToken ct) =>
            !await http.HasPermissionAsync(Permissions.BillingViewAmounts)
                ? Results.Json(new { message = "Adding an instalment sets its value, which needs the permission to see amounts.", code = "amounts-not-permitted" },
                    statusCode: StatusCodes.Status403Forbidden)
                : request.ToData() is { } data
                    ? ToHttp(await service.AddAsync(id, data, FeeTypeEndpoints.ActorOf(http), ct), created: true)
                    : Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = request.Missing() }));

        // Without billing.view-amounts the value sent is ignored (the stored one is kept) and none comes back.
        edit.MapPut("/{instalmentId:guid}", async (Guid id, Guid instalmentId, InstalmentRequest request, FixedFeeService service, HttpContext http, CancellationToken ct) =>
        {
            var amounts = await http.HasPermissionAsync(Permissions.BillingViewAmounts);
            if ((amounts ? request : request with { BaseValue = request.BaseValue ?? 0m }).ToData() is not { } data)
            {
                return Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = request.Missing() });
            }

            var outcome = await service.UpdateAsync(id, instalmentId, request.Version ?? 0, data, FeeTypeEndpoints.ActorOf(http), ct, amounts);
            return ToHttp(amounts || outcome.Value is null ? outcome : outcome with { Value = outcome.Value.WithoutAmounts() });
        });

        edit.MapPost("/{instalmentId:guid}/approve", async (Guid id, Guid instalmentId, VersionRequest request, FixedFeeService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await GatedAsync(http, await service.ApproveAsync(id, instalmentId, request.Version ?? 0, true, FeeTypeEndpoints.ActorOf(http), ct), v => v.WithoutAmounts())));

        edit.MapPost("/{instalmentId:guid}/unapprove", async (Guid id, Guid instalmentId, VersionRequest request, FixedFeeService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await GatedAsync(http, await service.ApproveAsync(id, instalmentId, request.Version ?? 0, false, FeeTypeEndpoints.ActorOf(http), ct), v => v.WithoutAmounts())));

        edit.MapDelete("/{instalmentId:guid}", async (Guid id, Guid instalmentId, int? version, FixedFeeService service, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await service.DeleteAsync(id, instalmentId, version ?? 0, FeeTypeEndpoints.ActorOf(http), ct);
            return outcome.Value is not null ? Results.NoContent() : ToHttp(outcome);
        });

        // A Client's own instalment lead days (prebill-emission.md §3.4 step 5): read like arrangements, changed with billing-arrangements.edit.
        endpoints.MapGet("/api/clients/{clientId:guid}/instalment-lead-days", async (Guid clientId, ClientLeadDaysService service, CancellationToken ct) =>
                await service.GetAsync(clientId, ct) is { } view ? Results.Ok(view) : Results.NotFound())
            .RequirePermission(BillingArrangementEndpoints.ReadPermissions).WithTags("Billing arrangements");
        endpoints.MapPut("/api/clients/{clientId:guid}/instalment-lead-days", async (Guid clientId, ClientLeadDaysRequest request, ClientLeadDaysService service, HttpContext http, CancellationToken ct) =>
                ToHttp(await service.SaveAsync(clientId, request.Version ?? 0, request.LeadDays, request.LeadDaysForeign, FeeTypeEndpoints.ActorOf(http), ct)))
            .RequirePermission(Permissions.BillingArrangementsEdit).WithTags("Billing arrangements");
    }

    /// <summary>Every instalment response blanks its values without <c>billing.view-amounts</c> (prebill-emission.md §3.11), not only the reads.</summary>
    private static async Task<Outcome<T>> GatedAsync<T>(HttpContext http, Outcome<T> outcome, Func<T, T> withoutAmounts) =>
        outcome.Value is { } value && !await http.HasPermissionAsync(Permissions.BillingViewAmounts) ? outcome with { Value = withoutAmounts(value) } : outcome;

    private static IResult ToHttp<T>(Outcome<T> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This changed since you loaded it. Reload it and try again." }),
        { Value: { } value } => created ? Results.Created((string?)null, value) : Results.Ok(value),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record GenerateRequest(int? Version, Guid? MatterId);

internal sealed record VersionRequest(int? Version);

internal sealed record ClientLeadDaysRequest(int? Version, int? LeadDays, int? LeadDaysForeign);

internal sealed record InstalmentRequest(
    int? Version, Guid? MatterId, DateOnly? ReferenceStart, DateOnly? ReferenceEnd, DateOnly? DueDate, decimal? BaseValue, string? Description, string? ReviewNote)
{
    public InstalmentData? ToData() => MatterId is { } m && ReferenceStart is { } s && ReferenceEnd is { } e && DueDate is { } d && BaseValue is { } v
        ? new InstalmentData(m, s, e, d, v, Description, ReviewNote)
        : null;

    public IReadOnlyList<FieldProblem> Missing() =>
        new (string Path, bool Present)[]
        {
            ("matterId", MatterId is not null), ("referenceStart", ReferenceStart is not null), ("referenceEnd", ReferenceEnd is not null),
            ("dueDate", DueDate is not null), ("baseValue", BaseValue is not null),
        }.Where(x => !x.Present).Select(x => new FieldProblem(x.Path, "required", "Required.")).ToList();
}
