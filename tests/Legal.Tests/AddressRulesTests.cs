using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Localities.Contracts;

namespace LegalDesk.Legal.Tests;

/// <summary>Municipality and country checks of addresses (ADR-0032), against an in-memory Localities module.</summary>
public sealed class AddressRulesTests
{
    private sealed class Localities : ILocalities
    {
        private static readonly MunicipalityView[] All =
        [
            new("3550308", "São Paulo", "SP", true),
            new("3199999", "Vila Extinta", "MG", false), // synthetic: a Municipality IBGE no longer lists
        ];

        public Task<IReadOnlyList<StateView>> StatesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<StateView>>([]);

        public Task<IReadOnlyList<CountryView>> CountriesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CountryView>>([new("BR", "Brasil"), new("US", "Estados Unidos")]);

        public Task<IReadOnlyList<MunicipalityView>> SearchMunicipalitiesAsync(string? uf, string? search, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MunicipalityView>>([]);

        public Task<IReadOnlyDictionary<string, MunicipalityView>> MunicipalitiesAsync(IReadOnlyCollection<string> codes, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, MunicipalityView>>(All.Where(m => codes.Contains(m.IbgeCode)).ToDictionary(m => m.IbgeCode));

        public Task<IReadOnlyList<MunicipalityView>> AllMunicipalitiesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<MunicipalityView>>(All);
    }

    private static async Task<List<string>> ProblemsAsync(IReadOnlyList<AddressData> addresses, IEnumerable<Address>? saved = null) =>
        (await AddressRules.CheckMunicipalitiesAsync(new Localities(), new PersonData(PersonKind.Foreign, "Example Corp", Addresses: addresses), saved ?? [], "person", TestContext.Current.CancellationToken))
            .Select(p => $"{p.Path}:{p.Code}").ToList();

    [Fact]
    public async Task An_unknown_code_is_refused_and_an_inactive_one_only_on_a_new_or_changed_address()
    {
        Assert.Equal(["person.addresses[0].municipalityCode:unknown-municipality", "person.addresses[1].municipalityCode:inactive-municipality"],
            await ProblemsAsync([new("Rua A", MunicipalityCode: "9999999", Main: true), new("Rua B", MunicipalityCode: "3199999")]));

        // An address saved before IBGE retired its Municipality stays valid while unchanged; edited, it needs the current one.
        var saved = Person.Create(new(PersonKind.Foreign, "Example Corp", Addresses: [new("Rua B", MunicipalityCode: "3199999", Main: true)]), "u", DateTimeOffset.UtcNow).Addresses;
        var id = saved.Single().Id;
        Assert.Empty(await ProblemsAsync([new("Rua B", MunicipalityCode: "3199999", Main: true, Id: id)], saved));
        Assert.Equal(["person.addresses[0].municipalityCode:inactive-municipality"],
            await ProblemsAsync([new("Rua C", MunicipalityCode: "3199999", Main: true, Id: id)], saved));
    }

    [Fact]
    public async Task A_foreign_address_needs_a_known_country_unless_it_is_kept_unchanged()
    {
        Assert.Empty(await ProblemsAsync([new("1 Example Plaza", City: "Springfield", Country: "US", Main: true)]));
        Assert.Equal(["person.addresses[0].country:invalid-country"], await ProblemsAsync([new("1 Example Plaza", Country: "UK", Main: true)]));

        // A migrated address may hold a legacy code that isn't ISO (UK for GB) until someone edits it.
        var saved = Person.Create(new(PersonKind.Foreign, "Example Corp", Addresses: [new("1 Example Road", Country: "UK", Main: true)]), "migration", DateTimeOffset.UtcNow).Addresses;
        var id = saved.Single().Id;
        Assert.Empty(await ProblemsAsync([new("1 Example Road", Country: "UK", Main: true, Id: id)], saved));
        Assert.Equal(["person.addresses[0].country:invalid-country"], await ProblemsAsync([new("2 Example Road", Country: "UK", Main: true, Id: id)], saved));
    }
}
