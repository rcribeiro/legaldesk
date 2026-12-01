using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Localities.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Modules.Legal.Api;

/// <summary>
/// A Person on its own (ADR-0033): created first when another module's role needs a new Person (a Professional), and its name,
/// tax ID and e-mail edited from that role's screen. Tenant Admins only, as for Professionals: renaming a Person or changing
/// its CPF changes every role it has. Permission: <c>professionals.manage</c> (ADR-0036). A Client's Person is edited on the Client screen.
/// </summary>
internal static class PersonEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var persons = endpoints.MapGroup("/api/persons").RequirePermission(Permissions.ProfessionalsManage).WithTags("Persons");

        persons.MapPost("/", async (PersonData request, PersonService service, ILocalities localities, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(await service.CreateAsync(request, await ClientEndpoints.TaxIdActorAsync(http), ct), localities, await ClientEndpoints.FullTaxIdsAsync(http), ct, created: true));

        // An Invoice Contact created from a Billing Arrangement's Payor (ADR-0035 §7): by whoever edits arrangements, no CPF needed.
        endpoints.MapGroup("/api/persons").RequirePermission(Permissions.BillingArrangementsEdit).WithTags("Persons")
            .MapPost("/invoice-contacts", async (InvoiceContactPerson request, PersonService service, HttpContext http, CancellationToken ct) =>
            {
                var actor = await ClientEndpoints.TaxIdActorAsync(http);
                var outcome = await service.CreateInvoiceContactAsync(request, actor, ct);
                if (outcome.Value is not { } contact)
                {
                    return Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems });
                }

                // A CPF is shown in full only to who may see full CPFs (persons.view-tax-ids, ADR-0036 §11); a CNPJ is public company data.
                var full = await ClientEndpoints.FullTaxIdsAsync(http);
                var shown = contact with { TaxId = full ? contact.TaxId : MaskCpf(contact.TaxId) };
                return contact.Created ? Results.Created($"/api/persons/{contact.Id}", shown) : Results.Ok(shown);
            });

        persons.MapGet("/{id:guid}", async (Guid id, PersonService service, ILocalities localities, HttpContext http, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } person
                ? Results.Ok(PersonResponse.From(person, await AddressRules.MunicipalitiesOfAsync(localities, person.Addresses, ct), await ClientEndpoints.FullTaxIdsAsync(http)))
                : Results.NotFound());

        persons.MapPut("/{id:guid}/identity", async (Guid id, IdentityEdit request, PersonService service, ILocalities localities, HttpContext http, CancellationToken ct) =>
            await ToHttpAsync(await service.UpdateIdentityAsync(id, request, await ClientEndpoints.TaxIdActorAsync(http), ct), localities, await ClientEndpoints.FullTaxIdsAsync(http), ct));
    }

    /// <summary>***.456.789-** for a CPF; anything else as it is (the rule of the Clients export).</summary>
    private static string? MaskCpf(string? taxId) =>
        taxId is { Length: 11 } cpf && cpf.All(char.IsAsciiDigit) ? $"***.{cpf[3..6]}.{cpf[6..9]}-**" : taxId;

    private static async Task<IResult> ToHttpAsync(Outcome<Person> outcome, ILocalities localities, bool fullTaxIds, CancellationToken ct, bool created = false)
    {
        if (outcome is { Value: { } person })
        {
            var response = PersonResponse.From(person, await AddressRules.MunicipalitiesOfAsync(localities, person.Addresses, ct), fullTaxIds);
            return created ? Results.Created($"/api/persons/{person.Id}", response) : Results.Ok(response);
        }

        return outcome switch
        {
            { NotFound: true } => Results.NotFound(),
            { Stale: true } => Results.Conflict(new { message = "This Person changed since you loaded it. Reload it and try again." }),
            _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
        };
    }
}
