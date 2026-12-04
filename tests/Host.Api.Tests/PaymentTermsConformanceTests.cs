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
}
