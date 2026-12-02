using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using LegalDesk.Platform.Tenancy.Contracts.Caching;

namespace LegalDesk.Platform.Indicators.Application;

/// <summary>Where the Banco Central's open data is read (configuration section <c>Indicators:Bcb</c>).</summary>
public sealed class BcbOptions
{
    public const string Section = "Indicators:Bcb";

    /// <summary>Off: the imports do nothing (installations without internet access type their rates).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>PTAX OData (https://olinda.bcb.gov.br, open data).</summary>
    public string PtaxBaseUrl { get; set; } = "https://olinda.bcb.gov.br/olinda/servico/PTAX/versao/v1/odata/";

    /// <summary>SGS, the time-series system (https://api.bcb.gov.br, open data).</summary>
    public string SgsBaseUrl { get; set; } = "https://api.bcb.gov.br/dados/serie/";
}

/// <summary>A closing PTAX rate: on <paramref name="Day"/>, 1 unit of the currency = <paramref name="Sell"/> reais.</summary>
public sealed record PtaxRate(DateOnly Day, decimal Sell, string Bulletin);

/// <summary>A monthly SGS value (the month's first day).</summary>
public sealed record SgsValue(DateOnly Month, decimal Value);

/// <summary>
/// Reads PTAX and SGS. Public data, the same for every Tenant: each answer is kept in one installation-wide
/// <see cref="BoundedCache"/> (1 MB, 6 hours), so 500 Tenants importing the same night make one call per currency and window,
/// not 500 (spec §3.5). Its keys start with <c>bcb</c>, not a Tenant schema, because nothing in them is a Tenant's.
/// </summary>
internal sealed class BcbClient(IHttpClientFactory httpClients, BoundedCache<BcbClient> cache, BcbOptions options)
{
    public const string HttpClientName = "indicators.bcb";
    private static readonly TimeSpan Keep = TimeSpan.FromHours(6);

    /// <summary>The closing PTAX rates of <paramref name="iso"/> from <paramref name="from"/> to <paramref name="to"/> (business days only: PTAX publishes no others).</summary>
    /// <remarks><paramref name="fresh"/>: skip the shared cache (a User's "import now" wants what the Banco Central says now).</remarks>
    public Task<IReadOnlyList<PtaxRate>> PtaxAsync(string iso, DateOnly from, DateOnly to, bool fresh, CancellationToken cancellationToken) =>
        Cached(fresh, ("bcb", "ptax", iso, from, to), async () =>
        {
            var path = string.Create(CultureInfo.InvariantCulture,
                $"{options.PtaxBaseUrl}CotacaoMoedaPeriodo(moeda=@moeda,dataInicial=@dataInicial,dataFinalCotacao=@dataFinalCotacao)" +
                $"?@moeda='{iso}'&@dataInicial='{from:MM-dd-yyyy}'&@dataFinalCotacao='{to:MM-dd-yyyy}'&$format=json&$select=cotacaoVenda,dataHoraCotacao,tipoBoletim");
            var body = await httpClients.CreateClient(HttpClientName).GetFromJsonAsync<PtaxResponse>(path, cancellationToken)
                ?? throw new HttpRequestException("PTAX answered nothing.");
            IReadOnlyList<PtaxRate> rates = body.Value
                .Where(v => v.Bulletin?.StartsWith("Fechamento", StringComparison.Ordinal) == true && v.Sell > 0m && v.At is { Length: >= 10 })
                .Select(v => new PtaxRate(DateOnly.ParseExact(v.At![..10], "yyyy-MM-dd", CultureInfo.InvariantCulture), v.Sell, v.Bulletin!))
                .GroupBy(r => r.Day).Select(g => g.Last()).OrderBy(r => r.Day).ToList();
            return rates;
        }, r => 64L * r.Count + 64, cancellationToken);

    /// <summary>The monthly values of SGS series <paramref name="series"/> from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public Task<IReadOnlyList<SgsValue>> SgsAsync(int series, DateOnly from, DateOnly to, bool fresh, CancellationToken cancellationToken) =>
        Cached(fresh, ("bcb", "sgs", series, from, to), async () =>
        {
            var path = string.Create(CultureInfo.InvariantCulture,
                $"{options.SgsBaseUrl}bcdata.sgs.{series}/dados?formato=json&dataInicial={from:dd/MM/yyyy}&dataFinal={to:dd/MM/yyyy}");
            var body = await httpClients.CreateClient(HttpClientName).GetFromJsonAsync<List<SgsRow>>(path, cancellationToken)
                ?? throw new HttpRequestException("SGS answered nothing.");
            IReadOnlyList<SgsValue> values = body
                .Where(r => r.Data is { Length: 10 } && decimal.TryParse(r.Valor, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                .Select(r => new SgsValue(
                    new DateOnly(int.Parse(r.Data![6..], CultureInfo.InvariantCulture), int.Parse(r.Data[3..5], CultureInfo.InvariantCulture), 1),
                    decimal.Parse(r.Valor!, NumberStyles.Number, CultureInfo.InvariantCulture)))
                .GroupBy(v => v.Month).Select(g => g.Last()).OrderBy(v => v.Month).ToList();
            return values;
        }, v => 48L * v.Count + 64, cancellationToken);

    private Task<IReadOnlyList<T>> Cached<T>(bool fresh, object key, Func<Task<IReadOnlyList<T>>> load, Func<IReadOnlyList<T>, long> size, CancellationToken cancellationToken) =>
        fresh ? load() : cache.Cache.GetOrLoadAsync(key, load, Keep, size, cancellationToken);

    private sealed record PtaxResponse([property: JsonPropertyName("value")] List<PtaxRow> Value);

    private sealed record PtaxRow(
        [property: JsonPropertyName("cotacaoVenda")] decimal Sell,
        [property: JsonPropertyName("dataHoraCotacao")] string? At,
        [property: JsonPropertyName("tipoBoletim")] string? Bulletin);

    private sealed record SgsRow([property: JsonPropertyName("data")] string? Data, [property: JsonPropertyName("valor")] string? Valor);
}
