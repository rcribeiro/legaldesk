using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
namespace LegalDesk.Modules.Legal.Domain;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PersonKind>))]
public enum PersonKind
{
    Individual,
    Company,
    Foreign,
}

/// <summary>
/// One real individual, company or foreign entity known to the Tenant (glossary: Person, ADR-0024). Clients and Payors
/// are roles of a Person; editing the identity here changes it for every role.
/// </summary>
public sealed class Person : IVersioned
{
    private readonly List<Address> _addresses = [];

    private Person()
    {
        Name = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }
    public PersonKind Kind { get; private set; }
    public string Name { get; private set; }
    public string? TradeName { get; private set; }

    /// <summary>The name's search key (ListText.SearchKey): lists find and sort by it ignoring case and accents.</summary>
    public string? NameSearch { get; private set; }

    /// <summary>The trade name's search key.</summary>
    public string? TradeNameSearch { get; private set; }

    /// <summary>CPF or CNPJ without punctuation (null for Foreign); unique per Tenant.</summary>
    public string? TaxId { get; private set; }

    public string? StateRegistration { get; private set; }
    public string? MunicipalRegistration { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public IReadOnlyList<Address> Addresses => _addresses;

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_cliente</c>; null for rows created here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; private set; }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Open Data Issues of this record (ADR-0028), kept up to date by the Data Issues module, for list filters.</summary>
    public int OpenDataIssues { get; private set; }

    /// <summary>
    /// Set when this Person was merged into another (ADR-0028): it stays as a tombstone, with its legacy key, so a later
    /// Pre-load or the Delta resolves it to the kept Person instead of recreating it. Its roles moved to the kept Person.
    /// </summary>
    public Guid? MergedIntoId { get; private set; }

    public DateTimeOffset? MergedAt { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static Person Create(PersonData data, string user, DateTimeOffset now)
    {
        var person = new Person { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        person.Update(data, user, now);
        return person;
    }

    /// <summary>Applies already-validated data (see PersonValidator).</summary>
    public void Update(PersonData data, string user, DateTimeOffset now)
    {
        SetIdentity(data, user, now);
        UpdateAddresses(data, now);
    }

    /// <summary>The identity fields only (addresses untouched), e.g. the values chosen when merging.</summary>
    internal void SetIdentity(PersonData data, string user, DateTimeOffset now)
    {
        Kind = data.Kind;
        Name = data.Name.Trim();
        TradeName = Blank(data.TradeName);
        NameSearch = ListText.SearchKey(Name);
        TradeNameSearch = ListText.SearchKey(TradeName);
        TaxId = data.Kind == PersonKind.Foreign || string.IsNullOrWhiteSpace(data.TaxId) ? null : Domain.TaxId.Normalize(data.TaxId);
        StateRegistration = Blank(data.StateRegistration);
        MunicipalRegistration = Blank(data.MunicipalRegistration);
        Email = Blank(data.Email);
        Phone = Blank(data.Phone);
        UpdatedBy = user;
        UpdatedAt = now;
    }

    internal void MergeInto(Person kept, string user, DateTimeOffset now)
    {
        MergedIntoId = kept.Id;
        MergedAt = now;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    private void UpdateAddresses(PersonData data, DateTimeOffset now)
    {
        // Addresses keep their identity when the caller sends their id (a Payor may point at one).
        var incoming = data.Addresses ?? [];
        _addresses.RemoveAll(a => incoming.All(i => i.Id != a.Id && (i.LegacyId is null || i.LegacyId != a.LegacyId)));
        foreach (var input in incoming)
        {
            var existing = input.Id is { } id ? _addresses.FirstOrDefault(a => a.Id == id)
                : input.LegacyId is { } legacyId ? _addresses.FirstOrDefault(a => a.LegacyId == legacyId) : null;
            if (existing is null)
            {
                existing = new Address(Guid.CreateVersion7(now));
                _addresses.Add(existing);
            }
            existing.Set(input);
        }
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// A Person's postal address. Exactly one is main when there are any. A Brazilian address points at its Municipality
/// (ADR-0032): its city and state are the Municipality's, so they are not stored. A foreign address keeps free-text city
/// and region. A migrated Brazilian address that matched no Municipality keeps its legacy text until a User picks one
/// (Data Issue <c>unknown-municipality</c>).
/// </summary>
public sealed class Address(Guid id)
{
    public Guid Id { get; private set; } = id;
    public string Street { get; private set; } = "";
    public string? Number { get; private set; }
    public string? Complement { get; private set; }
    public string? District { get; private set; }
    public string? PostalCode { get; private set; }

    /// <summary>Free-text city: foreign addresses, and migrated Brazilian ones without a Municipality.</summary>
    public string? City { get; private set; }

    /// <summary>Free-text state or region: foreign addresses, and migrated Brazilian ones without a Municipality.</summary>
    public string? State { get; private set; }

    /// <summary>The Municipality's 7-digit IBGE code (Brazilian addresses only); a foreign key to the Localities module.</summary>
    public string? MunicipalityCode { get; private set; }

    /// <summary>ISO 3166-1 alpha-2, e.g. BR.</summary>
    public string Country { get; private set; } = "BR";

    public bool Main { get; private set; }

    /// <summary>The legacy address key (ADR-0016), so migrated Payors can find their billing address.</summary>
    public string? LegacyId { get; private set; }

    internal void Set(AddressData data)
    {
        LegacyId = data.LegacyId ?? LegacyId;
        Street = data.Street.Trim();
        Number = data.Number?.Trim();
        Complement = data.Complement?.Trim();
        District = data.District?.Trim();
        PostalCode = data.PostalCode is null ? null : new string(data.PostalCode.Where(char.IsAsciiLetterOrDigit).ToArray());
        Country = string.IsNullOrWhiteSpace(data.Country) ? "BR" : data.Country.Trim().ToUpperInvariant();
        MunicipalityCode = Country == "BR" && !string.IsNullOrWhiteSpace(data.MunicipalityCode) ? data.MunicipalityCode.Trim() : null;
        // With a Municipality, city and state are its own (shown from the Localities module), never stored twice.
        City = MunicipalityCode is null ? Blank(data.City) : null;
        State = MunicipalityCode is null ? Blank(data.State)?.ToUpperInvariant() : null;
        Main = data.Main;
    }

    /// <summary>True when <paramref name="other"/> is the same place, as saved (ids, legacy key and main flag aside).</summary>
    internal bool SamePlaceAs(Address other) =>
        (Street, Number, Complement, District, PostalCode, City, State, Country, MunicipalityCode)
        == (other.Street, other.Number, other.Complement, other.District, other.PostalCode, other.City, other.State, other.Country, other.MunicipalityCode);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record PersonData(
    PersonKind Kind,
    string Name,
    string? TradeName = null,
    string? TaxId = null,
    string? StateRegistration = null,
    string? MunicipalRegistration = null,
    string? Email = null,
    string? Phone = null,
    IReadOnlyList<AddressData>? Addresses = null);

public sealed record AddressData(
    string Street,
    string? Number = null,
    string? Complement = null,
    string? District = null,
    string? PostalCode = null,
    string? City = null,
    string? State = null,
    string? Country = "BR",
    bool Main = false,
    Guid? Id = null,
    string? LegacyId = null,
    string? MunicipalityCode = null);
