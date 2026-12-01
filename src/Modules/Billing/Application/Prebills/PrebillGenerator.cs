using System.Data.Common;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.TimeExpense.Contracts;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Decides what one unit bills for its arrangement (docs/specs/prebill-emission.md §3.4): reads the items through
/// <see cref="IPrebillItems"/> on <see cref="PrebillUnitInput.Transaction"/>, values them and runs the money function, and answers a
/// Pre-bill to write, Billing Issues or nothing to bill. It never writes: <see cref="PrebillUnitRunner"/> does, in the unit's
/// transaction. The platform's is <see cref="EmissionGenerator"/> (hourly and fixed by instalments); tests may register their own.
/// </summary>
public interface IPrebillGenerator
{
    /// <summary>
    /// Runs before the unit's transaction, for work that may wait (the valuation drain, ADR-0041 §6): null to go on, or an outcome that
    /// ends the unit without generating. Holds no lock on the arrangement's items.
    /// </summary>
    Task<PrebillUnitResult?> PrepareAsync(PrebillBatch batch, BillingArrangement arrangement, IReadOnlyList<MatterDays> feesRanges, CancellationToken cancellationToken) =>
        Task.FromResult<PrebillUnitResult?>(null);

    Task<PrebillUnitResult> GenerateAsync(PrebillUnitInput input, CancellationToken cancellationToken);
}

/// <summary>
/// A unit's inputs, read when the unit runs (ADR-0047 §7): the arrangement with its Payors and coverage as they are now, its fees
/// ranges for the batch's period (<see cref="PrebillRouting"/>), and the unit's open transaction.
/// </summary>
public sealed record PrebillUnitInput(
    PrebillBatch Batch,
    PrebillBatchUnit Unit,
    BillingArrangement Arrangement,
    FeeType? FeeType,
    IReadOnlyList<MatterDays> FeesRanges,
    DbTransaction Transaction);
