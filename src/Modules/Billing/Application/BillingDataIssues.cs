using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>The Data Issues Billing's Pre-load raises on its own records (ADR-0028; docs/specs/prebill-emission.md §6.1).</summary>
public static class BillingDataIssues
{
    /// <summary>A Billing Arrangement itself (its currencies, billing-methods-m3b.md §6.1).</summary>
    public const string Arrangement = "billing-arrangement";

    /// <summary>
    /// A legacy currency of the arrangement or Rate Table has no ISO 4217 code: the record kept a placeholder and is flagged
    /// (<c>CurrencyCheck.Unconfirmed</c>) until a User picks or confirms the currency, or a Pre-load re-run finds an ISO code.
    /// </summary>
    public const string CurrencyNotIso = "currency-not-iso";

    /// <summary>
    /// The legacy billing office (SISJURI's billing Caso <c>PASTA.ORGNCODIG</c>, a LegalDesk 12 rule's <c>ID_ESCRITORIO</c>) is empty or
    /// names an office not brought over: the arrangement kept the office it had and, without one, can't bill (spec §8). The value is the
    /// legacy column and value. Settled when a User saves the arrangement with a billing office, or a re-run finds one.
    /// </summary>
    public const string BillingOfficeNotMigrated = "billing-office-not-migrated";

    /// <summary>Legal's Client (its records are described by Legal); Billing raises only <see cref="PaymentTermsInvalid"/> on it.</summary>
    public const string Client = "client";

    /// <summary>
    /// SISJURI Payment Terms rows (<c>CAD_CLI_DIASVENC</c> on the Client, <c>CAD_CAS_DIASVENC</c> on the arrangement billing the Caso) with a
    /// value missing or out of range: those rows were left out and the rest kept (none left: the firm's default days); the value lists
    /// them (type:value). Settled when a User saves the terms.
    /// </summary>
    public const string PaymentTermsInvalid = "payment-terms-invalid";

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
    public IReadOnlyCollection<string> Entities { get; } = [BillingDataIssues.Instalment, BillingDataIssues.Arrangement];

    public async Task<IReadOnlyDictionary<Guid, DataIssueRecord>> DescribeAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, DataIssueRecord>();
        if (entity == BillingDataIssues.Arrangement)
        {
            foreach (var chunk in recordIds.Chunk(500))
            {
                foreach (var a in await db.Arrangements.AsNoTracking().Where(a => chunk.Contains(a.Id)).Select(a => new { a.Id, a.Code, a.Name }).ToListAsync(ct))
                {
                    result[a.Id] = new DataIssueRecord($"{a.Code} · {a.Name}", $"/billing-arrangements/{a.Id}");
                }
            }

            return result;
        }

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
