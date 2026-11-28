using LegalDesk.Platform.Migration.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Migration.Infrastructure;

/// <summary>
/// The Legacy Archive inside one Tenant schema (ADR-0029). Never call HasDefaultSchema here: the Tenant schema comes from
/// the session (ADR-0026). Generate migrations with <c>--namespace LegalDesk.LegacyArchiveMigrations</c> (and <c>.Oracle</c>):
/// inside <c>LegalDesk.Platform.*</c> the <c>LegalDesk.Platform.Migration</c> namespace hides EF's <c>Migration</c> base class.
/// </summary>
public class MigrationDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<LegacyArchiveRow> ArchiveRows => Set<LegacyArchiveRow>();
    public DbSet<LegacyArchiveRun> ArchiveRuns => Set<LegacyArchiveRun>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var row = modelBuilder.Entity<LegacyArchiveRow>();
        row.ToTable(this.PortableTable("legacy_archive_row"));
        row.HasKey(r => r.Id);
        row.Property(r => r.Id).ValueGeneratedNever();
        row.Property(r => r.SourceSchema).HasMaxLength(128);
        row.Property(r => r.SourceTable).HasMaxLength(128);
        row.Property(r => r.LegacyKey).HasMaxLength(400);
        row.JsonColumn(r => r.Data, this, "row_data");
        row.Property(r => r.RowHash).HasMaxLength(64);
        row.HasIndex(r => new { r.SourceSchema, r.SourceTable, r.LegacyKey }).IsUnique();

        var run = modelBuilder.Entity<LegacyArchiveRun>();
        run.ToTable(this.PortableTable("legacy_archive_run"));
        run.HasKey(r => r.Id);
        run.Property(r => r.Id).ValueGeneratedNever();
        run.JsonColumn(r => r.Summary, this, "summary");
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleMigrationDbContext(DbContextOptions options) : MigrationDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class MigrationDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<MigrationDbContext>(MigrationModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleMigrationDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleMigrationDbContext>(MigrationModule.Name, DatabaseProvider.Oracle);
