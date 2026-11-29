using LegalDesk.Platform.Localities.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Localities.Infrastructure;

/// <summary>
/// The Localities tables inside one Tenant schema (ADR-0032): reference data, one copy per Tenant so other modules' foreign
/// keys stay inside the schema (ADR-0026, ADR-0031). Never call HasDefaultSchema here.
/// </summary>
public class LocalitiesDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<State> States => Set<State>();
    public DbSet<Municipality> Municipalities => Set<Municipality>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var country = modelBuilder.Entity<Country>();
        country.ToTable(this.PortableTable("country"));
        country.HasKey(c => c.IsoCode);
        country.Property(c => c.IsoCode).HasMaxLength(2);
        country.Property(c => c.Name).HasMaxLength(100);

        var state = modelBuilder.Entity<State>();
        state.ToTable(this.PortableTable("state"));
        state.HasKey(s => s.Uf);
        state.Property(s => s.Uf).HasMaxLength(2);
        state.Property(s => s.IbgeCode).HasMaxLength(2);
        state.Property(s => s.Name).HasMaxLength(60);
        state.HasIndex(s => s.IbgeCode).IsUnique();

        var municipality = modelBuilder.Entity<Municipality>();
        municipality.ToTable(this.PortableTable("municipality"));
        municipality.HasKey(m => m.IbgeCode);
        municipality.Property(m => m.IbgeCode).HasMaxLength(7);
        municipality.Property(m => m.Name).HasMaxLength(100);
        municipality.Property(m => m.SearchName).HasMaxLength(100);
        municipality.Property(m => m.Uf).HasMaxLength(2);
        municipality.HasOne<State>().WithMany().HasForeignKey(m => m.Uf).OnDelete(DeleteBehavior.Restrict);
        municipality.HasIndex(m => new { m.Uf, m.SearchName });
        municipality.HasIndex(m => m.SearchName);
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleLocalitiesDbContext(DbContextOptions options) : LocalitiesDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class LocalitiesDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<LocalitiesDbContext>(LocalitiesModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleLocalitiesDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleLocalitiesDbContext>(LocalitiesModule.Name, DatabaseProvider.Oracle);
