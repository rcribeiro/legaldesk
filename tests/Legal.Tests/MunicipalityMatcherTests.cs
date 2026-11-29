using LegalDesk.Modules.Legal.Preload;

namespace LegalDesk.Legal.Tests;

/// <summary>How the Pre-load matches a LegalDesk 12 city to an IBGE Municipality (ADR-0032). Public reference data only.</summary>
public sealed class MunicipalityMatcherTests
{
    private static readonly MunicipalityMatcher Matcher = new(
    [
        new("3550308", "São Paulo", "SP", true),
        new("3509502", "Campinas", "SP", true),
        new("3106200", "Belo Horizonte", "MG", true),
        new("3304557", "Rio de Janeiro", "RJ", true),
        // A split or merged Municipality IBGE no longer lists, sharing its name with the current one (synthetic code).
        new("3199999", "Vila Exemplo", "MG", false),
        new("3199998", "Vila Exemplo", "MG", true),
    ]);

    private static MunicipalityMatch Match(string? ibge = null, string? code = null, string? code2 = null, string? name = null, string? uf = null) =>
        Matcher.Match(new LegacyCity(ibge, code, code2, name, uf));

    [Fact]
    public void CODIGO_IBGE_wins_whatever_the_spelling() =>
        Assert.Equal(new MunicipalityMatch("3550308", MunicipalityMatchKind.IbgeCode), Match(ibge: "3550308", name: "S. Paulo", uf: "SP"));

    [Fact]
    public void CODIGO_IBGE_of_another_UF_falls_through_to_the_name() =>
        Assert.Equal(new MunicipalityMatch("3509502", MunicipalityMatchKind.NameAndUf), Match(ibge: "3106200", name: "Campinas", uf: "SP"));

    [Fact]
    public void A_Protheus_UF_CODMUN_code_is_the_state_code_followed_by_its_five_digits() =>
        Assert.Equal(new MunicipalityMatch("3106200", MunicipalityMatchKind.LegacyCode), Match(code: "MG_06200", name: "B. Horizonte", uf: "MG"));

    [Fact]
    public void A_seven_digit_CODIGO2_is_taken_only_in_the_city_s_own_UF()
    {
        Assert.Equal(new MunicipalityMatch("3509502", MunicipalityMatchKind.LegacyCode), Match(code: "4711", code2: "3509502", uf: "SP"));
        // A SISJURI CIDNCODIGO or another number that happens to be a code of another UF is never taken.
        Assert.Equal(new MunicipalityMatch(null, MunicipalityMatchKind.None), Match(code: "3304557", name: "Cidade Inventada", uf: "SP"));
        Assert.Equal(new MunicipalityMatch(null, MunicipalityMatchKind.None), Match(code: "SP_06200", uf: "MG"));
    }

    [Fact]
    public void Names_match_within_the_UF_ignoring_case_accents_and_punctuation()
    {
        Assert.Equal("3550308", Match(name: "SAO PAULO", uf: "sp").Code);
        Assert.Equal(new MunicipalityMatch(null, MunicipalityMatchKind.None), Match(name: "São Paulo", uf: "RJ"));
        Assert.Equal(new MunicipalityMatch(null, MunicipalityMatchKind.None), Match(name: "São Paulo")); // no UF, no name match
    }

    [Fact]
    public void An_active_Municipality_wins_over_an_inactive_one_with_the_same_name() =>
        Assert.Equal("3199998", Match(name: "Vila Exemplo", uf: "MG").Code);
}
