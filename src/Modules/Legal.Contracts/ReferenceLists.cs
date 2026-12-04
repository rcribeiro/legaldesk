namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>The Reference Lists (glossary) Legal keeps for the Tenant (docs/specs/pilot-fields.md §1).</summary>
public enum ReferenceList
{
    Office,
    PracticeArea,
    PracticeSubarea,
    PracticeGroup,
    ClientGroup,
}

/// <summary>
/// Read access to the Reference Lists for other modules, e.g. a Professional Period's Office and Practice Group in Time &amp;
/// Expense. A foreign key proves an entry exists; whether it is active is read here. Entries are changed only through Legal's API.
/// </summary>
public interface IReferenceLists
{
    /// <summary>The entries of <paramref name="list"/> with these ids.</summary>
    Task<IReadOnlyDictionary<Guid, ReferenceEntrySummary>> GetAsync(ReferenceList list, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Every entry of <paramref name="list"/>, active or not, in one query: for a reader of many rows (a CSV export) that would otherwise
    /// look entries up page by page. Reference Lists are a few dozen to a few hundred entries per Tenant.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ReferenceEntrySummary>> ListAsync(ReferenceList list, CancellationToken cancellationToken);

    /// <summary>Pre-load: the entries migrated from these legacy rows of <paramref name="legacySource"/>, by legacy ID.</summary>
    Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(
        ReferenceList list, string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken cancellationToken);
}

/// <summary>An entry as other modules see it. <paramref name="Name"/> is pt-BR; the translations are null when not given.</summary>
public sealed record ReferenceEntrySummary(Guid Id, string? Code, string Name, string? NameEn, string? NameEs, bool Active)
{
    /// <summary>The name a User reading in <paramref name="language"/> sees: its translation, or the pt-BR name.</summary>
    public string NameIn(string? language) => language switch
    {
        "en" => NameEn ?? Name,
        "es" => NameEs ?? Name,
        _ => Name,
    };
}

/// <summary>
/// Where each Office is (ADR-0054 §2), for the Calendar, which gives each Office the state and municipal Firm Holidays of its
/// place. Every Office, active or not: past months of a Professional may be counted on an Office closed since.
/// </summary>
public interface IOfficeLocations
{
    Task<IReadOnlyList<OfficeLocation>> ListOfficesAsync(CancellationToken cancellationToken);
}

/// <summary>An Office's place: its country (ISO alpha-2), and in Brazil its IBGE Municipality and that Municipality's UF (null when unknown).</summary>
public sealed record OfficeLocation(Guid Id, string? Code, string Name, bool Active, string CountryCode, string? MunicipalityCode, string? Uf);
