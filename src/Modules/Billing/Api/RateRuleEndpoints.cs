using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Billing.Api;

/// <summary>
/// Rate Rules API (docs/specs/rates-and-valuation.md, API): reads need <c>rates.view</c> (or <c>rates.edit</c>), changes
/// <c>rates.edit</c>.
/// </summary>
internal static class RateRuleEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var read = endpoints.MapGroup("/api/rate-rules").RequirePermission(Permissions.RatesView, Permissions.RatesEdit).WithTags("Rates");
        var edit = endpoints.MapGroup("/api/rate-rules").RequirePermission(Permissions.RatesEdit).WithTags("Rates");

        // sort and f as in /api/clients (docs/ux/list-parity.md); month = rules in force that month; status = the tabs.
        read.MapGet("/", async (RateScope? scopeKind, Guid? scopeId, Guid? targetId, DateOnly? month, RateRuleStatus? status, int? pageSize,
            string? after, bool? count, string? sort, string[]? f, RateRuleService service, CancellationToken ct) =>
            !RateRuleService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? ListResults.Problems(problems)
                : criteria.CursorProblems(after) is { Count: > 0 } badCursor // after: the page before's "next" (keyset, ADR-0048)
                    ? ListResults.Problems(badCursor)
                    : Results.Ok(RateRulePageResponse.From(await service.ListAsync(new RateRuleQuery(scopeKind, scopeId, targetId, month, status, pageSize ?? 25, after, count ?? after is null), criteria, ct))));

        read.MapGet("/{id:guid}", async (Guid id, RateRuleService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } rule ? Results.Ok(RateRuleResponse.From(rule)) : Results.NotFound());

        read.MapGet("/{id:guid}/history", async (Guid id, RateRuleService service, CancellationToken ct) =>
            Results.Ok((await service.HistoryAsync(id, ct)).Select(RateChangeResponse.From)));

        edit.MapPost("/", async (RateRuleRequest request, RateRuleService service, HttpContext http, CancellationToken ct) =>
            request.ToData() is { } data
                ? ToHttp(await service.CreateAsync(data, FeeTypeEndpoints.ActorOf(http), ct), created: true)
                : Missing(request));

        edit.MapPut("/{id:guid}", async (Guid id, RateRuleRequest request, RateRuleService service, HttpContext http, CancellationToken ct) =>
            request.ToData() is { } data
                ? ToHttp(await service.UpdateAsync(id, request.Version ?? 0, data, FeeTypeEndpoints.ActorOf(http), ct))
                : Missing(request));

        edit.MapDelete("/{id:guid}", async (Guid id, int? version, RateRuleService service, HttpContext http, CancellationToken ct) =>
            await service.DeleteAsync(id, version ?? 0, FeeTypeEndpoints.ActorOf(http), ct) switch
            {
                { NotFound: true } => Results.NotFound(),
                { Stale: true } => Results.Conflict(new { message = "This rule changed since you loaded it. Reload it and try again." }),
                { Value: true } => Results.NoContent(),
                var outcome => Results.UnprocessableEntity(new { message = "This rule can't be deleted.", problems = outcome.Problems }),
            });

        // The rules that can apply to a Matter, with where each comes from (its "Honorários" card).
        endpoints.MapGet("/api/matters/{matterId:guid}/rate-rules", async (Guid matterId, RateRuleService service, CancellationToken ct) =>
                await service.ForMatterAsync(matterId, ct) is { } rules ? Results.Ok(rules.Select(RateRuleResponse.From)) : Results.NotFound())
            .RequirePermission(Permissions.RatesView, Permissions.RatesEdit).WithTags("Rates");
    }

    private static IResult Missing(RateRuleRequest request)
    {
        var problems = new List<FieldProblem>();
        if (request.ScopeKind is null)
        {
            problems.Add(new("scopeKind", "required", "Choose where the rule applies."));
        }

        if (request.ScopeId is null)
        {
            problems.Add(new("scopeId", "required", "Choose the Rate Table, Client or Matter."));
        }

        if (request.TargetKind is null)
        {
            problems.Add(new("targetKind", "required", "Choose a Category or a Professional."));
        }

        if (request.TargetId is null)
        {
            problems.Add(new("targetId", "required", "Choose the Category or the Professional."));
        }

        if (request.Adjustment is null)
        {
            problems.Add(new("adjustment", "required", "Choose the adjustment."));
        }

        if (request.StartMonth is null)
        {
            problems.Add(new("startMonth", "required", "Choose the first month."));
        }

        return Results.UnprocessableEntity(new { message = "Some fields need attention.", problems });
    }

    private static IResult ToHttp(Outcome<RateRuleView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This rule changed since you loaded it. Reload it and try again." }),
        { Value: { } rule } => created ? Results.Created($"/api/rate-rules/{rule.Rule.Id}", RateRuleResponse.From(rule)) : Results.Ok(RateRuleResponse.From(rule)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>A Rate Rule as sent; months as their first day (yyyy-MM-01).</summary>
internal sealed record RateRuleRequest(
    int? Version, RateScope? ScopeKind, Guid? ScopeId, RateTarget? TargetKind, Guid? TargetId, RateAdjustment? Adjustment, decimal? Amount, decimal? Percent,
    string? Currency, RateCombine? Combine, Guid? InvoiceCategoryId, DateOnly? StartMonth, DateOnly? EndMonth, string? Note)
{
    public RateRuleData? ToData() =>
        ScopeKind is { } scope && ScopeId is { } scopeId && TargetKind is { } target && TargetId is { } targetId && Adjustment is { } adjustment && StartMonth is { } start
            ? new(scope, scopeId, target, targetId, adjustment, Amount, Percent, string.IsNullOrWhiteSpace(Currency) ? null : Currency, Combine, InvoiceCategoryId, start, EndMonth, Note)
            : null;
}

internal sealed record RateRuleResponse(
    Guid Id, int Version, RateScope ScopeKind, RateRef Scope, RateTarget TargetKind, RateRef Target, RateAdjustment Adjustment, decimal? Amount,
    decimal? Percent, string? Currency, RateCombine? Combine, RateRef? InvoiceCategory, DateOnly StartMonth, DateOnly? EndMonth, string? Note,
    RateRuleStatus Status, string? LegacyId)
{
    public static RateRuleResponse From(RateRuleView v) => new(v.Rule.Id, v.Rule.Version, v.Rule.ScopeKind, v.Scope, v.Rule.TargetKind, v.Target,
        v.Rule.Adjustment, v.Rule.Amount, v.Rule.Percent, v.Rule.Currency, v.Rule.Combine, v.InvoiceCategory, v.Rule.StartMonth, v.Rule.EndMonth,
        v.Rule.Note, v.Status, v.Rule.LegacyId);
}

internal sealed record RateRulePageResponse(IReadOnlyList<RateRuleResponse> Items, int? Total, int PageSize, RateRuleCounts? Counts, string? Next)
{
    public static RateRulePageResponse From(RateRulePage p) => new([.. p.Items.Select(RateRuleResponse.From)], p.Total, p.PageSize, p.Counts, p.Next);
}
