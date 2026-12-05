namespace LegalDesk.Modules.TimeExpense.Domain;

/// <summary>
/// Where the item-status consumer is with a Pre-bill (docs/specs/invoices.md §3.4.1): the generation it applies, its target, the last
/// entry id of its last committed batch, and how many of the Pre-bill's time lines it went through. One row per Pre-bill, written with
/// each batch in the batch's transaction, so a crash resumes after the last committed batch and never skips one.
/// </summary>
public sealed class PrebillItemSync
{
    public const int TargetMaxLength = 20;

    private PrebillItemSync()
    {
        Target = "";
    }

    public Guid PrebillId { get; private set; }
    public int Generation { get; private set; }
    public string Target { get; private set; }
    public Guid? InvoiceRef { get; private set; }

    /// <summary>The last entry id of the last committed batch (the keyset over the Pre-bill's time lines); null before the first.</summary>
    public Guid? AfterEntryId { get; private set; }

    public int Applied { get; private set; }

    /// <summary>The Pre-bill's time lines when the generation started (the progress' denominator).</summary>
    public int Total { get; private set; }

    public bool Finished { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static PrebillItemSync Start(Guid prebillId, int generation, string target, Guid? invoiceRef, int total, DateTimeOffset now) =>
        new() { PrebillId = prebillId, Generation = generation, Target = target, InvoiceRef = invoiceRef, Total = total, UpdatedAt = now };

    /// <summary>A newer generation replaces this one: it starts over from the first line.</summary>
    public void Restart(int generation, string target, Guid? invoiceRef, int total, DateTimeOffset now)
    {
        (Generation, Target, InvoiceRef, Total, AfterEntryId, Applied, Finished, UpdatedAt) = (generation, target, invoiceRef, total, null, 0, false, now);
    }

    /// <summary>A batch went through: the keyset moves to its last id, in the batch's transaction.</summary>
    public void Advance(Guid lastEntryId, int count, DateTimeOffset now)
    {
        (AfterEntryId, Applied, UpdatedAt) = (lastEntryId, Applied + count, now);
    }

    public void Finish(DateTimeOffset now)
    {
        (Finished, UpdatedAt) = (true, now);
    }
}
