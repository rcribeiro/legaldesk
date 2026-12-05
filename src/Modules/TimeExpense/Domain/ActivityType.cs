using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// The kind of work a Time Entry records, such as a hearing, research or a meeting (glossary: Activity Type; LegalDesk 12
/// <c>CAD_TIPOATIVIDADE</c>, SISJURI v11 <c>RCR.ATIVIDADE</c>). A Tenant Admin list. Its billable setting, default
/// narrative, names per language and practice areas come with the slices that use them (docs/specs/time-entries.md).
/// </summary>
public sealed class ActivityType : IVersioned
{
    public const int NameMaxLength = 100;

    /// <summary>A Narrative's length (LegalDesk 12 <c>DESCRICAO_PADRAO</c> is VARCHAR2(2000); entries take 4,000).</summary>
    public const int DefaultNarrativeMaxLength = 4000;

    private ActivityType()
    {
        Name = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>The name (LegalDesk 12 <c>DESCRICAO</c>).</summary>
    public string Name { get; private set; }

    /// <summary>The name's search key (ListText.SearchKey): lists find and sort by it ignoring case and accents.</summary>
    public string? NameSearch { get; private set; }

    /// <summary>An inactive Activity Type can't be used on a Time Entry, new or edited (LegalDesk 12 RN-191).</summary>
    public bool Active { get; private set; }

    /// <summary>
    /// The Default Narrative (glossary): the text a new Time Entry's empty Narrative takes when this type is picked
    /// (LegalDesk 12 <c>CAD_TIPOATIVIDADE.DESCRICAO_PADRAO</c>; docs/specs/timesheet-productivity.md §3.5).
    /// </summary>
    public string? DefaultNarrative { get; private set; }

    /// <summary>
    /// Time of this type bills nothing once reviewed (LegalDesk 12 <c>CAD_TIPOATIVIDADE.ZERA_TEMPO_REVISADO</c>,
    /// <c>TimesheetAtividadeNaoCobravel.cs:128-138</c>): when a Pre-bill reviewer gives an entry this type, its Billable Time becomes 0
    /// and stays there; time edits on that line are refused (<c>activity-zeroes-time</c>, docs/specs/prebill-review.md §3.4).
    /// </summary>
    public bool ZeroesBillableTime { get; private set; }

    /// <summary>
    /// Time of this type keeps its Billable Time when a Pre-bill reviewer edits a total (<i>Não ajustar ao editar total</i>;
    /// docs/specs/prebill-review.md §3.5 rule 1): Edit Total spreads the difference over the other lines only. LegalDesk 12's
    /// "participação do cliente" (<c>CAD_TIPOATIVIDADE.PARTICIPACAO_CLI</c>, read by <c>Calculations.cs</c> <c>AlteraValorCaso</c>).
    /// </summary>
    public bool ProtectedFromTotalEdit { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_tipoatividade</c>; null for rows created here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static ActivityType Create(ActivityTypeData data, string user, DateTimeOffset now)
    {
        var type = new ActivityType { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        type.Update(data, user, now);
        return type;
    }

    public void Update(ActivityTypeData data, string user, DateTimeOffset now)
    {
        Name = data.Name.Trim();
        NameSearch = ListText.SearchKey(Name);
        Active = data.Active;
        DefaultNarrative = string.IsNullOrWhiteSpace(data.DefaultNarrative) ? null : data.DefaultNarrative.Trim();
        ZeroesBillableTime = data.ZeroesBillableTime;
        ProtectedFromTotalEdit = data.ProtectedFromTotalEdit;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
}

public sealed record ActivityTypeData(string Name, bool Active, string? DefaultNarrative = null, bool ZeroesBillableTime = false, bool ProtectedFromTotalEdit = false);
