using System.Text.Json;
using LegalDesk.Platform.Dashboard.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LegalDesk.Platform.Dashboard.Infrastructure;

/// <summary>The Home Dashboard layouts inside one Tenant schema. Never call HasDefaultSchema here (ADR-0026).</summary>
public class DashboardDbContext(DbContextOptions options) : DbContext(options)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public DbSet<HomeDashboardLayout> Layouts => Set<HomeDashboardLayout>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var layout = modelBuilder.Entity<HomeDashboardLayout>();
        layout.ToTable(this.PortableTable("home_dashboard_layout"));
        layout.HasKey(l => l.Id);
        layout.Property(l => l.Id).ValueGeneratedNever();
        layout.Property(l => l.UserLogin).HasMaxLength(200);
        layout.HasIndex(l => new { l.UserLogin, l.ProfileId }).IsUnique();
        layout.JsonColumn(l => l.Widgets, this, "widgets").HasConversion(
            w => JsonSerializer.Serialize(w, Json),
            s => JsonSerializer.Deserialize<List<LayoutWidget>>(s, Json) ?? new List<LayoutWidget>(),
            new ValueComparer<List<LayoutWidget>>(
                (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
                w => JsonSerializer.Serialize(w, Json).GetHashCode(StringComparison.Ordinal),
                w => JsonSerializer.Deserialize<List<LayoutWidget>>(JsonSerializer.Serialize(w, Json), Json)!));
        layout.Property(l => l.Version).IsConcurrencyToken();
        layout.Property(l => l.CreatedBy).HasMaxLength(200);
        layout.Property(l => l.UpdatedBy).HasMaxLength(200);
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleDashboardDbContext(DbContextOptions options) : DashboardDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class DashboardDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<DashboardDbContext>(DashboardModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleDashboardDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleDashboardDbContext>(DashboardModule.Name, DatabaseProvider.Oracle);
