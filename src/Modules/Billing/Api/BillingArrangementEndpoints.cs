using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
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
    /// <summary>Who reads Billing Arrangements, Fee Types and a Matter's Billing card (an edit Permission implies the view).</summary>
    internal static readonly string[] ReadPermissions = [Permissions.BillingArrangementsView, Permissions.BillingArrangementsEdit, Permissions.BillingArrangementsFeeTypes];

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        // Reading billing data is a Permission (ADR-0036 §11, docs/specs/access-by-permission.md §3.3): view, or the edit ones.
        var read = endpoints.MapGroup("/api/billing-arrangements").RequirePermission(ReadPermissions).WithTags("Billing arrangements");
        var edit = endpoints.MapGroup("/api/billing-arrangements").RequirePermission(Permissions.BillingArrangementsEdit).WithTags("Billing arrangements");

        // The Cap Ledger (billing-methods-m3.md §3.6): amounts, so it also needs billing.view-amounts. Newest first, keyset.
        read.MapGet("/{id:guid}/cap-ledger", async (Guid id, DateTimeOffset? beforeAt, Guid? beforeId, int? pageSize, CapLedgerService service, HttpContext http, CancellationToken ct) =>
        {
            if (!await http.HasPermissionAsync(Permissions.BillingViewAmounts))
            {
                return Results.Forbid();
            }

            return await service.ListAsync(id, beforeAt, beforeId, pageSize ?? 50, ct) is { } page ? Results.Ok(page) : Results.NotFound();
        });

        // sort and f as in /api/clients (docs/ux/list-parity.md).
        read.MapGet("/", async (Guid? clientId, Guid? feeTypeId, Guid? matterId, string? search, ArrangementStatus? status, string? after, bool? count, int? pageSize,
            string? sort, string[]? f, Guid[]? ids, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            !BillingArrangementService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? ListResults.Problems(problems)
                : BillingArrangementService.AmountProblems(criteria, await http.HasPermissionAsync(Permissions.BillingViewAmounts)) is { Count: > 0 } hidden
                    ? ListResults.Problems(hidden)
                    : criteria.CursorProblems(after) is { Count: > 0 } badCursor // after: the page before's "next" (keyset, ADR-0048)
                        ? ListResults.Problems(badCursor)
                        : Results.Ok(await service.ListAsync(new ArrangementQuery(clientId, feeTypeId, matterId, search, status, after, pageSize ?? 25, ids, count ?? after is null), criteria, ct)));

        // Only for those who choose Payors; CPFs masked without persons.view-tax-ids (ADR-0036 §11).
        edit.MapGet("/payor-candidates", async (string? search, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            Results.Ok(await service.PayorCandidatesAsync(search ?? "", await ActorAsync(http), ct)));

        // Amounts only with billing.view-amounts (billing-methods-m3.md §3.8).
        read.MapGet("/{id:guid}", async (Guid id, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } arrangement ? Results.Ok(await ForReaderAsync(arrangement, http)) : Results.NotFound());

        read.MapGet("/{id:guid}/history", async (Guid id, BillingArrangementService service, CancellationToken ct) =>
            Results.Ok(await service.HistoryAsync(id, ct)));

        edit.MapPost("/{id:guid}/minimum-periods/confirm", async (Guid id, ConfirmMinimumRequest request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(http, await service.ConfirmMinimumPeriodsAsync(id, request.Version ?? 0, request.Through, FeeTypeEndpoints.ActorOf(http), ct)));

        edit.MapPost("/", async (CreateArrangementRequest request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(http, await service.CreateAsync(request.ClientId ?? Guid.Empty, request.ToData(), request.Payors?.Select(p => p.ToData()).ToList(), FeeTypeEndpoints.ActorOf(http), ct), created: true));

        edit.MapPut("/{id:guid}", async (Guid id, UpdateArrangementRequest request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(http, await service.UpdateAsync(id, request.Version ?? 0, request.ToData(), (request.Payors ?? []).Select(p => p.ToData()).ToList(), FeeTypeEndpoints.ActorOf(http), ct,
                await http.HasPermissionAsync(Permissions.BillingViewAmounts), request.ConfirmCurrency == true, request.ConfirmCapCurrency == true)));

        // Pre-bill Reviewers (ADR-0060 §2.3; billing-arrangements.md §1.4): read with who may review today, replaced whole in order.
        read.MapGet("/{id:guid}/prebill-reviewers", async (Guid id, ArrangementPrebillReviewers service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } view ? Results.Ok(view) : Results.NotFound());
        edit.MapPut("/{id:guid}/prebill-reviewers", async (Guid id, PrebillReviewersRequest request, ArrangementPrebillReviewers service, HttpContext http, CancellationToken ct) =>
            (await service.SetAsync(id, request.Version ?? 0, request.ProfessionalIds ?? [], FeeTypeEndpoints.ActorOf(http), ct)) switch
            {
                { NotFound: true } => Results.NotFound(),
                { Stale: true } => Results.Conflict(new { message = "This Billing Arrangement changed since you loaded it. Reload it and try again." }),
                { Problems.Count: > 0 } invalid => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = invalid.Problems }),
                var ok => Results.Ok(ok.Value),
            });

        edit.MapPut("/{id:guid}/coverage", async (Guid id, CoverageRequest request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(http, await service.SetCoverageAsync(id, request.Version ?? 0, request.Coverage ?? [], request.Reason, FeeTypeEndpoints.ActorOf(http), ct)));

        edit.MapPost("/{id:guid}/deactivate", async (Guid id, DeactivateRequest request, BillingArrangementService service, BillingClock clock, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(http, await service.DeactivateAsync(id, request.LastMonth ?? clock.Today, request.Reason, FeeTypeEndpoints.ActorOf(http), ct)));

        edit.MapPost("/{id:guid}/activate", async (Guid id, ReasonRequest? request, BillingArrangementService service, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(http, await service.ActivateAsync(id, request?.Reason, FeeTypeEndpoints.ActorOf(http), ct)));

        // A Matter's Billing card and "Change arrangement…" (spec §7).
        var matters = endpoints.MapGroup("/api/matters/{matterId:guid}/billing-coverage").WithTags("Billing arrangements");
        matters.MapGet("/", async (Guid matterId, DateOnly? month, BillingArrangementService service, BillingClock clock, CancellationToken ct) =>
            Results.Ok(await service.MatterCoverageAsync(matterId, month ?? clock.Today, ct))).RequirePermission(ReadPermissions);

        // Billing Issues (spec §13, §13a): the list for billing-issues.view; dismiss and reopen for billing-issues.dismiss.
        var issues = endpoints.MapGroup("/api/billing-issues").WithTags("Billing issues");
        issues.MapGet("/", async (BillingIssueState? state, string? code, Guid? clientId, Guid? matterId, Guid? arrangementId, Guid? batchId, string? after,
            int? pageSize, string? sort, string[]? f, BillingIssueService service, CancellationToken ct) =>
            BillingIssueService.Fields.TryParse(sort, f, out var criteria, out var problems)
                ? Results.Ok(await service.ListAsync(new BillingIssueQuery(state, code, clientId, matterId, arrangementId, batchId, after, pageSize ?? 25), criteria, ct))
                : ListResults.Problems(problems)).RequirePermission(Permissions.BillingIssuesView);
        issues.MapGet("/{id:guid}/history", async (Guid id, BillingIssueService service, CancellationToken ct) =>
            await service.HistoryAsync(id, ct) is { } history ? Results.Ok(history) : Results.NotFound()).RequirePermission(Permissions.BillingIssuesView);
        issues.MapPost("/{id:guid}/dismiss", async (Guid id, ReasonRequest? request, BillingIssueService service, HttpContext http, CancellationToken ct) =>
            IssueHttp(await service.DismissAsync(id, request?.Reason, FeeTypeEndpoints.ActorOf(http).Login, ct))).RequirePermission(Permissions.BillingIssuesDismiss);
        issues.MapPost("/{id:guid}/reopen", async (Guid id, ReasonRequest? request, BillingIssueService service, HttpContext http, CancellationToken ct) =>
            IssueHttp(await service.ReopenAsync(id, request?.Reason, FeeTypeEndpoints.ActorOf(http).Login, ct))).RequirePermission(Permissions.BillingIssuesDismiss);

        // "Verificar de novo": the Coverage Check of these issues' Matters, now (at most 100 issues; one Matter's check is short).
        // Needs billing-issues.dismiss, like the other actions that change an issue's state.
        issues.MapPost("/recheck", async (RecheckRequest request, BillingIssueService service, HttpContext http, CancellationToken ct) =>
        {
            var ids = request.Ids ?? [];
            if (ids.Count is 0 or > BillingIssueService.MaxRecheck)
            {
                return Results.UnprocessableEntity(new
                {
                    message = "Some fields need attention.",
                    problems = new[] { new { path = "ids", code = "ids-count", message = $"Choose between 1 and {BillingIssueService.MaxRecheck} issues." } },
                });
            }

            return Results.Ok(await service.RecheckAsync(ids, FeeTypeEndpoints.ActorOf(http).Login, ct));
        }).RequirePermission(Permissions.BillingIssuesDismiss); // it writes: it may reopen or resolve issues

        // Queued for the Worker, which runs it within a minute: a full check reads every Matter and never runs in a request.
        issues.MapPost("/coverage-check", async (BillingDbContext db, BillingClock clock, HttpContext http, CancellationToken ct) =>
        {
            var request = CoverageCheckRequest.Create(http.User.Identity?.Name ?? CoverageCheck.SystemUser, clock.Now);
            db.CoverageCheckRequests.Add(request);
            await db.SaveChangesAsync(ct);
            return Results.Accepted($"/api/billing-issues/coverage-check/{request.Id}", request);
        }).RequirePermission(Permissions.BillingArrangementsEdit);
        issues.MapGet("/coverage-check/{id:guid}", async (Guid id, BillingDbContext db, CancellationToken ct) =>
            await db.CoverageCheckRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct) is { } request ? Results.Ok(request) : Results.NotFound())
            .RequirePermission(Permissions.BillingIssuesView, Permissions.BillingArrangementsEdit); // billing data (access-by-permission §3.3)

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

    private static IResult IssueHttp(Outcome<BillingIssueView> outcome) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Billing Issue changed since you loaded it. Reload the list and try again.", code = "issue-changed" }),
        { Value: { } view } => Results.Ok(view),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };

    private static async Task<ArrangementView> ForReaderAsync(ArrangementView view, HttpContext http) =>
        await http.HasPermissionAsync(Permissions.BillingViewAmounts) ? view : view.WithoutAmounts();

    private static async Task<IResult> ToHttpAsync(HttpContext http, Outcome<ArrangementView> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Billing Arrangement changed since you loaded it. Reload it and try again." }),
        { Value: { } view } => created
            ? Results.Created($"/api/billing-arrangements/{view.Id}", await ForReaderAsync(view, http))
            : Results.Ok(await ForReaderAsync(view, http)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>An arrangement's settings as sent. Currency and languages default to the Client's defaults (today BRL and Portuguese).</summary>
/// <remarks>
/// <see cref="FixedFee"/>, <see cref="InstalmentsNeedApproval"/>, <see cref="Discounts"/>, <see cref="Presentation"/>, <see cref="Excess"/>,
/// <see cref="Minimum"/> and <see cref="Caps"/> left out keep
/// what the arrangement has.
/// </remarks>
internal record ArrangementRequest(string? Name, Guid? FeeTypeId, string? Currency, string? InvoiceLanguage, string? CoverLetterLanguage, string? Narrative, string? Notes)
{
    public FixedFeeTerms? FixedFee { get; init; }

    public bool? InstalmentsNeedApproval { get; init; }

    public IReadOnlyList<DiscountData>? Discounts { get; init; }

    public PresentationData? Presentation { get; init; }

    /// <summary>Misto excess terms (billing-methods-m3.md §3.2); kept only when the Fee Type is mixed.</summary>
    public ExcessTerms? Excess { get; init; }

    /// <summary>Valor mínimo variant (§3.3); kept only when the Fee Type is minimum value.</summary>
    public MinimumTerms? Minimum { get; init; }

    /// <summary>Caps (§3.4-3.5); kept only when the Fee Type is hourly with a cap.</summary>
    public CapTerms? Caps { get; init; }

    /// <summary>Billing Stopped per Item Kind (BA §4.4): each kind's reason, null to bill it; left out keeps what the arrangement has.</summary>
    public BillingStop? BillingStopped { get; init; }

    /// <summary>"Data do câmbio": <c>IssueDate</c> or <c>PrebillDate</c>; left out keeps what the arrangement has.</summary>
    public ExchangeRateDate? ExchangeRateDate { get; init; }

    /// <summary>The billing office (an Office id): required on a new arrangement; left out keeps what the arrangement has.</summary>
    public Guid? BillingOfficeId { get; init; }

    /// <summary>Payment Terms (invoices.md §3.5): left out keeps them; sent with <see cref="ClearPaymentTerms"/> false sets them.</summary>
    public PaymentTerms? PaymentTerms { get; init; }

    /// <summary>True removes the Payment Terms (the Tenant's default days apply).</summary>
    public bool? ClearPaymentTerms { get; init; }

    public ArrangementData ToData() => new(Name ?? "", FeeTypeId, Currency ?? BillingArrangement.DefaultCurrency, InvoiceLanguage ?? BillingArrangement.DefaultLanguage,
        string.IsNullOrWhiteSpace(CoverLetterLanguage) ? null : CoverLetterLanguage, Narrative, Notes, FixedFee, InstalmentsNeedApproval, Discounts, Presentation,
        Excess, Minimum, Caps, BillingStopped,
        ClearPaymentTerms == true ? new PaymentTermsChange(null) : PaymentTerms is { } terms ? new PaymentTermsChange(terms) : null)
    { ExchangeRateDate = ExchangeRateDate, BillingOfficeId = BillingOfficeId };
}

/// <summary><see cref="Payors"/> empty or missing: the Client's Person pays 100% at its main address.</summary>
internal sealed record CreateArrangementRequest(
    Guid? ClientId, string? Name, Guid? FeeTypeId, string? Currency, string? InvoiceLanguage, string? CoverLetterLanguage, string? Narrative, string? Notes,
    IReadOnlyList<PayorRequest>? Payors)
    : ArrangementRequest(Name, FeeTypeId, Currency, InvoiceLanguage, CoverLetterLanguage, Narrative, Notes);

internal sealed record UpdateArrangementRequest(
    int? Version, string? Name, Guid? FeeTypeId, string? Currency, string? InvoiceLanguage, string? CoverLetterLanguage, string? Narrative, string? Notes,
    IReadOnlyList<PayorRequest>? Payors)
    : ArrangementRequest(Name, FeeTypeId, Currency, InvoiceLanguage, CoverLetterLanguage, Narrative, Notes)
{
    /// <summary>"Confirmar moeda": the User keeps the currency the Pre-load could only keep as a placeholder.</summary>
    public bool? ConfirmCurrency { get; init; }

    /// <summary>The same for the caps' currency.</summary>
    public bool? ConfirmCapCurrency { get; init; }
}

/// <summary>
/// A Payor as sent: no address means the Person's main address. <see cref="Overrides"/> or <see cref="Contacts"/> left out keep
/// what the Payor has (a new Payor: no overrides, itself as its primary Invoice Contact).
/// </summary>
internal sealed record PayorRequest(Guid PersonId, Guid? AddressId, decimal Share, string? PoNumber, PayorOverrides? Overrides, IReadOnlyList<InvoiceContactData>? Contacts)
{
    public PayorData ToData() => new(PersonId, AddressId, Share, PoNumber, Overrides, Contacts);
}

internal sealed record CoverageRequest(int? Version, IReadOnlyList<CoverageInput>? Coverage, string? Reason);

internal sealed record DeactivateRequest(DateOnly? LastMonth, string? Reason);

internal sealed record ReasonRequest(string? Reason);

/// <summary>Bill the ended Minimum Periods through <see cref="Through"/> (a period's first month) in one batch.</summary>
internal sealed record ConfirmMinimumRequest(int? Version, DateOnly? Through);

internal sealed record RecheckRequest(IReadOnlyList<Guid>? Ids);

internal sealed record PrebillReviewersRequest(int? Version, IReadOnlyList<Guid>? ProfessionalIds);
