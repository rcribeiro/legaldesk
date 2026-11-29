using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using LegalDesk.Modules.Legal.Domain;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Modules.Legal.Infrastructure.CompanyRegistry;

/// <summary>Company data from the Receita Federal's CNPJ registry (ADR-0027). Optional: never blocks a User.</summary>
public interface ICompanyRegistry
{
    Task<CompanyLookup> LookupAsync(string cnpj, CancellationToken cancellationToken);
}

public enum CompanyLookupResult
{
    Found,
    NotFound,
    Unavailable,
    Disabled,
}

/// <summary>
/// Only company fields (never the partners' list, which is personal data). <c>MunicipalityCode</c> is the IBGE code of the
/// company's municipality (ADR-0032), so the address picks its Municipality without a name search.
/// </summary>
public sealed record CompanyData(
    string Cnpj,
    string Name,
    string? TradeName,
    string? Status,
    string? Street,
    string? Number,
    string? Complement,
    string? District,
    string? PostalCode,
    string? City,
    string? State,
    string? Phone,
    string? Email,
    string? MunicipalityCode = null);

public sealed record CompanyLookup(CompanyLookupResult Result, CompanyData? Company = null);

public sealed class CompanyRegistryOptions
{
    public bool Enabled { get; set; } = true;

    public string BaseUrl { get; set; } = "https://brasilapi.com.br/";
}

/// <summary>BrasilAPI (MIT, community service, no SLA). Swappable behind <see cref="ICompanyRegistry"/>.</summary>
internal sealed partial class BrasilApiCompanyRegistry(HttpClient http, IMemoryCache cache, CompanyRegistryOptions options, ILogger<BrasilApiCompanyRegistry> logger)
    : ICompanyRegistry
{
    public async Task<CompanyLookup> LookupAsync(string cnpj, CancellationToken cancellationToken)
    {
        if (!options.Enabled)
        {
            return new(CompanyLookupResult.Disabled);
        }

        var key = TaxId.Normalize(cnpj);
        if (cache.TryGetValue($"cnpj:{key}", out CompanyLookup? cached) && cached is not null)
        {
            return cached;
        }

        CompanyLookup lookup;
        try
        {
            using var response = await http.GetAsync($"api/cnpj/v1/{key}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                lookup = new(CompanyLookupResult.NotFound);
            }
            else if (!response.IsSuccessStatusCode)
            {
                LogUnavailable((int)response.StatusCode);
                return new(CompanyLookupResult.Unavailable);
            }
            else
            {
                var body = await response.Content.ReadFromJsonAsync<BrasilApiCnpj>(cancellationToken);
                lookup = body is null ? new(CompanyLookupResult.Unavailable) : new(CompanyLookupResult.Found, body.ToCompany(key));
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            LogUnavailable(0);
            return new(CompanyLookupResult.Unavailable);
        }

        cache.Set($"cnpj:{key}", lookup, lookup.Result == CompanyLookupResult.Found ? TimeSpan.FromHours(24) : TimeSpan.FromHours(1));
        return lookup;
    }

    [LoggerMessage(LogLevel.Warning, "CNPJ lookup unavailable (HTTP {Status}); the User fills the data in by hand")]
    private partial void LogUnavailable(int status);

    /// <summary>The BrasilAPI fields we use. Everything else (notably `qsa`, the partners) is ignored.</summary>
    private sealed record BrasilApiCnpj(
        [property: JsonPropertyName("razao_social")] string? RazaoSocial,
        [property: JsonPropertyName("nome_fantasia")] string? NomeFantasia,
        [property: JsonPropertyName("descricao_situacao_cadastral")] string? Situacao,
        [property: JsonPropertyName("descricao_tipo_de_logradouro")] string? TipoLogradouro,
        [property: JsonPropertyName("logradouro")] string? Logradouro,
        [property: JsonPropertyName("numero")] string? Numero,
        [property: JsonPropertyName("complemento")] string? Complemento,
        [property: JsonPropertyName("bairro")] string? Bairro,
        [property: JsonPropertyName("cep")] string? Cep,
        [property: JsonPropertyName("municipio")] string? Municipio,
        [property: JsonPropertyName("uf")] string? Uf,
        [property: JsonPropertyName("codigo_municipio_ibge"), JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long? CodigoMunicipioIbge,
        [property: JsonPropertyName("ddd_telefone_1")] string? Telefone,
        [property: JsonPropertyName("email")] string? Email)
    {
        public CompanyData ToCompany(string cnpj) => new(
            cnpj,
            Blank(RazaoSocial) ?? "",
            Blank(NomeFantasia),
            Blank(Situacao),
            Blank(string.Join(' ', new[] { TipoLogradouro, Logradouro }.Where(s => !string.IsNullOrWhiteSpace(s)))),
            Blank(Numero),
            Blank(Complemento),
            Blank(Bairro),
            Blank(Cep),
            Blank(Municipio),
            Blank(Uf),
            Blank(Telefone),
            Blank(Email),
            CodigoMunicipioIbge is >= 1_000_000 and <= 9_999_999 ? CodigoMunicipioIbge.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null);

        private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }
}
