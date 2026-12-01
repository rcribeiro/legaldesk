using System.Data.Common;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Jobs.Contracts;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Decides what one unit bills for its arrangement (docs/specs/prebill-emission.md §3.4): reads the items through
/// <see cref="IPrebillItems"/> on <see cref="PrebillUnitInput.Transaction"/>, values them and runs the money function, and answers a
/// Pre-bill to write, Billing Issues or nothing to bill. It never writes: <see cref="PrebillUnitRunner"/> does, in the unit's
/// transaction. Emission for the hourly and fixed-fee methods is plan step 7; until then the platform registers
/// <see cref="EmissionNotAvailable"/> and tests register their own.
/// </summary>
public interface IPrebillGenerator
{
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

/// <summary>
/// The generator until emission exists (plan step 7): every unit fails at once with <c>emission-not-available</c>, so no wrong
/// Pre-bill can be produced and the batch says why.
/// </summary>
internal sealed class EmissionNotAvailable : IPrebillGenerator
{
    public const string Code = "emission-not-available";

    public Task<PrebillUnitResult> GenerateAsync(PrebillUnitInput input, CancellationToken cancellationToken) =>
        throw new JobFailedException(Code, "Pre-bill emission arrives with plan step 7 of docs/specs/prebill-emission.md.");
}
