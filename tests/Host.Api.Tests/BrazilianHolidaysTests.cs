using LegalDesk.Platform.Calendar.Domain;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Brazil's national holidays by law and the Easter-based suggestions (ADR-0054 §9). Pure: no database.</summary>
public sealed class BrazilianHolidaysTests
{
    /// <summary>Easter Sunday 2003–2040 as published (Gregorian calendar).</summary>
    private const string PublishedEasters =
        "2003-04-20 2004-04-11 2005-03-27 2006-04-16 2007-04-08 2008-03-23 2009-04-12 2010-04-04 2011-04-24 2012-04-08 2013-03-31 2014-04-20 " +
        "2015-04-05 2016-03-27 2017-04-16 2018-04-01 2019-04-21 2020-04-12 2021-04-04 2022-04-17 2023-04-09 2024-03-31 2025-04-20 2026-04-05 " +
        "2027-03-28 2028-04-16 2029-04-01 2030-04-21 2031-04-13 2032-03-28 2033-04-17 2034-04-09 2035-03-25 2036-04-13 2037-04-05 2038-04-25 " +
        "2039-04-10 2040-04-01";

    [Fact]
    public void Easter_matches_the_published_dates()
    {
        foreach (var easter in PublishedEasters.Split(' ').Select(DateOnly.Parse))
        {
            Assert.Equal(easter, BrazilianHolidays.Easter(easter.Year));
        }
    }

    [Fact]
    public void National_holidays_follow_the_laws_and_20_November_is_national_from_2024()
    {
        Assert.Equal(
            ["01-01", "04-21", "05-01", "09-07", "10-12", "11-02", "11-15", "12-25"],
            BrazilianHolidays.National(2023).Select(h => h.Date.ToString("MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        var y2027 = BrazilianHolidays.National(2027);
        Assert.Equal(9, y2027.Count);
        Assert.Contains(y2027, h => h.Date == new DateOnly(2027, 11, 20) && h.Law == "Lei 14.759/2023, art. 1");
        Assert.Contains(y2027, h => h.Date == new DateOnly(2027, 10, 12) && h.Law == "Lei 6.802/1980, art. 1");
        Assert.Throws<ArgumentOutOfRangeException>(() => BrazilianHolidays.National(2002));
    }

    [Fact]
    public void Carnival_Ash_Wednesday_Good_Friday_and_Corpus_Christi_are_only_suggestions_from_Easter()
    {
        Assert.Equal(
            [new DateOnly(2027, 2, 8), new DateOnly(2027, 2, 9), new DateOnly(2027, 2, 10), new DateOnly(2027, 3, 26), new DateOnly(2027, 5, 27)],
            BrazilianHolidays.Suggestions(2027).Select(h => h.Date));
        Assert.DoesNotContain(BrazilianHolidays.National(2027), h => h.Name.Contains("Carnaval", StringComparison.Ordinal));
    }

    [Fact]
    public void The_curated_list_cites_a_law_for_every_row()
    {
        Assert.NotEmpty(CuratedHolidays.List);
        Assert.All(CuratedHolidays.List, c => Assert.False(string.IsNullOrWhiteSpace(c.Law)));
        Assert.Contains(CuratedHolidays.List, c => c is { Uf: "SP", Month: 7, Day: 9 });
    }
}
