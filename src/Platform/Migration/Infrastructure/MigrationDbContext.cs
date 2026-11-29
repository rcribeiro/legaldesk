using LegalDesk.Platform.Migration.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Migration.Infrastructure;

/// <summary>
/// The Legacy Archive (ADR-0029) and the Migration Runs with their sign-offs (ADR-0028) inside one Tenant schema. Never call HasDefaultSchema here: the Tenant schema comes from
/// the session (ADR-0026). Generate migrations with <c>--namespace LegalDesk.LegacyArchiveMigrations</c> (and <c>.Oracle</c>):
/// inside <c>LegalDesk.Platform.*</c> the <c>LegalDesk.Platform.Migration</c> namespace hides EF's <c>Migration</c> base class.
/// </summary>
public class MigrationDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<LegacyArchiveRow> ArchiveRows => Set<LegacyArchiveRow>();
    public DbSet<MigrationRun> Runs => Set<MigrationRun>();
    public DbSet<MigrationReportAcceptance> Acceptances => Set<MigrationReportAcceptance>();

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

        var run = modelBuilder.Entity<MigrationRun>();
        run.ToTable(this.PortableTable("migration_run"));
        run.HasKey(r => r.Id);
        run.Property(r => r.Id).ValueGeneratedNever();
        run.Property(r => r.Kind).HasMaxLength(20);
        run.JsonColumn(r => r.Summary, this, "summary");
        run.HasIndex(r => r.StartedAt);

        var acceptance = modelBuilder.Entity<MigrationReportAcceptance>();
        acceptance.ToTable(this.PortableTable("migration_report_acceptance"));
        acceptance.HasKey(a => a.Id);
        acceptance.Property(a => a.Id).ValueGeneratedNever();
        acceptance.Property(a => a.AcceptedBy).HasMaxLength(200);
        acceptance.Property(a => a.SignerName).HasMaxLength(200);
        acceptance.Property(a => a.SignerRole).HasMaxLength(200);
        acceptance.Property(a => a.Note).HasMaxLength(2000);
        acceptance.HasIndex(a => a.RunId).IsUnique(); // one sign-off per run, never replaced
        acceptance.HasOne<MigrationRun>().WithMany().HasForeignKey(a => a.RunId).OnDelete(DeleteBehavior.Restrict);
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
