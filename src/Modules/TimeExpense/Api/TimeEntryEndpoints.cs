using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>
/// Time Entries and Activity Types API (docs/specs/time-entries.md). What a User may record and see comes from their Active
/// Profile's Permissions (ADR-0036; <see cref="TimeEntryService"/>); changing Activity Types needs <c>activity-types.manage</c>.
/// </summary>
internal static class TimeEntryEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var entries = endpoints.MapGroup("/api/time-entries").RequireAuthorization().WithTags("Time entries");

        // sort and f as in /api/clients (docs/ux/list-parity.md).
        // team=true: the User's own time and their Work Groups' (ADR-0043), even for Profiles that see everyone's.
        entries.MapGet("/", async (Guid? professionalId, Guid? matterId, Guid? clientId, DateOnly? from, DateOnly? to, bool? withIssues, bool? team, string? after, bool? count, int? pageSize,
            string? sort, string[]? f, TimeEntryService service, HttpContext http, CancellationToken ct) =>
        {
            if (!TimeEntryService.Fields.TryParse(sort, f, out var criteria, out var problems))
            {
                return ListResults.Problems(problems);
            }

            // after: the cursor of the page before (its "next"), keyset pages in the requested order (ADR-0048). The total, the
            // sums and the days come with the first page only (or with count=true, for a page opened from a link).
            if (criteria.CursorProblems(after) is { Count: > 0 } badCursor)
            {
                return ListResults.Problems(badCursor);
            }

            var actor = await ActorOfAsync(http);
            return await service.BillableFieldProblemsAsync(criteria, actor, ct) is { Count: > 0 } hidden
                ? ListResults.Problems(hidden)
                : Results.Ok(await service.ListAsync(new TimeEntryQuery(professionalId, matterId, clientId, from, to, withIssues, after, pageSize ?? 50, team, count ?? after is null), criteria, actor, ct));
        });

        // What the screen needs to enter durations and days (ADR-0034, ADR-0044), from the Tenant Settings; any User reads it.
        entries.MapGet("/settings", async (ITenantSettings settings, CancellationToken ct) =>
        {
            var policy = await TimeEntryPolicy.ReadAsync(settings, ct);
            return Results.Ok(new TimeEntrySettings(policy.IncrementMinutes, "HM", TimeEntryRules.MinutesPerDay, policy.ComplementaryTimeClientId, policy.VacationMatterId,
                await GraceWindow.DaysAsync(settings, ct), (await settings.GetAsync(ct)).Boolean(TimeExpenseSettings.ShowProductiveTime)));
        });

        // What the entry form needs for a Matter's e-billing codes (ADR-0037; docs/specs/ebilling.md): any User reads it.
        entries.MapGet("/ebilling-context", async (Guid matterId, LegalDesk.Modules.Billing.Contracts.IEbillingProfiles profiles, EbillingCodeSetService sets,
            HttpContext http, CancellationToken ct) =>
        {
            // Like recording time: only a User who may record (their own or others') reads it.
            var actor = await ActorOfAsync(http);
            if (!actor.Can(Permissions.TimeEntriesRecord) && !actor.Can(Permissions.TimeEntriesRecordForOthers))
            {
                return Results.Json(new { message = "Your profile doesn't allow recording time." }, statusCode: StatusCodes.Status403Forbidden);
            }

            var profile = await profiles.EffectiveForMatterAsync(matterId, ct);
            var codes = profile.Enabled && profile.CodeSetId is { } setId ? await sets.ActiveCodesAsync(setId, ct) : null;
            return Results.Ok(codes is null
                ? new EbillingContext(false, null, false, false, [], [], [])
                : new EbillingContext(true, new CodeSetKeyRef(codes.Id, codes.Key), profile.RequiresTask, profile.RequiresActivity, codes.Phases, codes.Tasks, codes.Activities));
        });

        // The Cut-off for the Timesheet's banner and date checks (ADR-0042): any User reads it.
        // professionalId: the closes on that Professional's Office calendar (one the User may see), e.g. recording for a colleague.
        entries.MapGet("/cutoff/status", async (Guid? professionalId, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.CutoffStatusAsync(await ActorOfAsync(http), professionalId, ct)));

        // The Timesheet's Matter picker (docs/specs/matter-search.md): one request per keystroke, rate limited.
        entries.MapGet("/matter-lookup", async (Guid? professionalId, DateOnly? workedOn, string? q, Guid? clientId, int? limit,
            MatterLookupService service, HttpContext http, CancellationToken ct) =>
            await service.LookupAsync(new MatterLookupQuery(professionalId, workedOn, q, clientId, limit), await ActorOfAsync(http), ct) is { Response: { } response }
                ? Results.Ok(response)
                : Results.Json(new { message = "Your profile doesn't let you see this Professional's time." }, statusCode: StatusCodes.Status403Forbidden))
            .RequireRateLimiting(LookupRateLimit.Policy);

        // Favourites (Favoritos) of a Professional: whoever may record time for that Professional stars and un-stars.
        var favorites = endpoints.MapGroup("/api/professionals/{professionalId:guid}/favorite-matters").RequireAuthorization().WithTags("Time entries");
        favorites.MapPut("/{matterId:guid}", async (Guid professionalId, Guid matterId, MatterLookupService service, HttpContext http, CancellationToken ct) =>
            FavoriteResult(await service.SetFavoriteAsync(professionalId, matterId, true, await ActorOfAsync(http), ct)));
        favorites.MapDelete("/{matterId:guid}", async (Guid professionalId, Guid matterId, MatterLookupService service, HttpContext http, CancellationToken ct) =>
            FavoriteResult(await service.SetFavoriteAsync(professionalId, matterId, false, await ActorOfAsync(http), ct)));

        // The Month Calendar (docs/specs/timesheet-productivity.md §3.7).
        entries.MapGet("/month", async (Guid? professionalId, string? month, MonthCalendar calendar, HttpContext http, CancellationToken ct) =>
            await calendar.GetAsync(professionalId, month, await ActorOfAsync(http), ct) switch
            {
                { NotFound: true } => Results.NotFound(),
                { Value: { } view } => Results.Ok(view),
                var o => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = o.Problems }),
            });

        // Narrative Suggestions (docs/specs/timesheet-productivity.md §3.5).
        entries.MapGet("/narrative-suggestions", async (Guid? professionalId, Guid? matterId, Guid? activityTypeId, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.SuggestionsAsync(professionalId, matterId, activityTypeId, await ActorOfAsync(http), ct)));

        entries.MapGet("/{id:guid}", async (Guid id, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, await ActorOfAsync(http), ct) is { } entry ? Results.Ok(entry) : Results.NotFound());

        entries.MapPost("/", async (TimeEntryRequest request, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToInput(), await ActorOfAsync(http), ct), created: true));

        entries.MapPut("/{id:guid}", async (Guid id, TimeEntryRequest request, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToInput(), await ActorOfAsync(http), ct)));

        entries.MapDelete("/{id:guid}", async (Guid id, int? version, TimeEntryService service, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await service.DeleteAsync(id, version, await ActorOfAsync(http), ct);
            return outcome.Value is not null ? Results.NoContent() : ToHttp(outcome);
        });

        // Copying (docs/specs/timesheet-productivity.md §3.2): each copy saved or refused on its own, answered per item.
        entries.MapPost("/{id:guid}/repeat", async (Guid id, RepeatInput request, TimeEntryCopies copies, HttpContext http, CancellationToken ct) =>
            ToHttp(await copies.RepeatAsync(id, request, await ActorOfAsync(http), ct, IdempotencyKey(http))));

        entries.MapPost("/{id:guid}/copy-to-matters", async (Guid id, CopyToMattersInput request, TimeEntryCopies copies, HttpContext http, CancellationToken ct) =>
            ToHttp(await copies.CopyToMattersAsync(id, request, await ActorOfAsync(http), ct, IdempotencyKey(http))));

        entries.MapPost("/copy-week", async (CopyWeekInput request, TimeEntryCopies copies, HttpContext http, CancellationToken ct) =>
            ToHttp(await copies.CopyWeekAsync(request, await ActorOfAsync(http), ct, IdempotencyKey(http))));

        entries.MapPost("/{id:guid}/duplicate", async (Guid id, DuplicateRequest? request, TimeEntryService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.DuplicateAsync(id, request?.WorkedOn, await ActorOfAsync(http), ct), created: true));

        var types = endpoints.MapGroup("/api/activity-types").RequireAuthorization().WithTags("Time entries");
        var typesAdmin = endpoints.MapGroup("/api/activity-types").RequirePermission(Permissions.ActivityTypesManage).WithTags("Time entries");

        types.MapGet("/", async (bool? active, string? sort, string[]? f, ActivityTypeService service, CancellationToken ct) =>
            ActivityTypeService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok((await service.ListAsync(active, criteria, ct)).Select(ActivityTypeResponse.From))
                : ListResults.Problems(problems));

        types.MapGet("/{id:guid}", async (Guid id, ActivityTypeService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } type ? Results.Ok(ActivityTypeResponse.From(type)) : Results.NotFound());

        typesAdmin.MapPost("/", async (ActivityTypeRequest request, ActivityTypeService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToData(), await ActorOfAsync(http), ct), created: true));

        typesAdmin.MapPut("/{id:guid}", async (Guid id, ActivityTypeRequest request, ActivityTypeService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToData(), await ActorOfAsync(http), ct)));
    }

    private static IResult FavoriteResult(FavoriteOutcome outcome) => outcome switch
    {
        FavoriteOutcome.Done => Results.NoContent(),
        FavoriteOutcome.NotFound => Results.NotFound(),
        FavoriteOutcome.TooMany => Results.UnprocessableEntity(new
        {
            message = $"A Professional has at most {FavoriteMatter.MaxPerProfessional} favourite Matters.",
            problems = new[] { new { path = "matterId", code = "too-many-favorites", message = "Remove a favourite first." } },
        }),
        _ => Results.Json(new { message = "Your profile doesn't let you record time for this Professional." }, statusCode: StatusCodes.Status403Forbidden),
    };

    /// <summary>The client's <c>Idempotency-Key</c> header: a retried batch copy answers the copies already saved.</summary>
    private static string? IdempotencyKey(HttpContext http) =>
        http.Request.Headers.TryGetValue("Idempotency-Key", out var key) && !string.IsNullOrWhiteSpace(key.ToString()) ? key.ToString().Trim() : null;

    private static async Task<Actor> ActorOfAsync(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList(), (await http.AccessAsync()).Permissions);

    private static IResult ToHttp(Outcome<TimeEntryView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This time entry changed since you loaded it. Reload it and try again." }),
        { Forbidden: true } => Results.Json(new { message = outcome.Problems.FirstOrDefault()?.Message ?? "Your profile doesn't allow this.", problems = outcome.Problems }, statusCode: StatusCodes.Status403Forbidden),
        { Value: { } entry } => created ? Results.Created($"/api/time-entries/{entry.Id}", entry) : Results.Ok(entry),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };

    private static IResult ToHttp(Outcome<CopyBatch> outcome) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Value: { } batch } => Results.Ok(batch),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };

    private static IResult ToHttp(Outcome<ActivityType> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Activity Type changed since you loaded it. Reload it and try again." }),
        { Value: { } type } => created ? Results.Created($"/api/activity-types/{type.Id}", ActivityTypeResponse.From(type)) : Results.Ok(ActivityTypeResponse.From(type)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>A Time Entry as sent: <see cref="Minutes"/> is the time worked in minutes, rounded up to the billing increment on save.</summary>
/// <remarks><see cref="Billable"/>, <see cref="BilledAsProfessionalId"/>: optional; a value other than the current one is refused (<c>billable-on-review</c>, <c>billed-as-on-review</c>): billing actions change them (ADR-0053 §7).</remarks>
/// <remarks><see cref="Response"/>: the worker's response when saving a Rejected entry, which resubmits it (ADR-0042 §5).</remarks>
internal sealed record TimeEntryRequest(
    int? Version, Guid? ProfessionalId, Guid? MatterId, Guid? ActivityTypeId, DateOnly? WorkedOn, int? Minutes, string? Narrative, string? Note, bool? Billable,
    Guid? BilledAsProfessionalId = null, string? Response = null, EbillingInput? Ebilling = null, bool? OnReview = null)
{
    /// <remarks><see cref="OnReview"/>: recorded from Revisão por caso (time-entries.record-on-review + the Matter route, docs/specs/time-review-by-matter.md §3.6).</remarks>
    public TimeEntryInput ToInput() => new(ProfessionalId, MatterId, ActivityTypeId, WorkedOn, Minutes, Narrative, Note, Billable, BilledAsProfessionalId, Response, Ebilling,
        OnReview ?? false);
}

internal sealed record DuplicateRequest(DateOnly? WorkedOn);

/// <summary>
/// A Matter's e-billing for the entry form: whether its effective Profile is on, the Code Set, which codes are required and the
/// active codes for the pickers. The mapping's suggestion joins with the Mappings slice.
/// </summary>
internal sealed record EbillingContext(
    bool Enabled, CodeSetKeyRef? CodeSet, bool RequiresTask, bool RequiresActivity,
    IReadOnlyList<CodeOption> Phases, IReadOnlyList<CodeOption> Tasks, IReadOnlyList<CodeOption> Activities);

/// <summary>
/// Duration entry settings: the Billing Increment in minutes, the display format (HM), the daily maximum, and the Complementary
/// Time Client (whose Matters accept future days) and its Vacation Matter.
/// </summary>
/// <remarks>
/// <see cref="RejectedGraceDays"/>: the Grace Window of Rejected entries, in business days (ADR-0042 §4).
/// <see cref="ShowProductiveTime"/>: whether the screens show Productive Time (<c>timeExpense.showProductiveTime</c>).
/// </remarks>
internal sealed record TimeEntrySettings(
    int IncrementMinutes, string Display, int MaxMinutesPerDay, Guid? ComplementaryTimeClientId, Guid? VacationMatterId, int RejectedGraceDays,
    bool ShowProductiveTime);

internal sealed record ActivityTypeRequest(
    int? Version, string? Name, bool? Active, string? DefaultNarrative = null, bool? ZeroesBillableTime = null, bool? ProtectedFromTotalEdit = null)
{
    public ActivityTypeData ToData() => new(Name ?? "", Active ?? true, DefaultNarrative, ZeroesBillableTime ?? false, ProtectedFromTotalEdit ?? false);
}

internal sealed record ActivityTypeResponse(
    Guid Id, int Version, string Name, bool Active, string? LegacyId, string? DefaultNarrative = null, bool ZeroesBillableTime = false, bool ProtectedFromTotalEdit = false)
{
    public static ActivityTypeResponse From(ActivityType t) => new(t.Id, t.Version, t.Name, t.Active, t.LegacyId, t.DefaultNarrative, t.ZeroesBillableTime, t.ProtectedFromTotalEdit);
}
