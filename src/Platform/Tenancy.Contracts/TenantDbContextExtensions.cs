using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LegalDesk.Platform.Tenancy.Contracts;

public static class TenantDbContextExtensions
{
    public const string ConnectionStringName = "LegalDesk";

    /// <summary>
    /// Points a context at one Tenant schema. Tables are created unqualified and land in the schema through
    /// search_path, so generated migrations never hard-code a schema and can be applied to every Tenant.
    /// </summary>
    public static DbContextOptionsBuilder UseTenantSchema(
        this DbContextOptionsBuilder options, string connectionString, string schemaName, string module)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = schemaName };
        options
            .UseNpgsql(builder.ConnectionString, npgsql => npgsql.MigrationsHistoryTable($"__ef_migrations_{module}", schemaName))
            .UseSnakeCaseNamingConvention();
        return options;
    }

    /// <summary>Registers a module's DbContext for the current Tenant, and its migrator for every Tenant.</summary>
    public static IServiceCollection AddTenantDbContext<TContext>(this IServiceCollection services, string module)
        where TContext : DbContext
    {
        services.AddDbContext<TContext>((sp, options) =>
        {
            var tenant = sp.GetRequiredService<ITenantContext>();
            options.UseTenantSchema(GetConnectionString(sp.GetRequiredService<IConfiguration>()), tenant.SchemaName, module);
        });
        services.AddSingleton<ITenantSchemaMigrator>(sp =>
            new TenantSchemaMigrator<TContext>(module, GetConnectionString(sp.GetRequiredService<IConfiguration>())));
        return services;
    }

    public static string GetConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString(ConnectionStringName)
        ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");

    internal static TContext Create<TContext>(DbContextOptions<TContext> options)
        where TContext : DbContext =>
        (TContext)Activator.CreateInstance(typeof(TContext), options)!;
}

internal sealed class TenantSchemaMigrator<TContext>(string module, string connectionString) : ITenantSchemaMigrator
    where TContext : DbContext
{
    public string Module => module;

    public async Task MigrateAsync(string schemaName, CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<TContext>();
        options.UseTenantSchema(connectionString, schemaName, module);
        await using var context = TenantDbContextExtensions.Create(options.Options);
        await context.Database.MigrateAsync(cancellationToken);
    }
}

/// <summary>Base for each module's design-time factory, so `dotnet ef migrations add` works without a host.</summary>
public abstract class TenantDbContextDesignTimeFactory<TContext>(string module) : IDesignTimeDbContextFactory<TContext>
    where TContext : DbContext
{
    public TContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TContext>();
        options.UseTenantSchema("Host=localhost;Database=legaldesk_design_time", "tenant_design_time", module);
        return TenantDbContextExtensions.Create(options.Options);
    }
}
