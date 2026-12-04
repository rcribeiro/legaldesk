using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>
/// Professionals and Categories API (docs/specs/professionals.md). Any signed-in User reads them (pickers need them);
/// only Users whose Active Profile grants <c>professionals.manage</c> change them (ADR-0036), since a Professional's sign-in decides whose time a User records.
/// </summary>
internal static class ProfessionalEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var read = endpoints.MapGroup("/api/professionals").RequireAuthorization().WithTags("Professionals");
        var admin = endpoints.MapGroup("/api/professionals").RequirePermission(Permissions.ProfessionalsManage).WithTags("Professionals");

        // sort and f as in /api/clients (docs/ux/list-parity.md).
        // ids: these Professionals (the labels of chosen filter values, at most 100). responsible=true: only who may be a Responsible Partner or Matter Reviewer (pickers, ADR-0051 §4).
        // reviewsPrebills=true: only those whose Profiles let them review Pre-bills (the Pre-bill's Delegar picker, prebill-review §3.2).
        read.MapGet("/", async (string? search, ProfessionalStatus? status, Guid? categoryId, bool? partner, bool? withLogin, bool? withIssues, int? page, int? pageSize,
            string? sort, string[]? f, bool? responsible, Guid[]? ids, bool? reviewsPrebills, ProfessionalService service, HttpContext http, CancellationToken ct) =>
            ProfessionalService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(new ProfessionalQuery(search, status, categoryId, partner, withLogin, withIssues, page ?? 1, pageSize ?? 25, responsible, ids?.Take(100).ToList(), reviewsPrebills), criteria, await SeesTaxIdsAsync(http), ct))
                : ListResults.Problems(problems));

        // The signed-in User's Professional (404 when the User is none: such a User can't record time).
        read.MapGet("/me", async (ProfessionalService service, HttpContext http, CancellationToken ct) =>
            await service.ForLoginAsync(ActorOf(http).Login, ct) is { } professional ? Results.Ok(professional) : Results.NotFound());

        read.MapGet("/{id:guid}", async (Guid id, ProfessionalService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await SeesTaxIdsAsync(http), ct) is { } professional ? Results.Ok(professional) : Results.NotFound());

        read.MapGet("/{id:guid}/history", async (Guid id, ProfessionalService service, CancellationToken ct) =>
            Results.Ok(await service.HistoryAsync(id, ct)));

        admin.MapGet("/person-candidates", async (string? search, ProfessionalService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.PersonCandidatesAsync(search ?? "", await SeesTaxIdsAsync(http), ct)));

        admin.MapPost("/", async (CreateProfessionalRequest request, ProfessionalService service, TimeExpenseClock clock, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(new CreateProfessional(request.PersonId, request.ToData(clock.Today), request.Period), await ActorOfAsync(http), ct), created: true));

        admin.MapPut("/{id:guid}", async (Guid id, UpdateProfessionalRequest request, ProfessionalService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, new UpdateProfessional(request.Version, request.ToData(), request.Period), await ActorOfAsync(http), ct)));

        // Corrects only the Office and Practice Group of one period (owner, 2026-12-01), e.g. a migrated month without them.
        admin.MapPost("/{id:guid}/periods/{periodId:guid}/correct", async (Guid id, Guid periodId, CorrectPeriodInput request, ProfessionalService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CorrectPeriodAsync(id, periodId, request, await ActorOfAsync(http), ct)));

        admin.MapPost("/{id:guid}/deactivate", async (Guid id, StatusRequest request, ProfessionalService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.DeactivateAsync(id, request.Reason, request.On, request.Version, await ActorOfAsync(http), ct)));

        admin.MapPost("/{id:guid}/reactivate", async (Guid id, StatusRequest request, ProfessionalService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.ReactivateAsync(id, request.Reason, request.Version, await ActorOfAsync(http), ct)));

        var categories = endpoints.MapGroup("/api/professional-categories").RequireAuthorization().WithTags("Professionals");
        var categoriesAdmin = endpoints.MapGroup("/api/professional-categories").RequirePermission(Permissions.ProfessionalsManage).WithTags("Professionals");

        categories.MapGet("/", async (bool? active, string? sort, string[]? f, CategoryService service, CancellationToken ct) =>
            CategoryService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(active, criteria, ct))
                : ListResults.Problems(problems));

        categories.MapGet("/{id:guid}", async (Guid id, CategoryService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } category ? Results.Ok(CategoryResponse.From(category)) : Results.NotFound());

        categoriesAdmin.MapPost("/", async (CategoryRequest request, CategoryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToData(), await ActorOfAsync(http), ct), created: true));

        categoriesAdmin.MapPut("/{id:guid}", async (Guid id, CategoryRequest request, CategoryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToData(), await ActorOfAsync(http), ct)));
    }

    /// <summary>Users who manage Professionals see and search by the Person's CPF; other Users don't (LGPD).</summary>
    /// <summary>Full CPFs, and searching by them, with <c>persons.view-tax-ids</c> (ADR-0036 §11; every Profile with <c>professionals.manage</c> got it).</summary>
    private static Task<bool> SeesTaxIdsAsync(HttpContext http) => http.HasPermissionAsync(Permissions.PersonsViewTaxIds);

    private static Actor ActorOf(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList());

    /// <summary>The acting User with their Permissions: a save answers with the Person's CPF only with persons.view-tax-ids.</summary>
    private static async Task<Actor> ActorOfAsync(HttpContext http) =>
        ActorOf(http) with { Permissions = (await http.AccessAsync()).Permissions };

    private static IResult ToHttp(Outcome<ProfessionalView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Professional changed since you loaded it. Reload it and try again." }),
        { Value: { } professional } => created ? Results.Created($"/api/professionals/{professional.Id}", professional) : Results.Ok(professional),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };

    private static IResult ToHttp(Outcome<Category> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Category changed since you loaded it. Reload it and try again." }),
        { Value: { } category } => created
            ? Results.Created($"/api/professional-categories/{category.Id}", CategoryResponse.From(category))
            : Results.Ok(CategoryResponse.From(category)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record CreateProfessionalRequest(
    Guid PersonId, string? Initials, string? DisplayName, string? BarNumber, bool? Reviewer, DateOnly? StartedOn, string? Login, string? Notes,
    JsonObject? Custom, PeriodInput Period)
{
    public ProfessionalData ToData(DateOnly today) =>
        new(Initials ?? "", DisplayName, BarNumber, Reviewer ?? false, StartedOn ?? today, Login, Notes, Custom);
}

internal sealed record UpdateProfessionalRequest(
    int Version, string? Initials, string? DisplayName, string? BarNumber, bool Reviewer, DateOnly StartedOn, string? Login, string? Notes,
    JsonObject? Custom, PeriodInput? Period)
{
    public ProfessionalData ToData() => new(Initials ?? "", DisplayName, BarNumber, Reviewer, StartedOn, Login, Notes, Custom);
}

/// <summary>A status change: the reason, the end date (Deactivate) and the version read, which is checked when sent.</summary>
internal sealed record StatusRequest(string? Reason, DateOnly? On, int? Version = null);

/// <summary>A Category as sent; <see cref="DailyLimitMinutes"/> null means no Daily Hour Limit.</summary>
internal sealed record CategoryRequest(int? Version, string? Code, string? Name, bool? Active, int? DailyLimitMinutes)
{
    public CategoryData ToData() => new(Code ?? "", Name ?? "", Active ?? true, DailyLimitMinutes);
}

internal sealed record CategoryResponse(Guid Id, int Version, string Code, string Name, bool Active, int? DailyLimitMinutes, string? LegacyId)
{
    public static CategoryResponse From(Category c) => new(c.Id, c.Version, c.Code, c.Name, c.Active, c.DailyLimitMinutes, c.LegacyId);
}
