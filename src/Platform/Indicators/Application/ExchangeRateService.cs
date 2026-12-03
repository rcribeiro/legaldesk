using System.Globalization;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Domain;
using LegalDesk.Platform.Indicators.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Indicators.Application;

/// <summary>
/// Exchange Rates: the rule other modules convert with (<see cref="IExchangeRates"/>; docs/specs/billing-methods-m3b.md §3.4) and
/// the Tenant's own rates (typed, changed, deleted, listed).
/// </summary>
internal sealed class ExchangeRateService(IndicatorsDbContext db, IBusinessDays businessDays, ITenantSettings settings, TimeProvider clock) : IExchangeRates
{
    /// <summary>Rows per page of the list (keyset, newest first; spec §4).</summary>
    public const int PageSize = 100;

    public Task<RateLookup> RateForAsync(string from, string to, DateOnly referenceDate, CancellationToken cancellationToken) =>
        LookupAsync(from, to, referenceDate, null, cancellationToken);

    public Task<RateLookup> RateForAsync(string from, string to, DateOnly referenceDate, IReadOnlyList<ExchangeRateSource> sources, CancellationToken cancellationToken) =>
        LookupAsync(from, to, referenceDate, sources, cancellationToken);

    private async Task<RateLookup> LookupAsync(string from, string to, DateOnly referenceDate, IReadOnlyList<ExchangeRateSource>? sources, CancellationToken cancellationToken)
    {
        var lookup = new RateLookup(from, to, referenceDate, null);
        var wanted = lookup.WantedDate;
        if (string.Equals(from, to, StringComparison.Ordinal))
        {
            return lookup with { Found = new ExchangeRateFound(1m, wanted, ExchangeRateSource.Tenant, "same-currency", false, 0, null) };
        }

        var values = await settings.GetAsync(cancellationToken);
        var lookback = (int)Math.Clamp(values.Integer(IndicatorsSettings.LookbackBusinessDays), 0, 10);
        var order = sources is not null ? sources.ToArray()
            : values.Text(IndicatorsSettings.ExchangeRateSource) == IndicatorsSettings.PtaxFirst
            ? new[] { ExchangeRateSource.Ptax, ExchangeRateSource.Tenant, ExchangeRateSource.Legacy }
            : new[] { ExchangeRateSource.Tenant, ExchangeRateSource.Ptax, ExchangeRateSource.Legacy };

        // The wanted day itself (whatever weekday: SISJURI firms keyed weekend rates), then up to `lookback` Business Days before it.
        var calendar = await businessDays.GetAsync(cancellationToken);
        var days = new List<DateOnly> { wanted };
        for (var day = wanted.AddDays(-1); days.Count <= lookback && day > wanted.AddDays(-40); day = day.AddDays(-1))
        {
            if (calendar.IsBusinessDay(day))
            {
                days.Add(day);
            }
        }

        var earliest = days[^1];
        var rows = await db.ExchangeRates.AsNoTracking()
            .Where(r => ((r.FromCurrency == from && r.ToCurrency == to) || (r.FromCurrency == to && r.ToCurrency == from))
                && r.RateDate >= earliest && r.RateDate <= wanted)
            .Select(r => new { r.Id, r.FromCurrency, r.RateDate, r.Rate, r.Source, r.Bulletin })
            .ToListAsync(cancellationToken);
        for (var k = 0; k < days.Count; k++)
        {
            var onDay = rows.Where(r => r.RateDate == days[k] && order.Contains(r.Source)).OrderBy(r => Array.IndexOf(order, r.Source)).ToList();
            // The direct pair first, then the inverse (SISJURI STR:483; research §b), each in the setting's source order.
            if (onDay.FirstOrDefault(r => r.FromCurrency == from) is { } direct)
            {
                return lookup with { Found = new(direct.Rate, direct.RateDate, direct.Source, direct.Bulletin, false, k, direct.Id) };
            }

            if (onDay.FirstOrDefault() is { } inverse)
            {
                return lookup with { Found = new(1m / inverse.Rate, inverse.RateDate, inverse.Source, inverse.Bulletin, true, k, inverse.Id) };
            }
        }

        return lookup;
    }

    public Task<long> VersionAsync(CancellationToken cancellationToken) => IndicatorChanges.VersionAsync(db, cancellationToken);

    /// <summary>One page of rates, newest first; filtered by pair (either direction) and up to a day; <paramref name="after"/> is the previous page's token.</summary>
    public async Task<(IReadOnlyList<ExchangeRate> Rows, string? Next)> ListAsync(string? from, string? to, DateOnly? until, string? after, CancellationToken cancellationToken)
    {
        var query = db.ExchangeRates.AsNoTracking();
        if (from is not null && to is not null)
        {
            query = query.Where(r => (r.FromCurrency == from && r.ToCurrency == to) || (r.FromCurrency == to && r.ToCurrency == from));
        }
        else if (from is not null)
        {
            query = query.Where(r => r.FromCurrency == from || r.ToCurrency == from);
        }

        if (until is { } u)
        {
            query = query.Where(r => r.RateDate <= u);
        }

        if (Token(after) is { } t)
        {
            query = query.Where(r => r.RateDate < t.Day || (r.RateDate == t.Day && r.Id.CompareTo(t.Id) < 0));
        }

        var rows = await query.OrderByDescending(r => r.RateDate).ThenByDescending(r => r.Id).Take(PageSize + 1).ToListAsync(cancellationToken);
        var next = rows.Count > PageSize ? $"{rows[PageSize - 1].RateDate:yyyy-MM-dd}|{rows[PageSize - 1].Id}" : null;
        return (rows.Take(PageSize).ToList(), next);
    }

    /// <summary>Types (or changes) the Tenant's rate of a pair and day.</summary>
    public async Task<Outcome<ExchangeRate>> SetAsync(string? from, string? to, DateOnly? day, decimal? rate, string? note, string by, CancellationToken cancellationToken)
    {
        var problems = new List<FieldProblem>();
        var codes = await db.Currencies.AsNoTracking().Select(c => c.Code).ToListAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(from) || !codes.Contains(from))
        {
            problems.Add(new("from", string.IsNullOrWhiteSpace(from) ? "required" : "unknown-currency", "Choose one of the Tenant's currencies."));
        }

        if (string.IsNullOrWhiteSpace(to) || !codes.Contains(to))
        {
            problems.Add(new("to", string.IsNullOrWhiteSpace(to) ? "required" : "unknown-currency", "Choose one of the Tenant's currencies."));
        }
        else if (from == to)
        {
            problems.Add(new("to", "same-currency", "The two currencies must differ."));
        }

        if (day is null)
        {
            problems.Add(new("date", "required", "The day is required."));
        }

        if (rate is not { } r || r <= 0m)
        {
            problems.Add(new("rate", rate is null ? "required" : "not-positive", "The rate must be above zero."));
        }
        else if (decimal.Round(r, ExchangeRate.RateScale) != r || r > ExchangeRate.MaxValue)
        {
            problems.Add(new("rate", "too-precise", "A rate keeps at most 18 digits before and 10 after the decimal point."));
        }

        if (note is { Length: > ExchangeRate.NoteMaxLength })
        {
            problems.Add(new("note", "too-long", $"At most {ExchangeRate.NoteMaxLength} characters."));
        }

        if (problems.Count > 0)
        {
            return Outcome<ExchangeRate>.Invalid(problems);
        }

        var now = clock.GetUtcNow();
        var existing = await db.ExchangeRates.SingleOrDefaultAsync(x => x.FromCurrency == from && x.ToCurrency == to && x.RateDate == day && x.Source == ExchangeRateSource.Tenant, cancellationToken);
        var subject = $"{from}→{to} {day:yyyy-MM-dd} {ExchangeRateSource.Tenant}";
        if (existing is null)
        {
            existing = ExchangeRate.Create(from!, to!, day!.Value, rate!.Value, ExchangeRateSource.Tenant, null, note, by, now);
            db.ExchangeRates.Add(existing);
            db.Changes.Add(IndicatorChange.Of("exchange-rate", subject, null, Text(rate.Value), by, now));
        }
        else
        {
            db.Changes.Add(IndicatorChange.Of("exchange-rate", subject, Text(existing.Rate), Text(rate!.Value), by, now));
            existing.Change(rate.Value, note, by, now);
        }

        await IndicatorChanges.SaveAsync(db, cancellationToken);
        return Outcome<ExchangeRate>.Ok(existing);
    }

    /// <summary>Deletes one of the Tenant's typed rates (imported and migrated ones stay: they are the record of what was used).</summary>
    public async Task<Outcome<ExchangeRate>> DeleteAsync(Guid id, string by, CancellationToken cancellationToken)
    {
        var row = await db.ExchangeRates.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (row is null)
        {
            return Outcome<ExchangeRate>.Missing();
        }

        if (row.Source != ExchangeRateSource.Tenant)
        {
            return Outcome<ExchangeRate>.Invalid([new("id", "not-tenant-rate", "Only rates typed by the firm can be deleted.")]);
        }

        db.ExchangeRates.Remove(row);
        db.Changes.Add(IndicatorChange.Of("exchange-rate", $"{row.FromCurrency}→{row.ToCurrency} {row.RateDate:yyyy-MM-dd} {row.Source}", Text(row.Rate), null, by, clock.GetUtcNow()));
        await IndicatorChanges.SaveAsync(db, cancellationToken);
        return Outcome<ExchangeRate>.Ok(row);
    }

    private static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static (DateOnly Day, Guid Id)? Token(string? after)
    {
        var parts = after?.Split('|');
        return parts is { Length: 2 } && DateOnly.TryParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            && Guid.TryParse(parts[1], out var id) ? (day, id) : null;
    }
}
