using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LegalDesk.Platform.Tenancy.Infrastructure;

/// <summary>The Tenant catalog, in the shared 'platform' schema. Tenant data never lives here.</summary>
public sealed class TenancyDbContext(DbContextOptions<TenancyDbContext> options) : DbContext(options)
{
    public const string Schema = "platform";
    public const string HistoryTable = "__ef_migrations_tenancy";

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(HistoryTable, Schema))
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<Tenant>(tenant =>
        {
            tenant.ToTable("tenant");
            tenant.HasKey(t => t.Id);
            tenant.Property(t => t.Slug).HasMaxLength(41);
            tenant.HasIndex(t => t.Slug).IsUnique();
            tenant.Property(t => t.Name).HasMaxLength(200);
            tenant.Property(t => t.SchemaName).HasMaxLength(48);
            tenant.HasIndex(t => t.SchemaName).IsUnique();
        });
    }
}

/// <summary>Lets `dotnet ef` create the context at design time.</summary>
public sealed class TenancyDbContextDesignTimeFactory : IDesignTimeDbContextFactory<TenancyDbContext>
{
    public TenancyDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<TenancyDbContext>();
        TenancyDbContext.Configure(options, "Host=localhost;Database=legaldesk_design_time");
        return new TenancyDbContext(options.Options);
    }
}
