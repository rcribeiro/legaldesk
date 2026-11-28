using System.Text.Json;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LegalDesk.Platform.Configuration.Infrastructure;

/// <summary>
/// The Configuration module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the connection's search_path.
/// </summary>
public sealed class ConfigurationDbContext(DbContextOptions<ConfigurationDbContext> options) : DbContext(options)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public DbSet<ConfigurationVersion> Versions => Set<ConfigurationVersion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var version = modelBuilder.Entity<ConfigurationVersion>();
        version.ToTable("configuration_version");
        version.HasKey(v => v.Id);
        version.Property(v => v.Status).HasConversion<string>().HasMaxLength(20);
        version.Property(v => v.Document)
            .HasColumnType("jsonb")
            .HasConversion(
                d => JsonSerializer.Serialize(d, Json),
                s => JsonSerializer.Deserialize<ConfigurationDocument>(s, Json) ?? ConfigurationDocument.Empty,
                new ValueComparer<ConfigurationDocument>(
                    (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
                    d => JsonSerializer.Serialize(d, Json).GetHashCode(StringComparison.Ordinal),
                    d => JsonSerializer.Deserialize<ConfigurationDocument>(JsonSerializer.Serialize(d, Json), Json)!));
        version.Property(v => v.Revision).IsConcurrencyToken();
        version.Property(v => v.CreatedBy).HasMaxLength(200);
        version.Property(v => v.UpdatedBy).HasMaxLength(200);
        version.Property(v => v.PublishedBy).HasMaxLength(200);
        version.Property(v => v.Comment).HasMaxLength(500);

        // At most one draft and one published version per Tenant; numbers never repeat.
        version.HasIndex(v => v.Status).IsUnique().HasFilter("status IN ('Draft', 'Published')").HasDatabaseName("ux_configuration_version_current");
        version.HasIndex(v => v.Number).IsUnique().HasFilter("number IS NOT NULL");
    }
}

/// <summary>Lets `dotnet ef` create the context at design time.</summary>
public sealed class ConfigurationDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<ConfigurationDbContext>(ConfigurationModule.Name);
