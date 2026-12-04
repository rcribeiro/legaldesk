using System.Text.Json;
using LegalDesk.Platform.Configuration.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LegalDesk.Platform.Configuration.Infrastructure;

/// <summary>
/// The Configuration module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the session (search_path / CURRENT_SCHEMA, ADR-0026).
/// </summary>
public class ConfigurationDbContext(DbContextOptions options) : DbContext(options)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public DbSet<ConfigurationVersion> Versions => Set<ConfigurationVersion>();

    /// <summary>The audit of Tenant Settings: one row per setting a published version changed (ADR-0044).</summary>
    public DbSet<TenantSettingChange> SettingChanges => Set<TenantSettingChange>();

    public DbSet<UserPreference> UserPreferences => Set<UserPreference>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var version = modelBuilder.Entity<ConfigurationVersion>();
        version.ToTable(this.PortableTable("configuration_version"));
        version.HasKey(v => v.Id);
        version.Property(v => v.Status).HasConversion<string>().HasMaxLength(20);
        version.JsonColumn(v => v.Document, this, "document").HasConversion(
            d => JsonSerializer.Serialize(d, Json),
            s => JsonSerializer.Deserialize<ConfigurationDocument>(s, Json) ?? ConfigurationDocument.Empty,
            new ValueComparer<ConfigurationDocument>(
                (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
                d => JsonSerializer.Serialize(d, Json).GetHashCode(StringComparison.Ordinal),
                d => JsonSerializer.Deserialize<ConfigurationDocument>(JsonSerializer.Serialize(d, Json), Json)!));
        version.Property(v => v.Number).HasPortableName(this, "version_number");
        version.Property(v => v.Comment).HasPortableName(this, "publish_comment");
        version.Property(v => v.CurrentSlot).HasMaxLength(20);
        version.Property(v => v.Revision).IsConcurrencyToken();
        version.Property(v => v.CreatedBy).HasMaxLength(200);
        version.Property(v => v.UpdatedBy).HasMaxLength(200);
        version.Property(v => v.PublishedBy).HasMaxLength(200);
        version.Property(v => v.Comment).HasMaxLength(500);

        // At most one draft and one published version per Tenant; numbers never repeat. Both columns are null for
        // the rows the rule does not cover, and both databases allow many nulls in a unique index.
        version.HasIndex(v => v.CurrentSlot).IsUnique();
        version.HasIndex(v => v.Number).IsUnique();

        var change = modelBuilder.Entity<TenantSettingChange>();
        change.ToTable(this.PortableTable("tenant_setting_change"));
        change.HasKey(c => c.Id);
        change.Property(c => c.Id).ValueGeneratedNever();
        change.Property(c => c.VersionNumber).HasPortableName(this, "version_number");
        change.Property(c => c.Key).HasPortableName(this, "setting_key").HasMaxLength(100);
        change.Property(c => c.OldValue).HasMaxLength(2000);
        change.Property(c => c.NewValue).HasMaxLength(2000);
        change.Property(c => c.ChangedBy).HasMaxLength(200);
        change.Property(c => c.Source).HasMaxLength(TenantSettingChange.SourceMaxLength);
        change.HasIndex(c => c.VersionNumber);
        change.HasIndex(c => new { c.Key, c.VersionNumber }); // a Setting's latest change, for the Workflow Template preview (ADR-0059)

        var preference = modelBuilder.Entity<UserPreference>();
        preference.ToTable(this.PortableTable("user_preference"));
        preference.HasKey(p => new { p.UserName, p.Name });
        preference.Property(p => p.UserName).HasMaxLength(200);
        preference.Property(p => p.Name).HasPortableName(this, "preference_name").HasMaxLength(UserPreferenceService.MaxNameLength);
        preference.Property(p => p.Value).HasPortableName(this, "preference_value").HasMaxLength(UserPreferenceService.MaxValueLength);

        WorkflowTemplates.WorkflowTemplateModel.Configure(modelBuilder, this);
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleConfigurationDbContext(DbContextOptions options) : ConfigurationDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class ConfigurationDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<ConfigurationDbContext>(ConfigurationModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleConfigurationDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleConfigurationDbContext>(ConfigurationModule.Name, DatabaseProvider.Oracle);
