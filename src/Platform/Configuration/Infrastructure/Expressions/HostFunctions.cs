using System.Collections;
using System.Globalization;

namespace LegalDesk.Platform.Configuration.Infrastructure.Expressions;

/// <summary>
/// Functions the platform adds to CEL (ADR-0023). Each one has a twin in web/src/configuration/expressions.ts with the
/// same semantics, and conformance cases in tests/conformance/expressions.json. Add both and a case, or neither.
/// </summary>
internal static class HostFunctions
{
    /// <summary>Names of every host function, for the checker.</summary>
    public static readonly IReadOnlySet<string> Names = new HashSet<string>(StringComparer.Ordinal)
    {
        "roundHalfUp", "roundAbnt", "addBusinessDays", "monthsBetween", "daysBetween", "substring", "lowerAscii", "upperAscii",
    };

    /// <summary>Rounds half away from zero, on the shortest decimal form of the value (1.005 → 1.01).</summary>
    public static double RoundHalfUp(double value, long places) => Round(value, places, MidpointRounding.AwayFromZero);

    /// <summary>Rounds per ABNT NBR 5891 (half to even), on the shortest decimal form of the value (2.345 → 2.34).</summary>
    public static double RoundAbnt(double value, long places) => Round(value, places, MidpointRounding.ToEven);

    private static double Round(double value, long places, MidpointRounding mode)
    {
        if (places is < 0 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(places), "Rounding places must be between 0 and 10.");
        }

        var shortest = decimal.Parse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
        return (double)Math.Round(shortest, (int)places, mode);
    }

    /// <summary>Adds business days to an ISO date, skipping Saturdays, Sundays and the given ISO holidays.</summary>
    public static string AddBusinessDays(string isoDate, long days, IEnumerable holidays)
    {
        if (days is < 0 or > 3660)
        {
            throw new ArgumentOutOfRangeException(nameof(days), "Business days must be between 0 and 3660.");
        }

        var skip = holidays.Cast<object>().Select(h => ParseDate((string)h)).ToHashSet();
        var date = ParseDate(isoDate);
        while (days > 0)
        {
            date = date.AddDays(1);
            if (date.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday && !skip.Contains(date))
            {
                days--;
            }
        }
        return Iso(date);
    }

    /// <summary>Whole months from the first ISO date to the second (negative if the second is earlier).</summary>
    public static long MonthsBetween(string from, string to)
    {
        var a = ParseDate(from);
        var b = ParseDate(to);
        return (b.Year - a.Year) * 12 + (b.Month - a.Month) - (b.Day < a.Day ? 1 : 0);
    }

    /// <summary>Calendar days from the first ISO date to the second (negative if the second is earlier).</summary>
    public static long DaysBetween(string from, string to) => ParseDate(to).DayNumber - ParseDate(from).DayNumber;

    /// <summary>CEL strings extension: characters [start, end).</summary>
    public static string Substring(string text, long start, long end) => text[(int)start..(int)end];

    public static string LowerAscii(string text) => text.ToLowerInvariant();

    public static string UpperAscii(string text) => text.ToUpperInvariant();

    private static DateOnly ParseDate(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
