using LegalDesk.Platform.Calendar.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// Payment Terms (glossary; docs/specs/invoices.md §3.5): how an Invoice's due date is computed from its issue date. First
/// <see cref="DaysAfterIssue"/> days (business days of the billing office when <see cref="BusinessDays"/>) give the reference date;
/// then the first allowed day of the month (<see cref="MonthDays"/>), or else the first allowed weekday (<see cref="Weekdays"/>; with
/// <see cref="LastWeekOfMonth"/>, the last such weekday of the month), on or after it. SISJURI <c>CAD_CLI_DIASVENC</c> /
/// <c>CAD_CAS_DIASVENC</c> (types D, M, S), read by <c>SSJR.FAT_FN_DATAVENC</c> (ATU:9861-10453).
/// </summary>
public sealed record PaymentTerms(
    int DaysAfterIssue,
    bool BusinessDays,
    IReadOnlyList<int> MonthDays,
    bool MonthDaysBusiness,
    IReadOnlyList<Weekday> Weekdays,
    bool LastWeekOfMonth)
{
    public const int MaxDays = 365;

    public static PaymentTerms DaysOnly(int days, bool businessDays = false) => new(days, businessDays, [], false, [], false);

    /// <summary>The problems of these terms, by field path under <paramref name="path"/>; empty when valid.</summary>
    public IReadOnlyList<(string Path, string Code)> Problems(string path)
    {
        var problems = new List<(string, string)>();
        if (DaysAfterIssue is < 0 or > MaxDays)
        {
            problems.Add(($"{path}.daysAfterIssue", "out-of-range"));
        }

        if (MonthDays.Any(d => d is < 1 or > 31) || MonthDays.Distinct().Count() != MonthDays.Count)
        {
            problems.Add(($"{path}.monthDays", "out-of-range"));
        }

        if (Weekdays.Any(d => !Enum.IsDefined(d)) || Weekdays.Distinct().Count() != Weekdays.Count)
        {
            problems.Add(($"{path}.weekdays", "out-of-range"));
        }

        if (MonthDays.Count > 0 && Weekdays.Count > 0)
        {
            problems.Add(($"{path}.weekdays", "month-days-or-weekdays"));
        }

        return problems;
    }

    /// <summary>The terms in order (month days ascending, weekdays Sunday first), so equal terms compare and store equal.</summary>
    public PaymentTerms Normalized() => this with
    {
        MonthDays = [.. MonthDays.Distinct().Order()],
        Weekdays = [.. Weekdays.Distinct().Order()],
        MonthDaysBusiness = MonthDays.Count > 0 && MonthDaysBusiness,
        LastWeekOfMonth = Weekdays.Count > 0 && LastWeekOfMonth,
    };

    public bool Equals(PaymentTerms? other) =>
        other is not null && DaysAfterIssue == other.DaysAfterIssue && BusinessDays == other.BusinessDays && MonthDays.SequenceEqual(other.MonthDays)
        && MonthDaysBusiness == other.MonthDaysBusiness && Weekdays.SequenceEqual(other.Weekdays) && LastWeekOfMonth == other.LastWeekOfMonth;

    public override int GetHashCode() => HashCode.Combine(DaysAfterIssue, BusinessDays, MonthDays.Count, MonthDaysBusiness, Weekdays.Count, LastWeekOfMonth);

    /// <summary>
    /// The due date of an Invoice issued on <paramref name="issueDate"/> (invoices.md §3.5), in the billing office's
    /// <paramref name="calendar"/>. Null <paramref name="terms"/> is SISJURI's old rule: <paramref name="defaultDays"/> calendar days
    /// (Tenant Setting <c>billing.defaultDueDays.national</c> or <c>.foreign</c>), then the next business day (ATU:10437-10441).
    /// A date found by a month day or a weekday moves to the next business day when <paramref name="moveToBusinessDay"/> (Tenant Setting
    /// <c>billing.dueDateNextBusinessDay</c>, default on; owner decision 2026-12-03, §7 D3); off keeps it as SISJURI did. "Last of the
    /// month" never gives a date before the reference date (owner decision 2026-12-03, §7 D2).
    /// Conformance cases: <c>tests/conformance/due-dates.json</c> (both suites; the browser's copy is <c>payment-terms.ts</c>).
    /// </summary>
    public static DateOnly DueDate(DateOnly issueDate, PaymentTerms? terms, int defaultDays, BusinessCalendar calendar, bool moveToBusinessDay) =>
        DueDate(issueDate, terms, defaultDays, calendar.IsBusinessDay, moveToBusinessDay);

    /// <summary>As <see cref="DueDate(DateOnly, PaymentTerms?, int, BusinessCalendar, bool)"/>, with the business-day test given.</summary>
    public static DateOnly DueDate(DateOnly issueDate, PaymentTerms? terms, int defaultDays, Func<DateOnly, bool> isBusinessDay, bool moveToBusinessDay)
    {
        if (terms is null)
        {
            return NextBusinessDay(issueDate.AddDays(defaultDays), isBusinessDay);
        }

        // Reference date: n days after issue, or n business days of the office (RCR.FN_PROXDIAUTIL(date, office, n)).
        var reference = terms.BusinessDays ? AddBusinessDays(issueDate, terms.DaysAfterIssue, isBusinessDay) : issueDate.AddDays(terms.DaysAfterIssue);
        DateOnly result;
        var found = false;
        if (terms.MonthDays.Count > 0)
        {
            result = reference;
            foreach (var day in terms.MonthDays.Order())
            {
                var candidate = InMonth(reference.Year, reference.Month, day, terms.MonthDaysBusiness, isBusinessDay);
                if (candidate >= reference && candidate.Month == reference.Month)
                {
                    result = candidate;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                // None left this month: the smallest day of the next month (its last day when shorter), the next business day of it.
                var next = new DateOnly(reference.Year, reference.Month, 1).AddMonths(1);
                var day = Math.Min(terms.MonthDays.Min(), DateTime.DaysInMonth(next.Year, next.Month));
                result = new DateOnly(next.Year, next.Month, day);
            }
        }
        else if (terms.Weekdays.Count > 0)
        {
            result = terms.LastWeekOfMonth ? LastWeekday(reference, terms.Weekdays) : NextWeekday(reference, terms.Weekdays);
            found = true;
        }
        else
        {
            result = reference;
        }

        // Not set by a month day or weekday: the next business day of the office (ATU:10444-10448). A found date too, when the Tenant says so.
        return found && !moveToBusinessDay ? result : NextBusinessDay(result, isBusinessDay);
    }

    /// <summary>
    /// The days after issue when the Invoice's Payor has no Payment Terms (SISJURI's old rule, ATU:10437-10441; owner decision
    /// 2026-12-03, §7 D5): in the Functional Currency the Client's national days, else the Tenant's; in another currency the Client's
    /// foreign-currency days, else the Tenant's. Conformance: the <c>defaultDays</c> cases of <c>tests/conformance/due-dates.json</c>.
    /// </summary>
    public static int DefaultDays(bool foreignCurrency, int? clientNational, int? clientForeign, int tenantNational, int tenantForeign) =>
        foreignCurrency ? clientForeign ?? tenantForeign : clientNational ?? tenantNational;

    /// <summary>
    /// The listed day in a month: beyond the month's end, its last day; with business days, the next business day, or the previous
    /// business day when the next one falls in the following month (ATU:10180-10215).
    /// </summary>
    private static DateOnly InMonth(int year, int month, int day, bool business, Func<DateOnly, bool> isBusinessDay)
    {
        var date = new DateOnly(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
        if (!business)
        {
            return date;
        }

        var next = NextBusinessDay(date, isBusinessDay);
        return next.Month == month ? next : PreviousBusinessDay(date, isBusinessDay);
    }

    /// <summary>The first listed weekday on or after the reference date within its week (Sunday to Saturday), else the next week's first listed weekday.</summary>
    private static DateOnly NextWeekday(DateOnly reference, IReadOnlyList<Weekday> weekdays)
    {
        for (var d = reference; ; d = d.AddDays(1))
        {
            if (weekdays.Contains((Weekday)d.DayOfWeek))
            {
                return d;
            }
        }
    }

    /// <summary>The last listed weekday of the reference date's month; when it falls before the reference date, the next month's.</summary>
    private static DateOnly LastWeekday(DateOnly reference, IReadOnlyList<Weekday> weekdays)
    {
        for (var month = new DateOnly(reference.Year, reference.Month, 1); ; month = month.AddMonths(1))
        {
            var d = month.AddMonths(1).AddDays(-1);
            while (!weekdays.Contains((Weekday)d.DayOfWeek))
            {
                d = d.AddDays(-1);
            }

            if (d >= reference)
            {
                return d;
            }
        }
    }

    /// <summary>The <paramref name="count"/>-th business day after <paramref name="day"/>; <paramref name="day"/> itself when 0 (as <see cref="BusinessCalendar.AddBusinessDays"/>).</summary>
    private static DateOnly AddBusinessDays(DateOnly day, int count, Func<DateOnly, bool> isBusinessDay)
    {
        var current = day;
        for (var left = count; left > 0;)
        {
            current = current.AddDays(1);
            if (isBusinessDay(current))
            {
                left--;
            }
        }

        return current;
    }

    private static DateOnly NextBusinessDay(DateOnly day, Func<DateOnly, bool> isBusinessDay)
    {
        while (!isBusinessDay(day))
        {
            day = day.AddDays(1);
        }

        return day;
    }

    private static DateOnly PreviousBusinessDay(DateOnly day, Func<DateOnly, bool> isBusinessDay)
    {
        while (!isBusinessDay(day))
        {
            day = day.AddDays(-1);
        }

        return day;
    }
}

/// <summary>A day of the week in Payment Terms, in <see cref="DayOfWeek"/>'s order (Sunday first), sent and stored by name.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<Weekday>))]
public enum Weekday
{
    Sunday,
    Monday,
    Tuesday,
    Wednesday,
    Thursday,
    Friday,
    Saturday,
}

/// <summary>Payment Terms as stored (a JSON column): weekdays by name, lists in order, so equal terms are equal text.</summary>
public static class PaymentTermsCodec
{
    private static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static string? Write(PaymentTerms? terms) =>
        terms is null ? null : System.Text.Json.JsonSerializer.Serialize(terms.Normalized(), Options);

    public static PaymentTerms? Read(string? json) =>
        string.IsNullOrEmpty(json) ? null : System.Text.Json.JsonSerializer.Deserialize<PaymentTerms>(json, Options);

    /// <summary>
    /// Whether stored JSON holds <paramref name="terms"/>, compared as values: PostgreSQL's jsonb hands back its own canonical text
    /// (keys reordered, spaces added), never the text it was given, so comparing text would always differ (ADR-0017 re-runs).
    /// </summary>
    public static bool Same(string? json, PaymentTerms? terms) => Equals(Read(json), terms?.Normalized());

    /// <summary>A short summary for lists and exports ("10 dias; dia 15, 30"), in a neutral notation: numbers and weekday names.</summary>
    public static string? Summary(PaymentTerms? t)
    {
        if (t is null)
        {
            return null;
        }

        var parts = new List<string> { string.Create(System.Globalization.CultureInfo.InvariantCulture, $"+{t.DaysAfterIssue}{(t.BusinessDays ? "bd" : "d")}") };
        if (t.MonthDays.Count > 0)
        {
            parts.Add($"days {string.Join(",", t.MonthDays)}{(t.MonthDaysBusiness ? " bd" : "")}");
        }

        if (t.Weekdays.Count > 0)
        {
            parts.Add($"{(t.LastWeekOfMonth ? "last " : "")}{string.Join(",", t.Weekdays.Select(w => w.ToString()[..3]))}");
        }

        return string.Join("; ", parts);
    }
}
