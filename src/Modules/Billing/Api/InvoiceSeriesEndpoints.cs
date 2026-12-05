using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// Invoice Numbering Series API (docs/specs/invoices.md §3.3, §3.14): Administração › Séries de faturas, all under
/// <c>invoice-series.manage</c>. The list is whole (≤ 200 series per Tenant, §4); history is keyset-paged.
/// </summary>
internal static class InvoiceSeriesEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/invoice-series").RequirePermission(Permissions.InvoiceSeriesManage).WithTags("Invoices");

        group.MapGet("/", async (InvoiceSeriesService service, CancellationToken ct) => Results.Ok(await service.ListAsync(ct)));

        group.MapGet("/{id:guid}", async (Guid id, InvoiceSeriesService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } series ? Results.Ok(series) : Results.NotFound());

        group.MapGet("/{id:guid}/history", async (Guid id, Guid? before, InvoiceSeriesService service, CancellationToken ct) =>
            await service.HistoryAsync(id, before, ct) is { } page ? Results.Ok(new { rows = page.Rows, more = page.More }) : Results.NotFound());

        group.MapPost("/", async (InvoiceSeriesNewRequest request, InvoiceSeriesService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToData(), FeeTypeEndpoints.ActorOf(http), ct), created: true));

        group.MapPut("/{id:guid}", async (Guid id, InvoiceSeriesEditRequest request, InvoiceSeriesService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, new(request.Version ?? 0, request.NextNumber, request.LastNumber, request.Prefix, request.Active), FeeTypeEndpoints.ActorOf(http), ct)));

        group.MapPost("/{id:guid}/reserved", async (Guid id, ReservedRangeRequest request, InvoiceSeriesService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.ReserveAsync(id, request.Version ?? 0, request.From, request.To, request.Reason, FeeTypeEndpoints.ActorOf(http), ct)));

        group.MapDelete("/{id:guid}/reserved/{rangeId:guid}", async (Guid id, Guid rangeId, int? version, InvoiceSeriesService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UnreserveAsync(id, rangeId, version ?? 0, FeeTypeEndpoints.ActorOf(http), ct)));
    }

    private static IResult ToHttp(Outcome<InvoiceSeriesView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true, Problems: [var p] } => Results.Conflict(new { message = p.Message, code = p.Code }),
        { Stale: true } => Results.Conflict(new { message = "This series changed since you loaded it. Reload it and try again." }),
        { Value: { } series } => created ? Results.Created($"/api/invoice-series/{series.Id}", series) : Results.Ok(series),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>A new series as sent; <see cref="Document"/> <c>Invoice</c> or <c>Draft</c>, <see cref="Kind"/> one of the Series Kinds.</summary>
internal sealed record InvoiceSeriesNewRequest(Guid? OfficeId, string? Document, string? Kind, long? FirstNumber, long? LastNumber, string? Prefix)
{
    public InvoiceSeriesNew ToData() => new(OfficeId, Parse<SeriesDocument>(Document), Parse<SeriesKind>(Kind), FirstNumber, LastNumber, Prefix);

    private static T? Parse<T>(string? text) where T : struct, Enum =>
        Enum.TryParse<T>(text, ignoreCase: false, out var value) && Enum.IsDefined(value) && !int.TryParse(text, out _) ? value : null;
}

internal sealed record InvoiceSeriesEditRequest(int? Version, long? NextNumber, long? LastNumber, string? Prefix, bool? Active);

internal sealed record ReservedRangeRequest(int? Version, long? From, long? To, string? Reason);
