using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Legal.Domain;

/// <summary>
/// A unit of work and billing for a Client (glossary: Matter, ADR-0024). Dossiers (legal records) belong to a Matter
/// and arrive with the legal-work slice. Who pays it and how it is billed live on its Billing Arrangements (ADR-0045).
/// </summary>
public sealed class Matter : IVersioned
{
    private Matter()
    {
        Number = NumberSort = Code = CodeKey = CodeFormat = Title = NormalizedTitle = CreatedBy = UpdatedBy = "";
        CustomFields = [];
    }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Client Client { get; private set; } = null!;

    /// <summary>Sequential per Client; the legacy number is kept on migration (ADR-0016).</summary>
    public string Number { get; private set; }

    /// <summary>
    /// The number as it sorts (numbers zero-padded to 20 digits, anything else in upper case), so a Client's Matters are
    /// listed highest number first from an index on both databases (docs/specs/matter-search.md, the Client chip).
    /// </summary>
    public string NumberSort { get; private set; }

    public static string SortKeyOf(string number) =>
        number.Length is > 0 and <= 20 && number.All(char.IsAsciiDigit) ? number.PadLeft(20, '0') : number.ToUpperInvariant();

    /// <summary>
    /// The Matter Code (ADR-0049): the Tenant's format applied to the Client's code and the number ("1023/7"). Stored, so
    /// it can be unique and found; rewritten in the background when the format changes.
    /// </summary>
    public string Code { get; private set; }

    /// <summary>The code's key (<see cref="MatterCodeFormat.Key"/>): unique in the Tenant, typed with any separator.</summary>
    public string CodeKey { get; private set; }

    /// <summary>The format pattern <see cref="Code"/> was written with; another one means the rewrite hasn't reached it yet.</summary>
    public string CodeFormat { get; private set; }

    public string Title { get; private set; }

    /// <summary>Title in lower case with single spaces: unique per Client.</summary>
    public string NormalizedTitle { get; private set; }

    /// <summary>The title's search key (ListText.SearchKey): lists find and sort by it ignoring case and accents.</summary>
    public string? TitleSearch { get; private set; }

    public string? Description { get; private set; }
    public Guid? ParentMatterId { get; private set; }

    /// <summary>The Parent Matter, for the list's column and sort (read only; set through <see cref="ParentMatterId"/>).</summary>
    public Matter? ParentMatter { get; private set; }
    public OpenStatus Status { get; private set; }
    public DateOnly OpenedOn { get; private set; }
    public DateOnly? ClosedOn { get; private set; }
    public bool TimeEntriesBlocked { get; private set; }
    public bool ExpensesBlocked { get; private set; }

    /// <summary>Inactive Matters are hidden from pickers; nothing else changes.</summary>
    public bool Active { get; private set; }

    public bool Confidential { get; private set; }

    /// <summary>
    /// The Professionals of the Matter (docs/specs/pilot-fields.md §2): plain ids whose foreign keys to Time &amp; Expense's
    /// <c>professional</c> are added by that module's migration <c>ProfessionalReferences</c> (ADR-0051).
    /// </summary>
    public Guid? ResponsiblePartnerId { get; private set; }

    public Guid? RequestingProfessionalId { get; private set; }
    public Guid? OriginatingProfessionalId { get; private set; }

    /// <summary>Reviews the Matter's time before billing (glossary: Matter Reviewer).</summary>
    public Guid? ReviewerProfessionalId { get; private set; }

    private readonly List<MatterReviewer> otherReviewers = [];

    /// <summary>
    /// The Other Reviewers (glossary): Professionals besides the Responsible Partner and the Matter Reviewer who review the
    /// Matter's time (ADR-0053 §3). Loaded only where included.
    /// </summary>
    public IReadOnlyList<MatterReviewer> OtherReviewers => otherReviewers;

    public Guid? OfficeId { get; private set; }
    public Office? Office { get; private set; }
    public Guid? PracticeAreaId { get; private set; }
    public PracticeArea? PracticeArea { get; private set; }

    /// <summary>A sub-area of <see cref="PracticeAreaId"/> (checked on save).</summary>
    public Guid? PracticeSubareaId { get; private set; }

    public PracticeSubarea? PracticeSubarea { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_cliente</c>; null for rows created here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; private set; }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
    public JsonObject CustomFields { get; private set; }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    /// <summary>Open Data Issues of this record (ADR-0028), kept up to date by the Data Issues module, for list filters.</summary>
    public int OpenDataIssues { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static string Normalize(string title) => string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    public static Matter Create(Client client, string number, MatterCodeFormat format, MatterData data, string user, DateTimeOffset now)
    {
        var matter = new Matter
        {
            Id = Guid.CreateVersion7(now),
            ClientId = client.Id,
            Client = client,
            Number = number,
            NumberSort = SortKeyOf(number),
            Status = OpenStatus.Open,
            Active = true,
            CreatedBy = user,
            CreatedAt = now,
        };
        matter.ApplyCode(format, client.Code);
        matter.Update(data, user, now);
        return matter;
    }

    /// <summary>The rewrite reached this Matter but its new code is another Matter's: it keeps its code (with a Data Issue).</summary>
    internal void MarkCodeFormat(string pattern) => CodeFormat = pattern;

    /// <summary>Pre-load: a migrated code another Matter already has gets the legacy id appended, so it stays unique (ADR-0028).</summary>
    internal void DisambiguateCode(string legacyId)
    {
        Code = $"{Code}~{legacyId}";
        CodeKey = MatterCodeFormat.Key(Code);
    }

    /// <summary>Writes the Matter Code with a format (on creation, a migrated number, or the rewrite after a format change).</summary>
    internal bool ApplyCode(MatterCodeFormat format, string clientCode)
    {
        var code = format.Format(clientCode, Number);
        if (code == Code && CodeFormat == format.Pattern)
        {
            return false;
        }

        Code = code;
        CodeKey = MatterCodeFormat.Key(code);
        CodeFormat = format.Pattern;
        return true;
    }

    /// <summary>Applies already-validated data (see MatterService).</summary>
    public void Update(MatterData data, string user, DateTimeOffset now)
    {
        Title = string.Join(' ', data.Title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        NormalizedTitle = Normalize(data.Title);
        TitleSearch = ListText.SearchKey(Title);
        Description = string.IsNullOrWhiteSpace(data.Description) ? null : data.Description.Trim();
        ParentMatterId = data.ParentMatterId;
        OpenedOn = data.OpenedOn;
        Confidential = data.Confidential;
        ResponsiblePartnerId = data.ResponsiblePartnerId;
        RequestingProfessionalId = data.RequestingProfessionalId;
        OriginatingProfessionalId = data.OriginatingProfessionalId;
        ReviewerProfessionalId = data.ReviewerProfessionalId;
        OfficeId = data.OfficeId;
        PracticeAreaId = data.PracticeAreaId;
        PracticeSubareaId = data.PracticeSubareaId;
        if (data.OtherReviewerIds is { } others)
        {
            SetOtherReviewers(others, user, now);
        }

        CustomFields = data.CustomFields?.DeepClone().AsObject() ?? [];
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>The Other Reviewers' Professionals in their stored order (<see cref="MatterReviewer.Position"/>, then id).</summary>
    public IReadOnlyList<Guid> OtherReviewerIdsInOrder() =>
        otherReviewers.OrderBy(r => r.Position).ThenBy(r => r.ProfessionalId).Select(r => r.ProfessionalId).ToList();

    /// <summary>
    /// Replaces the Other Reviewers with <paramref name="ids"/>, in that order (already validated; the Responsible Partner and the
    /// Matter Reviewer are left out): kept ones keep who added them and when, and take their new position.
    /// </summary>
    internal void SetOtherReviewers(IEnumerable<Guid> ids, string user, DateTimeOffset now)
    {
        var wanted = ids.Where(id => id != ResponsiblePartnerId && id != ReviewerProfessionalId).Distinct().ToList();
        otherReviewers.RemoveAll(r => !wanted.Contains(r.ProfessionalId));
        for (var i = 0; i < wanted.Count; i++)
        {
            if (otherReviewers.Find(r => r.ProfessionalId == wanted[i]) is { } kept)
            {
                if (kept.Position != i)
                {
                    kept.MoveTo(i);
                }
            }
            else
            {
                otherReviewers.Add(MatterReviewer.Of(Id, wanted[i], i, user, now));
            }
        }
    }

    /// <summary>
    /// Pre-load only: the migrated Other Reviewers become <paramref name="migrated"/>, in that order (the legacy order, by
    /// Professional, with the legacy key); rows added on the platform are kept, after them, in their own order. When a re-run adds,
    /// removes or reorders anyone, it returns true and the Matter itself is touched (<see cref="UpdatedAt"/>); the caller marks the
    /// Matter's entry modified so its version goes up even when the clock hasn't moved, and a User
    /// holding the old version gets a conflict instead of saving the previous order back.
    /// </summary>
    internal bool ApplyLegacyReviewers(IReadOnlyList<(Guid ProfessionalId, string LegacyId)> migrated, string source, string user, DateTimeOffset now)
    {
        migrated = migrated.Where(m => m.ProfessionalId != ResponsiblePartnerId && m.ProfessionalId != ReviewerProfessionalId)
            .DistinctBy(m => m.ProfessionalId).ToList();
        var changed = otherReviewers.RemoveAll(r => r.LegacySource == source && migrated.All(m => m.ProfessionalId != r.ProfessionalId)) > 0;
        var platformOnes = otherReviewers.Where(r => migrated.All(m => m.ProfessionalId != r.ProfessionalId))
            .OrderBy(r => r.Position).ThenBy(r => r.ProfessionalId).ToList();
        for (var i = 0; i < migrated.Count; i++)
        {
            var (professionalId, legacyId) = migrated[i];
            if (otherReviewers.Find(r => r.ProfessionalId == professionalId) is { } kept)
            {
                if (kept.Position != i)
                {
                    kept.MoveTo(i);
                    changed = true;
                }
            }
            else
            {
                otherReviewers.Add(MatterReviewer.Of(Id, professionalId, i, user, now, source, legacyId));
                changed = true;
            }
        }

        for (var i = 0; i < platformOnes.Count; i++)
        {
            if (platformOnes[i].Position != migrated.Count + i)
            {
                platformOnes[i].MoveTo(migrated.Count + i);
                changed = true;
            }
        }

        if (changed)
        {
            UpdatedAt = now;
            UpdatedBy = user;
        }

        return changed;
    }

    /// <summary>Pre-load only: the legacy status, blocks and parent, as they are (ADR-0017).</summary>
    internal void ApplyLegacyState(OpenStatus status, DateOnly? closedOn, bool timeEntriesBlocked, bool expensesBlocked, bool active)
    {
        Status = status;
        ClosedOn = status == OpenStatus.Closed ? closedOn : null;
        TimeEntriesBlocked = timeEntriesBlocked;
        ExpensesBlocked = expensesBlocked;
        Active = active;
    }

    internal void SetParent(Guid? parentMatterId) => ParentMatterId = parentMatterId;

    /// <summary>Pre-load only: the Professionals as the legacy system has them (ADR-0017), whatever their role today.</summary>
    internal void ApplyLegacyProfessionals(Guid? responsible, Guid? requesting, Guid? originating, Guid? reviewer)
    {
        ResponsiblePartnerId = responsible;
        RequestingProfessionalId = requesting;
        OriginatingProfessionalId = originating;
        ReviewerProfessionalId = reviewer;
    }

    public StatusChange Close(DateOnly closedOn, string reason, string user, DateTimeOffset now)
    {
        if (Status == OpenStatus.Closed)
        {
            throw new DomainException("already-closed", "The Matter is already closed.");
        }

        var change = Record(StatusChangeKind.Closed, reason, user, now, reasonRequired: true);
        Status = OpenStatus.Closed;
        ClosedOn = closedOn;
        return change;
    }

    public StatusChange Reopen(string reason, string user, DateTimeOffset now)
    {
        if (Status == OpenStatus.Open)
        {
            throw new DomainException("already-open", "The Matter is already open.");
        }

        var change = Record(StatusChangeKind.Reopened, reason, user, now, reasonRequired: true);
        Status = OpenStatus.Open;
        ClosedOn = null;
        return change;
    }

    public StatusChange BlockTimeEntries(bool block, string reason, string user, DateTimeOffset now)
    {
        if (TimeEntriesBlocked == block)
        {
            throw new DomainException("no-change", block ? "Time entries are already blocked." : "Time entries are not blocked.");
        }

        var change = Record(block ? StatusChangeKind.TimeEntriesBlocked : StatusChangeKind.TimeEntriesUnblocked, reason, user, now, reasonRequired: block);
        TimeEntriesBlocked = block;
        return change;
    }

    public StatusChange BlockExpenses(bool block, string reason, string user, DateTimeOffset now)
    {
        if (ExpensesBlocked == block)
        {
            throw new DomainException("no-change", block ? "Expenses are already blocked." : "Expenses are not blocked.");
        }

        var change = Record(block ? StatusChangeKind.ExpensesBlocked : StatusChangeKind.ExpensesUnblocked, reason, user, now, reasonRequired: block);
        ExpensesBlocked = block;
        return change;
    }

    public StatusChange SetActive(bool active, string reason, string user, DateTimeOffset now)
    {
        if (Active == active)
        {
            throw new DomainException("no-change", active ? "The Matter is already active." : "The Matter is already inactive.");
        }

        var change = Record(active ? StatusChangeKind.Reactivated : StatusChangeKind.Deactivated, reason, user, now, reasonRequired: false);
        Active = active;
        return change;
    }

    private StatusChange Record(StatusChangeKind kind, string reason, string user, DateTimeOffset now, bool reasonRequired) =>
        StatusChange.ForMatter(Id, kind, reason, user, now, reasonRequired);
}

public sealed record MatterData(
    string Title,
    string? Description,
    Guid? ParentMatterId,
    DateOnly OpenedOn,
    bool Confidential,
    JsonObject? CustomFields,
    Guid? ResponsiblePartnerId = null,
    Guid? RequestingProfessionalId = null,
    Guid? OriginatingProfessionalId = null,
    Guid? ReviewerProfessionalId = null,
    Guid? OfficeId = null,
    Guid? PracticeAreaId = null,
    Guid? PracticeSubareaId = null,
    IReadOnlyList<Guid>? OtherReviewerIds = null);
