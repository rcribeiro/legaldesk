using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;

namespace LegalDesk.Legal.Tests;

/// <summary>The Matter picker's words (docs/specs/matter-search.md, "Search terms"): the cases the backfill SQL must agree with.</summary>
public sealed class SearchTermsTests
{
    [Fact]
    public void Terms_are_accent_free_upper_case_words_without_stop_words_and_single_letters() =>
        Assert.Equal(["RECLAMACAO", "TRABALHISTA", "JOAO", "SOUZA"], SearchTerms.Of("Reclamação trabalhista de João Souza e A"));

    [Fact]
    public void Terms_split_on_anything_that_is_not_a_letter_or_digit_and_are_distinct() =>
        Assert.Equal(["CONTRATO", "LOCACAO", "2026"], SearchTerms.Of("Contrato/locação-2026 (locação)"));

    [Fact]
    public void Long_words_are_cut_to_40_characters() =>
        Assert.Equal(new string('X', 40), Assert.Single(SearchTerms.Of(new string('x', 55))));

    [Fact]
    public void A_query_of_only_stop_words_keeps_them() =>
        Assert.Equal(["E"], SearchTerms.OfQuery("e"));

    [Fact]
    public void A_query_uses_at_most_five_words() =>
        Assert.Equal(5, SearchTerms.OfQuery("um dois tres quatro cinco seis sete").Count);

    [Theory]
    [InlineData("1023/7", "10237")]
    [InlineData("ab-12", "AB12")]
    [InlineData("7", "7")]
    [InlineData("--", null)]
    public void Codes_are_one_term_without_separators(string code, string? term) => Assert.Equal(term, SearchTerms.OfCode(code));

    [Fact]
    public void The_upper_bound_of_a_prefix_follows_every_word_that_starts_with_it()
    {
        var bound = SearchTerms.UpperBound("SIL");
        Assert.True(string.CompareOrdinal("SILVA", bound) < 0);
        Assert.True(string.CompareOrdinal("SIM", bound) >= 0);
    }

    [Theory]
    [InlineData("12.345.678", "12345678")] // a CNPJ root
    [InlineData("12.345.678/0001-90", "12345678000190")]
    [InlineData("529.982.247-25", "52998224725")] // a CPF
    [InlineData("12ABC345", "12ABC345")] // an alphanumeric CNPJ root
    [InlineData("silvaaaa", null)] // a word of 8 letters is not a tax ID
    [InlineData("1023/7", null)]
    public void Tax_ids_are_recognised(string text, string? expected) => Assert.Equal(expected, MatterSearchService.TaxIdPrefix(text));
}

/// <summary>The number's sort key: the Client chip lists highest numbers first from an index on both databases.</summary>
public sealed class MatterNumberSortTests
{
    [Fact]
    public void Numbers_sort_by_value_and_other_numbers_after_them()
    {
        string[] numbers = ["9", "10", "007", "A7", "104233"];
        Assert.Equal(["A7", "104233", "10", "9", "007"], numbers.OrderByDescending(Matter.SortKeyOf, StringComparer.Ordinal));
    }
}
