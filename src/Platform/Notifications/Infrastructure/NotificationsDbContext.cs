using System.Text.Json;
using LegalDesk.Platform.Notifications.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LegalDesk.Platform.Notifications.Infrastructure;

/// <summary>The Notifications module's tables inside one Tenant schema. Never call HasDefaultSchema here (ADR-0026).</summary>
public class NotificationsDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationPreference> Preferences => Set<NotificationPreference>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var notification = modelBuilder.Entity<Notification>();
        notification.ToTable(this.PortableTable("notification"));
        notification.Property(n => n.Id).ValueGeneratedNever();
        notification.Property(n => n.Recipient).HasMaxLength(Notification.RecipientMaxLength);
        notification.Property(n => n.Kind).HasMaxLength(Notification.KindMaxLength);
        notification.Property(n => n.Link).HasMaxLength(Notification.LinkMaxLength);
        notification.JsonColumn(n => n.Values, this, "notice_values")
            .HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null) ?? new Dictionary<string, string>(),
                new ValueComparer<Dictionary<string, string>>((a, b) => a!.Count == b!.Count && !a.Except(b).Any(), v => v.Count, v => new Dictionary<string, string>(v)));
        notification.HasIndex(n => new { n.Recipient, n.CreatedAt }); // the bell: newest first, and the unread count
        notification.HasIndex(n => n.CreatedAt); // clean-up after 90 days; the e-mail outbox

        var preference = modelBuilder.Entity<NotificationPreference>();
        preference.ToTable(this.PortableTable("notification_preference"));
        preference.HasKey(p => new { p.Recipient, p.Kind });
        preference.Property(p => p.Recipient).HasMaxLength(Notification.RecipientMaxLength);
        preference.Property(p => p.Kind).HasMaxLength(Notification.KindMaxLength);
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleNotificationsDbContext(DbContextOptions options) : NotificationsDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class NotificationsDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<NotificationsDbContext>(NotificationsModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleNotificationsDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleNotificationsDbContext>(NotificationsModule.Name, DatabaseProvider.Oracle);
