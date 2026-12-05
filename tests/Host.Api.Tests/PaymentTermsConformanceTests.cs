using System.Text.Json;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Calendar.Contracts;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// PaymentTerms.DueDate (docs/specs/invoices.md §3.5): tests/conformance/due-dates.json, the same cases the browser's payment-terms.ts
/// runs, on a BusinessCalendar with the case's holidays; and the stored form round-trips.
/// </summary>
public sealed class PaymentTermsConformanceTests
{
    private static readonly JsonNode File = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "due-dates.json")))!;

    public static TheoryData<string> Cases() => [.. File["cases"]!.AsArray().Select(c => (string)c!["name"]!)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Due_date(string name)
    {
        var c = File["cases"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        var terms = c["terms"] is { } t ? t.Deserialize<PaymentTerms>(new JsonSerializerOptions(JsonSerializerDefaults.Web)) : null;
        var calendar = new BusinessCalendar(c["holidays"]!.AsArray().Select(h => new FirmHolidayDay(DateOnly.Parse((string)h!, System.Globalization.CultureInfo.InvariantCulture), false, "Feriado fictício")));
        var move = c["moveToBusinessDay"] is { } m && (bool)m; // absent: SISJURI's behaviour (the setting off)
        var due = PaymentTerms.DueDate(DateOnly.Parse((string)c["issue"]!, System.Globalization.CultureInfo.InvariantCulture), terms, (int)c["defaultDays"]!, calendar, move);
        Assert.Equal((string)c["expected"]!, due.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    public static TheoryData<string> DefaultDaysCases() => [.. File["defaultDays"]!.AsArray().Select(c => (string)c!["name"]!)];

    [Theory]
    [MemberData(nameof(DefaultDaysCases))]
    public void Default_days(string name)
    {
        var c = File["defaultDays"]!.AsArray().Single(x => (string)x!["name"]! == name)!;
        Assert.Equal((int)c["expected"]!, PaymentTerms.DefaultDays(
            (bool)c["foreignCurrency"]!, (int?)c["clientNational"], (int?)c["clientForeign"], (int)c["tenantNational"]!, (int)c["tenantForeign"]!));
    }

    [Fact]
    public void Stored_terms_round_trip_in_order()
    {
        var terms = new PaymentTerms(10, true, [30, 15, 15], true, [], false);
        var json = PaymentTermsCodec.Write(terms)!;
        Assert.Contains("\"monthDays\":[15,30]", json, StringComparison.Ordinal);
        Assert.Equal(terms.Normalized(), PaymentTermsCodec.Read(json));
        var weekly = PaymentTermsCodec.Write(new PaymentTerms(0, false, [], false, [Weekday.Friday, Weekday.Monday], true))!;
        Assert.Contains("\"weekdays\":[\"Monday\",\"Friday\"]", weekly, StringComparison.Ordinal);
        Assert.Equal([("t.weekdays", "month-days-or-weekdays")], new PaymentTerms(0, false, [5], false, [Weekday.Friday], false).Problems("t"));
        Assert.Equal([("t.daysAfterIssue", "out-of-range"), ("t.monthDays", "out-of-range")], new PaymentTerms(366, false, [0], false, [], false).Problems("t"));
    }

    /// <summary>The limits are inclusive: 0 and 365 days, month days 1 to 31, each day and weekday once; month days or weekdays, not both.</summary>
    [Fact]
    public void Terms_are_valid_within_their_inclusive_limits()
    {
        static IReadOnlyList<(string, string)> Problems(int days, int[] monthDays, Weekday[] weekdays) =>
            new PaymentTerms(days, false, monthDays, false, weekdays, false).Problems("t");

        Assert.Empty(Problems(0, [1, 31], []));
        Assert.Empty(Problems(PaymentTerms.MaxDays, [], [Weekday.Monday, Weekday.Friday]));
        Assert.Equal([("t.daysAfterIssue", "out-of-range")], Problems(-1, [], []));
        Assert.Equal([("t.monthDays", "out-of-range")], Problems(10, [5, 32], []));
        Assert.Equal([("t.monthDays", "out-of-range")], Problems(10, [5, 5], []));
        Assert.Equal([("t.weekdays", "out-of-range")], Problems(10, [], [Weekday.Monday, Weekday.Monday]));
        Assert.Equal([("t.weekdays", "out-of-range")], Problems(10, [], [(Weekday)99]));
    }

    /// <summary>
    /// Stored terms compare as values (a Pre-load re-run finds them unchanged, ADR-0017): every field counts, and a flag that only means
    /// something with month days or weekdays is dropped without them.
    /// </summary>
    [Fact]
    public void Terms_compare_by_every_field_and_drop_flags_that_mean_nothing()
    {
        var terms = new PaymentTerms(10, false, [15], false, [], false);
        Assert.Equal(terms, new PaymentTerms(10, false, [15], false, [], false));
        Assert.NotEqual(terms, new PaymentTerms(11, false, [15], false, [], false));
        Assert.NotEqual(terms, new PaymentTerms(10, true, [15], false, [], false));
        Assert.NotEqual(terms, new PaymentTerms(10, false, [16], false, [], false));
        Assert.NotEqual(terms, new PaymentTerms(10, false, [15], true, [], false));
        Assert.NotEqual(terms, new PaymentTerms(10, false, [15], false, [Weekday.Monday], false));
        Assert.NotEqual(new PaymentTerms(0, false, [], false, [Weekday.Monday], false), new PaymentTerms(0, false, [], false, [Weekday.Monday], true));
        Assert.False(terms.Equals(null));

        static (bool, bool) Flags(PaymentTerms t) => (t.Normalized().MonthDaysBusiness, t.Normalized().LastWeekOfMonth);
        Assert.Equal((false, false), Flags(new PaymentTerms(0, false, [], true, [], true)));
        Assert.Equal((true, true), Flags(new PaymentTerms(0, false, [5], true, [Weekday.Monday], true)));
        Assert.Equal((false, false), Flags(new PaymentTerms(0, false, [5], false, [Weekday.Monday], false)));

        Assert.Null(PaymentTermsCodec.Write(null));
        Assert.Null(PaymentTermsCodec.Read(null));
        Assert.Null(PaymentTermsCodec.Read(""));
        Assert.True(PaymentTermsCodec.Same(PaymentTermsCodec.Write(new PaymentTerms(10, false, [30, 15], false, [], false)), new PaymentTerms(10, false, [15, 30], false, [], false)));
        Assert.Equal(PaymentTerms.DaysOnly(30, businessDays: true), new PaymentTerms(30, true, [], false, [], false));
    }

    [Fact]
    public void The_summary_names_days_and_weekdays_in_a_neutral_notation()
    {
        Assert.Null(PaymentTermsCodec.Summary(null));
        Assert.Equal("+10bd; days 15,30 bd", PaymentTermsCodec.Summary(new PaymentTerms(10, true, [15, 30], true, [], false)));
        Assert.Equal("+0d; last Mon,Fri", PaymentTermsCodec.Summary(new PaymentTerms(0, false, [], false, [Weekday.Monday, Weekday.Friday], true)));
        Assert.Equal("+5d; Wed", PaymentTermsCodec.Summary(new PaymentTerms(5, false, [], false, [Weekday.Wednesday], false)));
        Assert.Equal("+5d; days 10", PaymentTermsCodec.Summary(new PaymentTerms(5, false, [10], false, [], false)));
    }
}
