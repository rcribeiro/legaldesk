using System.Text.Json.Nodes;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LegalDesk.Modules.Legal.Infrastructure;

/// <summary>
/// The Legal module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the connection's search_path.
/// </summary>
public sealed class LegalDbContext(DbContextOptions<LegalDbContext> options) : DbContext(options)
{
    public DbSet<Person> Persons => Set<Person>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Matter> Matters => Set<Matter>();
    public DbSet<StatusChange> StatusChanges => Set<StatusChange>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var person = modelBuilder.Entity<Person>();
        person.ToTable("person");
        person.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        person.Property(p => p.Name).HasMaxLength(255);
        person.Property(p => p.TradeName).HasMaxLength(200);
        person.Property(p => p.TaxId).HasMaxLength(14);
        person.Property(p => p.StateRegistration).HasMaxLength(30);
        person.Property(p => p.MunicipalRegistration).HasMaxLength(30);
        person.Property(p => p.Email).HasMaxLength(200);
        person.Property(p => p.Phone).HasMaxLength(60);
        person.Property(p => p.CreatedBy).HasMaxLength(200);
        person.Property(p => p.UpdatedBy).HasMaxLength(200);
        person.Property(p => p.Version).IsRowVersion();
        person.HasIndex(p => p.TaxId).IsUnique().HasFilter("tax_id IS NOT NULL");
        person.OwnsMany(p => p.Addresses, address =>
        {
            address.ToTable("person_address");
            address.WithOwner().HasForeignKey("PersonId");
            address.HasKey(a => a.Id);
            address.Property(a => a.Id).ValueGeneratedNever();
            address.Property(a => a.Street).HasMaxLength(300);
            address.Property(a => a.Number).HasMaxLength(20);
            address.Property(a => a.Complement).HasMaxLength(100);
            address.Property(a => a.District).HasMaxLength(100);
            address.Property(a => a.PostalCode).HasMaxLength(20);
            address.Property(a => a.City).HasMaxLength(100);
            address.Property(a => a.State).HasMaxLength(60);
            address.Property(a => a.Country).HasMaxLength(2);
        });
        person.Navigation(p => p.Addresses).HasField("_addresses");

        var client = modelBuilder.Entity<Client>();
        client.ToTable("client");
        client.Property(c => c.Code).HasMaxLength(50);
        client.HasIndex(c => c.Code).IsUnique();
        client.HasOne(c => c.Person).WithMany().HasForeignKey(c => c.PersonId).OnDelete(DeleteBehavior.Restrict);
        client.Property(c => c.Stage).HasConversion<string>().HasMaxLength(20);
        client.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        client.Property(c => c.Notes).HasMaxLength(10_000);
        client.Property(c => c.CreatedBy).HasMaxLength(200);
        client.Property(c => c.UpdatedBy).HasMaxLength(200);
        client.Property(c => c.Version).IsRowVersion();
        client.Property(c => c.CustomFields).HasColumnType("jsonb").HasConversion(
            v => v.ToJsonString(null),
            s => (JsonNode.Parse(s, null, default) as JsonObject) ?? new JsonObject(),
            new ValueComparer<JsonObject>((a, b) => a!.ToJsonString(null) == b!.ToJsonString(null), v => v.ToJsonString(null).GetHashCode(StringComparison.Ordinal), v => v.DeepClone().AsObject()));

        var matter = modelBuilder.Entity<Matter>();
        matter.ToTable("matter");
        matter.HasOne(m => m.Client).WithMany().HasForeignKey(m => m.ClientId).OnDelete(DeleteBehavior.Restrict);
        matter.HasOne<Matter>().WithMany().HasForeignKey(m => m.ParentMatterId).OnDelete(DeleteBehavior.Restrict);
        matter.Property(m => m.Number).HasMaxLength(50);
        matter.Property(m => m.Title).HasMaxLength(200);
        matter.Property(m => m.NormalizedTitle).HasMaxLength(200);
        matter.Property(m => m.Description).HasMaxLength(10_000);
        matter.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        matter.Property(m => m.CreatedBy).HasMaxLength(200);
        matter.Property(m => m.UpdatedBy).HasMaxLength(200);
        matter.Property(m => m.Version).IsRowVersion();
        matter.HasIndex(m => new { m.ClientId, m.Number }).IsUnique();
        matter.HasIndex(m => new { m.ClientId, m.NormalizedTitle }).IsUnique();
        matter.Property(m => m.CustomFields).HasColumnType("jsonb").HasConversion(
            v => v.ToJsonString(null),
            s => (JsonNode.Parse(s, null, default) as JsonObject) ?? new JsonObject(),
            new ValueComparer<JsonObject>((a, b) => a!.ToJsonString(null) == b!.ToJsonString(null), v => v.ToJsonString(null).GetHashCode(StringComparison.Ordinal), v => v.DeepClone().AsObject()));
        matter.OwnsMany(m => m.Payors, payor =>
        {
            payor.ToTable("matter_payor");
            payor.WithOwner().HasForeignKey("MatterId");
            payor.HasKey(p => p.Id);
            payor.Property(p => p.Id).ValueGeneratedNever();
            payor.Property(p => p.Share).HasPrecision(5, 2);
            payor.HasOne<Person>().WithMany().HasForeignKey(p => p.PersonId).OnDelete(DeleteBehavior.Restrict);
        });
        matter.Navigation(m => m.Payors).HasField("_payors");

        var change = modelBuilder.Entity<StatusChange>();
        change.ToTable("status_change");
        change.Property(c => c.EntityType).HasMaxLength(20);
        change.Property(c => c.Kind).HasConversion<string>().HasMaxLength(40);
        change.Property(c => c.Reason).HasMaxLength(2000);
        change.Property(c => c.ChangedBy).HasMaxLength(200);
        change.HasIndex(c => new { c.EntityType, c.EntityId, c.ChangedAt });

        modelBuilder.Entity<Counter>(counter =>
        {
            counter.ToTable("counter");
            counter.HasKey(c => c.Key);
            counter.Property(c => c.Key).HasMaxLength(100);
        });
    }

    /// <summary>Atomically returns the next number for a key (Client codes, Matter numbers per Client).</summary>
    public async Task<long> NextAsync(string key, CancellationToken cancellationToken) =>
        (await Database.SqlQuery<long>(
            $"INSERT INTO counter (key, value) VALUES ({key}, 1) ON CONFLICT (key) DO UPDATE SET value = counter.value + 1 RETURNING value AS \"Value\"")
            .ToListAsync(cancellationToken)).Single();
}

/// <summary>A per-Tenant sequence used for business numbers.</summary>
public sealed class Counter
{
    public string Key { get; set; } = "";
    public long Value { get; set; }
}

/// <summary>Lets `dotnet ef` create the context at design time.</summary>
public sealed class LegalDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<LegalDbContext>(LegalModule.Name);
