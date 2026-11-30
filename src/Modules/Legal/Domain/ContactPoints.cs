namespace LegalDesk.Modules.Legal.Domain;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PhoneKind>))]
public enum PhoneKind
{
    Mobile,
    Landline,
    Fax,
    Other,
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SocialNetwork>))]
public enum SocialNetwork
{
    LinkedIn,
    Instagram,
    Facebook,
    X,
    YouTube,
    TikTok,
    Website,
    Other,
}

/// <summary>
/// A Contact Point of a Person (glossary; ADR-0035 §1, §3): an address, e-mail, phone or Social Profile. Its id is kept for
/// life, because roles (and other modules, ADR-0031) reference it. It is archived, never deleted; an archived one is never main.
/// </summary>
public interface IContactPoint
{
    Guid Id { get; }
    string? LegacyId { get; }
    bool Main { get; }
    DateTimeOffset? ArchivedAt { get; }
    void Archive(DateTimeOffset now);
    void Restore();
}

/// <summary>A Contact Point as a request sends it: <see cref="Id"/> (or <see cref="LegacyId"/>) names a saved one.</summary>
public interface IContactPointData
{
    Guid? Id { get; }
    string? LegacyId { get; }
    bool Main { get; }
    bool Archived { get; }
}

/// <summary>A Person's e-mail address, as typed (trimmed). Compared ignoring case.</summary>
public sealed class PersonEmail(Guid id) : IContactPoint
{
    public Guid Id { get; private set; } = id;
    public string Address { get; private set; } = "";
    public string? Label { get; private set; }
    public bool Main { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>The legacy key (ADR-0016), filled by the Pre-load of contact points.</summary>
    public string? LegacyId { get; private set; }

    internal void Set(EmailData data)
    {
        LegacyId = data.LegacyId ?? LegacyId;
        Address = (data.Address ?? "").Trim();
        Label = ContactText.Blank(data.Label);
        Main = data.Main;
    }

    internal void SetAddress(string address) => Address = address.Trim();

    internal void SetMain(bool main) => Main = main && ArchivedAt is null;

    public bool SameAs(string address) => ContactText.EmailKey(Address) == ContactText.EmailKey(address);

    public void Archive(DateTimeOffset now)
    {
        ArchivedAt ??= now;
        Main = false;
    }

    public void Restore() => ArchivedAt = null;
}

/// <summary>A Person's phone number, kept as typed, with its digits for search and duplicate checks.</summary>
public sealed class PersonPhone(Guid id) : IContactPoint
{
    public Guid Id { get; private set; } = id;
    public string Number { get; private set; } = "";

    /// <summary>The number's digits only (written by the application): duplicates, search and future integrations.</summary>
    public string? Digits { get; private set; }

    public PhoneKind Kind { get; private set; } = PhoneKind.Other;

    /// <summary>Reachable on WhatsApp (ADR-0035 §2); nothing calls WhatsApp yet.</summary>
    public bool WhatsApp { get; private set; }

    public string? Label { get; private set; }
    public bool Main { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }
    public string? LegacyId { get; private set; }

    internal void Set(PhoneData data)
    {
        LegacyId = data.LegacyId ?? LegacyId;
        SetNumber(data.Number ?? "");
        Kind = data.Kind ?? PhoneKind.Other;
        WhatsApp = data.WhatsApp;
        Label = ContactText.Blank(data.Label);
        Main = data.Main;
    }

    internal void SetNumber(string number)
    {
        Number = number.Trim();
        Digits = ContactText.Digits(Number) is { Length: > 0 } digits ? digits : null; // Oracle stores "" as NULL
    }

    internal void SetMain(bool main) => Main = main && ArchivedAt is null;

    public void Archive(DateTimeOffset now)
    {
        ArchivedAt ??= now;
        Main = false;
    }

    public void Restore() => ArchivedAt = null;
}

/// <summary>
/// A Person's Social Profile (glossary; ADR-0035 §2): a network and the handle or address as typed. Its external ID is filled
/// only by a future integration that confirms the profile; Users never type it.
/// </summary>
public sealed class PersonSocialProfile(Guid id) : IContactPoint
{
    public Guid Id { get; private set; } = id;
    public SocialNetwork Network { get; private set; }
    public string Handle { get; private set; } = "";

    /// <summary>The handle normalised (<see cref="ContactText.HandleKey"/>): duplicates within the Person.</summary>
    public string? HandleKey { get; private set; }

    public string? ExternalId { get; private set; }
    public string? Label { get; private set; }
    public bool Main { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }
    public string? LegacyId { get; private set; }

    internal void Set(SocialProfileData data)
    {
        LegacyId = data.LegacyId ?? LegacyId;
        Handle = (data.Handle ?? "").Trim();
        HandleKey = ContactText.HandleKey(Handle) is { Length: > 0 } key ? key : null;
        Network = ContactText.NetworkOf(Handle) ?? data.Network ?? SocialNetwork.Other;
        Label = ContactText.Blank(data.Label);
        Main = data.Main;
    }

    internal void SetMain(bool main) => Main = main && ArchivedAt is null;

    public void Archive(DateTimeOffset now)
    {
        ArchivedAt ??= now;
        Main = false;
    }

    public void Restore() => ArchivedAt = null;
}

public sealed record EmailData(string Address, string? Label = null, bool Main = false, Guid? Id = null, bool Archived = false, string? LegacyId = null)
    : IContactPointData;

public sealed record PhoneData(
    string Number, PhoneKind? Kind = null, bool WhatsApp = false, string? Label = null, bool Main = false, Guid? Id = null, bool Archived = false,
    string? LegacyId = null) : IContactPointData;

public sealed record SocialProfileData(
    string Handle, SocialNetwork? Network = null, string? Label = null, bool Main = false, Guid? Id = null, bool Archived = false, string? LegacyId = null)
    : IContactPointData;

/// <summary>Normalisation shared by the Contact Points, the validator and the merge (docs/specs/person-contacts-and-names.md).</summary>
public static class ContactText
{
    public static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static string EmailKey(string address) => address.Trim().ToLowerInvariant();

    public static string Digits(string number) => new(number.Where(char.IsAsciiDigit).ToArray());

    /// <summary>
    /// A handle or an http(s) address: no other scheme (javascript:, data:, mailto:…), no spaces or control characters, so a
    /// profile is never a link to anything but a web page.
    /// </summary>
    public static bool IsSafeHandle(string handle)
    {
        var text = handle.Trim();
        if (text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return false;
        }

        var scheme = System.Text.RegularExpressions.Regex.Match(text, "^[A-Za-z][A-Za-z0-9+.-]*:");
        return !scheme.Success || text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A handle or URL without scheme, "www.", a leading "@" or a trailing "/", in lower case.</summary>
    public static string HandleKey(string handle)
    {
        var key = handle.Trim().ToLowerInvariant();
        foreach (var prefix in new[] { "https://", "http://" })
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal))
            {
                key = key[prefix.Length..];
            }
        }

        if (key.StartsWith("www.", StringComparison.Ordinal))
        {
            key = key[4..];
        }

        return key.TrimStart('@').TrimEnd('/');
    }

    private static readonly (string Host, SocialNetwork Network)[] Hosts =
    [
        ("linkedin.com", SocialNetwork.LinkedIn), ("instagram.com", SocialNetwork.Instagram), ("facebook.com", SocialNetwork.Facebook),
        ("fb.com", SocialNetwork.Facebook), ("x.com", SocialNetwork.X), ("twitter.com", SocialNetwork.X), ("youtube.com", SocialNetwork.YouTube),
        ("youtu.be", SocialNetwork.YouTube), ("tiktok.com", SocialNetwork.TikTok),
    ];

    /// <summary>The network a URL belongs to (a known network's host, or any other web address: Website); null for a plain handle.</summary>
    public static SocialNetwork? NetworkOf(string handle)
    {
        var text = handle.Trim();
        var isUrl = text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        var key = HandleKey(text);
        var host = key.Split('/', 2)[0];
        foreach (var (known, network) in Hosts)
        {
            if (host == known || host.EndsWith("." + known, StringComparison.Ordinal))
            {
                return network;
            }
        }

        return isUrl ? SocialNetwork.Website : null;
    }
}

/// <summary>Applies a list of Contact Points sent by a screen to the saved ones: matched by id (or legacy key); left out means archived.</summary>
internal static class ContactPointList
{
    public static void Sync<T, TData>(List<T> saved, IReadOnlyList<TData> incoming, Func<Guid, T> create, Action<T, TData> set, DateTimeOffset now)
        where T : class, IContactPoint
        where TData : IContactPointData
    {
        var matched = new HashSet<T>(ReferenceEqualityComparer.Instance);
        foreach (var input in incoming)
        {
            var existing = input.Id is { } id ? saved.FirstOrDefault(a => a.Id == id)
                : input.LegacyId is { } legacyId ? saved.FirstOrDefault(a => a.LegacyId == legacyId) : null;
            if (existing is not null && matched.Contains(existing))
            {
                existing = null; // the same id twice: the second is a new entry
            }

            if (input.Archived)
            {
                // Archiving keeps the entry exactly as it was saved: values sent with it are ignored, so nothing unchecked is
                // stored. An entry that was never saved can't be archived (the validator refuses it); it is not created.
                if (existing is not null)
                {
                    matched.Add(existing);
                    existing.Archive(now);
                }

                continue;
            }

            if (existing is null)
            {
                existing = create(Guid.CreateVersion7(now));
                saved.Add(existing);
            }

            matched.Add(existing);
            set(existing, input); // validated like any active entry, restored ones included
            existing.Restore();
        }

        // Removing a Contact Point archives it (ADR-0035 §3): roles and other modules may still reference it.
        foreach (var gone in saved.Where(a => !matched.Contains(a)))
        {
            gone.Archive(now);
        }
    }
}
