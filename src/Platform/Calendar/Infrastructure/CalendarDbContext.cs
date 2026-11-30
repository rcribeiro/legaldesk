using LegalDesk.Platform.Calendar.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Calendar.Infrastructure;

/// <summary>The Calendar module's tables inside one Tenant schema. Never call HasDefaultSchema here (ADR-0026).</summary>
public class CalendarDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<FirmHoliday> FirmHolidays => Set<FirmHoliday>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var holiday = modelBuilder.Entity<FirmHoliday>();
        holiday.ToTable(this.PortableTable("firm_holiday"));
        holiday.Property(h => h.Id).ValueGeneratedNever();
        holiday.Property(h => h.Date).HasPortableName(this, "holiday_date");
        // One holiday per day (yearly ones stored in year 2000, FirmHoliday.YearlyYear): a second one would change nothing.
        holiday.HasIndex(h => new { h.Date, h.EveryYear }).IsUnique();
        holiday.Property(h => h.Name).HasMaxLength(FirmHoliday.NameMaxLength);
        holiday.Property(h => h.CreatedBy).HasMaxLength(200);
        holiday.Property(h => h.UpdatedBy).HasMaxLength(200);
        holiday.Property(h => h.LegacySource).HasMaxLength(60);
        holiday.Property(h => h.LegacyId).HasMaxLength(100);
        holiday.HasIndex(h => new { h.LegacySource, h.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        holiday.Property(h => h.Version).IsConcurrencyToken();
    }
}

/// <summary>The same model on Oracle; it exists so EF keeps the Oracle migrations apart (Infrastructure/Migrations/Oracle).</summary>
public sealed class OracleCalendarDbContext(DbContextOptions options) : CalendarDbContext(options);

/// <summary>Lets `dotnet ef` create the PostgreSQL context at design time.</summary>
public sealed class CalendarDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<CalendarDbContext>(CalendarModule.Name);

/// <summary>Lets `dotnet ef` create the Oracle context at design time.</summary>
public sealed class OracleCalendarDbContextDesignTimeFactory()
    : TenantDbContextDesignTimeFactory<OracleCalendarDbContext>(CalendarModule.Name, DatabaseProvider.Oracle);
