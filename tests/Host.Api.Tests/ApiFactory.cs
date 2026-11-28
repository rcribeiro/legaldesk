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

        });
    }
}
