using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Contracts.Expressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:LegalDesk", connectionString);
        builder.UseSetting("Identity:Authority", "http://keycloak.invalid/realms/legaldesk");
        builder.UseSetting("Identity:RequireHttpsMetadata", "false");
        builder.ConfigureTestServices(services =>
        {
            services
                .AddAuthentication(o =>
                {
                    o.DefaultAuthenticateScheme = TestSignIn.SchemeName;
                    o.DefaultChallengeScheme = TestSignIn.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestSignIn>(TestSignIn.SchemeName, _ => { });

            // A configurable entity for the configuration tests, until the golden module registers Client and Matter.
            services.AddSingleton<IConfigurableEntity, TestMatterEntity>();
        });
    }
}

internal sealed class TestMatterEntity : IConfigurableEntity
{
    public string Name => "matter";

    public LocalizedText Label => new("Caso", "Matter", "Asunto");

    public IReadOnlyList<ExpressionField> StandardFields { get; } =
    [
        new("title", ExpressionType.Text),
        new("status", ExpressionType.Text),
        new("claimValue", ExpressionType.Money),
        new("openingDate", ExpressionType.Date),
    ];
}
