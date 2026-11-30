using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Calendar.Domain;

/// <summary>
/// A day the firm doesn't work (glossary: Firm Holiday), on one date or on the same day and month every year (LegalDesk 12
/// <c>CAD_FERIADO</c>: <c>ANO</c> null repeats yearly). With weekends, Firm Holidays decide the business days of the Cut-off and
/// the Hours Target (ADR-0042). Until offices exist, every holiday is the whole Tenant's.
/// </summary>
public sealed class FirmHoliday : IVersioned
{
    public const int NameMaxLength = 100;

    /// <summary>The year a yearly holiday's day and month are stored in.</summary>
    public const int YearlyYear = 2000;

    /// <summary>Where migrated holidays come from (ADR-0016).</summary>
    public const string LegacyTable = "ldesk.cad_feriado";

    private FirmHoliday()
    {
        Name = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>
    /// The day; when <see cref="EveryYear"/>, only its day and month count, stored in <see cref="YearlyYear"/> (a leap year, so
    /// 29 February fits; it then falls only in leap years).
    /// </summary>
    public DateOnly Date { get; private set; }

    /// <summary>Repeats every year on the same day and month, past and future (LegalDesk 12 <c>ANO</c> null).</summary>
    public bool EveryYear { get; private set; }

    public string Name { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016); null for rows created here.</summary>
    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026).</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static FirmHoliday Create(FirmHolidayData data, string user, DateTimeOffset now)
    {
        var holiday = new FirmHoliday { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        holiday.Update(data, user, now);
        return holiday;
    }

    public void Update(FirmHolidayData data, string user, DateTimeOffset now)
    {
        EveryYear = data.EveryYear;
        Date = Normalize(data.Date, data.EveryYear);
        Name = data.Name.Trim();
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>A yearly holiday's date in <see cref="YearlyYear"/>; a dated one unchanged.</summary>
    public static DateOnly Normalize(DateOnly date, bool everyYear) => everyYear ? new DateOnly(YearlyYear, date.Month, date.Day) : date;

    /// <summary>Pre-load only (ADR-0016): the legacy key that makes the Pre-load re-runnable.</summary>
    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    /// <summary>Whether this holiday falls on the same days as <paramref name="other"/> (a duplicate).</summary>
    public bool SameDayAs(FirmHolidayData other) => EveryYear == other.EveryYear && Date == Normalize(other.Date, other.EveryYear);

    public FirmHolidayDay ToDay() => new(Date, EveryYear, Name);
}

public sealed record FirmHolidayData(DateOnly Date, bool EveryYear, string Name);
