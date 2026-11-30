using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// The Billing module's tables inside one Tenant schema (ADR-0002).
/// Never call HasDefaultSchema here: the Tenant schema comes from the session (search_path / CURRENT_SCHEMA, ADR-0026).
/// </summary>
public class BillingDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<FeeType> FeeTypes => Set<FeeType>();
    public DbSet<BillingArrangement> Arrangements => Set<BillingArrangement>();
    public DbSet<BillingCoverage> Coverage => Set<BillingCoverage>();
    public DbSet<ArrangementChange> ArrangementChanges => Set<ArrangementChange>();
    public DbSet<BillingCounter> Counters => Set<BillingCounter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var feeType = modelBuilder.Entity<FeeType>();
        feeType.ToTable(this.PortableTable("fee_type"), t => t.HasAllowedValues<BillingMethod>(this, "method"));
        feeType.Property(t => t.Id).ValueGeneratedNever();
        feeType.Property(t => t.Code).HasMaxLength(FeeType.CodeMaxLength);
        feeType.HasIndex(t => t.Code).IsUnique();
        feeType.Property(t => t.Name).HasMaxLength(FeeType.NameMaxLength);
        feeType.Property(t => t.NameEn).HasMaxLength(FeeType.NameMaxLength);
        feeType.Property(t => t.NameEs).HasMaxLength(FeeType.NameMaxLength);
        feeType.Property(t => t.NameSearch).HasMaxLength(FeeType.NameMaxLength);
        feeType.HasIndex(t => t.NameSearch);
        feeType.Property(t => t.Method).HasConversion<string>().HasMaxLength(30);
        feeType.Property(t => t.CreatedBy).HasMaxLength(200);
        feeType.Property(t => t.UpdatedBy).HasMaxLength(200);
        feeType.Property(t => t.LegacySource).HasMaxLength(60);
        feeType.Property(t => t.LegacyId).HasMaxLength(100);
        feeType.HasIndex(t => new { t.LegacySource, t.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        feeType.Property(t => t.Version).IsConcurrencyToken();

        // Billing Arrangements (ADR-0045). client_id references Legal's client, and the Payors' person_id and address_id
        // Legal's person and person_address: cross-module foreign keys written as SQL in the migration (ADR-0031).
        var arrangement = modelBuilder.Entity<BillingArrangement>();
        arrangement.ToTable(this.PortableTable("billing_arrangement"));
        arrangement.Property(a => a.Id).ValueGeneratedNever();
        arrangement.Property(a => a.Code).HasMaxLength(20);
        arrangement.HasIndex(a => a.Code).IsUnique();
        arrangement.Property(a => a.Name).HasMaxLength(BillingArrangement.NameMaxLength);
        arrangement.Property(a => a.NameKey).HasMaxLength(BillingArrangement.NameMaxLength);
        arrangement.HasIndex(a => new { a.ClientId, a.NameKey }).IsUnique();
        arrangement.Property(a => a.NameSearch).HasMaxLength(BillingArrangement.NameMaxLength);
        arrangement.HasIndex(a => a.NameSearch);
        arrangement.HasOne<FeeType>().WithMany().HasForeignKey(a => a.FeeTypeId).OnDelete(DeleteBehavior.Restrict);
        arrangement.Property(a => a.Currency).HasMaxLength(3);
        arrangement.Property(a => a.InvoiceLanguage).HasMaxLength(5);
        arrangement.Property(a => a.CoverLetterLanguage).HasMaxLength(5);
        arrangement.Property(a => a.Narrative).HasMaxLength(BillingArrangement.TextMaxLength);
        arrangement.Property(a => a.Notes).HasMaxLength(BillingArrangement.TextMaxLength);
        arrangement.Property(a => a.InactiveReason).HasMaxLength(2000);
        arrangement.Property(a => a.CreatedBy).HasMaxLength(200);
        arrangement.Property(a => a.UpdatedBy).HasMaxLength(200);
        arrangement.Property(a => a.LegacySource).HasMaxLength(60);
        arrangement.Property(a => a.LegacyId).HasMaxLength(100);
        arrangement.HasIndex(a => new { a.LegacySource, a.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        arrangement.Property(a => a.Version).IsConcurrencyToken();
        arrangement.OwnsMany(a => a.Payors, payor =>
        {
            payor.ToTable(this.PortableTable("billing_arrangement_payor"), t => t.HasRange(this, "share_percent", 0.01m, 100m));
            payor.WithOwner().HasForeignKey("ArrangementId");
            payor.HasKey(p => p.Id);
            payor.Property(p => p.Id).ValueGeneratedNever();
            payor.Property(p => p.Share).HasPrecision(5, 2).HasPortableName(this, "share_percent");
            payor.Property(p => p.PoNumber).HasMaxLength(ArrangementPayor.PoNumberMaxLength);
            payor.HasIndex("ArrangementId", nameof(ArrangementPayor.PersonId)).IsUnique(); // a Person pays an arrangement once
            payor.HasIndex(p => p.PersonId);
            payor.HasIndex(p => p.AddressId);
        });
        arrangement.Navigation(a => a.Payors).HasField("_payors");
        arrangement.HasMany(a => a.Coverage).WithOne().HasForeignKey(c => c.ArrangementId).OnDelete(DeleteBehavior.Cascade);
        arrangement.Navigation(a => a.Coverage).HasField("_coverage");

        var coverage = modelBuilder.Entity<BillingCoverage>();
        coverage.ToTable(this.PortableTable("billing_coverage"), t => t.HasAllowedValues<ItemKind>(this, "item_kind"));
        coverage.Property(c => c.Id).ValueGeneratedNever();
        coverage.Property(c => c.ItemKind).HasConversion<string>().HasMaxLength(20);
        coverage.Property(c => c.CreatedBy).HasMaxLength(200);
        // Identical rows are refused by the database; overlapping months by the application (ADR-0045 §2, ADR-0026).
        coverage.HasIndex(c => new { c.MatterId, c.ItemKind, c.FromMonth }).IsUnique();

        var change = modelBuilder.Entity<ArrangementChange>();
        change.ToTable(this.PortableTable("billing_arrangement_change"), t => t.HasAllowedValues<ArrangementChangeKind>(this, "kind"));
        change.Property(c => c.Id).ValueGeneratedNever();
        change.HasOne<BillingArrangement>().WithMany().HasForeignKey(c => c.ArrangementId).OnDelete(DeleteBehavior.Cascade);
        change.HasIndex(c => new { c.ArrangementId, c.ChangedAt });
        change.Property(c => c.Kind).HasConversion<string>().HasMaxLength(30);
        change.Property(c => c.Reason).HasMaxLength(2000);
        change.Property(c => c.Detail).HasMaxLength(BillingArrangement.TextMaxLength);
        change.Property(c => c.ChangedBy).HasMaxLength(200);

        var counter = modelBuilder.Entity<BillingCounter>();
        counter.ToTable(this.PortableTable("billing_counter"));
        counter.HasKey(c => c.Key);
        counter.Property(c => c.Key).HasMaxLength(100).HasPortableName(this, "counter_key");
        counter.Property(c => c.Value).HasPortableName(this, "counter_value");
    }

    /// <summary>
    /// Atomically returns the next number for a key (arrangement codes), and takes the key's row lock until the transaction ends:
    /// the coverage of one Matter is saved under its key, so two saves can't both pass the overlap check (ADR-0045 §2).
    /// </summary>
    public async Task<long> NextAsync(string key, CancellationToken cancellationToken)
    {
        if (!this.IsOracle())
        {
            return (await Database.SqlQuery<long>(
                $"INSERT INTO billing_counter (counter_key, counter_value) VALUES ({key}, 1) ON CONFLICT (counter_key) DO UPDATE SET counter_value = billing_counter.counter_value + 1 RETURNING counter_value AS \"Value\"")
                .ToListAsync(cancellationToken)).Single();
        }

        // Oracle: increment under a row lock, inserting the first value if the key is new (ADR-0026).
        var connection = Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await Database.OpenConnectionAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        if (command is Oracle.ManagedDataAccess.Client.OracleCommand oracle)
        {
            oracle.BindByName = true;
        }

        command.Transaction = Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            BEGIN
              UPDATE BILLING_COUNTER SET COUNTER_VALUE = COUNTER_VALUE + 1 WHERE COUNTER_KEY = :k RETURNING COUNTER_VALUE INTO :v;
              IF SQL%ROWCOUNT = 0 THEN
                BEGIN
                  INSERT INTO BILLING_COUNTER (COUNTER_KEY, COUNTER_VALUE) VALUES (:k, 1);
                  :v := 1;
                EXCEPTION WHEN DUP_VAL_ON_INDEX THEN
                  UPDATE BILLING_COUNTER SET COUNTER_VALUE = COUNTER_VALUE + 1 WHERE COUNTER_KEY = :k RETURNING COUNTER_VALUE INTO :v;
                END;
              END IF;
            END;
            """;
        var keyParameter = command.CreateParameter();
        keyParameter.ParameterName = "k";
        keyParameter.Value = key;
        command.Parameters.Add(keyParameter);
        var valueParameter = command.CreateParameter();
        valueParameter.ParameterName = "v";
        valueParameter.DbType = System.Data.DbType.Int64;
        valueParameter.Direction = System.Data.ParameterDirection.Output;
        command.Parameters.Add(valueParameter);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return Convert.ToInt64(valueParameter.Value, System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>A per-Tenant sequence of the Billing module (arrangement codes), and the lock key of a Matter's coverage.</summary>
public sealed class BillingCounter
{
    public string Key { get; set; } = "";
    public long Value { get; set; }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleBillingDbContext(DbContextOptions options) : BillingDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class BillingDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<BillingDbContext>(BillingModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleBillingDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleBillingDbContext>(BillingModule.Name, DatabaseProvider.Oracle);
