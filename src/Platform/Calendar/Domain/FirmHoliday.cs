using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Platform.Calendar.Domain;

/// <summary>
/// A day the firm doesn't work (glossary: Firm Holiday), on one date or on the same day and month every year (LegalDesk 12
/// <c>CAD_FERIADO</c>: <c>ANO</c> null repeats yearly). With weekends, Firm Holidays decide the business days of the Cut-off and
/// the Hours Target (ADR-0042). Its Holiday Scope says where it applies (ADR-0054 §1): exactly the scope's key column is set,
/// and <see cref="ScopeKey"/> repeats it in one string for the uniqueness of (scope, day).
/// </summary>
public sealed class FirmHoliday : IVersioned
{
    public const int NameMaxLength = 200;
    public const int CodeMaxLength = 50;

    /// <summary>Hours off of a partial day are more than 0 and less than 24 (ADR-0054 §7).</summary>
    public const decimal MaxHoursOff = 24m;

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

    public HolidayScope Scope { get; private set; }

    /// <summary>ISO 3166-1 alpha-2: national holidays only.</summary>
    public string? CountryCode { get; private set; }

    /// <summary>State holidays only.</summary>
    public string? Uf { get; private set; }

    /// <summary>IBGE code: municipal holidays only (foreign key to Localities, ADR-0031).</summary>
    public string? MunicipalityCode { get; private set; }

    /// <summary>One-Office holidays only (foreign key to Legal's Office, ADR-0054 §12).</summary>
    public Guid? OfficeId { get; private set; }

    /// <summary><c>firm</c>, <c>national:BR</c>, <c>state:SP</c>, <c>municipality:3550308</c> or <c>office:{id}</c>.</summary>
    public string ScopeKey { get; private set; } = HolidayScopes.FirmKey;

    /// <summary>A partial day's hours off (LegalDesk 12 <c>QUANTIDADE_HORAS</c>); null: the whole day.</summary>
    public decimal? HoursOff { get; private set; }

    /// <summary>
    /// Whether the day still counts for legal deadlines (LegalDesk 12 <c>CONTA_PRAZO_JURIDICO</c>), for the Court Holiday
    /// Calendar (ADR-0054 §8). Nothing reads it yet.
    /// </summary>
    public bool CountsForDeadlines { get; private set; }

    /// <summary>An integration code (LegalDesk 12 <c>CODIGO</c>); unique when set.</summary>
    public string? Code { get; private set; }

    /// <summary>How it came: typed, by law, from the curated list, imported or migrated.</summary>
    public HolidaySource Source { get; private set; }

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

    public static FirmHoliday Create(FirmHolidayData data, string user, DateTimeOffset now, HolidaySource source = HolidaySource.Manual)
    {
        var holiday = new FirmHoliday { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now, Source = source };
        holiday.Update(data, user, now);
        return holiday;
    }

    public void Update(FirmHolidayData data, string user, DateTimeOffset now)
    {
        EveryYear = data.EveryYear;
        Date = Normalize(data.Date, data.EveryYear);
        Name = data.Name.Trim();
        Scope = data.Scope;
        CountryCode = data.Scope == HolidayScope.National ? data.CountryCode : null;
        Uf = data.Scope == HolidayScope.State ? data.Uf : null;
        MunicipalityCode = data.Scope == HolidayScope.Municipality ? data.MunicipalityCode : null;
        OfficeId = data.Scope == HolidayScope.Office ? data.OfficeId : null;
        ScopeKey = HolidayScopes.Key(data.Scope, CountryCode, Uf, MunicipalityCode, OfficeId);
        HoursOff = data.HoursOff;
        CountsForDeadlines = data.CountsForDeadlines;
        Code = string.IsNullOrWhiteSpace(data.Code) ? null : data.Code.Trim();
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
        Source = HolidaySource.Preload;
    }

    /// <summary>Whether this holiday falls on the same days as <paramref name="other"/> in the same scope (a duplicate).</summary>
    public bool SameDayAs(FirmHolidayData other) =>
        ScopeKey == other.ScopeKey && EveryYear == other.EveryYear && Date == Normalize(other.Date, other.EveryYear);

    public FirmHolidayDay ToDay() => new(Date, EveryYear, Name, HoursOff);

    public HolidayPlace Place => new(Scope, CountryCode, Uf, MunicipalityCode, OfficeId);
}

/// <summary>How a holiday came to the list (ADR-0054 §9-§10, §13).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<HolidaySource>))]
public enum HolidaySource
{
    Manual,
    Law,
    Curated,
    Import,
    Preload,
}

/// <summary>What a holiday is, already validated; the scope's key in the matching field (the others are ignored).</summary>
public sealed record FirmHolidayData(
    DateOnly Date, bool EveryYear, string Name, HolidayScope Scope = HolidayScope.Firm, string? CountryCode = null, string? Uf = null,
    string? MunicipalityCode = null, Guid? OfficeId = null, decimal? HoursOff = null, bool CountsForDeadlines = false, string? Code = null)
{
    public string ScopeKey => HolidayScopes.Key(Scope, CountryCode, Uf, MunicipalityCode, OfficeId);
}

/// <summary>A holiday's scope and key.</summary>
public sealed record HolidayPlace(HolidayScope Scope, string? CountryCode, string? Uf, string? MunicipalityCode, Guid? OfficeId);

/// <summary>Where an Office is, as the Calendar reads it from Legal (ADR-0054 §2).</summary>
public sealed record OfficePlace(Guid Id, string Name, string CountryCode, string? Uf, string? MunicipalityCode, string? Code = null);

/// <summary>Which holidays reach which calendar (ADR-0054 §1, §3).</summary>
public static class HolidayScopes
{
    public const string FirmKey = "firm";

    /// <summary>The country of the Tenant calendar and of Offices without a known one.</summary>
    public const string DefaultCountry = "BR";

    public static string Key(HolidayScope scope, string? country, string? uf, string? municipality, Guid? office) => scope switch
    {
        HolidayScope.National => $"national:{country}",
        HolidayScope.State => $"state:{uf}",
        HolidayScope.Municipality => $"municipality:{municipality}",
        HolidayScope.Office => $"office:{office:D}",
        _ => FirmKey,
    };

    /// <summary>The stored name of a scope (the CHECK constraint's values).</summary>
    public static string Name(HolidayScope scope) => scope switch
    {
        HolidayScope.National => "national",
        HolidayScope.State => "state",
        HolidayScope.Municipality => "municipality",
        HolidayScope.Office => "office",
        _ => "firm",
    };

    /// <summary>
    /// Whether a holiday of <paramref name="place"/> is in the calendar of <paramref name="office"/> (null: the Tenant calendar,
    /// which has the whole-firm and Brazil's national holidays).
    /// </summary>
    public static bool Reaches(HolidayPlace place, OfficePlace? office) => place.Scope switch
    {
        HolidayScope.Firm => true,
        HolidayScope.National => place.CountryCode == (office?.CountryCode ?? DefaultCountry),
        HolidayScope.State => office?.Uf is { } uf && place.Uf == uf,
        HolidayScope.Municipality => office?.MunicipalityCode is { } code && place.MunicipalityCode == code,
        HolidayScope.Office => office is not null && place.OfficeId == office.Id,
        _ => false,
    };
}
