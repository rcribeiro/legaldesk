namespace LegalDesk.Modules.Billing.Domain;

/// <summary>Where a Pre-bill Batch stands (ADR-0047 §12; milestone 2 has no pause yet, docs/specs/prebill-emission.md §3.10).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillBatchState>))]
public enum PrebillBatchState
{
    /// <summary>The worker is turning its criteria into units.</summary>
    Expanding,

    Running,
    Finished,
    Canceled,
}

/// <summary>Which arrangements a batch takes (milestone 2: arrangements, Clients or all; Batch Filters come in milestone 4).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillBatchCriterion>))]
public enum PrebillBatchCriterion
{
    Arrangements,
    Clients,
    All,
}

/// <summary>
/// A Pre-bill Batch (glossary; ADR-0047): one generation of Pre-bills, with the parameters it was started with and who started it.
/// The worker expands it into one unit per Billing Arrangement; each unit commits on its own. Progress is counted from the units,
/// never from counters every unit would update (ADR-0047 §9).
/// </summary>
public sealed class PrebillBatch
{
    /// <summary>At most this many arrangements or Clients in one batch's selection.</summary>
    public const int MaxSelection = 500;

    private PrebillBatch()
    {
        ItemKinds = RequestedBy = "";
    }

    public Guid Id { get; private set; }

    /// <summary>Sequential per Tenant, as the screens say "lote 128".</summary>
    public long Number { get; private set; }

    public PrebillBatchState State { get; private set; }
    public PrebillBatchCriterion Criterion { get; private set; }

    /// <summary>The ids chosen (arrangements or Clients) as a JSON array; null for all.</summary>
    public string? Selection { get; private set; }

    public DateOnly? FeesFrom { get; private set; }
    public DateOnly FeesTo { get; private set; }
    public string ItemKinds { get; private set; }

    /// <summary>The batch whose failures or Billing Issues this one re-runs (ADR-0047 §12).</summary>
    public Guid? ParentId { get; private set; }

    public string RequestedBy { get; private set; }
    public Guid? ProfileId { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>
    /// "user:key" from the client's <c>Idempotency-Key</c>: the same key from the same User returns the same batch. One column, so its
    /// unique index ignores batches without a key on both databases (a composite with a null part collides on Oracle).
    /// </summary>
    public string? IdempotencyKey { get; private set; }

    public static string? KeyOf(string user, string? key) => key is null ? null : $"{user}:{key}";

    public DateTimeOffset? ExpandedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public string? CanceledBy { get; private set; }

    public IReadOnlyList<Guid> SelectedIds => string.IsNullOrEmpty(Selection) ? [] : System.Text.Json.JsonSerializer.Deserialize<List<Guid>>(Selection) ?? [];

    internal static PrebillBatch Start(
        long number, PrebillBatchCriterion criterion, IReadOnlyCollection<Guid> ids, DateOnly? feesFrom, DateOnly feesTo, string itemKinds,
        Guid? parentId, string user, Guid? profileId, string? idempotencyKey, DateTimeOffset now) => new()
        {
            Id = Guid.CreateVersion7(now),
            Number = number,
            State = PrebillBatchState.Expanding,
            Criterion = criterion,
            Selection = ids.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(ids),
            FeesFrom = feesFrom,
            FeesTo = feesTo,
            ItemKinds = itemKinds,
            ParentId = parentId,
            RequestedBy = user,
            ProfileId = profileId,
            RequestedAt = now,
            IdempotencyKey = KeyOf(user, idempotencyKey),
        };

    internal void Expanded(DateTimeOffset now)
    {
        if (State == PrebillBatchState.Expanding)
        {
            State = PrebillBatchState.Running;
        }

        ExpandedAt ??= now;
    }

    internal void Cancel(string user, DateTimeOffset now)
    {
        State = PrebillBatchState.Canceled;
        CanceledBy = user;
        FinishedAt ??= now;
    }
}

/// <summary>How a batch unit ended (ADR-0047 §3), or that it hasn't yet.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillUnitOutcome>))]
public enum PrebillUnitOutcome
{
    Queued,
    Running,
    Generated,
    NothingToBill,
    BillingIssues,
    Failed,

    /// <summary>The arrangement is claimed by another running batch (ADR-0047 §6); the unit links to it.</summary>
    SkippedInOtherBatch,

    Canceled,
}

/// <summary>
/// One Billing Arrangement of a batch (ADR-0047 §3): it ends in exactly one outcome, committed with the Pre-bill it generated. Its
/// job in the worker queue (<c>prebill-unit</c>) carries the lease and the retries (ADR-0047 §4-5).
/// </summary>
public sealed class PrebillBatchUnit : LegalDesk.Platform.Tenancy.Contracts.IVersioned
{
    public const int NoteMaxLength = 2000;

    private PrebillBatchUnit()
    {
    }

    public Guid Id { get; private set; }
    public Guid BatchId { get; private set; }
    public Guid ArrangementId { get; private set; }
    public Guid ClientId { get; private set; }
    public PrebillUnitOutcome Outcome { get; private set; }

    /// <summary>Billable items counted at expansion: the order units run in (largest first) and the progress by weight.</summary>
    public int Weight { get; private set; }

    public Guid? JobId { get; private set; }
    public int Attempts { get; private set; }
    public Guid? PrebillId { get; private set; }

    /// <summary>The batch that held the arrangement, for <see cref="PrebillUnitOutcome.SkippedInOtherBatch"/>.</summary>
    public Guid? OtherBatchId { get; private set; }

    public string? ErrorCode { get; private set; }

    /// <summary>What the operator reads: which open Pre-bills hold the rest, the Issues raised (spec §3.4 step 8).</summary>
    public string? Note { get; private set; }

    public int Issues { get; private set; }

    /// <summary>
    /// Sections of its Pre-bill left with nobody who may review (<i>Sem revisor</i>; ADR-0060 §3): a warning, never a refusal. The batch
    /// page lists the units that have some, each linking to its Pre-bill's <i>Sem revisor</i> filter.
    /// </summary>
    public int SectionsWithoutReviewer { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>A concurrency token: a cancel and a worker never both win (ADR-0047 §12).</summary>
    public int Version { get; private set; }

    void LegalDesk.Platform.Tenancy.Contracts.IVersioned.IncrementVersion() => Version++;

    public bool Ended => Outcome is not (PrebillUnitOutcome.Queued or PrebillUnitOutcome.Running);

    internal static PrebillBatchUnit Queue(Guid batchId, Guid arrangementId, Guid clientId, int weight, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        BatchId = batchId,
        ArrangementId = arrangementId,
        ClientId = clientId,
        Weight = weight,
        Outcome = PrebillUnitOutcome.Queued,
    };

    internal static PrebillBatchUnit Skipped(Guid batchId, Guid arrangementId, Guid clientId, int weight, Guid otherBatchId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        BatchId = batchId,
        ArrangementId = arrangementId,
        ClientId = clientId,
        Weight = weight,
        Outcome = PrebillUnitOutcome.SkippedInOtherBatch,
        OtherBatchId = otherBatchId,
        FinishedAt = now,
    };

    internal void Enqueued(Guid jobId) => JobId = jobId;

    internal void Start(DateTimeOffset now)
    {
        Outcome = PrebillUnitOutcome.Running;
        Attempts++;
        StartedAt ??= now;
    }

    internal void End(
        PrebillUnitOutcome outcome, DateTimeOffset now, Guid? prebillId = null, string? note = null, int issues = 0, string? errorCode = null,
        int sectionsWithoutReviewer = 0)
    {
        Outcome = outcome;
        SectionsWithoutReviewer = sectionsWithoutReviewer;
        PrebillId = prebillId;
        Note = note is { Length: > NoteMaxLength } ? note[..NoteMaxLength] : note;
        Issues = issues;
        ErrorCode = errorCode;
        FinishedAt = now;
    }
}

/// <summary>An arrangement is in at most one running batch (ADR-0047 §6): the claim's key is the arrangement.</summary>
public sealed class PrebillArrangementClaim
{
    private PrebillArrangementClaim()
    {
    }

    public Guid ArrangementId { get; private set; }
    public Guid BatchId { get; private set; }
    public Guid UnitId { get; private set; }
    public DateTimeOffset ClaimedAt { get; private set; }

    internal static PrebillArrangementClaim Create(Guid arrangementId, Guid batchId, Guid unitId, DateTimeOffset now) =>
        new() { ArrangementId = arrangementId, BatchId = batchId, UnitId = unitId, ClaimedAt = now };
}
