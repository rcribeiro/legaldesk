using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>The database the platform runs on (ADR-0026). PostgreSQL by default; Oracle 19c and 23ai supported.</summary>
public enum DatabaseProvider
{
    PostgreSql,
    Oracle,
}

public static class TenantDbContextExtensions
{
    public const string ConnectionStringName = "LegalDesk";

    /// <summary><c>Database:Provider</c> in configuration: <c>PostgreSql</c> (default) or <c>Oracle</c>.</summary>
    public static DatabaseProvider GetDatabaseProvider(IConfiguration configuration) =>
        Enum.TryParse<DatabaseProvider>(configuration["Database:Provider"], ignoreCase: true, out var provider) ? provider : DatabaseProvider.PostgreSql;

    /// <summary>
    /// The schema's real name: as given on PostgreSQL (lower case), upper case on Oracle, where a schema is a user and
    /// unquoted names are upper case.
    /// </summary>
    public static string SchemaName(DatabaseProvider provider, string schema) =>
        provider == DatabaseProvider.Oracle ? schema.ToUpperInvariant() : schema;

    /// <summary>
    /// Points a context at one schema. Tables are created unqualified and land in the schema through the session
    /// (search_path on PostgreSQL, CURRENT_SCHEMA on Oracle), so migrations never hard-code a schema and apply to every
    /// Tenant. Oracle runs in 19c compatibility so the same SQL works on 19c and 23ai (ADR-0026).
    /// </summary>
    public static DbContextOptionsBuilder UseTenantSchema(
        this DbContextOptionsBuilder options, TenantDatabase database, string schemaName, string module)
    {
        var history = $"__ef_migrations_{module}";
        if (database.Provider == DatabaseProvider.Oracle)
        {
            var schema = SchemaName(database.Provider, schemaName);
            options
                .UseOracle(database.ConnectionString, oracle => oracle
                    .MigrationsHistoryTable(history.ToUpperInvariant(), schema)
                    .UseOracleSQLCompatibility(OracleSQLCompatibility.DatabaseVersion19))
                .UseUpperSnakeCaseNamingConvention()
                .ReplaceService<IMigrationsSqlGenerator, OracleCheckConstraintsSqlGenerator>()
                .AddInterceptors(new OracleCurrentSchema(schema));
        }
        else
        {
            // The shared pool (TenantDatabase); the schema is set per open, never in the connection string.
            options
                .UseNpgsql(database.Postgres, npgsql => npgsql.MigrationsHistoryTable(history, schemaName))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(new PostgresSearchPath(schemaName));
        }
        options.AddInterceptors(VersionIncrement.Instance);
        return options;
    }

    /// <summary>
    /// Registers a module's DbContext for the current Tenant, and its migrator for every Tenant. <typeparamref name="TOracle"/>
    /// is the module's Oracle subclass, which only exists so EF keeps a separate Oracle migrations set.
    /// </summary>
    public static IServiceCollection AddTenantDbContext<TContext, TOracle>(this IServiceCollection services, string module)
        where TContext : DbContext
        where TOracle : TContext
    {
        // A factory rather than AddDbContext: the concrete type depends on the provider (the Oracle subclass carries
        // the Oracle migrations).
        services.AddTenantDatabase();
        services.AddScoped<TContext>(sp =>
        {
            var database = sp.GetRequiredService<TenantDatabase>();
            var provider = database.Provider;
            var options = new DbContextOptionsBuilder(provider == DatabaseProvider.Oracle ? new DbContextOptions<TOracle>() : new DbContextOptions<TContext>());
            options.UseTenantSchema(database, sp.GetRequiredService<ITenantContext>().SchemaName, module);
            return provider == DatabaseProvider.Oracle
                ? (TContext)Activator.CreateInstance(typeof(TOracle), options.Options)!
                : (TContext)Activator.CreateInstance(typeof(TContext), options.Options)!;
        });
        services.AddSingleton<ITenantSchemaMigrator>(sp =>
        {
            var configuration = sp.GetRequiredService<IConfiguration>();
            return new TenantSchemaMigrator<TContext, TOracle>(
                module, sp.GetRequiredService<TenantDatabase>(), MigrationCommandTimeout(configuration));
        });
        return services;
    }

    /// <summary>Registers the process's one <see cref="TenantDatabase"/> (one connection pool for every Tenant), once.</summary>
    public static IServiceCollection AddTenantDatabase(this IServiceCollection services)
    {
        services.TryAddSingleton(sp => TenantDatabase.From(sp.GetRequiredService<IConfiguration>()));
        return services;
    }

    /// <summary>The configuration key of <see cref="MigrationCommandTimeout"/>, in minutes.</summary>
    public const string MigrationCommandTimeoutKey = "Database:MigrationCommandTimeoutMinutes";

    /// <summary>
    /// How long one migration statement may run (<c>Database:MigrationCommandTimeoutMinutes</c>, default 30): building an index
    /// or validating a constraint over millions of rows takes minutes, far past the 30-second default. It applies only to the
    /// migrator's own context; the contexts that serve requests keep the provider's default.
    /// </summary>
    public static TimeSpan MigrationCommandTimeout(IConfiguration configuration) =>
        TimeSpan.FromMinutes(int.TryParse(configuration[MigrationCommandTimeoutKey], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var minutes) && minutes > 0
            ? minutes
            : 30);

    public static string GetConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString(ConnectionStringName)
        ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");

    /// <summary>True when the context runs on Oracle (for the few provider-specific mappings, e.g. JSON columns).</summary>
    public static bool IsOracle(this DbContext context) => context.Database.ProviderName?.Contains("Oracle", StringComparison.Ordinal) == true;
}

internal sealed class TenantSchemaMigrator<TContext, TOracle>(string module, TenantDatabase database, TimeSpan commandTimeout)
    : ITenantSchemaMigrator
    where TContext : DbContext
    where TOracle : TContext
{
    public string Module => module;

    public Type ContextType => typeof(TContext);

    public async Task MigrateAsync(string schemaName, CancellationToken cancellationToken)
    {
        await using var context = Create(schemaName);
        context.Database.SetCommandTimeout(commandTimeout); // this context only migrates; request contexts are untouched
        await context.Database.MigrateAsync(cancellationToken);
    }

    public async Task AfterAllModulesAsync(string schemaName, CancellationToken cancellationToken)
    {
        if (!typeof(IAfterTenantMigration).IsAssignableFrom(typeof(TContext)))
        {
            return;
        }

        await using var context = Create(schemaName);
        await ((IAfterTenantMigration)context).AfterTenantMigrationAsync(cancellationToken);
    }

    private DbContext Create(string schemaName)
    {
        var oracle = database.Provider == DatabaseProvider.Oracle;
        var type = oracle ? typeof(TOracle) : typeof(TContext);
        var options = new DbContextOptionsBuilder(oracle ? new DbContextOptions<TOracle>() : new DbContextOptions<TContext>());
        options.UseTenantSchema(database, schemaName, module);
        return (DbContext)Activator.CreateInstance(type, options.Options)!;
    }
}

/// <summary>
/// Base for each module's design-time factories, so `dotnet ef migrations add` works without a host.
/// Use <c>--context &lt;Module&gt;DbContext</c> for PostgreSQL migrations and <c>--context Oracle&lt;Module&gt;DbContext</c>
/// (output folder Infrastructure/Migrations/Oracle) for Oracle ones.
/// </summary>
public abstract class TenantDbContextDesignTimeFactory<TContext>(string module, DatabaseProvider provider = DatabaseProvider.PostgreSql)
    : IDesignTimeDbContextFactory<TContext>
    where TContext : DbContext
{
    public TContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder(new DbContextOptions<TContext>());
        var connectionString = provider == DatabaseProvider.Oracle
            ? "User Id=design_time;Password=design_time;Data Source=localhost/FREEPDB1"
            : "Host=localhost;Database=legaldesk_design_time";
        // Never opened: `dotnet ef` only builds the model and compares snapshots.
        options.UseTenantSchema(new TenantDatabase(provider, connectionString), "tenant_design_time", module);
        return (TContext)Activator.CreateInstance(typeof(TContext), options.Options)!;
    }
}

/// <summary>
/// Points every Oracle connection at the Tenant's schema as it opens, once per context. ODP.NET keeps session state across
/// pool uses, so the schema must be set on every open; EF opens and closes the connection around each query outside a
/// transaction, which made that two round trips per query. The context keeps its connection open instead (the close is
/// suppressed; disposing the context returns the session to the pool), so the ALTER runs once per context, and never relies
/// on what a pooled session was used for before. The cost: a context holds one session from its first query until it is
/// disposed (a request, a Widget's scope, a job's scope), not only while a query runs; size Oracle's <c>Max Pool Size</c>
/// for concurrent requests plus Widget parallelism (6 per dashboard request) plus the worker (ADR-0026, as built).
/// </summary>
internal sealed class OracleCurrentSchema(string schema) : DbConnectionInterceptor
{
    // The schema comes from TenantSchema.ForSlug (only [a-z0-9_]) or a constant, upper-cased.
    private readonly string _sql = $"ALTER SESSION SET CURRENT_SCHEMA = {schema}";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = _sql;
            command.ExecuteNonQuery();
        }
        catch
        {
            // Never keep a session still on its previous borrower's schema: closed, the next query opens (and sets) again.
            connection.Close();
            throw;
        }
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = _sql;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch
        {
            await connection.CloseAsync(); // see ConnectionOpened
            throw;
        }
    }

    // Keep the session (already on the schema) until the context is disposed: EF then sees it open and does not reopen it.
    public override InterceptionResult ConnectionClosing(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
        InterceptionResult.Suppress();

    public override ValueTask<InterceptionResult> ConnectionClosingAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
        ValueTask.FromResult(InterceptionResult.Suppress());
}

/// <summary>
/// An entity with optimistic concurrency that works on PostgreSQL and Oracle (ADR-0026): an integer version, checked on
/// update (map it with <c>IsConcurrencyToken()</c>) and incremented on every save by the platform.
/// </summary>
public interface IVersioned
{
    int Version { get; }

    void IncrementVersion();
}

/// <summary>Increments <see cref="IVersioned.Version"/> on every modified entity before it is saved.</summary>
internal sealed class VersionIncrement : SaveChangesInterceptor
{
    public static readonly VersionIncrement Instance = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Increment(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Increment(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Increment(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<IVersioned>().Where(e => e.State == EntityState.Modified || HasModifiedOwned(e)))
        {
            if (entry.State == EntityState.Unchanged)
            {
                entry.State = EntityState.Modified;
            }

            entry.Entity.IncrementVersion();
        }
    }

    // A change to an owned collection (addresses, payors) also changes the owner's version.
    private static bool HasModifiedOwned(EntityEntry entry) =>
        entry.References.Concat<NavigationEntry>(entry.Collections)
            .Where(n => n.Metadata.TargetEntityType.IsOwned())
            .SelectMany(n => n.CurrentValue is System.Collections.IEnumerable items and not string
                ? items.Cast<object>().Select(i => entry.Context.Entry(i))
                : n.CurrentValue is { } single ? [entry.Context.Entry(single)] : [])
            .Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
}
