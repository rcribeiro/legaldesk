using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.DataIssues.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.DataIssues.Infrastructure;

/// <summary>The Data Issues table inside one Tenant schema. Never call HasDefaultSchema here (ADR-0026).</summary>
public class DataIssuesDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<DataIssue> Issues => Set<DataIssue>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var issue = modelBuilder.Entity<DataIssue>();
        issue.ToTable(this.PortableTable("data_issue"), t => t.HasAllowedValues<DataIssueStatus>(this, "status"));
        issue.HasKey(i => i.Id);
        issue.Property(i => i.Id).ValueGeneratedNever();
        issue.Property(i => i.Entity).HasMaxLength(40);
        issue.Property(i => i.Code).HasMaxLength(60);
        issue.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
        issue.Property(i => i.Origin).HasMaxLength(20);
        issue.Property(i => i.LegacyId).HasMaxLength(400);
        issue.Property(i => i.LegacyValue).HasMaxLength(2000);
        issue.Property(i => i.ClosedBy).HasMaxLength(200);
        issue.Property(i => i.Note).HasMaxLength(2000);
        issue.HasIndex(i => new { i.Entity, i.RecordId, i.Code }).IsUnique();
        issue.HasIndex(i => new { i.Status, i.Entity, i.Code });
        // The list's default order also has an expression index, made by the DataIssueListOrder migration (EF can't model it).
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleDataIssuesDbContext(DbContextOptions options) : DataIssuesDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class DataIssuesDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<DataIssuesDbContext>(DataIssuesModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleDataIssuesDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleDataIssuesDbContext>(DataIssuesModule.Name, DatabaseProvider.Oracle);
