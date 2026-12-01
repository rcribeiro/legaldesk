namespace LegalDesk.Platform.Calendar.Domain;

/// <summary>
/// Brazil's national holidays of a year, computed from federal law with no network call (ADR-0054 §9), and the days that are
/// holidays only where a state or municipal law says so, offered as suggestions (ticked: most firms close on them; the firm
/// unticks the ones it doesn't). Pure and deterministic.
/// <list type="bullet">
/// <item>Lei 662/1949, art. 1, as worded by Lei 10.607/2002 (in force from its publication, 19 December 2002): 1 January,
/// 21 April, 1 May, 7 September, 2 November, 15 November and 25 December;</item>
/// <item>Lei 6.802/1980, art. 1: 12 October (Nossa Senhora Aparecida);</item>
/// <item>Lei 14.759/2023 (dated 21 December 2023, published in the DOU on 22 December 2023), art. 1: 20 November (Dia Nacional de
/// Zumbi e da Consciência Negra), from 2024.</item>
/// </list>
/// Suggestions, from Easter Sunday (Gregorian computus): Good Friday (a municipal religious holiday, Lei 9.093/1995, art. 2),
/// Carnival Monday and Tuesday, Ash Wednesday and Corpus Christi (holidays only by state or municipal law).
/// </summary>
public static class BrazilianHolidays
{
    /// <summary>The first year computed: Lei 10.607/2002 gave art. 1 of Lei 662/1949 its current wording in December 2002.</summary>
    public const int FirstYear = 2003;

    public const int LastYear = 2199;

    /// <summary>The national holidays of <paramref name="year"/>, by date.</summary>
    public static IReadOnlyList<LawHoliday> National(int year)
    {
        Check(year);
        const string Lei662 = "Lei 662/1949, art. 1 (redação da Lei 10.607/2002)";
        var days = new List<LawHoliday>
        {
            new(new DateOnly(year, 1, 1), "Confraternização Universal", Lei662),
            new(new DateOnly(year, 4, 21), "Tiradentes", Lei662),
            new(new DateOnly(year, 5, 1), "Dia do Trabalho", Lei662),
            new(new DateOnly(year, 9, 7), "Independência do Brasil", Lei662),
            new(new DateOnly(year, 10, 12), "Nossa Senhora Aparecida", "Lei 6.802/1980, art. 1"),
            new(new DateOnly(year, 11, 2), "Finados", Lei662),
            new(new DateOnly(year, 11, 15), "Proclamação da República", Lei662),
            new(new DateOnly(year, 12, 25), "Natal", Lei662),
        };
        if (year >= 2024)
        {
            days.Add(new(new DateOnly(year, 11, 20), "Dia Nacional de Zumbi e da Consciência Negra", "Lei 14.759/2023, art. 1"));
        }

        return days.OrderBy(d => d.Date).ToList();
    }

    /// <summary>
    /// Days that are holidays only where a state or municipal law says so, computed from Easter, offered ticked in the import
    /// (owner, 2026-12-01).
    /// </summary>
    public static IReadOnlyList<LawHoliday> Suggestions(int year)
    {
        var easter = Easter(year);
        const string Local = "Feriado só por lei estadual ou municipal";
        return
        [
            new(easter.AddDays(-48), "Carnaval (segunda-feira)", Local),
            new(easter.AddDays(-47), "Carnaval (terça-feira)", Local),
            new(easter.AddDays(-46), "Quarta-feira de Cinzas", Local),
            new(easter.AddDays(-2), "Sexta-feira da Paixão", "Lei 9.093/1995, art. 2 (feriado religioso municipal)"),
            new(easter.AddDays(60), "Corpus Christi", Local),
        ];
    }

    /// <summary>Easter Sunday in the Gregorian calendar (the anonymous Gregorian algorithm, Meeus/Jones/Butcher).</summary>
    public static DateOnly Easter(int year)
    {
        Check(year);
        var a = year % 19;
        var b = year / 100;
        var c = year % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = ((19 * a) + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        var m = (a + (11 * h) + (22 * l)) / 451;
        var month = (h + l - (7 * m) + 114) / 31;
        var day = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateOnly(year, month, day);
    }

    private static void Check(int year)
    {
        if (year is < FirstYear or > LastYear)
        {
            throw new ArgumentOutOfRangeException(nameof(year), $"Years {FirstYear} to {LastYear} only.");
        }
    }
}

/// <summary>A holiday by law: its date, pt-BR name and legal basis.</summary>
public sealed record LawHoliday(DateOnly Date, string Name, string Law);
