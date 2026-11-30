using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;

namespace LegalDesk.Legal.Tests;

public sealed class PersonValidatorTests
{
    private static IReadOnlyList<string> Codes(PersonData data) => PersonValidator.Validate(data).Select(p => $"{p.Path}:{p.Code}").ToList();

    [Fact]
    public void A_company_needs_a_valid_CNPJ() =>
        Assert.Equal(["person.taxId:invalid-cnpj"], Codes(new(PersonKind.Company, "Empresa Exemplo Ltda", TaxId: "11.222.333/0001-82")));

    [Fact]
    public void An_individual_needs_a_CPF() =>
        Assert.Equal(["person.taxId:required"], Codes(new(PersonKind.Individual, "Maria Exemplo")));

    [Fact]
    public void A_foreign_entity_needs_no_tax_ID() =>
        Assert.Empty(Codes(new(PersonKind.Foreign, "Example Corp")));

    [Fact]
    public void Addresses_need_a_street_and_exactly_one_main() =>
        Assert.Equal(["person.addresses[1].street:required", "person.addresses:one-main-address"],
            Codes(new(PersonKind.Foreign, "Example Corp", Addresses: [new("Rua A", Country: "US", Main: true), new(" ", Country: "US", Main: true)])));

    [Fact]
    public void E_mail_and_country_are_checked() =>
        Assert.Equal(["person.email:invalid-email", "person.addresses[0].country:invalid-country"],
            Codes(new(PersonKind.Foreign, "Example Corp", Email: "not-an-email", Addresses: [new("Main St", Country: "USA", Main: true)])));

    // ADR-0032: a Brazilian address points at its IBGE Municipality; a foreign one keeps free-text city and region.
    [Fact]
    public void A_Brazilian_address_needs_a_well_formed_Municipality_code() =>
        Assert.Equal(["person.addresses[0].municipalityCode:required", "person.addresses[1].municipalityCode:invalid-municipality"],
            Codes(new(PersonKind.Foreign, "Example Corp", Addresses: [new("Rua A", City: "São Paulo", State: "SP", Main: true), new("Rua B", MunicipalityCode: "355030")])));

    [Fact]
    public void A_foreign_address_needs_no_Municipality() =>
        Assert.Empty(Codes(new(PersonKind.Foreign, "Example Corp", Addresses: [new("1 Example Plaza", City: "Springfield", State: "IL", Country: "US", Main: true)])));

    [Fact]
    public void An_address_kept_unchanged_without_a_Municipality_stays_valid_but_a_changed_one_needs_one()
    {
        // A migrated address that matched no Municipality (Data Issue unknown-municipality) stays editable as it is.
        var migrated = Person.Create(new(PersonKind.Foreign, "Example Corp", Addresses: [new("Rua Antiga", City: "Vila Fictícia", State: "MG", Main: true)]), "migration", DateTimeOffset.UtcNow);
        var saved = migrated.Addresses.Single();
        var needs = AddressRules.NeedsMunicipality(migrated.Addresses);
        AddressData Same(string street) => new(street, City: "Vila Fictícia", State: "MG", Main: true, Id: saved.Id);

        Assert.Empty(PersonValidator.Validate(new(PersonKind.Foreign, "Example Corp", Addresses: [Same("Rua Antiga")]), needsMunicipality: needs));
        Assert.Equal(["person.addresses[0].municipalityCode:required"],
            PersonValidator.Validate(new(PersonKind.Foreign, "Example Corp", Addresses: [Same("Rua Nova")]), needsMunicipality: needs).Select(p => $"{p.Path}:{p.Code}"));
        Assert.Equal(["person.addresses[0].municipalityCode:required"], // a new address
            PersonValidator.Validate(new(PersonKind.Foreign, "Example Corp", Addresses: [new("Rua Antiga", City: "Vila Fictícia", State: "MG", Main: true)]), needsMunicipality: needs).Select(p => $"{p.Path}:{p.Code}"));
    }

    [Fact]
    public void With_a_Municipality_the_city_and_state_are_not_stored_twice()
    {
        var person = Person.Create(new(PersonKind.Foreign, "Example Corp", Addresses: [new("Rua A", City: "Sao Paulo", State: "SP", MunicipalityCode: "3550308", Main: true)]), "u", DateTimeOffset.UtcNow);
        var address = person.Addresses.Single();
        Assert.Equal(("3550308", null, null), (address.MunicipalityCode, address.City, address.State));

        var foreign = Person.Create(new(PersonKind.Foreign, "Example Corp", Addresses: [new("Main St", City: "Springfield", Country: "US", MunicipalityCode: "3550308", Main: true)]), "u", DateTimeOffset.UtcNow);
        Assert.Equal((null, "Springfield"), (foreign.Addresses.Single().MunicipalityCode, foreign.Addresses.Single().City));
    }

    [Theory]
    [InlineData("São Paulo", "SAO PAULO")]
    [InlineData("  embu-guaçu ", "EMBU GUACU")]
    [InlineData("Sant'Ana do Livramento", "SANTANA DO LIVRAMENTO")]
    [InlineData("Alta Floresta D'Oeste", "ALTA FLORESTA DOESTE")]
    [InlineData(null, "")]
    public void Place_names_compare_without_case_accents_or_punctuation(string? name, string expected) =>
        Assert.Equal(expected, LegalDesk.Platform.Localities.Contracts.LocalityNames.Normalize(name));

    // ADR-0035 §3: an archived Contact Point is kept as it was; the main one is chosen among the others.
    [Fact]
    public void Archived_Contact_Points_are_not_checked_and_are_never_the_main_one() =>
        Assert.Equal(["person.emails:one-main-email"],
            Codes(new(PersonKind.Foreign, "Example Corp", Emails: [new("legacy value", Main: true, Archived: true), new("ana@example.com")])));

    [Fact]
    public void A_URL_of_a_known_network_names_its_network() =>
        Assert.Equal((SocialNetwork.LinkedIn, SocialNetwork.Website, (SocialNetwork?)null),
            (ContactText.NetworkOf("https://www.linkedin.com/in/ana")!.Value, ContactText.NetworkOf("https://example.com")!.Value, ContactText.NetworkOf("@ana")));
}
