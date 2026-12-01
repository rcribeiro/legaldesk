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
    private readonly List<PersonEmail> _emails = [];
    private readonly List<PersonPhone> _phones = [];
    private readonly List<PersonSocialProfile> _socialProfiles = [];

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
    /// <summary>The main e-mail's address, kept by the application for compatibility until the column is dropped (ADR-0035).</summary>
    public string? Email { get; private set; }

    /// <summary>The main phone's number, kept by the application for compatibility until the column is dropped (ADR-0035).</summary>
    public string? Phone { get; private set; }

    /// <summary>The main phone's digits (the Clients list's phone filter, indexed), kept by the application.</summary>
    public string? PhoneDigits { get; private set; }

    /// <summary>Every address, archived ones included (ADR-0035 §3); screens and pickers show <see cref="ActiveAddresses"/>.</summary>
    public IReadOnlyList<Address> Addresses => _addresses;
    public IReadOnlyList<PersonEmail> Emails => _emails;
    public IReadOnlyList<PersonPhone> Phones => _phones;
    public IReadOnlyList<PersonSocialProfile> SocialProfiles => _socialProfiles;
    public IEnumerable<Address> ActiveAddresses => _addresses.Where(a => a.ArchivedAt is null);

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

    /// <summary>
    /// Created on the spot as an Invoice Contact (ADR-0035 §7): its CPF/CNPJ may stay blank when its identity is edited. Other
    /// Persons (Professionals, Clients) keep it required; becoming a Client needs one either way.
    /// </summary>
    public bool CreatedAsInvoiceContact { get; private set; }

    internal void MarkInvoiceContact() => CreatedAsInvoiceContact = true;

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
        if (data.Emails is { } emails)
        {
            ContactPointList.Sync(_emails, emails, id => new PersonEmail(id), (e, d) => e.Set(d), now);
        }
        else
        {
            SetMainEmail(data.Email, now);
        }

        if (data.Phones is { } phones)
        {
            ContactPointList.Sync(_phones, phones, id => new PersonPhone(id), (p, d) => p.Set(d), now);
        }
        else
        {
            SetMainPhone(data.Phone, now);
        }

        if (data.SocialProfiles is { } profiles)
        {
            ContactPointList.Sync(_socialProfiles, profiles, id => new PersonSocialProfile(id), (p, d) => p.Set(d), now);
        }

        MirrorMainContacts();
    }

    /// <summary>
    /// The single e-mail of a caller that sends no list (the Professional screen, the Pre-load): it becomes the main e-mail. The
    /// same address already on the Person becomes main; otherwise the main one is corrected in place, or added; blank archives it.
    /// </summary>
    internal void SetMainEmail(string? email, DateTimeOffset now)
    {
        var active = _emails.Where(e => e.ArchivedAt is null).ToList();
        var main = active.FirstOrDefault(e => e.Main);
        if (Blank(email) is not { } address)
        {
            main?.Archive(now);
            if (main is not null && active.FirstOrDefault(e => e != main) is { } next)
            {
                next.SetMain(true);
            }
        }
        else if (active.FirstOrDefault(e => e.SameAs(address)) is { } same)
        {
            active.ForEach(e => e.SetMain(e == same));
        }
        else if (main is not null)
        {
            main.SetAddress(address);
        }
        else
        {
            var added = new PersonEmail(Guid.CreateVersion7(now));
            added.Set(new EmailData(address, Main: true));
            active.ForEach(e => e.SetMain(false));
            _emails.Add(added);
        }

        MirrorMainContacts();
    }

    /// <summary>The single phone of a caller that sends no list, as <see cref="SetMainEmail"/>; the same digits mean the same phone.</summary>
    internal void SetMainPhone(string? phone, DateTimeOffset now)
    {
        var active = _phones.Where(p => p.ArchivedAt is null).ToList();
        var main = active.FirstOrDefault(p => p.Main);
        var number = Blank(phone);
        var digits = number is null ? "" : ContactText.Digits(number);
        if (number is null)
        {
            main?.Archive(now);
            if (main is not null && active.FirstOrDefault(p => p != main) is { } next)
            {
                next.SetMain(true);
            }
        }
        else if (active.FirstOrDefault(p => digits.Length > 0 ? p.Digits == digits : p.Number == number) is { } same)
        {
            active.ForEach(p => p.SetMain(p == same));
        }
        else if (main is not null)
        {
            main.SetNumber(number);
        }
        else
        {
            var added = new PersonPhone(Guid.CreateVersion7(now));
            added.Set(new PhoneData(number, Main: true));
            active.ForEach(p => p.SetMain(false));
            _phones.Add(added);
        }

        MirrorMainContacts();
    }

    /// <summary>
    /// After a merge moved Contact Points here: the main e-mail and phone are those chosen on the merge screen, when the Person
    /// has them (a value it doesn't have is ignored); otherwise each kind keeps its main one, or its first active one becomes main.
    /// </summary>
    internal void ChooseMainContacts(string? email, string? phone)
    {
        var emails = _emails.Where(e => e.ArchivedAt is null).ToList();
        if (Blank(email) is { } address && emails.FirstOrDefault(e => e.SameAs(address)) is { } chosenEmail)
        {
            emails.ForEach(e => e.SetMain(e == chosenEmail));
        }
        else if (emails.Count > 0 && !emails.Any(e => e.Main))
        {
            emails[0].SetMain(true);
        }

        var phones = _phones.Where(p => p.ArchivedAt is null).ToList();
        var digits = Blank(phone) is { } number ? ContactText.Digits(number) : "";
        if (digits.Length > 0 && phones.FirstOrDefault(p => p.Digits == digits) is { } chosenPhone)
        {
            phones.ForEach(p => p.SetMain(p == chosenPhone));
        }
        else if (phones.Count > 0 && !phones.Any(p => p.Main))
        {
            phones[0].SetMain(true);
        }

        // No choice on the merge screen for Social Profiles: the kept Person's main stays main, or the first active one becomes it.
        var profiles = _socialProfiles.Where(p => p.ArchivedAt is null).OrderBy(p => p.Id).ToList();
        if (profiles.Count > 0 && !profiles.Any(p => p.Main))
        {
            profiles[0].SetMain(true);
        }

        MirrorMainContacts();
    }

    private void MirrorMainContacts()
    {
        Email = _emails.FirstOrDefault(e => e.ArchivedAt is null && e.Main)?.Address;
        var mainPhone = _phones.FirstOrDefault(p => p.ArchivedAt is null && p.Main);
        Phone = mainPhone?.Number;
        PhoneDigits = mainPhone?.Digits;
    }

    /// <summary>
    /// After a merge moved other Persons' Contact Points here: each one this Person already has (e-mail ignoring case, phone by
    /// digits, Social Profile by network and handle) is archived, keeping this Person's own (ADR-0035 §6).
    /// </summary>
    internal void ArchiveDuplicates(IReadOnlySet<Guid> own, DateTimeOffset now)
    {
        static void Dedupe<T>(IEnumerable<T> items, IReadOnlySet<Guid> own, Func<T, string?> key, DateTimeOffset now) where T : IContactPoint
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in items.Where(i => i.ArchivedAt is null).OrderByDescending(i => own.Contains(i.Id)).ThenByDescending(i => i.Main).ThenBy(i => i.Id))
            {
                if (key(item) is { Length: > 0 } k && !seen.Add(k))
                {
                    item.Archive(now);
                }
            }
        }

        Dedupe(_emails, own, e => ContactText.EmailKey(e.Address), now);
        Dedupe(_phones, own, p => p.Digits, now);
        Dedupe(_socialProfiles, own, p => $"{p.Network}:{p.HandleKey}", now);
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
        // Addresses keep their identity when the caller sends their id (a Payor may point at one); one left out is archived.
        ContactPointList.Sync(_addresses, data.Addresses ?? [], id => new Address(id), (a, d) => a.Set(d), now);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// A Person's postal address. Exactly one is main when there are any. A Brazilian address points at its Municipality
/// (ADR-0032): its city and state are the Municipality's, so they are not stored. A foreign address keeps free-text city
/// and region. A migrated Brazilian address that matched no Municipality keeps its legacy text until a User picks one
/// (Data Issue <c>unknown-municipality</c>).
/// </summary>
public sealed class Address(Guid id) : IContactPoint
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

    /// <summary>A short name for the address, e.g. "Financeiro" (ADR-0035 §1).</summary>
    public string? Label { get; private set; }

    /// <summary>Set when a User removed the address: hidden from screens and pickers, never deleted (ADR-0035 §3).</summary>
    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>The legacy address key (ADR-0016), so migrated Payors can find their billing address.</summary>
    public string? LegacyId { get; private set; }

    public void Archive(DateTimeOffset now)
    {
        ArchivedAt ??= now;
        Main = false;
    }

    public void Restore() => ArchivedAt = null;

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
        Label = Blank(data.Label);
        Main = data.Main;
    }

    /// <summary>True when <paramref name="other"/> is the same place, as saved (ids, legacy key and main flag aside).</summary>
    internal bool SamePlaceAs(Address other) =>
        (Street, Number, Complement, District, PostalCode, City, State, Country, MunicipalityCode)
        == (other.Street, other.Number, other.Complement, other.District, other.PostalCode, other.City, other.State, other.Country, other.MunicipalityCode);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <param name="Email">The main e-mail, for callers that send no <paramref name="Emails"/> list (it is then ignored).</param>
/// <param name="Phone">The main phone, for callers that send no <paramref name="Phones"/> list (it is then ignored).</param>
/// <param name="Emails">Every Contact Point of the kind the screen keeps (ADR-0035): one left out is archived. Null leaves the list as it is.</param>
public sealed record PersonData(
    PersonKind Kind,
    string Name,
    string? TradeName = null,
    string? TaxId = null,
    string? StateRegistration = null,
    string? MunicipalRegistration = null,
    string? Email = null,
    string? Phone = null,
    IReadOnlyList<AddressData>? Addresses = null,
    IReadOnlyList<EmailData>? Emails = null,
    IReadOnlyList<PhoneData>? Phones = null,
    IReadOnlyList<SocialProfileData>? SocialProfiles = null);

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
    string? MunicipalityCode = null,
    string? Label = null,
    bool Archived = false) : IContactPointData;
