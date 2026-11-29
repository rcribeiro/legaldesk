using System.Net;
using LegalDesk.Modules.Legal.Infrastructure.CompanyRegistry;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace LegalDesk.Legal.Tests;

/// <summary>"Buscar dados" (ADR-0027) against a stubbed BrasilAPI: CI never calls the real service.</summary>
public sealed class CompanyRegistryTests
{
    // Shape of a real BrasilAPI answer, with synthetic values. `qsa` (partners) must be ignored.
    private const string Found = """
        {"cnpj":"11444777000161","razao_social":"EMPRESA EXEMPLO LTDA","nome_fantasia":"EXEMPLO","descricao_situacao_cadastral":"ATIVA",
         "descricao_tipo_de_logradouro":"AVENIDA","logradouro":"DAS NACOES","numero":"100","complemento":"","bairro":"CENTRO",
         "cep":"01000000","municipio":"SAO PAULO","uf":"SP","codigo_municipio":7107,"codigo_municipio_ibge":3550308,"ddd_telefone_1":"1130000000","email":null,
         "qsa":[{"nome_socio":"PESSOA FICTICIA","cnpj_cpf_do_socio":"***123456**"}]}
        """;

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }

    private static (ICompanyRegistry Registry, Stub Stub) Registry(Func<HttpRequestMessage, HttpResponseMessage> respond, bool enabled = true)
    {
        var stub = new Stub(respond);
        var http = new HttpClient(stub) { BaseAddress = new Uri("https://brasilapi.test/") };
        var registry = new BrasilApiCompanyRegistry(http, new MemoryCache(new MemoryCacheOptions()), new CompanyRegistryOptions { Enabled = enabled }, NullLogger<BrasilApiCompanyRegistry>.Instance);
        return (registry, stub);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    [Fact]
    public async Task A_registered_company_is_mapped_to_company_fields_only()
    {
        var (registry, stub) = Registry(r =>
        {
            Assert.Equal("/api/cnpj/v1/11444777000161", r.RequestUri!.AbsolutePath); // punctuation removed
            return Json(HttpStatusCode.OK, Found);
        });

        var lookup = await registry.LookupAsync("11.444.777/0001-61", TestContext.Current.CancellationToken);

        Assert.Equal(CompanyLookupResult.Found, lookup.Result);
        var c = lookup.Company!;
        Assert.Equal(("EMPRESA EXEMPLO LTDA", "EXEMPLO", "ATIVA"), (c.Name, c.TradeName, c.Status));
        Assert.Equal(("AVENIDA DAS NACOES", "100", null, "CENTRO", "01000000", "SAO PAULO", "SP"), (c.Street, c.Number, c.Complement, c.District, c.PostalCode, c.City, c.State));
        Assert.Equal("1130000000", c.Phone);
        Assert.Equal("3550308", c.MunicipalityCode); // IBGE, not the SIAFI "codigo_municipio" (ADR-0032)

        await registry.LookupAsync("11444777000161", TestContext.Current.CancellationToken);
        Assert.Equal(1, stub.Calls); // cached
    }

    [Fact]
    public async Task An_unregistered_CNPJ_is_not_found()
    {
        var (registry, _) = Registry(_ => Json(HttpStatusCode.NotFound, """{"type":"not_found"}"""));
        Assert.Equal(CompanyLookupResult.NotFound, (await registry.LookupAsync("12ABC345000188", TestContext.Current.CancellationToken)).Result);
    }

    [Fact]
    public async Task Service_errors_and_timeouts_are_unavailable_and_never_cached()
    {
        var failures = 0;
        var (registry, stub) = Registry(_ => ++failures == 1 ? Json(HttpStatusCode.BadGateway, "{}") : throw new TaskCanceledException("timeout"));
        Assert.Equal(CompanyLookupResult.Unavailable, (await registry.LookupAsync("11444777000161", TestContext.Current.CancellationToken)).Result);
        Assert.Equal(CompanyLookupResult.Unavailable, (await registry.LookupAsync("11444777000161", TestContext.Current.CancellationToken)).Result);
        Assert.Equal(2, stub.Calls);
    }

    [Fact]
    public async Task A_disabled_registry_never_calls_out()
    {
        var (registry, stub) = Registry(_ => Json(HttpStatusCode.OK, Found), enabled: false);
        Assert.Equal(CompanyLookupResult.Disabled, (await registry.LookupAsync("11444777000161", TestContext.Current.CancellationToken)).Result);
        Assert.Equal(0, stub.Calls);
    }
}
