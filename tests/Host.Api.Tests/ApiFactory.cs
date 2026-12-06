using LegalDesk.TestSupport;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

public sealed class ApiFactory(DatabaseFixture database) : WebApplicationFactory<Program>
{
    /// <summary>
    /// Provision Tenants with every module's real EF migrations, as production does. Off by default: Tenants get the recorded
    /// statements of those migrations replayed (<see cref="ReplayedTenantSchemaMigrator"/>), the same schema at a fraction of
    /// the cost. Tests of migrations themselves turn it on.
    /// </summary>
    public bool RealMigrations { get; init; }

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
            // LEGALDESK_TEST_REAL_MIGRATIONS=1 provisions every test's Tenant with the real migrations (to compare or bisect).
            if (!RealMigrations && Environment.GetEnvironmentVariable("LEGALDESK_TEST_REAL_MIGRATIONS") != "1")
            {
                ReplayedTenantMigrations.Use(services);
            }

        });
    }
}
