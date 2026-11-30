using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Calendar.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Calendar.Infrastructure;

/// <summary>The Calendar module's tables inside one Tenant schema. Never call HasDefaultSchema here (ADR-0026).</summary>
public class CalendarDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<FirmHoliday> FirmHolidays => Set<FirmHoliday>();

    public DbSet<CalendarReminder> CalendarReminders => Set<CalendarReminder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var holiday = modelBuilder.Entity<FirmHoliday>();
        holiday.ToTable(this.PortableTable("firm_holiday"), t =>
        {
            t.HasAllowedValues<HolidayScope>(this, "scope");
            t.HasAllowedValues<HolidaySource>(this, "source");
            t.HasRange(this, "hours_off", 0.01m, 23.99m);
            // Exactly the scope's key column is set (integrity, ADR-0003; ADR-0054 §1).
            t.HasCheckConstraint("CK_FIRM_HOLIDAY_SCOPE_KEY", ScopeCheck());
        });
        holiday.Property(h => h.Id).ValueGeneratedNever();
        holiday.Property(h => h.Date).HasPortableName(this, "holiday_date");
        holiday.Property(h => h.Scope).HasConversion<string>().HasMaxLength(20).HasDefaultValue(HolidayScope.Firm).HasSentinel((HolidayScope)(-1));
        holiday.Property(h => h.Source).HasConversion<string>().HasMaxLength(20).HasDefaultValue(HolidaySource.Manual).HasSentinel((HolidaySource)(-1));
        holiday.Property(h => h.CountryCode).HasMaxLength(2);
        holiday.Property(h => h.Uf).HasMaxLength(2);
        // Foreign keys to Localities' municipality and Legal's office, written in the migration (ADR-0031, ADR-0054 §12).
        holiday.Property(h => h.MunicipalityCode).HasMaxLength(7);
        holiday.HasIndex(h => h.MunicipalityCode);
        holiday.HasIndex(h => h.OfficeId);
        holiday.Property(h => h.ScopeKey).HasMaxLength(60).HasDefaultValue(HolidayScopes.FirmKey);
        holiday.Property(h => h.HoursOff).HasPrecision(4, 2);
        holiday.Property(h => h.Code).HasMaxLength(FirmHoliday.CodeMaxLength);
        holiday.HasIndex(h => h.Code).IsUnique(); // many NULLs allowed on both databases
        // One holiday per scope and day (yearly ones stored in year 2000, FirmHoliday.YearlyYear): a second would change nothing.
        holiday.HasIndex(h => new { h.ScopeKey, h.Date, h.EveryYear }).IsUnique();
        holiday.HasIndex(h => h.Date); // a year's list
        holiday.Property(h => h.Name).HasMaxLength(FirmHoliday.NameMaxLength);
        holiday.Property(h => h.CreatedBy).HasMaxLength(200);
        holiday.Property(h => h.UpdatedBy).HasMaxLength(200);
        holiday.Property(h => h.LegacySource).HasMaxLength(60);
        holiday.Property(h => h.LegacyId).HasMaxLength(100);
        holiday.HasIndex(h => new { h.LegacySource, h.LegacyId }).IsUnique(); // ADR-0016; native rows have both null
        holiday.Property(h => h.Version).IsConcurrencyToken();

        var reminder = modelBuilder.Entity<CalendarReminder>();
        reminder.ToTable(this.PortableTable("calendar_reminder"));
        reminder.HasKey(r => r.Year); // once per year: a second worker's insert fails
        reminder.Property(r => r.Year).ValueGeneratedNever().HasPortableName(this, "reminder_year");
    }

    private string ScopeCheck()
    {
        string N(string column) => this.IsOracle() ? column.ToUpperInvariant() : column;
        string Only(string? column) => string.Join(" AND ", new[] { "country_code", "uf", "municipality_code", "office_id" }
            .Select(c => $"{N(c)} IS {(c == column ? "NOT " : "")}NULL"));
        return string.Join(" OR ", new (HolidayScope Scope, string? Column)[]
        {
            (HolidayScope.Firm, null), (HolidayScope.National, "country_code"), (HolidayScope.State, "uf"),
            (HolidayScope.Municipality, "municipality_code"), (HolidayScope.Office, "office_id"),
        }.Select(x => $"({N("scope")} = '{x.Scope}' AND {Only(x.Column)})"));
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
