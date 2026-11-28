using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LegalDesk.Platform.Tenancy.Infrastructure;

/// <summary>The Tenant catalog, in the shared 'platform' schema. Tenant data never lives here.</summary>
public class TenancyDbContext(DbContextOptions options) : DbContext(options)
{
    public const string Schema = "platform";
    public const string HistoryTable = "__ef_migrations_tenancy";

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public static void Configure(DbContextOptionsBuilder options, DatabaseProvider provider, string connectionString)
    {
        if (provider == DatabaseProvider.Oracle)
        {
            options
                .UseOracle(connectionString, oracle => oracle
                    .MigrationsHistoryTable(HistoryTable.ToUpperInvariant(), Schema.ToUpperInvariant())
                    .UseOracleSQLCompatibility(OracleSQLCompatibility.DatabaseVersion19))
                .UseUpperSnakeCaseNamingConvention();
        }
        else
        {
            options
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(HistoryTable, Schema))
                .UseSnakeCaseNamingConvention();
        }
    }

    /// <summary>Creates the catalog for the configured provider: the Oracle subclass carries the Oracle migrations.</summary>
    public static TenancyDbContext Create(DatabaseProvider provider, string connectionString)
    {
        var options = new DbContextOptionsBuilder(provider == DatabaseProvider.Oracle ? new DbContextOptions<OracleTenancyDbContext>() : new DbContextOptions<TenancyDbContext>());
        Configure(options, provider, connectionString);
        return provider == DatabaseProvider.Oracle ? new OracleTenancyDbContext(options.Options) : new TenancyDbContext(options.Options);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(this.IsOracle() ? Schema.ToUpperInvariant() : Schema);
        modelBuilder.Entity<Tenant>(tenant =>
        {
            tenant.ToTable(this.PortableTable("tenant"));
            tenant.HasKey(t => t.Id);
            tenant.Property(t => t.Slug).HasMaxLength(41);
            tenant.HasIndex(t => t.Slug).IsUnique();
            tenant.Property(t => t.Name).HasMaxLength(200);
            tenant.Property(t => t.SchemaName).HasMaxLength(48);
            tenant.HasIndex(t => t.SchemaName).IsUnique();
        });
    }
}

/// <summary>The same catalog on Oracle; it exists so EF keeps the Oracle migrations apart.</summary>
public sealed class OracleTenancyDbContext(DbContextOptions options) : TenancyDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL catalog at design time.</summary>
public sealed class TenancyDbContextDesignTimeFactory : IDesignTimeDbContextFactory<TenancyDbContext>
{
    public TenancyDbContext CreateDbContext(string[] args) =>
        TenancyDbContext.Create(DatabaseProvider.PostgreSql, "Host=localhost;Database=legaldesk_design_time");
}

/// <summary>Lets `dotnet ef` create the Oracle catalog at design time.</summary>
public sealed class OracleTenancyDbContextDesignTimeFactory : IDesignTimeDbContextFactory<OracleTenancyDbContext>
{
    public OracleTenancyDbContext CreateDbContext(string[] args) =>
        (OracleTenancyDbContext)TenancyDbContext.Create(DatabaseProvider.Oracle, "User Id=design_time;Password=design_time;Data Source=localhost/FREEPDB1");
}
