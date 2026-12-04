using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>Matters API (docs/specs/clients-and-matters.md); their Payors are on their Billing Arrangements (ADR-0045). Any signed-in User of the Tenant reads; changes need <c>matters.edit</c> (ADR-0036).</summary>
internal static class MatterEndpoints
{
    private static readonly HashSet<string> Actions =
        ["close", "reopen", "block-time-entries", "unblock-time-entries", "block-expenses", "unblock-expenses", "deactivate", "reactivate"];

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var matters = endpoints.MapGroup("/api/matters").RequireAuthorization().WithTags("Matters");

        // sort and f as in /api/clients (docs/ux/list-parity.md).
        // The Billing Arrangements that bill each Matter only with billing-arrangements.view: left out of the rows otherwise, and
        // their filter refused (billing-arrangements.md §7.1).
        matters.MapGet("/", async (Guid? clientId, string? search, OpenStatus? status, bool? active, bool? blocked, bool? confidential, bool? withIssues, string? after, bool? count, int? pageSize,
            string? sort, string[]? f, MatterService service, HttpContext http, CancellationToken ct) =>
        {
            var arrangements = await http.HasPermissionAsync(Permissions.BillingArrangementsView);
            var (others, reviewers, reviewerProblems) = MatterService.ReviewerFilters(f);
            if (reviewerProblems.Count > 0)
            {
                return ListResults.Problems(reviewerProblems);
            }

            var (rest, ids, idProblems) = await service.ArrangementFiltersAsync(others, arrangements, ct);
            if (idProblems.Count > 0)
            {
                // A gated field's filter is 422 field-not-permitted (access-by-permission.md §4); a malformed one 400.
                return idProblems.Any(p => p.Code == "field-not-permitted")
                    ? Results.UnprocessableEntity(new { message = "Your profile can't filter by this field.", problems = idProblems })
                    : ListResults.Problems(idProblems);
            }

            // after: the cursor of the page before (its "next"), keyset pages in the requested order (ADR-0048). The total and
            // the status counts come with the first page only (or with count=true, for a page opened from a link).
            return MatterService.Fields.TryParse(sort, rest, out var criteria, out var problems) && (problems = criteria.CursorProblems(after)).Count == 0
                ? Results.Ok(await service.ListAsync(
                    new MatterQuery(clientId, search, status, active, after, pageSize ?? 25, blocked, confidential, withIssues, ids, reviewers,
                        await http.HasPermissionAsync(Permissions.PersonsViewTaxIds), count ?? after is null), criteria, ct, arrangements))
                : ListResults.Problems(problems);
        });

        // The Matter picker outside Time & Expense (docs/specs/matter-search.md): one request per keystroke, rate limited.
        matters.MapGet("/lookup", async (string? q, Guid? clientId, int? limit, IMatterSearch search, HttpContext http, CancellationToken ct) =>
            Results.Ok(MatterLookupResponse.From(await search.SearchAsync(
                new MatterSearch(q, clientId, limit ?? 20, FullTaxIds: await http.HasPermissionAsync(Permissions.PersonsViewTaxIds)), ct))))
            .RequireRateLimiting(LookupRateLimit.Policy);

        // How the firm numbers Matters, for the forms (a typed-number field when allowed): settings only, no table read (ADR-0049).
        matters.MapGet("/numbering", async (ITenantSettings settings, CancellationToken ct) =>
        {
            var policy = await NumberingPolicy.ReadAsync(settings, ct);
            return Results.Ok(new NumberingResponse(policy.TenantWide ? LegalSettings.ScopeTenant : LegalSettings.ScopeClient, policy.Format.Pattern, policy.ManualAllowed));
        });

        // The background rewrite's progress after a format change, for the settings screen.
        matters.MapGet("/numbering/rewrite", async (IMatterCodeRewrite rewrite, CancellationToken ct) => Results.Ok(await rewrite.StatusAsync(ct)));

        matters.MapGet("/{id:guid}", async (Guid id, MatterService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } matter
                ? Results.Ok(MatterResponse.From(matter, await service.ReferencesAsync(matter, ct)))
                : Results.NotFound());

        matters.MapPost("/", async (CreateMatterRequest request, MatterService service, LegalClock clock, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(service, await service.CreateAsync(request.ClientId, request.ToData(clock.Today), ClientEndpoints.ActorOf(http), ct, request.Number), ct, created: true))
            .RequirePermission(Permissions.MattersEdit);

        matters.MapPut("/{id:guid}", async (Guid id, UpdateMatterRequest request, MatterService service, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(service, await service.UpdateAsync(id, request.Version, request.ToData(), ClientEndpoints.ActorOf(http), ct, request.Keep()), ct))
            .RequirePermission(Permissions.MattersEdit);

        matters.MapPost("/{id:guid}/{action}", async (Guid id, string action, StatusRequest request, MatterService service, HttpContext http, CancellationToken ct) =>
            Actions.Contains(action)
                ? await ToHttpAsync(service, await service.ChangeStatusAsync(id, action, request.Reason, request.On, ClientEndpoints.ActorOf(http), ct), ct)
                : Results.NotFound())
            .RequirePermission(Permissions.MattersEdit);

        matters.MapGet("/{id:guid}/history", async (Guid id, MatterService service, CancellationToken ct) =>
            Results.Ok(await service.HistoryAsync(id, ct)));
    }

    private static async Task<IResult> ToHttpAsync(MatterService service, Outcome<Matter> outcome, CancellationToken ct, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Matter changed since you loaded it. Reload it and try again." }),
        { Value: { } matter } => created
            ? Results.Created($"/api/matters/{matter.Id}", MatterResponse.From(matter, await service.ReferencesAsync(matter, ct)))
            : Results.Ok(MatterResponse.From(matter, await service.ReferencesAsync(matter, ct))),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record CreateMatterRequest(
    Guid ClientId, string Title, string? Description, Guid? ParentMatterId, DateOnly? OpenedOn, bool? Confidential, JsonObject? Custom,
    Guid? ResponsiblePartnerId = null, Guid? RequestingProfessionalId = null, Guid? OriginatingProfessionalId = null, Guid? ReviewerProfessionalId = null,
    Guid? OfficeId = null, Guid? PracticeAreaId = null, Guid? PracticeSubareaId = null, string? Number = null, IReadOnlyList<Guid>? OtherReviewerIds = null)
{
    public MatterData ToData(DateOnly today) => new(Title, Description, ParentMatterId, OpenedOn ?? today, Confidential ?? false, Custom,
        ResponsiblePartnerId, RequestingProfessionalId, OriginatingProfessionalId, ReviewerProfessionalId, OfficeId, PracticeAreaId, PracticeSubareaId,
        OtherReviewerIds ?? []);
}

internal sealed record UpdateMatterRequest(
    int Version, string Title, string? Description, Guid? ParentMatterId, DateOnly OpenedOn, bool Confidential, JsonObject? Custom,
    Optional<Guid?> ResponsiblePartnerId = default, Optional<Guid?> RequestingProfessionalId = default, Optional<Guid?> OriginatingProfessionalId = default,
    Optional<Guid?> ReviewerProfessionalId = default, Optional<Guid?> OfficeId = default, Optional<Guid?> PracticeAreaId = default,
    Optional<Guid?> PracticeSubareaId = default, IReadOnlyList<Guid>? OtherReviewerIds = null)
{
    /// <remarks><see cref="OtherReviewerIds"/> left out (null) keeps the saved Other Reviewers; an empty list clears them.</remarks>
    public MatterData ToData() => new(Title, Description, ParentMatterId, OpenedOn, Confidential, Custom,
        ResponsiblePartnerId.Value, RequestingProfessionalId.Value, OriginatingProfessionalId.Value, ReviewerProfessionalId.Value, OfficeId.Value,
        PracticeAreaId.Value, PracticeSubareaId.Value, OtherReviewerIds);

    /// <summary>The reference fields left out (absent means unchanged; null clears).</summary>
    public IReadOnlySet<string> Keep() => new[]
    {
        ("responsiblePartnerId", ResponsiblePartnerId.IsSet), ("requestingProfessionalId", RequestingProfessionalId.IsSet),
        ("originatingProfessionalId", OriginatingProfessionalId.IsSet), ("reviewerProfessionalId", ReviewerProfessionalId.IsSet),
        ("officeId", OfficeId.IsSet), ("practiceAreaId", PracticeAreaId.IsSet), ("practiceSubareaId", PracticeSubareaId.IsSet),
    }.Where(f => !f.Item2).Select(f => f.Item1).ToHashSet(StringComparer.Ordinal);
}

internal sealed record MatterResponse(
    Guid Id, string Code, string Number, int Version, string Title, string? Description, Guid? ParentMatterId, OpenStatus Status, DateOnly OpenedOn,
    DateOnly? ClosedOn, bool TimeEntriesBlocked, bool ExpensesBlocked, bool Active, bool Confidential,
    JsonObject Custom, MatterClient Client,
    ProfessionalRef? ResponsiblePartner, ProfessionalRef? RequestingProfessional, ProfessionalRef? OriginatingProfessional, ProfessionalRef? ReviewerProfessional,
    EntryRef? Office, EntryRef? PracticeArea, EntryRef? PracticeSubarea, IReadOnlyList<ProfessionalRef> OtherReviewers,
    string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    public static MatterResponse From(Matter m, MatterReferenceViews r) => new(
        m.Id, m.Code, m.Number, m.Version, m.Title, m.Description, m.ParentMatterId, m.Status, m.OpenedOn, m.ClosedOn, m.TimeEntriesBlocked,
        m.ExpensesBlocked, m.Active, m.Confidential,
        m.CustomFields,
        new MatterClient(m.Client.Id, m.Client.Code, m.Client.Person.Name, m.Client.PersonId),
        r.ResponsiblePartner, r.RequestingProfessional, r.OriginatingProfessional, r.ReviewerProfessional, r.Office, r.PracticeArea, r.PracticeSubarea, r.OtherReviewers,
        m.CreatedBy, m.CreatedAt, m.UpdatedBy, m.UpdatedAt);
}

internal sealed record MatterClient(Guid Id, string Code, string Name, Guid PersonId);

/// <summary>The picker's answer: Matters best first, the Client named by the text (for the chip), and Clients the words match.</summary>
internal sealed record MatterLookupResponse(
    IReadOnlyList<MatterLookupItem> Items, bool More, ClientSummary? Client, IReadOnlyList<ClientSummary> Clients, int ClientCount)
{
    public static MatterLookupResponse From(MatterSearchResult r) =>
        new(r.Items.Select(h => MatterLookupItem.From(h.Matter, h.ExactCode)).ToList(), r.More, r.Client, r.Clients, r.ClientCount);
}

internal sealed record MatterLookupItem(
    Guid Id, string Code, string Number, string Title, Guid ClientId, string ClientCode, string ClientName, bool Closed, DateOnly? ClosedOn, bool TimeEntriesBlocked,
    bool ExactCode)
{
    public static MatterLookupItem From(MatterSummary m, bool exactCode) =>
        new(m.Id, m.Code, m.Number, m.Title, m.ClientId, m.ClientCode, m.ClientName, m.Closed, m.ClosedOn, m.TimeEntriesBlocked, exactCode);
}

/// <summary>The numbering in force: scope (client or tenant), format, and whether codes may be typed.</summary>
internal sealed record NumberingResponse(string Scope, string Format, bool ManualNumbers);
