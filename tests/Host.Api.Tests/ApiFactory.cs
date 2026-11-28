using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LegalDesk.Host.Api.Tests;

public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:LegalDesk", connectionString);
        builder.UseSetting("Identity:Authority", "http://keycloak.invalid/realms/legaldesk");
        builder.UseSetting("Identity:RequireHttpsMetadata", "false");
    }
}
