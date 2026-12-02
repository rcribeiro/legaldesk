using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Indicators.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Indicators.Infrastructure;

/// <summary>The Indicators module's tables inside one Tenant schema (ADR-0032's pattern: reference data per Tenant). Never HasDefaultSchema (ADR-0026).</summary>
public class IndicatorsDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Currency> Currencies => Set<Currency>();

    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();

    public DbSet<CorrectionIndex> CorrectionIndexes => Set<CorrectionIndex>();

    public DbSet<CorrectionIndexValue> CorrectionIndexValues => Set<CorrectionIndexValue>();

    public DbSet<IndicatorChange> Changes => Set<IndicatorChange>();

    public DbSet<IndicatorStamp> Stamps => Set<IndicatorStamp>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var currency = modelBuilder.Entity<Currency>();
        currency.ToTable(this.PortableTable("currency"), t => t.HasRange(this, "decimals", 0, 4));
        currency.HasKey(c => c.Code);
        currency.Property(c => c.Code).HasMaxLength(Currency.CodeMaxLength).HasPortableName(this, "code");
        currency.Property(c => c.IsoCode).HasMaxLength(3);
        currency.HasIndex(c => c.IsoCode); // not unique: a migrated Tenant can keep a legacy code beside the ISO one
        currency.Property(c => c.Name).HasMaxLength(Currency.NameMaxLength);
        currency.Property(c => c.Symbol).HasMaxLength(Currency.SymbolMaxLength);
        currency.Property(c => c.UpdatedBy).HasMaxLength(200);
        Legacy(currency.Property(c => c.LegacySource), currency.Property(c => c.LegacyId));
        currency.HasIndex(c => new { c.LegacySource, c.LegacyId }).IsUnique();
        currency.Property(c => c.Version).IsConcurrencyToken();

        var rate = modelBuilder.Entity<ExchangeRate>();
        rate.ToTable(this.PortableTable("exchange_rate"), t =>
        {
            t.HasAllowedValues<ExchangeRateSource>(this, "source");
            // A rate is positive (integrity, ADR-0003); a zero or negative legacy rate is never stored (spec §6.1).
            t.HasCheckConstraint("CK_EXCHANGE_RATE_POSITIVE", (this.IsOracle() ? "RATE" : "rate") + " > 0");
        });
        rate.Property(r => r.Id).ValueGeneratedNever();
        rate.Property(r => r.FromCurrency).HasMaxLength(Currency.CodeMaxLength);
        rate.Property(r => r.ToCurrency).HasMaxLength(Currency.CodeMaxLength);
        rate.Property(r => r.RateDate);
        rate.Property(r => r.Rate).HasPrecision(ExchangeRate.RatePrecision, ExchangeRate.RateScale);
        rate.Property(r => r.Source).HasConversion<string>().HasMaxLength(10);
        rate.Property(r => r.Bulletin).HasMaxLength(ExchangeRate.BulletinMaxLength);
        rate.Property(r => r.Note).HasMaxLength(ExchangeRate.NoteMaxLength);
        rate.Property(r => r.UpdatedBy).HasMaxLength(200);
        Legacy(rate.Property(r => r.LegacySource), rate.Property(r => r.LegacyId));
        // RateFor and the list read a pair's days newest first; one rate per pair, day and source (decision 37).
        rate.HasIndex(r => new { r.FromCurrency, r.ToCurrency, r.RateDate, r.Source }).IsUnique();
        rate.HasIndex(r => new { r.LegacySource, r.LegacyId }).IsUnique();
        rate.Property(r => r.Version).IsConcurrencyToken();

        var index = modelBuilder.Entity<CorrectionIndex>();
        index.ToTable(this.PortableTable("correction_index"), t =>
        {
            t.HasAllowedValues<CorrectionIndexKind>(this, "kind");
            t.HasAllowedValues<IndexSource>(this, "source");
        });
        index.Property(i => i.Id).ValueGeneratedNever();
        index.Property(i => i.Code).HasMaxLength(CorrectionIndex.CodeMaxLength);
        index.HasIndex(i => i.Code).IsUnique();
        index.Property(i => i.Name).HasMaxLength(CorrectionIndex.NameMaxLength);
        index.Property(i => i.Kind).HasConversion<string>().HasMaxLength(30);
        index.Property(i => i.Source).HasConversion<string>().HasMaxLength(10);
        index.Property(i => i.UpdatedBy).HasMaxLength(200);
        Legacy(index.Property(i => i.LegacySource), index.Property(i => i.LegacyId));
        index.HasIndex(i => new { i.LegacySource, i.LegacyId }).IsUnique();
        index.Property(i => i.Version).IsConcurrencyToken();

        var value = modelBuilder.Entity<CorrectionIndexValue>();
        value.ToTable(this.PortableTable("correction_index_value"));
        value.HasKey(v => new { v.IndexId, v.Month });
        value.Property(v => v.Month).HasPortableName(this, "value_month");
        value.Property(v => v.Value).HasPrecision(ExchangeRate.RatePrecision, ExchangeRate.RateScale).HasPortableName(this, "index_value");
        value.Property(v => v.Origin).HasMaxLength(10);
        value.Property(v => v.Note).HasMaxLength(CorrectionIndexValue.NoteMaxLength);
        value.Property(v => v.UpdatedBy).HasMaxLength(200);
        value.HasOne<CorrectionIndex>().WithMany().HasForeignKey(v => v.IndexId).OnDelete(DeleteBehavior.Restrict);

        var change = modelBuilder.Entity<IndicatorChange>();
        change.ToTable(this.PortableTable("indicator_change"));
        change.Property(c => c.Id).ValueGeneratedNever();
        change.Property(c => c.Kind).HasMaxLength(20);
        change.Property(c => c.Subject).HasMaxLength(100);
        change.Property(c => c.Before).HasMaxLength(100);
        change.Property(c => c.After).HasMaxLength(100);
        change.Property(c => c.ChangedBy).HasMaxLength(200);
        change.HasIndex(c => c.ChangedAt);

        var stamp = modelBuilder.Entity<IndicatorStamp>();
        stamp.ToTable(this.PortableTable("indicator_stamp"));
        stamp.Property(s => s.Id).ValueGeneratedNever();
        stamp.Property(s => s.Value).HasPortableName(this, "stamp_value").IsConcurrencyToken();
    }

    private static void Legacy(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<string?> source, Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<string?> id)
    {
        source.HasMaxLength(60);
        id.HasMaxLength(100);
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleIndicatorsDbContext(DbContextOptions options) : IndicatorsDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class IndicatorsDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<IndicatorsDbContext>(IndicatorsModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleIndicatorsDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleIndicatorsDbContext>(IndicatorsModule.Name, DatabaseProvider.Oracle);
