using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

public sealed class ApiFactory(DatabaseFixture database) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:LegalDesk", database.ConnectionString);
        builder.UseSetting("Database:Provider", database.Provider.ToString());
        builder.UseSetting("Identity:Authority", "http://keycloak.invalid/realms/legaldesk");
        builder.UseSetting("Identity:RequireHttpsMetadata", "false");
        builder.UseSetting("Indicators:Bcb:Enabled", "false"); // tests never call the Banco Central; IndicatorsApiTests turns it on against a fake
        builder.ConfigureTestServices(services =>
        {
            services
                .AddAuthentication(o =>
                {
                    o.DefaultAuthenticateScheme = TestSignIn.SchemeName;
                    o.DefaultChallengeScheme = TestSignIn.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestSignIn>(TestSignIn.SchemeName, _ => { });
            services.AddScoped<LegalDesk.Platform.Storage.Contracts.IFileStore, InMemoryFileStore>();
            services.AddSingleton<IStartupFilter, QueryBudgets.Middleware>(); // [QueryBudget] tests measure their requests

        });
    }
}
