using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure.CompanyRegistry;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Localities.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>
/// Clients and Persons API (docs/specs/clients-and-matters.md). Any signed-in User of the Tenant reads; changing a Client needs
/// <c>clients.edit</c> and merging Persons <c>persons.merge</c> (ADR-0036).
/// </summary>
internal static class ClientEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var clients = endpoints.MapGroup("/api/clients").RequireAuthorization().WithTags("Clients");

        // sort: "name" or "-openedOn" (several with commas); f: "field:operator:value", repeated, all must hold (docs/ux/list-parity.md).
        clients.MapGet("/", async (string? search, OpenStatus? status, ClientStage? stage, PersonKind? kind, bool? withIssues, string? after, bool? count, int? pageSize,
            string? sort, string[]? f, ClientService service, HttpContext http, CancellationToken ct) =>
        {
            if (ClientService.PhoneFilterWithoutDigits(f) is { } noDigits)
            {
                return ListResults.Problems([noDigits]);
            }

            // after: the cursor of the page before (its "next"), keyset pages in the requested order (ADR-0048). The total and
            // the status counts come with the first page only (or with count=true, for a page opened from a link).
            if (!ClientService.Fields.TryParse(sort, ClientService.PhoneFilterDigits(f), out var criteria, out var problems))
            {
                return ListResults.Problems(problems);
            }

            if (criteria.CursorProblems(after) is { Count: > 0 } badCursor)
            {
                return ListResults.Problems(badCursor);
            }

            var full = await FullTaxIdsAsync(http);
            return ClientService.TaxIdFieldProblems(criteria, full) is { Count: > 0 } refused
                ? ListResults.Problems(refused)
                : Results.Ok(await service.ListAsync(new ClientQuery(search, status, stage, kind, after, pageSize ?? 25, withIssues, full, count ?? after is null), criteria, ct));
        });

        clients.MapGet("/{id:guid}", async (Guid id, ClientService service, ILocalities localities, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } client
                ? Results.Ok(await ClientResponse.FromAsync(client, service, localities, await FullTaxIdsAsync(http), ct))
                : Results.NotFound());

        clients.MapPost("/", async (CreateClientRequest request, ClientService service, LegalClock clock, ILocalities localities, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(await service.CreateAsync(new CreateClient(request.Person, request.PersonId, request.ToData(clock.Today), request.Code), await TaxIdActorAsync(http), ct), service, localities, await FullTaxIdsAsync(http), ct, created: true))
            .RequirePermission(Permissions.ClientsEdit);

        clients.MapPut("/{id:guid}", async (Guid id, UpdateClientRequest request, ClientService service, ILocalities localities, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(await service.UpdateAsync(id, new UpdateClient(request.Version, request.PersonVersion, request.Person, request.ToData(), request.Keep()), await TaxIdActorAsync(http), ct), service, localities, await FullTaxIdsAsync(http), ct))
            .RequirePermission(Permissions.ClientsEdit);

        clients.MapPost("/{id:guid}/close", async (Guid id, StatusRequest request, ClientService service, ILocalities localities, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(await service.CloseAsync(id, request.Reason, request.On, ActorOf(http), ct), service, localities, await FullTaxIdsAsync(http), ct))
            .RequirePermission(Permissions.ClientsEdit);

        clients.MapPost("/{id:guid}/reopen", async (Guid id, StatusRequest request, ClientService service, ILocalities localities, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(await service.ReopenAsync(id, request.Reason, ActorOf(http), ct), service, localities, await FullTaxIdsAsync(http), ct))
            .RequirePermission(Permissions.ClientsEdit);

        clients.MapGet("/{id:guid}/history", async (Guid id, ClientService service, CancellationToken ct) =>
            Results.Ok(await service.HistoryAsync(id, ct)));

        // "Buscar dados" (ADR-0027): company data for a CNPJ, server-side; never blocks the User.
        endpoints.MapGet("/api/persons/cnpj/{cnpj}", async (string cnpj, ICompanyRegistry registry, CancellationToken ct) =>
        {
            // The route keeps an encoded "/" (%2F) as text, so a formatted CNPJ ("11.222.333/0001-81") is decoded and
            // stripped of its mask here, whatever the caller sends.
            cnpj = TaxId.Normalize(Uri.UnescapeDataString(cnpj));
            if (!TaxId.IsValidCnpj(cnpj))
            {
                return Results.UnprocessableEntity(new { message = "This CNPJ is not valid.", problems = new[] { new FieldProblem("person.taxId", "invalid-cnpj", "This CNPJ is not valid.") } });
            }

            var lookup = await registry.LookupAsync(cnpj, ct);
            return lookup.Result switch
            {
                CompanyLookupResult.Found => Results.Ok(lookup.Company),
                CompanyLookupResult.NotFound => Results.NotFound(new { code = "cnpj-not-found", message = "No company with this CNPJ in the Receita Federal registry." }),
                _ => Results.Json(new { code = "lookup-unavailable", message = "The CNPJ lookup is unavailable right now." }, statusCode: StatusCodes.Status503ServiceUnavailable),
            };
        }).RequireAuthorization().WithTags("Clients");

        // Who already has this tax ID (the Client form's duplicate check, Person pickers): only for those who register Persons, and a
        // CPF lookup only with persons.view-tax-ids (otherwise it would tell whose CPF it is; docs/specs/access-by-permission.md §3.7).
        endpoints.MapGet("/api/persons", async (string taxId, ClientService service, ILocalities localities, HttpContext http, CancellationToken ct) =>
        {
            var full = await FullTaxIdsAsync(http);
            if (!full && TaxId.Normalize(taxId).Length == 11)
            {
                return TaxIdNotPermitted();
            }

            var persons = await service.FindPersonsAsync(taxId, ct);
            var municipalities = await AddressRules.MunicipalitiesOfAsync(localities, persons.SelectMany(p => p.Addresses), ct);
            return Results.Ok(persons.Select(p => PersonResponse.From(p, municipalities, full)));
        })
            .RequirePermission(Permissions.ClientsEdit, Permissions.MattersEdit, Permissions.ProfessionalsManage, Permissions.BillingArrangementsEdit, Permissions.PersonsMerge)
            .WithTags("Clients");

        // Person merge tool (ADR-0028), for Tenant Admins: the duplicates of a Person (or tax ID), then the merge.
        var merge = endpoints.MapGroup("/api/persons").RequirePermission(Permissions.PersonsMerge).WithTags("Clients");
        merge.MapGet("/merge-candidates", async (Guid? personId, string? taxId, PersonMergeService service, HttpContext http, CancellationToken ct) =>
        {
            var full = await FullTaxIdsAsync(http);
            if (!full && taxId is not null && TaxId.Normalize(taxId).Length == 11)
            {
                return TaxIdNotPermitted(); // who holds a CPF would be an oracle (ADR-0036 §11)
            }

            var found = await service.CandidatesAsync(personId, taxId, ct);
            return Results.Ok(full ? found : found.Select(c => c with { TaxId = TaxId.MaskCpf(c.TaxId) }).ToList());
        });
        merge.MapPost("/merge", async (MergeRequest request, PersonMergeService service, ILocalities localities, HttpContext http, CancellationToken ct) =>
            await service.MergeAsync(new MergePersons(request.KeepId, request.MergeIds, request.Person), await TaxIdActorAsync(http), ct) switch
            {
                { Value: { } kept } => Results.Ok(PersonResponse.From(kept, await AddressRules.MunicipalitiesOfAsync(localities, kept.Addresses, ct), await FullTaxIdsAsync(http))),
                var outcome => Results.UnprocessableEntity(new { message = "The merge needs attention.", problems = outcome.Problems }),
            });
    }

    internal static Actor ActorOf(HttpContext http) =>
        new(http.User.Identity?.Name ?? "unknown", http.User.FindAll(LegalDeskClaims.Roles).Select(c => c.Value).ToList());

    private static IResult TaxIdNotPermitted() =>
        Results.Json(new { message = "Your profile doesn't show full CPFs.", problems = new[] { new FieldProblem("taxId", "tax-id-not-permitted", "Your profile doesn't show full CPFs.") } },
            statusCode: StatusCodes.Status403Forbidden);

    /// <summary>The acting User, with whether they see full CPFs (for saves that check a CPF is not taken).</summary>
    internal static async Task<Actor> TaxIdActorAsync(HttpContext http) => ActorOf(http) with { FullTaxIds = await FullTaxIdsAsync(http) };

    /// <summary>Whether the User sees full CPFs (<c>persons.view-tax-ids</c>); every Client and Person response masks them otherwise.</summary>
    internal static Task<bool> FullTaxIdsAsync(HttpContext http) => http.HasPermissionAsync(Permissions.PersonsViewTaxIds);

    private static async Task<IResult> ToHttpAsync(Outcome<Client> outcome, ClientService service, ILocalities localities, bool fullTaxIds, CancellationToken ct, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This Client changed since you loaded it. Reload it and try again." }),
        { Value: { } client } => created
            ? Results.Created($"/api/clients/{client.Id}", await ClientResponse.FromAsync(client, service, localities, fullTaxIds, ct))
            : Results.Ok(await ClientResponse.FromAsync(client, service, localities, fullTaxIds, ct)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record CreateClientRequest(
    PersonData? Person, Guid? PersonId, ClientStage? Stage, DateOnly? OpenedOn, bool? AcceptsNewMatters, bool? Confidential, string? Notes, JsonObject? Custom,
    Guid? ResponsiblePartnerId = null, Guid? ClientGroupId = null, string? Code = null)
{
    public ClientData ToData(DateOnly today) =>
        new(Stage ?? ClientStage.Active, OpenedOn ?? today, AcceptsNewMatters ?? true, Confidential ?? false, Notes, Custom, ResponsiblePartnerId, ClientGroupId);
}

internal sealed record UpdateClientRequest(
    int Version, int PersonVersion, PersonData Person, ClientStage Stage, DateOnly OpenedOn, bool AcceptsNewMatters, bool Confidential, string? Notes, JsonObject? Custom,
    Optional<Guid?> ResponsiblePartnerId = default, Optional<Guid?> ClientGroupId = default)
{
    public ClientData ToData() => new(Stage, OpenedOn, AcceptsNewMatters, Confidential, Notes, Custom, ResponsiblePartnerId.Value, ClientGroupId.Value);

    /// <summary>The reference fields left out (absent means unchanged; null clears).</summary>
    public IReadOnlySet<string> Keep() => new HashSet<string>(StringComparer.Ordinal)
    {
        ResponsiblePartnerId.IsSet ? "" : "responsiblePartnerId",
        ClientGroupId.IsSet ? "" : "clientGroupId",
    };
}

internal sealed record StatusRequest(string? Reason, DateOnly? On);

/// <summary>Merge <paramref name="MergeIds"/> into <paramref name="KeepId"/>, with the identity values chosen (addresses are all kept).</summary>
internal sealed record MergeRequest(Guid KeepId, IReadOnlyList<Guid> MergeIds, PersonData Person);

internal sealed record ClientResponse(
    Guid Id, string Code, int Version, ClientStage Stage, OpenStatus Status, DateOnly OpenedOn, DateOnly? ClosedOn,
    bool AcceptsNewMatters, bool Confidential, string? Notes, JsonObject Custom, PersonResponse Person,
    ProfessionalRef? ResponsiblePartner, EntryRef? ClientGroup,
    string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    public static async Task<ClientResponse> FromAsync(Client c, ClientService service, ILocalities localities, bool fullTaxIds, CancellationToken ct)
    {
        var group = c.ClientGroupId is { } g ? await service.ClientGroupAsync(g, ct) : null;
        return new(
            c.Id, c.Code, c.Version, c.Stage, c.Status, c.OpenedOn, c.ClosedOn, c.AcceptsNewMatters, c.Confidential, c.Notes,
            c.CustomFields, PersonResponse.From(c.Person, await AddressRules.MunicipalitiesOfAsync(localities, c.Person.Addresses, ct), fullTaxIds),
            await service.ResponsiblePartnerAsync(c, ct), group, c.CreatedBy, c.CreatedAt, c.UpdatedBy, c.UpdatedAt);
    }
}

/// <summary>
/// A Person as the API returns it. <c>email</c> and <c>phone</c> are the main ones (compatibility, ADR-0035); every Contact Point
/// list holds the archived entries too (<c>archived: true</c>), which screens hide unless the User asks for them.
/// </summary>
internal sealed record PersonResponse(
    Guid Id, int Version, PersonKind Kind, string Name, string? TradeName, string? TaxId, string? StateRegistration,
    string? MunicipalRegistration, string? Email, string? Phone, IReadOnlyList<AddressResponse> Addresses,
    IReadOnlyList<EmailResponse> Emails, IReadOnlyList<PhoneResponse> Phones, IReadOnlyList<SocialProfileResponse> SocialProfiles)
{
    /// <param name="fullTaxIds">The User sees full CPFs (<c>persons.view-tax-ids</c>); otherwise <c>***.456.789-**</c>, a CNPJ as it is.</param>
    public static PersonResponse From(Person p, IReadOnlyDictionary<string, MunicipalityView> municipalities, bool fullTaxIds) => new(
        p.Id, p.Version, p.Kind, p.Name, p.TradeName, fullTaxIds ? p.TaxId : Domain.TaxId.MaskCpf(p.TaxId), p.StateRegistration, p.MunicipalRegistration, p.Email, p.Phone,
        p.Addresses.OrderBy(a => a.ArchivedAt is not null).ThenByDescending(a => a.Main).ThenBy(a => a.Id).Select(a => AddressResponse.From(a, municipalities)).ToList(),
        Ordered(p.Emails).Select(e => new EmailResponse(e.Id, e.Address, e.Label, e.Main, e.ArchivedAt is not null, e.ArchivedAt)).ToList(),
        Ordered(p.Phones).Select(e => new PhoneResponse(e.Id, e.Number, e.Kind, e.WhatsApp, e.Label, e.Main, e.ArchivedAt is not null, e.ArchivedAt)).ToList(),
        Ordered(p.SocialProfiles).Select(e => new SocialProfileResponse(e.Id, e.Network, e.Handle, e.ExternalId, e.Label, e.Main, e.ArchivedAt is not null, e.ArchivedAt)).ToList());

    /// <summary>Main first, then the others in the order they were added (ids are time-ordered), archived last.</summary>
    private static IEnumerable<T> Ordered<T>(IEnumerable<T> items) where T : IContactPoint =>
        items.OrderBy(i => i.ArchivedAt is not null).ThenByDescending(i => i.Main).ThenBy(i => i.Id);
}

internal sealed record EmailResponse(Guid Id, string Address, string? Label, bool Main, bool Archived, DateTimeOffset? ArchivedAt);

internal sealed record PhoneResponse(Guid Id, string Number, PhoneKind Kind, bool WhatsApp, string? Label, bool Main, bool Archived, DateTimeOffset? ArchivedAt);

internal sealed record SocialProfileResponse(
    Guid Id, SocialNetwork Network, string Handle, string? ExternalId, string? Label, bool Main, bool Archived, DateTimeOffset? ArchivedAt);

/// <summary>
/// An address as the API returns it. A Brazilian address with a Municipality shows the Municipality's name and UF as its city
/// and state (ADR-0032); otherwise, its own free text.
/// </summary>
internal sealed record AddressResponse(
    Guid Id, string Street, string? Number, string? Complement, string? District, string? PostalCode, string? City, string? State,
    string Country, string? MunicipalityCode, bool Main, string? LegacyId, string? Label, bool Archived)
{
    public static AddressResponse From(Address a, IReadOnlyDictionary<string, MunicipalityView> municipalities)
    {
        var m = a.MunicipalityCode is { } code ? municipalities.GetValueOrDefault(code) : null;
        return new(a.Id, a.Street, a.Number, a.Complement, a.District, a.PostalCode, m?.Name ?? a.City, m?.Uf ?? a.State, a.Country,
            a.MunicipalityCode, a.Main, a.LegacyId, a.Label, a.ArchivedAt is not null);
    }
}
