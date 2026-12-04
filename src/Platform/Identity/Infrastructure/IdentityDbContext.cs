using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Identity.Infrastructure;

/// <summary>
/// Profiles, their Permissions, the Tenant's Users and their Profiles, and the history of changes, inside one Tenant schema
/// (ADR-0036). Never call HasDefaultSchema here (ADR-0026).
/// </summary>
public class IdentityDbContext(DbContextOptions options) : DbContext(options), IAfterTenantMigration
{
    public DbSet<Profile> Profiles => Set<Profile>();

    public DbSet<TenantUser> Users => Set<TenantUser>();

    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();

    public DbSet<AccessChange> Changes => Set<AccessChange>();

    public DbSet<AccessGeneration> Generation => Set<AccessGeneration>();

    /// <summary>
    /// Saves, and when the save touches anyone's access (Profiles, Permissions, Users' Profiles, an Active Profile), increments
    /// the Tenant's <see cref="AccessGeneration"/> in the same transaction, so no API instance serves the cached access again.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        if (!ChangesAccess())
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        if (Database.CurrentTransaction is not null)
        {
            var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            await BumpGenerationAsync(cancellationToken);
            return saved;
        }

        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
        var count = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        await BumpGenerationAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    /// <summary>
    /// Migrations may grant or revoke Permissions of built-in Profiles with SQL (any module's, e.g. Billing's): after a Tenant
    /// schema is migrated, its access generation moves on, so no instance keeps serving access cached before them.
    /// </summary>
    public async Task AfterTenantMigrationAsync(CancellationToken cancellationToken) => await BumpGenerationAsync(cancellationToken);

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        ChangesAccess()
            ? throw new InvalidOperationException("Save access changes with SaveChangesAsync, which increments the access generation.")
            : base.SaveChanges(acceptAllChangesOnSuccess);

    private bool ChangesAccess() =>
        ChangeTracker.Entries().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && e.Entity switch
        {
            Profile or ProfilePermission or UserProfile => true,
            // Signing in, or being seen again, changes nobody's access; switching the Active Profile does.
            TenantUser => e.State == EntityState.Deleted
                || (e.State == EntityState.Modified && e.Property(nameof(TenantUser.ActiveProfileId)).IsModified)
                || (e.State == EntityState.Added && e.Property(nameof(TenantUser.ActiveProfileId)).CurrentValue is not null),
            _ => false,
        });

    // An atomic increment in the database: two concurrent changes always end with two different numbers.
    private Task<int> BumpGenerationAsync(CancellationToken ct) =>
        Generation.Where(g => g.Id == AccessGeneration.RowId).ExecuteUpdateAsync(s => s.SetProperty(g => g.Value, g => g.Value + 1), ct);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var profile = modelBuilder.Entity<Profile>();
        profile.ToTable(this.PortableTable("profile"));
        profile.HasKey(p => p.Id);
        profile.Property(p => p.Id).ValueGeneratedNever();
        profile.Property(p => p.BuiltInKey).HasMaxLength(40);
        profile.HasIndex(p => p.BuiltInKey).IsUnique(); // NULLs don't collide on either database
        profile.Property(p => p.Name).HasMaxLength(Profile.NameMaxLength);
        profile.Property(p => p.NameKey).HasMaxLength(Profile.NameMaxLength);
        profile.HasIndex(p => p.NameKey).IsUnique(); // names unique ignoring case
        profile.Property(p => p.DefaultSlot).HasMaxLength(10);
        profile.HasIndex(p => p.DefaultSlot).IsUnique(); // one default per Tenant; NULLs don't collide on either database
        profile.Ignore(p => p.IsDefault);
        profile.Ignore(p => p.Privileged);
        profile.Property(p => p.Description).HasMaxLength(Profile.DescriptionMaxLength);
        profile.Property(p => p.CreatedBy).HasMaxLength(200);
        profile.Property(p => p.UpdatedBy).HasMaxLength(200);
        profile.Property(p => p.Version).IsConcurrencyToken();
        profile.HasMany(p => p.Permissions).WithOne().HasForeignKey(p => p.ProfileId).OnDelete(DeleteBehavior.Cascade);
        profile.Navigation(p => p.Permissions).HasField("permissions").UsePropertyAccessMode(PropertyAccessMode.Field);
        profile.Ignore(p => p.Locked);

        var permission = modelBuilder.Entity<ProfilePermission>();
        permission.ToTable(this.PortableTable("profile_permission"));
        permission.HasKey(p => new { p.ProfileId, p.Permission });
        permission.Property(p => p.Permission).HasMaxLength(80);

        var user = modelBuilder.Entity<TenantUser>();
        user.ToTable(this.PortableTable("tenant_user"));
        user.HasKey(u => u.Login);
        user.Property(u => u.Login).HasMaxLength(TenantUser.LoginMaxLength);
        user.Property(u => u.Name).HasMaxLength(200);
        user.Property(u => u.Email).HasMaxLength(320);
        user.Property(u => u.AssignmentVersion).IsConcurrencyToken();
        user.HasOne<Profile>().WithMany().HasForeignKey(u => u.ActiveProfileId).OnDelete(DeleteBehavior.SetNull);
        user.HasMany(u => u.Profiles).WithOne().HasForeignKey(p => p.Login).OnDelete(DeleteBehavior.Cascade);
        user.Navigation(u => u.Profiles).HasField("profiles").UsePropertyAccessMode(PropertyAccessMode.Field);

        var userProfile = modelBuilder.Entity<UserProfile>();
        userProfile.ToTable(this.PortableTable("user_profile"));
        userProfile.HasKey(p => new { p.Login, p.ProfileId });
        userProfile.Property(p => p.AssignedBy).HasMaxLength(200);
        // A Profile that Users hold can't be deleted: take it away from them first (the screen says so).
        userProfile.HasOne<Profile>().WithMany().HasForeignKey(p => p.ProfileId).OnDelete(DeleteBehavior.Restrict);
        userProfile.HasIndex(p => p.ProfileId);

        var change = modelBuilder.Entity<AccessChange>();
        change.ToTable(this.PortableTable("access_change"), t => t.HasAllowedValues<AccessChangeKind>(this, "kind"));
        change.HasKey(c => c.Id);
        change.Property(c => c.Id).ValueGeneratedNever();
        change.Property(c => c.ChangedBy).HasMaxLength(200);
        change.Property(c => c.Kind).HasConversion<string>().HasMaxLength(40);
        change.Property(c => c.ProfileName).HasMaxLength(Profile.NameMaxLength);
        change.Property(c => c.Login).HasMaxLength(TenantUser.LoginMaxLength);
        change.Property(c => c.Detail).HasMaxLength(AccessChange.DetailMaxLength);
        change.Property(c => c.Source).HasMaxLength(AccessChange.SourceMaxLength);
        change.HasIndex(c => new { c.OccurredAt, c.Id }); // the history, newest first, a keyset page at a time (ADR-0048)
        change.HasIndex(c => new { c.ProfileId, c.OccurredAt }); // a Profile's latest change, for the Workflow Template preview (ADR-0059)

        var generation = modelBuilder.Entity<AccessGeneration>();
        generation.ToTable(this.PortableTable("access_generation"));
        generation.HasKey(g => g.Id);
        generation.Property(g => g.Id).ValueGeneratedNever();
        generation.Property(g => g.Value).HasPortableName(this, "generation");
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleIdentityDbContext(DbContextOptions options) : IdentityDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class IdentityDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<IdentityDbContext>(IdentityModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleIdentityDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleIdentityDbContext>(IdentityModule.Name, DatabaseProvider.Oracle);
