using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Indicators.Application;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.Indicators.Api;

/// <summary>
/// Currencies, Exchange Rates and Correction Indexes (docs/specs/billing-methods-m3b.md §3.5). Any signed-in User reads them (public
/// rates and indices, and what every converted amount shows); changing them needs <c>indicators.manage</c>.
/// </summary>
internal static class IndicatorsEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var read = endpoints.MapGroup("/api").RequireAuthorization().WithTags("Indicators");
        var manage = endpoints.MapGroup("/api").RequirePermission(Permissions.IndicatorsManage).WithTags("Indicators");

        read.MapGet("/currencies", async (CurrencyService currencies, CancellationToken ct) => Results.Ok(await currencies.ListAsync(ct)));

        manage.MapPost("/currencies", async (CurrencyRequest r, CurrencyService currencies, HttpContext http, CancellationToken ct) =>
            ToHttp(await currencies.SaveAsync(r.Code, null, r.IsoCode, r.Name, r.Symbol, r.Decimals, r.Active, User(http), ct), CurrencyResponse.Of, created: true));

        manage.MapPut("/currencies/{code}", async (string code, CurrencyRequest r, CurrencyService currencies, HttpContext http, CancellationToken ct) =>
            ToHttp(await currencies.SaveAsync(code, r.Version ?? 0, r.IsoCode, r.Name, r.Symbol, r.Decimals, r.Active, User(http), ct), CurrencyResponse.Of));

        // Newest first, 100 a page (keyset): ?from=&to= (either direction), ?until=, ?after= the previous page's token.
        read.MapGet("/exchange-rates", async (string? from, string? to, DateOnly? until, string? after, ExchangeRateService rates, CancellationToken ct) =>
        {
            var (rows, next) = await rates.ListAsync(from, to, until, after, ct);
            return Results.Ok(new ExchangeRatePage(rows.Select(ExchangeRateResponse.Of).ToList(), next));
        });

        // What IExchangeRates answers for a conversion on `date` (the day before, else the look-back), for screens and support.
        read.MapGet("/exchange-rates/rate", async (string from, string to, DateOnly date, IExchangeRates rates, CancellationToken ct) =>
            Results.Ok(await rates.RateForAsync(from, to, date, ct)));

        manage.MapPut("/exchange-rates", async (ExchangeRateRequest r, ExchangeRateService rates, HttpContext http, CancellationToken ct) =>
            ToHttp(await rates.SetAsync(r.From, r.To, r.Date, r.Rate, r.Note, User(http), ct), ExchangeRateResponse.Of));

        manage.MapDelete("/exchange-rates/{id:guid}", async (Guid id, ExchangeRateService rates, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await rates.DeleteAsync(id, User(http), ct);
            return outcome.Value is not null ? Results.NoContent() : ToHttp(outcome, ExchangeRateResponse.Of);
        });

        // Imports now (PTAX and SGS) for this Tenant, as the nightly job does but bypassing the shared cache; at most ~20 calls.
        manage.MapPost("/indicators/import", async (IndicatorsImport import, HttpContext http, CancellationToken ct) =>
            Results.Ok(await import.RunAsync(User(http), fresh: true, ct)));

        read.MapGet("/correction-indexes", async (CorrectionIndexService indexes, CancellationToken ct) =>
            Results.Ok((await indexes.ListAsync(ct)).Select(CorrectionIndexResponse.Of)));

        manage.MapPost("/correction-indexes", async (CorrectionIndexRequest r, CorrectionIndexService indexes, HttpContext http, CancellationToken ct) =>
            ToHttp(await indexes.CreateAsync(r.Code, r.Name, r.Kind, User(http), ct), CorrectionIndexResponse.Of, created: true));

        manage.MapPut("/correction-indexes/{id:guid}", async (Guid id, CorrectionIndexRequest r, CorrectionIndexService indexes, HttpContext http, CancellationToken ct) =>
            ToHttp(await indexes.ChangeAsync(id, r.Version ?? 0, r.Name, r.Kind, r.Active, User(http), ct), CorrectionIndexResponse.Of));

        read.MapGet("/correction-indexes/{id:guid}/values", async (Guid id, int year, CorrectionIndexService indexes, CancellationToken ct) =>
            await indexes.ValuesAsync(id, year, ct) is { } values
                ? Results.Ok(values.Select(v => new IndexValueResponse(v.Month, v.Value, v.Origin, v.Note, v.UpdatedBy, v.UpdatedAt)))
                : Results.NotFound());

        manage.MapPut("/correction-indexes/{id:guid}/values", async (Guid id, IndexValueRequest r, CorrectionIndexService indexes, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await indexes.SetValueAsync(id, r.Month, r.Value, r.Delete == true, r.Note, User(http), ct);
            return outcome switch
            {
                { NotFound: true } => Results.NotFound(),
                { Problems.Count: > 0 } => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
                { Value: { } v } => Results.Ok(new IndexValueResponse(v.Month, v.Value, v.Origin, v.Note, v.UpdatedBy, v.UpdatedAt)),
                _ => Results.NoContent(),
            };
        });
    }

    private static string User(HttpContext http) => http.User.Identity?.Name ?? "unknown";

    private static IResult ToHttp<T, TResponse>(Outcome<T> outcome, Func<T, TResponse> map, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This record changed since you loaded it. Reload it and try again." }),
        { Value: { } v } => created ? Results.Json(map(v), statusCode: StatusCodes.Status201Created) : Results.Ok(map(v)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

internal sealed record CurrencyRequest(string? Code, int? Version, string? IsoCode, string? Name, string? Symbol, int? Decimals, bool? Active);

internal sealed record CurrencyResponse(string Code, int Version, string? IsoCode, string Name, string? Symbol, int Decimals, bool Active)
{
    public static CurrencyResponse Of(Currency c) => new(c.Code, c.Version, c.IsoCode, c.Name, c.Symbol, c.Decimals, c.Active);
}

internal sealed record ExchangeRateRequest(string? From, string? To, DateOnly? Date, decimal? Rate, string? Note);

internal sealed record ExchangeRateResponse(
    Guid Id, string From, string To, DateOnly Date, decimal Rate, ExchangeRateSource Source, string? Bulletin, string? Note, string UpdatedBy, DateTimeOffset UpdatedAt)
{
    public static ExchangeRateResponse Of(ExchangeRate r) =>
        new(r.Id, r.FromCurrency, r.ToCurrency, r.RateDate, r.Rate, r.Source, r.Bulletin, r.Note, r.UpdatedBy, r.UpdatedAt);
}

internal sealed record ExchangeRatePage(IReadOnlyList<ExchangeRateResponse> Items, string? Next);

internal sealed record CorrectionIndexRequest(string? Code, int? Version, string? Name, CorrectionIndexKind? Kind, bool? Active);

internal sealed record CorrectionIndexResponse(Guid Id, int Version, string Code, string Name, CorrectionIndexKind Kind, IndexSource Source, int? SeriesCode, bool Active)
{
    public static CorrectionIndexResponse Of(CorrectionIndex i) => new(i.Id, i.Version, i.Code, i.Name, i.Kind, i.Source, i.SeriesCode, i.Active);
}

internal sealed record IndexValueRequest(DateOnly? Month, decimal? Value, bool? Delete, string? Note);

internal sealed record IndexValueResponse(DateOnly Month, decimal Value, string Origin, string? Note, string UpdatedBy, DateTimeOffset UpdatedAt);
