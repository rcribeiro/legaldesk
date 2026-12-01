using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Legal.Domain;

/// <summary>
/// An entry of a Reference List (glossary): an Office, Practice Area, Practice Sub-area, Practice Group or Client Group.
/// Records point at entries with foreign keys, so an entry is deactivated, never deleted (docs/specs/pilot-fields.md §1).
/// Each list is its own table; this base only shares the columns and rules.
/// </summary>
public abstract class ReferenceListEntry : IVersioned
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 100;

    protected ReferenceListEntry()
    {
        Name = NameSearch = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; protected set; }

    /// <summary>Optional short code (LegalDesk 12 <c>SIGLA</c>, or <c>CODIGO</c>); unique in its list when set, checked by the application.</summary>
    public string? Code { get; protected set; }

    /// <summary>The pt-BR name; lists sort by its search key.</summary>
    public string Name { get; protected set; }

    /// <summary>The name's search key (<see cref="ListText.SearchKey"/>): sorting and uniqueness ignore case and accents.</summary>
    public string NameSearch { get; protected set; }

    public string? NameEn { get; protected set; }
    public string? NameEs { get; protected set; }

    /// <summary>An inactive entry can't be chosen for a new or changed value; records that have it keep it.</summary>
    public bool Active { get; protected set; }

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_escritorio</c>; null for rows created here.</summary>
    public string? LegacySource { get; protected set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; protected set; }

    public string CreatedBy { get; protected set; }
    public DateTimeOffset CreatedAt { get; protected set; }
    public string UpdatedBy { get; protected set; }
    public DateTimeOffset UpdatedAt { get; protected set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; protected set; }

    void IVersioned.IncrementVersion() => Version++;

    /// <summary>The name a User reading in <paramref name="language"/> sees: its translation, or the pt-BR name.</summary>
    public string NameIn(string? language) => language switch
    {
        "en" => NameEn ?? Name,
        "es" => NameEs ?? Name,
        _ => Name,
    };

    internal void Initialize(string user, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        CreatedBy = user;
        CreatedAt = now;
    }

    /// <summary>Applies already-validated data.</summary>
    public void Update(ReferenceEntryData data, string user, DateTimeOffset now)
    {
        Code = Blank(data.Code);
        Name = data.Name.Trim();
        NameSearch = ListText.SearchKey(Name) ?? "";
        NameEn = Blank(data.NameEn);
        NameEs = Blank(data.NameEs);
        Active = data.Active;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>A location of the Tenant where Matters are run and Professionals are based (glossary: Office).</summary>
/// <remarks>
/// Its location decides which state and municipal Firm Holidays apply to it (ADR-0054 §2): a country and, for a Brazilian
/// Office, an IBGE Municipality (ADR-0032), whose state is the UF. Without a Municipality it has only the whole-firm and
/// national holidays.
/// </remarks>
public sealed class Office : ReferenceListEntry
{
    public const string DefaultCountry = "BR";

    /// <summary>ISO 3166-1 alpha-2; Brazil unless told otherwise.</summary>
    public string CountryCode { get; private set; } = DefaultCountry;

    /// <summary>The 7-digit IBGE code of a Brazilian Office's Municipality; null when unknown (or abroad).</summary>
    public string? MunicipalityCode { get; private set; }

    /// <summary>Applies an already-validated location: a Municipality only in Brazil.</summary>
    public void SetLocation(string countryCode, string? municipalityCode, string user, DateTimeOffset now)
    {
        CountryCode = countryCode;
        MunicipalityCode = countryCode == DefaultCountry ? municipalityCode : null;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>Whether <paramref name="countryCode"/> and <paramref name="municipalityCode"/> are where it already is.</summary>
    public bool IsAt(string countryCode, string? municipalityCode) =>
        CountryCode == countryCode && MunicipalityCode == (countryCode == DefaultCountry ? municipalityCode : null);
}

/// <summary>The area of law of a Matter (glossary: Practice Area).</summary>
public sealed class PracticeArea : ReferenceListEntry;

/// <summary>A sub-area of one Practice Area; a Matter's sub-area belongs to the Matter's Practice Area.</summary>
public sealed class PracticeSubarea : ReferenceListEntry
{
    /// <summary>The Practice Area it belongs to; fixed once created.</summary>
    public Guid PracticeAreaId { get; internal set; }
}

/// <summary>The team of the Tenant a Professional belongs to in a month (glossary: Practice Group).</summary>
public sealed class PracticeGroup : ReferenceListEntry;

/// <summary>Clients that belong to the same corporate group (glossary: Client Group).</summary>
public sealed class ClientGroup : ReferenceListEntry;

/// <summary>What a User sends for an entry.</summary>
public sealed record ReferenceEntryData(string? Code, string Name, string? NameEn, string? NameEs, bool Active);
