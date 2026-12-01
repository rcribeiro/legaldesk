using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Messaging.Infrastructure;

/// <summary>The outbox table inside one Tenant schema (ADR-0041 §3): this module owns its migrations; publishers map it without them.</summary>
public class MessagingDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<OutboxMessage> Messages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.MapOutbox(this, ownsTable: true);
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleMessagingDbContext(DbContextOptions options) : MessagingDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class MessagingDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<MessagingDbContext>(MessagingModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleMessagingDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleMessagingDbContext>(MessagingModule.Name, DatabaseProvider.Oracle);
