using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>The Data Issues Billing's Pre-load raises on its own records (ADR-0028; docs/specs/prebill-emission.md §6.1).</summary>
public static class BillingDataIssues
{
    /// <summary>A Fixed-fee Instalment migrated from LegalDesk 12 (<c>CAD_REGRA_FATURAMENTO_PARCELA</c>) or SISJURI (<c>SSJR.FAT_CONDVENCIMENTOS</c>).</summary>
    public const string Instalment = "fixed-fee-instalment";

    /// <summary>Its legacy pre-bill is still open: not migrated, so the instalment is pending and the first batch bills it again.</summary>
    public const string InstalmentOnOpenLegacyPrebill = "instalment-on-open-legacy-prebill";

    /// <summary>Its legacy pre-bill is unknown, missing, or invoiced while the instalment said otherwise: billed, never billed twice.</summary>
    public const string InstalmentOnClosedLegacyPrebill = "instalment-on-closed-legacy-prebill";

    /// <summary>A value with more than cents (LegalDesk 12 kept 7 decimals) was rounded to cents.</summary>
    public const string InstalmentValueRounded = "instalment-value-rounded";

    /// <summary>The base value is zero or less.</summary>
    public const string InstalmentValueNotPositive = "instalment-value-not-positive";

    /// <summary>The legacy corrected value was below zero: not used (LegalDesk 12 uses it only above zero).</summary>
    public const string InstalmentCorrectedNotPositive = "instalment-corrected-not-positive";

    /// <summary>The due date was missing and taken from the reference period.</summary>
    public const string InstalmentDueDateRepaired = "instalment-due-date-repaired";

    /// <summary>A pending migrated instalment whose legacy row no longer exists (a re-run or the delta): kept, for the firm to decide.</summary>
    public const string InstalmentRemovedInLegacy = "instalment-removed-in-legacy";

    /// <summary>SISJURI: pending, with a Draft Invoice still open in SISJURI (<c>CONDVENCIMENTOS_MINUTA</c>); the value names it (office/number).</summary>
    public const string InstalmentOnOpenLegacyDraft = "instalment-on-open-legacy-draft";

    /// <summary>SISJURI: billed (F) with no valid invoice linked: billed all the same, never billed twice.</summary>
    public const string InstalmentBilledWithoutInvoice = "instalment-billed-without-invoice";

    /// <summary>SISJURI: a situation other than N, F or W: billed, never billed twice; the value is the situation.</summary>
    public const string InstalmentSituationUnknown = "instalment-situation-unknown";

    /// <summary>SISJURI: the Caso's fixed-fee currency differs from the arrangement's; the value is kept as it was.</summary>
    public const string InstalmentCurrencyDiffers = "instalment-currency-differs";

    /// <summary>SISJURI: no arrangement billed the Matter's fees in the instalment's reference month; it went to the nearest one in time.</summary>
    public const string InstalmentOutsideCoverage = "instalment-outside-coverage";

    /// <summary>
    /// SISJURI: pending, but its Caso is one SISJURI never offers for billing (not fixed, fees closed, registration not final or held in
    /// review, OBJ:457-462); the value names the flags. Kept pending: the firm decides.
    /// </summary>
    public const string InstalmentNotOfferedInLegacy = "instalment-not-offered-in-legacy";

    /// <summary>
    /// SISJURI: the row is flagged <c>EXITO</c> (a hidden checkbox); SISJURI bills it as an ordinary instalment (OBJ:383), so it migrated as
    /// one. The value is the flag. Success fees themselves are <c>RCR.CONDICAOEXITO</c> (billing-methods-m3b.md §3.1.1).
    /// </summary>
    public const string InstalmentFlaggedSuccess = "instalment-flagged-success";

    public static IReadOnlyList<string> InstalmentCodes { get; } =
    [
        InstalmentNotOfferedInLegacy, InstalmentOnOpenLegacyDraft, InstalmentBilledWithoutInvoice, InstalmentSituationUnknown, InstalmentCurrencyDiffers, InstalmentOutsideCoverage,
        InstalmentOnOpenLegacyPrebill, InstalmentOnClosedLegacyPrebill, InstalmentValueRounded, InstalmentValueNotPositive, InstalmentCorrectedNotPositive, InstalmentDueDateRepaired,
        InstalmentRemovedInLegacy, InstalmentFlaggedSuccess,
    ];
}

/// <summary>Names a migrated Fixed-fee Instalment in the Data Issues list: "Parcela 3 · 0016", linking to its arrangement.</summary>
internal sealed class InstalmentDataIssueRecords(BillingDbContext db) : IDataIssueRecords
{
    public IReadOnlyCollection<string> Entities { get; } = [BillingDataIssues.Instalment];

    public async Task<IReadOnlyDictionary<Guid, DataIssueRecord>> DescribeAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, DataIssueRecord>();
        foreach (var chunk in recordIds.Chunk(500))
        {
            var ids = chunk.ToList();
            foreach (var row in await db.Instalments.AsNoTracking().Where(i => ids.Contains(i.Id))
                .Join(db.Arrangements, i => i.ArrangementId, a => a.Id, (i, a) => new { i.Id, i.Number, a.Code, ArrangementId = a.Id }).ToListAsync(ct))
            {
                result[row.Id] = new DataIssueRecord($"{row.Number} · {row.Code}", $"/billing-arrangements/{row.ArrangementId}");
            }
        }

        return result;
    }

    /// <summary>Instalments keep no count of their open issues (no list filters by it yet).</summary>
    public Task OpenIssuesChangedAsync(string entity, IReadOnlyDictionary<Guid, int> openIssues, CancellationToken ct) => Task.CompletedTask;
}
