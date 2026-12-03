using System.Globalization;
using System.Text.Json.Nodes;
using LegalDesk.Modules.TimeExpense.Contracts;

namespace LegalDesk.Host.Api.Tests;

/// <summary>Runs tests/conformance/durations.json, the cases the web duration rules also run (ADR-0044).</summary>
public sealed class DurationConformanceTests
{
    private static readonly JsonNode File = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "durations.json")))!;

    public static TheoryData<int, int, int> RoundUpCases() =>
        [.. File["roundUp"]!.AsArray().Select(c => ((int)c!["minutes"]!, (int)c["increment"]!, (int)c["expected"]!))];

    public static TheoryData<int, int, int?> BillableMinutesCases() =>
        [.. File["billableMinutes"]!.AsArray().Select(c => ((int)c!["minutes"]!, (int)c["increment"]!, (int?)c["expected"]))];

    public static TheoryData<int, int, int, int?> ProductiveMinutesCases() =>
        [.. File["productiveMinutes"]!.AsArray().Select(c => ((int)c!["minutes"]!, (int)c["increment"]!, (int)c["worked"]!, (int?)c["expected"]))];

    public static TheoryData<long, string> ToDecimalHoursCases() =>
        [.. File["toDecimalHours"]!.AsArray().Select(c => ((long)c!["minutes"]!, (string)c["expected"]!))];

    public static TheoryData<string, long> FromDecimalHoursCases() =>
        [.. File["fromDecimalHours"]!.AsArray().Select(c => ((string)c!["hours"]!, (long)c["expected"]!))];

    [Theory]
    [MemberData(nameof(RoundUpCases))]
    public void Time_is_rounded_up_to_the_billing_increment(int minutes, int increment, int expected) =>
        Assert.Equal(expected, Durations.RoundUp(minutes, increment));

    [Theory]
    [MemberData(nameof(BillableMinutesCases))]
    public void Billable_time_is_rounded_up_and_kept_within_one_day(int minutes, int increment, int? expected) =>
        Assert.Equal(expected, Durations.BillableMinutes(minutes, increment));

    [Theory]
    [MemberData(nameof(ProductiveMinutesCases))]
    public void Productive_time_is_rounded_up_and_never_above_the_worked_time(int minutes, int increment, int worked, int? expected) =>
        Assert.Equal(expected, Durations.ProductiveMinutes(minutes, increment, worked));

    public static TheoryData<int> InvalidIncrements() => [.. File["invalidIncrements"]!.AsArray().Select(c => (int)c!)];

    [Theory]
    [MemberData(nameof(InvalidIncrements))]
    public void An_increment_below_one_minute_is_an_error(int increment) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Durations.RoundUp(10, increment));

    [Theory]
    [MemberData(nameof(ToDecimalHoursCases))]
    public void Minutes_convert_to_decimal_hours_with_two_decimals_halves_away_from_zero(long minutes, string expected)
    {
        var hours = Durations.ToDecimalHours(minutes);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), hours);
        Assert.Equal(expected, hours.ToString(CultureInfo.InvariantCulture)); // always two decimal places, as the API sends it
    }

    [Theory]
    [MemberData(nameof(FromDecimalHoursCases))]
    public void Decimal_hours_convert_to_whole_minutes_halves_away_from_zero(string hours, long expected) =>
        Assert.Equal(expected, Durations.FromDecimalHours(decimal.Parse(hours, CultureInfo.InvariantCulture)));

    [Fact]
    public void A_total_is_converted_once_not_summed_from_rounded_values()
    {
        Assert.Equal(1.00m, Durations.ToDecimalHours(6 * 10));
        Assert.Equal(1.02m, 6 * Durations.ToDecimalHours(10)); // why totals are converted, never summed after converting
    }
}
