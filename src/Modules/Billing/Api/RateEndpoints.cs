using System.Globalization;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// Rate Tables, Matter Rate Terms and Clients' default Rate Tables (docs/specs/rates-and-valuation.md, API). Reads need
/// <c>rates.view</c> (or <c>rates.edit</c>, which implies it); changes need <c>rates.edit</c> (spec §3). A lawyer never sees them.
/// </summary>
internal static class RateEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var read = endpoints.MapGroup("/api/rate-tables").RequirePermission(Permissions.RatesView, Permissions.RatesEdit).WithTags("Rates");
        var edit = endpoints.MapGroup("/api/rate-tables").RequirePermission(Permissions.RatesEdit).WithTags("Rates");

        // sort and f as in /api/clients (docs/ux/list-parity.md); a short Tenant list, read whole.
        read.MapGet("/", async (bool? active, string? sort, string[]? f, RateTableService service, CancellationToken ct) =>
            RateTableService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok((await service.ListAsync(active, criteria, ct)).Select(RateTableSummaryResponse.From))
                : ListResults.Problems(problems));

        // The Categories a version can rate (Time & Expense's list, read through its contract).
        read.MapGet("/categories", async (RateTableService service, CancellationToken ct) =>
            Results.Ok((await service.CategoriesAsync(ct)).Select(c => new { c.Id, c.Code, c.Name, c.Active })));

        read.MapGet("/{id:guid}", async (Guid id, RateTableService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } table ? Results.Ok(RateTableResponse.From(table)) : Results.NotFound());

        read.MapGet("/{id:guid}/history", async (Guid id, RateTableService service, CancellationToken ct) =>
            Results.Ok((await service.HistoryAsync(RateSubject.RateTable, id, ct)).Select(RateChangeResponse.From)));

        edit.MapPost("/", async (CreateRateTableRequest request, RateTableService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToData(), request.Currency, request.EffectiveFrom, FeeTypeEndpoints.ActorOf(http), ct), created: true));

        edit.MapPut("/{id:guid}", async (Guid id, UpdateRateTableRequest request, RateTableService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToData(), FeeTypeEndpoints.ActorOf(http), ct)));

        // A migrated table whose legacy currency has no ISO code: the User confirms the currency (the one shown or another), once.
        edit.MapPost("/{id:guid}/confirm-currency", async (Guid id, ConfirmCurrencyRequest request, RateTableService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.ConfirmCurrencyAsync(id, request.Version ?? 0, request.Currency, FeeTypeEndpoints.ActorOf(http), ct)));

        edit.MapPut("/{id:guid}/versions/{month}", async (Guid id, string month, RateVersionRequest request, RateTableService service, HttpContext http, CancellationToken ct) =>
            ParseMonth(month) is { } m
                ? ToHttp(await service.SetVersionAsync(id, request.Version ?? 0, m, request.Rates ?? [], FeeTypeEndpoints.ActorOf(http), ct))
                : Results.NotFound());

        edit.MapDelete("/{id:guid}/versions/{month}", async (Guid id, string month, int? version, RateTableService service, HttpContext http, CancellationToken ct) =>
            ParseMonth(month) is { } m
                ? ToHttp(await service.RemoveVersionAsync(id, version ?? 0, m, FeeTypeEndpoints.ActorOf(http), ct))
                : Results.NotFound());

        // "Explain this rate" (ADR-0039 §10): rates are shown, so it needs rates.view and billing.view-amounts.
        endpoints.MapGet("/api/rates/explain", async (Guid matterId, Guid professionalId, string month, int? minutes, ValuationService service, HttpContext http, CancellationToken ct) =>
            {
                if (!await http.HasPermissionAsync(Permissions.BillingViewAmounts))
                {
                    return Results.Forbid();
                }

                return ParseMonth(month) is { } m && await service.ExplainAsync(matterId, professionalId, m, Math.Clamp(minutes ?? 60, 0, 1440), ct) is { } explanation
                    ? Results.Ok(explanation)
                    : Results.NotFound();
            })
            .RequirePermission(Permissions.RatesView, Permissions.RatesEdit).WithTags("Rates");

        // A Time Entry's valuation: the value, rate, trace and history (ADR-0041 §2), and whether changes are still being applied.
        // The valuation check's runs (ADR-0041 §7), newest first: for Tenant Admins.
        endpoints.MapGet("/api/rates/valuation-checks", async (LegalDesk.Modules.Billing.Infrastructure.BillingDbContext db, CancellationToken ct) =>
                Results.Ok(await db.ValuationChecks.AsNoTracking().OrderByDescending(c => c.CheckedAt).Take(90)
                    .Select(c => new { c.CheckedAt, c.Reason, c.StaleOutbox, c.BilledChanged, clean = c.StaleOutbox == 0 && c.BilledChanged == 0 })
                    .ToListAsync(ct)))
            .RequirePermission(Permissions.ConfigurationManage).WithTags("Rates");

        endpoints.MapGet("/api/time-entries/{entryId:guid}/valuation", async (Guid entryId, ValuationQueries queries, HttpContext http, CancellationToken ct) =>
            {
                var access = await http.AccessAsync();
                var roles = http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList();
                return await queries.ForEntryAsync(entryId, http.User.Identity?.Name ?? "unknown", roles, access.Permissions, ct) is { } view
                    ? Results.Ok(view)
                    : Results.NotFound(); // no such entry, or one the User doesn't see (as the Time Entries list)
            })
            .RequirePermission(Permissions.BillingViewAmounts).WithTags("Rates");

        // A Matter's "Honorários" card.
        endpoints.MapGet("/api/matters/{matterId:guid}/rate-terms", async (Guid matterId, MatterRateTermsService service, CancellationToken ct) =>
                await service.GetAsync(matterId, ct) is { } view ? Results.Ok(MatterRateTermsResponse.From(view)) : Results.NotFound())
            .RequirePermission(Permissions.RatesView, Permissions.RatesEdit).WithTags("Rates");
        endpoints.MapGet("/api/matters/{matterId:guid}/rate-terms/history", async (Guid matterId, MatterRateTermsService service, CancellationToken ct) =>
                Results.Ok((await service.HistoryAsync(matterId, ct)).Select(RateChangeResponse.From)))
            .RequirePermission(Permissions.RatesView, Permissions.RatesEdit).WithTags("Rates");
        endpoints.MapPut("/api/matters/{matterId:guid}/rate-terms", async (Guid matterId, MatterRateTermsRequest request, MatterRateTermsService service, HttpContext http, CancellationToken ct) =>
                await service.SaveAsync(matterId, request.Terms ?? [], request.KnownIds, FeeTypeEndpoints.ActorOf(http), ct) switch
                {
                    { NotFound: true } => Results.NotFound(),
                    { Stale: true } => Results.Conflict(new { message = "This Matter's rate terms changed since you loaded them. Reload and try again." }),
                    { Value: { } view } => Results.Ok(MatterRateTermsResponse.From(view)),
                    var outcome => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
                })
            .RequirePermission(Permissions.RatesEdit).WithTags("Rates");

        // A Client's default Rate Table, copied into its new Matters.
        endpoints.MapGet("/api/clients/{clientId:guid}/rate-default", async (Guid clientId, MatterRateTermsService service, CancellationToken ct) =>
                await service.GetClientDefaultAsync(clientId, ct) is { } view ? Results.Ok(ClientRateDefaultResponse.From(view)) : Results.NotFound())
            .RequirePermission(Permissions.RatesView, Permissions.RatesEdit).WithTags("Rates");
        endpoints.MapPut("/api/clients/{clientId:guid}/rate-default", async (Guid clientId, ClientRateDefaultRequest request, MatterRateTermsService service, HttpContext http, CancellationToken ct) =>
                await service.SaveClientDefaultAsync(clientId, request.Version ?? 0, request.RateTableId, FeeTypeEndpoints.ActorOf(http), ct) switch
                {
                    { NotFound: true } => Results.NotFound(),
                    { Stale: true } => Results.Conflict(new { message = "This Client's default rate table changed since you loaded it. Reload and try again." }),
                    { Value: { } view } => Results.Ok(ClientRateDefaultResponse.From(view)),
                    var outcome => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
                })
            .RequirePermission(Permissions.RatesEdit).WithTags("Rates");
    }

    /// <summary>A month as the API writes it, <c>yyyy-MM</c>; its first day.</summary>
    internal static DateOnly? ParseMonth(string text) =>
        DateOnly.TryParseExact(text + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static IResult ToHttp(Outcome<RateTable> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Rate Table changed since you loaded it. Reload it and try again." }),
        { Value: { } table } => created ? Results.Created($"/api/rate-tables/{table.Id}", RateTableResponse.From(table)) : Results.Ok(RateTableResponse.From(table)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record CreateRateTableRequest(string? Code, string? Name, string? Currency, bool? Active, DateOnly? EffectiveFrom)
{
    public RateTableData ToData() => new(Code ?? "", Name ?? "", Active ?? true);
}

internal sealed record UpdateRateTableRequest(int? Version, string? Code, string? Name, bool? Active)
{
    public RateTableData ToData() => new(Code ?? "", Name ?? "", Active ?? true);
}

/// <summary>A version's rates as sent, with the table's version read.</summary>
internal sealed record RateVersionRequest(int? Version, IReadOnlyList<CategoryRateInput>? Rates);

/// <summary>A Matter's terms as sent, with the ids of the rows the User loaded (so a row added meanwhile is a conflict, not a delete).</summary>
internal sealed record MatterRateTermsRequest(IReadOnlyList<MatterRateTermsInput>? Terms, IReadOnlyList<Guid>? KnownIds);

internal sealed record ClientRateDefaultRequest(int? Version, Guid? RateTableId);

internal sealed record RateTableSummaryResponse(
    Guid Id, int Version, string Code, string Name, string Currency, bool Active, DateOnly LatestVersion, string? LegacyId, CurrencyCheck CurrencyCheck)
{
    public static RateTableSummaryResponse From(RateTable t) => new(t.Id, t.Version, t.Code, t.Name, t.Currency, t.Active, t.LatestVersionFrom, t.LegacyId, t.CurrencyCheck);
}

internal sealed record ConfirmCurrencyRequest(int? Version, string? Currency);

internal sealed record RateVersionResponse(DateOnly EffectiveFrom, IReadOnlyList<CategoryRateResponse> Rates);

internal sealed record CategoryRateResponse(Guid CategoryId, decimal Rate);

internal sealed record RateTableResponse(
    Guid Id, int Version, string Code, string Name, string Currency, bool Active, DateOnly LatestVersion, string? LegacyId, IReadOnlyList<RateVersionResponse> Versions,
    CurrencyCheck CurrencyCheck)
{
    public static RateTableResponse From(RateTable t) => new(t.Id, t.Version, t.Code, t.Name, t.Currency, t.Active, t.LatestVersionFrom, t.LegacyId,
        [.. t.Versions.OrderByDescending(v => v.EffectiveFrom).Select(v => new RateVersionResponse(v.EffectiveFrom, [.. v.Rates.Select(r => new CategoryRateResponse(r.CategoryId, r.Rate))]))],
        t.CurrencyCheck);
}

internal sealed record RateChangeResponse(Guid Id, RateChangeKind Kind, DateOnly? Month, string? Detail, string ChangedBy, DateTimeOffset ChangedAt)
{
    public static RateChangeResponse From(RateChange c) => new(c.Id, c.Kind, c.Month, c.Detail, c.ChangedBy, c.ChangedAt);
}

internal sealed record RateTableRef(Guid Id, string Code, string Name, string Currency, bool Active)
{
    public static RateTableRef? From(RateTable? t) => t is null ? null : new(t.Id, t.Code, t.Name, t.Currency, t.Active);
}

internal sealed record MatterRateTermsRowResponse(
    Guid Id, int Version, DateOnly EffectiveFrom, RateTableRef RateTable, HourlyTariff HourlyTariff, decimal? TariffAmount, bool InheritParentRules, string? LegacyId);

internal sealed record MatterRateTermsResponse(Guid MatterId, bool HasParent, IReadOnlyList<MatterRateTermsRowResponse> Terms, RateTableRef? ClientDefault)
{
    public static MatterRateTermsResponse From(MatterRateTermsView v) => new(v.MatterId, v.HasParent,
        [.. v.Rows.Select(r => new MatterRateTermsRowResponse(r.Id, r.Version, r.EffectiveFrom, RateTableRef.From(v.Tables.GetValueOrDefault(r.RateTableId))!,
            r.HourlyTariff, r.TariffAmount, r.InheritParentRules, r.LegacyId))],
        v.ClientDefaultTableId is { } id ? RateTableRef.From(v.Tables.GetValueOrDefault(id)) : null);
}

internal sealed record ClientRateDefaultResponse(Guid ClientId, int Version, RateTableRef? RateTable)
{
    public static ClientRateDefaultResponse From(ClientRateDefaultView v) => new(v.ClientId, v.Version, RateTableRef.From(v.Table));
}
