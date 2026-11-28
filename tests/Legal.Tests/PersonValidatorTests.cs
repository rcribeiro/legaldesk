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
            Codes(new(PersonKind.Foreign, "Example Corp", Addresses: [new("Rua A", Main: true), new(" ", Main: true)])));

    [Fact]
    public void E_mail_and_country_are_checked() =>
        Assert.Equal(["person.email:invalid-email", "person.addresses[0].country:invalid-country"],
            Codes(new(PersonKind.Foreign, "Example Corp", Email: "not-an-email", Addresses: [new("Main St", Country: "USA", Main: true)])));
}
