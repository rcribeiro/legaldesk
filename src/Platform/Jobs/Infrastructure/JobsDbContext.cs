using LegalDesk.Platform.Jobs.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Jobs.Infrastructure;

/// <summary>The Jobs module's tables inside one Tenant schema. Never call HasDefaultSchema here (ADR-0026).</summary>
public class JobsDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<WorkerBeat> WorkerBeats => Set<WorkerBeat>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var job = modelBuilder.Entity<Job>();
        job.ToTable(this.PortableTable("worker_job"), t => t.HasAllowedValues<JobState>(this, "state"));
        job.Property(j => j.Id).ValueGeneratedNever();
        job.Property(j => j.Kind).HasMaxLength(Job.KindMaxLength);
        job.Property(j => j.RequestedBy).HasMaxLength(200);
        job.Property(j => j.State).HasConversion<string>().HasMaxLength(20);
        job.Property(j => j.LeaseOwner).HasMaxLength(200);
        job.Property(j => j.ErrorCode).HasMaxLength(Job.CodeMaxLength);
        job.HasIndex(j => new { j.State, j.NextAttemptAt }); // the runner's claim query
        job.HasIndex(j => new { j.Kind, j.State }); // the per-Tenant cap
        job.HasIndex(j => j.SubjectId);
        job.HasIndex(j => new { j.RequestedBy, j.Kind, j.State }); // per-User limits

        var beat = modelBuilder.Entity<WorkerBeat>();
        beat.ToTable(this.PortableTable("worker_heartbeat"));
        beat.Property(b => b.Id).ValueGeneratedNever();
        beat.Property(b => b.Worker).HasMaxLength(WorkerBeat.WorkerMaxLength);
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleJobsDbContext(DbContextOptions options) : JobsDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class JobsDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<JobsDbContext>(JobsModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleJobsDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleJobsDbContext>(JobsModule.Name, DatabaseProvider.Oracle);
