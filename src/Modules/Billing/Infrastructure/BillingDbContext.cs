using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// The Billing module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the session (search_path / CURRENT_SCHEMA, ADR-0026).
/// </summary>
public class BillingDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<FeeType> FeeTypes => Set<FeeType>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var feeType = modelBuilder.Entity<FeeType>();
        feeType.ToTable(this.PortableTable("fee_type"), t => t.HasAllowedValues<BillingMethod>(this, "method"));
        feeType.Property(t => t.Id).ValueGeneratedNever();
        feeType.Property(t => t.Code).HasMaxLength(FeeType.CodeMaxLength);
        feeType.HasIndex(t => t.Code).IsUnique();
        feeType.Property(t => t.Name).HasMaxLength(FeeType.NameMaxLength);
        feeType.Property(t => t.NameEn).HasMaxLength(FeeType.NameMaxLength);
        feeType.Property(t => t.NameEs).HasMaxLength(FeeType.NameMaxLength);
        feeType.Property(t => t.NameSearch).HasMaxLength(FeeType.NameMaxLength);
        feeType.HasIndex(t => t.NameSearch);
        feeType.Property(t => t.Method).HasConversion<string>().HasMaxLength(30);
        feeType.Property(t => t.CreatedBy).HasMaxLength(200);
        feeType.Property(t => t.UpdatedBy).HasMaxLength(200);
        feeType.Property(t => t.LegacySource).HasMaxLength(60);
        feeType.Property(t => t.LegacyId).HasMaxLength(100);
        feeType.HasIndex(t => new { t.LegacySource, t.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        feeType.Property(t => t.Version).IsConcurrencyToken();
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleBillingDbContext(DbContextOptions options) : BillingDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class BillingDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<BillingDbContext>(BillingModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleBillingDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleBillingDbContext>(BillingModule.Name, DatabaseProvider.Oracle);
