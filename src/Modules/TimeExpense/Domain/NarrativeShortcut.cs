using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// A Narrative Shortcut (glossary; docs/specs/timesheet-productivity.md §3.8; LegalDesk 12 <c>CAD_TERMOS_SUBSTITUICAO</c>): an
/// abbreviation the Narrative field expands to its full text. A Tenant Admin list; inactive ones stay and never expand.
/// </summary>
public sealed class NarrativeShortcut : IVersioned
{
    /// <summary>LegalDesk 12 <c>TERMO</c> is VARCHAR2(50).</summary>
    public const int AbbreviationMaxLength = 50;

    /// <summary>LegalDesk 12 <c>SUBSTITUICAO</c> is VARCHAR2(4000), a Narrative's length.</summary>
    public const int ExpansionMaxLength = 4000;

    private NarrativeShortcut()
    {
        Abbreviation = AbbreviationKey = Expansion = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    public string Abbreviation { get; private set; }

    /// <summary>The abbreviation ignoring case and accents (ListText.SearchKey): what a typed word is matched by.</summary>
    public string AbbreviationKey { get; private set; }

    public string Expansion { get; private set; }

    public bool Active { get; private set; }

    /// <summary>
    /// The abbreviation's key while active, null while inactive: unique, so two active shortcuts never share an abbreviation (a
    /// partial index isn't portable; NULLs never collide on PostgreSQL or Oracle). Inactive ones may repeat, as in LegalDesk 12.
    /// </summary>
    public string? ActiveKey { get; private set; }

    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    public string CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string UpdatedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static NarrativeShortcut Create(string abbreviation, string expansion, bool active, string user, DateTimeOffset now)
    {
        var shortcut = new NarrativeShortcut { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        shortcut.Update(abbreviation, expansion, active, user, now);
        return shortcut;
    }

    public void Update(string abbreviation, string expansion, bool active, string user, DateTimeOffset now)
    {
        Abbreviation = abbreviation.Trim();
        AbbreviationKey = KeyOf(Abbreviation);
        Expansion = expansion.Trim();
        Active = active;
        ActiveKey = active ? AbbreviationKey : null;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    public static string KeyOf(string abbreviation) => ListText.SearchKey(abbreviation.Trim()) ?? "";

    /// <summary>What the Narrative field can expand: one word of letters, digits, dots, dashes and underscores (narrative-shortcut-text.ts).</summary>
    public static bool Expandable(string abbreviation) =>
        abbreviation.Length > 0 && abbreviation.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_');

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
}
