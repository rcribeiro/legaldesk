namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// One rounding group and month of a Pre-bill (docs/specs/prebill-review.md §3.1, §3.8.1; PE §3.6 step 1): the lines of one Matter billed as
/// one Professional at one rate, invoice Category, currency and factor (and Minimum Period), in one month. Keeps their count, minutes and
/// the exact sum of their values, so the recompute never reads the lines: an edit adjusts its group by difference (§3.8.2 step 4) and the
/// money function runs on the groups (≈ 25,000 for a 1,000,000-line Pre-bill).
/// </summary>
public sealed class PrebillGroup
{
    private PrebillGroup()
    {
        RateCurrency = GroupKey = "";
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }
    public Guid MatterId { get; private set; }

    /// <summary>Its section's position: a section's groups are read by <c>(prebill_id, matter_position, group_key)</c>.</summary>
    public int MatterPosition { get; private set; }

    public Guid BilledAsId { get; private set; }
    public decimal Rate { get; private set; }
    public Guid? InvoiceCategoryId { get; private set; }
    public string RateCurrency { get; private set; }

    /// <summary>To the Pre-bill's currency (the exchange rate the lines were converted with); 1 in one currency.</summary>
    public decimal Factor { get; private set; }

    /// <summary>The first day of the lines' month.</summary>
    public DateOnly Month { get; private set; }

    /// <summary>A Minimum or Excess Period's first day when its time is rounded apart (billing-methods-m3.md §3.3); null otherwise.</summary>
    public DateOnly? RoundingPeriod { get; private set; }

    /// <summary><see cref="PrebillGroupKey.Hash"/>: unique per Pre-bill and section.</summary>
    public string GroupKey { get; private set; }

    public int Lines { get; private set; }
    public int Minutes { get; private set; }

    /// <summary>Σ of the lines' values, exact (never rounded).</summary>
    public decimal ValueSum { get; private set; }

    /// <summary>This row's part of its rounding group's rounded amount (<see cref="PrebillGroups.Amounts"/>), for display.</summary>
    public decimal Amount { get; private set; }

    public PrebillGroupKey Key => new(MatterId, BilledAsId, Rate, InvoiceCategoryId, RateCurrency, Factor, Month, RoundingPeriod);

    public StoredGroup AsStored() => new(Key, Lines, Minutes, ValueSum);

    internal static PrebillGroup Create(Guid prebillId, int matterPosition, StoredGroup group, decimal amount, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        PrebillId = prebillId,
        MatterId = group.Key.MatterId,
        MatterPosition = matterPosition,
        BilledAsId = group.Key.BilledAs,
        Rate = group.Key.Rate,
        InvoiceCategoryId = group.Key.InvoiceCategoryId,
        RateCurrency = group.Key.RateCurrency,
        Factor = group.Key.Factor,
        Month = group.Key.Month,
        RoundingPeriod = group.Key.RoundingPeriod,
        GroupKey = group.Key.Hash(),
        Lines = group.Lines,
        Minutes = group.Minutes,
        ValueSum = group.ValueSum,
        Amount = amount,
    };

    /// <summary>Adds an act's difference (spec §3.8.2 step 4); the amount is set by the caller once every row of the group is known.</summary>
    internal void Add(GroupDelta delta)
    {
        Lines += delta.Lines;
        Minutes += delta.Minutes;
        ValueSum += delta.Value;
    }

    internal void SetAmount(decimal amount) => Amount = amount;
}

/// <summary>
/// A Pre-bill's amounts and recompute generations (spec §3.1 <c>prebill_totals</c>, §3.8.4, §3.8.8 level 8): one row per Pre-bill,
/// separate from the header, so amounts and state never share a row lock. Edits change it by difference in one statement, last
/// before their commit; the re-spread job sets it from the whole Pre-bill.
/// </summary>
public sealed class PrebillTotalsRow
{
    private PrebillTotalsRow()
    {
    }

    public Guid PrebillId { get; private set; }
    public decimal FeesGross { get; private set; }
    public decimal Discounts { get; private set; }
    public decimal FeesNet { get; private set; }
    public decimal Expenses { get; private set; }
    public decimal Total { get; private set; }

    /// <summary>Lines and minutes now: the only copy (the header has none, so edits never lock it, §3.8.8).</summary>
    public int LineCount { get; private set; }

    public int Minutes { get; private set; }

    /// <summary>Bumped by every edit that needs the cross-Matter steps run again (spec §3.8.4).</summary>
    public long RespreadGeneration { get; private set; }

    /// <summary>The generation the last re-spread finished; equal to <see cref="RespreadGeneration"/> when nothing is pending.</summary>
    public long CleanGeneration { get; private set; }

    /// <summary>
    /// Until when a re-spread job holds this Pre-bill (single-flight, spec §3.8.4): another job finds it held and leaves; the holder
    /// releases it and looks at the generation once more, so a change made meanwhile is never left without a job.
    /// </summary>
    public DateTimeOffset? RespreadLeaseUntil { get; private set; }

    /// <summary>Which job holds the lease: renewing and releasing it need this token, so a job whose lease lapsed never frees another's.</summary>
    public Guid? RespreadLeaseToken { get; private set; }

    /// <summary>
    /// How many times in a row a re-spread job queued the next one because the Pre-bill was still dirty (§3.8.4); back to 0 when a pass
    /// writes the clean generation. At <c>PrebillRespread.MaxRequeues</c> the chain stops (logged) and the nightly check takes over.
    /// </summary>
    public int RespreadRequeues { get; private set; }

    /// <summary>The re-spread is behind: amounts that span Matters show "recalculando"; forward and issue answer <c>recalculating</c>.</summary>
    public bool Recalculating => RespreadGeneration != CleanGeneration;

    /// <summary>
    /// Sections not concluded (prebill-review §3.3): every section act changes it by difference under this row's lock (level 8), so
    /// exactly one act sees it reach 0 and rolls the Pre-bill up, without locking the header unless the roll-up changes.
    /// </summary>
    public int OpenSections { get; private set; }

    /// <summary>Sections <i>Concluída com restrições</i>: the roll-up is <i>Revisada com restrições</i> when there is one.</summary>
    public int RestrictedSections { get; private set; }

    internal static PrebillTotalsRow Of(Guid prebillId, IReadOnlyCollection<PrebillMatter> sections, int lines, int minutes)
    {
        var net = sections.Sum(s => s.FeesNet);
        var expenses = sections.Sum(s => s.Expenses);
        return new()
        {
            PrebillId = prebillId,
            FeesGross = sections.Sum(s => s.FeesGross),
            Discounts = sections.Sum(s => s.Discounts),
            FeesNet = net,
            Expenses = expenses,
            Total = net + expenses,
            LineCount = lines,
            Minutes = minutes,
            OpenSections = sections.Count,
        };
    }
}

/// <summary>
/// A review request already answered (spec §3.8.3): its <c>Idempotency-Key</c>, a hash of its body and its outcome, so a retry answers
/// the same without acting twice and a key reused with another body answers <c>idempotency-key-reused</c>. Kept 7 days.
/// </summary>
public sealed class PrebillReviewRequest
{
    public const int KeyMaxLength = 64;

    /// <summary>How long a request is kept (spec §3.8.3).</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromDays(7);

    private PrebillReviewRequest()
    {
        IdempotencyKey = BodyHash = Outcome = "";
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }
    public string IdempotencyKey { get; private set; }

    /// <summary>SHA-256 (hex) of the request's body as sent.</summary>
    public string BodyHash { get; private set; }

    /// <summary>The HTTP status answered.</summary>
    public int Status { get; private set; }

    /// <summary>The answer's body (JSON).</summary>
    public string Outcome { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    internal static PrebillReviewRequest Record(Guid prebillId, string key, string bodyHash, int status, string outcome, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        PrebillId = prebillId,
        IdempotencyKey = key,
        BodyHash = bodyHash,
        Status = status,
        Outcome = outcome,
        CreatedAt = now,
    };
}
