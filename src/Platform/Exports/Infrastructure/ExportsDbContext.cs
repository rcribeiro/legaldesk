using LegalDesk.Platform.Exports.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Exports.Infrastructure;

/// <summary>The Exports module's tables inside one Tenant schema. Never call HasDefaultSchema here (ADR-0026).</summary>
public class ExportsDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Export> Exports => Set<Export>();

    public DbSet<ExportDownload> Downloads => Set<ExportDownload>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var export = modelBuilder.Entity<Export>();
        export.ToTable(this.PortableTable("export"), t =>
        {
            t.HasAllowedValues<ExportState>(this, "state");
            t.HasAllowedValues<ExportMode>(this, "export_mode");
        });
        export.Property(e => e.Id).ValueGeneratedNever();
        export.Property(e => e.ListKey).HasMaxLength(Export.ListKeyMaxLength);
        export.Property(e => e.Query).HasPortableName(this, "list_query").HasMaxLength(Export.QueryMaxLength);
        export.Property(e => e.FilterLabels).HasMaxLength(Export.FilterLabelsMaxLength);
        export.Property(e => e.Format).HasMaxLength(10);
        export.Property(e => e.Language).HasMaxLength(Export.LanguageMaxLength);
        export.Property(e => e.Mode).HasPortableName(this, "export_mode").HasConversion<string>().HasMaxLength(20);
        export.Property(e => e.State).HasConversion<string>().HasMaxLength(20);
        export.Property(e => e.RequestedBy).HasMaxLength(200);
        export.Property(e => e.CanceledBy).HasMaxLength(200);
        export.Property(e => e.FileKey).HasMaxLength(400);
        export.Property(e => e.FileName).HasMaxLength(Export.FileNameMaxLength);
        export.Property(e => e.ErrorCode).HasMaxLength(Export.CodeMaxLength);
        export.Property(e => e.DownloadTokenHash).HasMaxLength(64);
        export.Property(e => e.DownloadTokenFor).HasMaxLength(200);
        export.Property(e => e.Version).IsConcurrencyToken();
        export.HasIndex(e => new { e.RequestedBy, e.RequestedAt }); // My Exports, newest first; the per-User limit
        export.HasIndex(e => new { e.State, e.ExpiresAt }); // the clean-up job: Ready files past their retention
        export.HasIndex(e => new { e.State, e.FilesCleared }); // the clean-up job: parts left by Failed or Canceled Exports
        export.HasIndex(e => new { e.NotifiedAt, e.FinishedAt }); // the notifier: ended Exports not yet announced
        export.HasIndex(e => e.RequestedAt); // Administração › Exportações; records past 5 years

        var download = modelBuilder.Entity<ExportDownload>();
        download.ToTable(this.PortableTable("export_download"), t => t.HasAllowedValues<ExportDownloadVia>(this, "via"));
        download.Property(d => d.Via).HasConversion<string>().HasMaxLength(20);
        download.Property(d => d.Id).ValueGeneratedNever();
        download.Property(d => d.DownloadedBy).HasMaxLength(200);
        download.HasIndex(d => d.ExportId);
        download.HasOne<Export>().WithMany().HasForeignKey(d => d.ExportId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleExportsDbContext(DbContextOptions options) : ExportsDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class ExportsDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<ExportsDbContext>(ExportsModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleExportsDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleExportsDbContext>(ExportsModule.Name, DatabaseProvider.Oracle);
