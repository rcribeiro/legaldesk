using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>The kinds of E-billing Code (ADR-0037 §1). Stored as text with a CHECK constraint.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<EbillingCodeType>))]
public enum EbillingCodeType
{
    Phase,
    Task,
    Activity,
    Expense,
}

/// <summary>
/// A named list of E-billing Codes the Tenant keeps (glossary: Code Set; ADR-0037 §1), such as the UTBMS litigation codes
/// with the ABA activity codes, or a Client's own subset. Never deleted: deactivated. Its <see cref="Key"/> is copied onto
/// Time Entries, so it never changes.
/// </summary>
public sealed class EbillingCodeSet : IVersioned
{
    public const int KeyMaxLength = 30;
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 1000;
    public const int SourceMaxLength = 500;
    public const int NoticeMaxLength = 1000;

    /// <summary>At most this many codes per set: keeps the pickers' payload bounded (docs/specs/ebilling.md, Volumes and performance).</summary>
    public const int MaxCodes = 2000;

    private readonly List<EbillingCode> _codes = [];

    private EbillingCodeSet()
    {
        Key = Name = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>The set's key, upper case, unique per Tenant; copied onto entries as text (ADR-0037 §4).</summary>
    public string Key { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    /// <summary>An inactive set can't be chosen for an E-billing Profile; Profiles already using it keep working.</summary>
    public bool Active { get; private set; }

    /// <summary>For an activated official set: where it comes from (body and URL), its version and its copyright notice, verbatim.</summary>
    public string? Source { get; private set; }

    public string? SourceVersion { get; private set; }

    public string? Notice { get; private set; }

    /// <summary>The official seed set this set was activated from (<c>EbillingSeedSets</c>); null for a set made here.</summary>
    public string? SeedKey { get; private set; }

    public IReadOnlyList<EbillingCode> Codes => _codes;

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static EbillingCodeSet Create(string key, string name, string? description, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        Key = key.Trim().ToUpperInvariant(),
        Name = name.Trim(),
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
        Active = true,
        CreatedBy = user,
        CreatedAt = now,
        UpdatedBy = user,
        UpdatedAt = now,
    };

    /// <summary>A copy of an official seed set, with its source, version and notice (ADR-0037 §1).</summary>
    public static EbillingCodeSet FromSeed(EbillingSeedSet seed, string key, string user, DateTimeOffset now)
    {
        var set = Create(key, seed.Name, seed.Description, user, now);
        set.Source = seed.Source;
        set.SourceVersion = seed.Version;
        set.Notice = seed.Notice;
        set.SeedKey = seed.Key;
        foreach (var phase in seed.Codes.Where(c => c.Type == EbillingCodeType.Phase))
        {
            set.AddCode(phase.Type, phase.Code, phase.Name, null, user, now);
        }

        foreach (var code in seed.Codes.Where(c => c.Type != EbillingCodeType.Phase))
        {
            var phase = code.Phase is null ? null : set._codes.Single(c => c.Type == EbillingCodeType.Phase && c.Code == code.Phase);
            set.AddCode(code.Type, code.Code, code.Name, phase?.Id, user, now);
        }

        return set;
    }

    public void Update(string name, string? description, bool active, string user, DateTimeOffset now)
    {
        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Active = active;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    public EbillingCode AddCode(EbillingCodeType type, string code, string name, Guid? phaseId, string user, DateTimeOffset now)
    {
        var added = EbillingCode.Create(Id, type, code, name, phaseId, now);
        _codes.Add(added);
        UpdatedBy = user;
        UpdatedAt = now;
        return added;
    }

    /// <summary>Marks the set changed when one of its codes changes, so its version moves and caches refresh.</summary>
    public void Touch(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now;
    }
}

/// <summary>
/// One code of a Code Set (glossary: E-billing Code): a phase, a task (under a phase when the set has phases), an activity or
/// an expense. Deactivated, never deleted; entries keep its text (ADR-0037 §4).
/// </summary>
public sealed class EbillingCode
{
    public const int CodeMaxLength = 10; // LEDES XML task_code / task_activity: string 10
    public const int NameMaxLength = 200;

    private EbillingCode()
    {
        Code = Name = "";
    }

    public Guid Id { get; private set; }

    public Guid CodeSetId { get; private set; }

    public EbillingCodeType Type { get; private set; }

    /// <summary>The code, upper case, without spaces; unique per set and type.</summary>
    public string Code { get; private set; }

    public string Name { get; private set; }

    /// <summary>A task's phase, a code of the same set (foreign key); null for other types and for tasks of a set without phases.</summary>
    public Guid? PhaseId { get; private set; }

    public bool Active { get; private set; }

    internal static EbillingCode Create(Guid setId, EbillingCodeType type, string code, string name, Guid? phaseId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        CodeSetId = setId,
        Type = type,
        Code = Normalize(code),
        Name = name.Trim(),
        PhaseId = type == EbillingCodeType.Task ? phaseId : null,
        Active = true,
    };

    public void Update(string name, bool active)
    {
        Name = name.Trim();
        Active = active;
    }

    /// <summary>Codes are compared and stored upper case and trimmed.</summary>
    public static string Normalize(string code) => code.Trim().ToUpperInvariant();
}

/// <summary>The codes copied onto a Time Entry (ADR-0037 §4): the Code Set's key and the codes' text, never links.</summary>
public sealed record EbillingCodes(string CodeSet, string? Phase, string? Task, string? Activity);

/// <summary>One official Code Set shipped with the product (ADR-0037 §1), read from <c>Data/Utbms</c>.</summary>
public sealed record EbillingSeedSet(
    string Key, string Name, string? Description, string Source, string Version, string Notice, IReadOnlyList<EbillingSeedCode> Codes);

public sealed record EbillingSeedCode(EbillingCodeType Type, string Code, string Name, string? Phase);
