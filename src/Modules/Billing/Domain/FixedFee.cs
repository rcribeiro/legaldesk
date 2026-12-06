using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>How a fixed amount is corrected (spec billing-arrangements.md §4.1, billing-methods-m3b.md §3.3; SISJURI <c>TIPOCORRECAO</c> N/I/T).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<FixedFeeCorrection>))]
public enum FixedFeeCorrection
{
    None,
    Index,
    ConversionTable,
}

/// <summary>
/// A Billing Arrangement's fixed-fee terms (spec billing-arrangements.md §4.1; SISJURI <c>CasoCondicoesTipoFatFA.dfm:99-450</c>,
/// LegalDesk 12 <c>_FX</c> columns), stored as columns of the arrangement. Instalments are generated from them
/// (<see cref="FixedFeeSchedule"/>); amounts are billed by the Pre-bill (ADR-0055).
/// </summary>
public sealed record FixedFeeTerms
{
    public const int DescriptionMaxLength = 200;

    public string? Currency { get; init; }

    /// <summary>The amount of each instalment, in <see cref="Currency"/>.</summary>
    public decimal? BaseValue { get; init; }

    /// <summary>The date the base value refers to, for its correction.</summary>
    public DateOnly? BaseDate { get; init; }

    /// <summary>Months between instalments (SISJURI <c>PERCOBFIXO</c>).</summary>
    public int? PeriodicityMonths { get; init; }

    /// <summary>First instalment's reference period start (SISJURI <c>DATAREFINI</c>).</summary>
    public DateOnly? ReferenceStart { get; init; }

    /// <summary>Instalments are generated with due dates up to this day (SISJURI <c>DATAREFFIM</c>).</summary>
    public DateOnly? ReferenceEnd { get; init; }

    /// <summary>The first instalment's due date (SISJURI <c>DATA_VENC</c>).</summary>
    public DateOnly? FirstDueDate { get; init; }

    public FixedFeeCorrection Correction { get; init; }

    /// <summary>The Correction Index's code (Indicators, <c>ICorrectionIndexes</c>), for <see cref="FixedFeeCorrection.Index"/>.</summary>
    public string? CorrectionIndex { get; init; }

    /// <summary>Months between corrections: the amount changes only in the base month plus a multiple of it (SISJURI <c>PERCORRECAO</c>).</summary>
    public int? CorrectionPeriodicityMonths { get; init; }

    /// <summary>
    /// For <see cref="FixedFeeCorrection.ConversionTable"/>: the Exchange Rate pair whose ratio corrects the amount, "1 from = rate to"
    /// (SISJURI <c>TABELACONV</c>'s <c>CODIGO2</c> → <c>CODIGO</c>; billing-methods-m3b.md §3.3).
    /// </summary>
    public string? CorrectionRateFrom { get; init; }

    public string? CorrectionRateTo { get; init; }

    /// <summary>
    /// What a correction needs and is missing, as field names (billing-methods-m3b.md §3.3): the base date, and the index or the rate
    /// pair; a periodicity of none or 0 never corrects (it is not missing).
    /// </summary>
    public IReadOnlyList<string> MissingForCorrection()
    {
        var missing = new List<string>();
        if (Correction == FixedFeeCorrection.None)
        {
            return missing;
        }

        if (BaseDate is null)
        {
            missing.Add("baseDate");
        }

        if (Correction == FixedFeeCorrection.Index && string.IsNullOrWhiteSpace(CorrectionIndex))
        {
            missing.Add("correctionIndex");
        }

        if (Correction == FixedFeeCorrection.ConversionTable && (string.IsNullOrWhiteSpace(CorrectionRateFrom) || string.IsNullOrWhiteSpace(CorrectionRateTo)))
        {
            missing.Add("correctionRate");
        }

        return missing;
    }

    /// <summary>Open-ended: the next instalment is created after each one is billed (SISJURI <c>PARCELAFIXA</c>).</summary>
    public bool OpenEnded { get; init; }

    /// <summary>Billed when the Matter ends (SISJURI <c>FINALCASO</c>).</summary>
    public bool BillAtMatterEnd { get; init; }

    /// <summary>The instalments' description on the invoice (SISJURI <c>DESCRICAORELAT</c>).</summary>
    public string? Description { get; init; }

    /// <summary>
    /// What "Generate instalments" needs and is missing, as field names (SISJURI requires periodicity, currency, base value,
    /// both reference dates and the due date, <c>CasoCondicoesTipoFatFA.pas:178-185</c>).
    /// </summary>
    public IReadOnlyList<string> MissingForInstalments()
    {
        var missing = new List<string>();
        if (PeriodicityMonths is null)
        {
            missing.Add("periodicityMonths");
        }

        if (string.IsNullOrWhiteSpace(Currency))
        {
            missing.Add("currency");
        }

        if (BaseValue is null)
        {
            missing.Add("baseValue");
        }

        if (ReferenceStart is null)
        {
            missing.Add("referenceStart");
        }

        if (ReferenceEnd is null)
        {
            missing.Add("referenceEnd");
        }

        if (FirstDueDate is null)
        {
            missing.Add("firstDueDate");
        }

        return missing;
    }
}

/// <summary>Where a Fixed-fee Instalment is (glossary; spec billing-arrangements.md §4.1).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<InstalmentStatus>))]
public enum InstalmentStatus
{
    Pending,
    OnPrebill,
    Billed,
    WrittenOff,
}

/// <summary>
/// One amount of a Billing Arrangement's fixed-fee terms, with its reference period, due date and Matter, billed once on a
/// Pre-bill (glossary: Fixed-fee Instalment; SISJURI <c>SSJR.FAT_CONDVENCIMENTOS</c>). Only a pending one can be changed,
/// approved or deleted (SISJURI <c>CasoVencCondCobFA.pas:161-185</c>): once on a Pre-bill, billed or written off, it is locked.
/// </summary>
public sealed class FixedFeeInstalment : IVersioned
{
    public const int TextMaxLength = 2000;

    private FixedFeeInstalment()
    {
        Currency = CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid ArrangementId { get; private set; }

    /// <summary>The covered Matter it is billed on (SISJURI <c>FAT_CONDVENCIMENTOS.PASTA</c>).</summary>
    public Guid MatterId { get; private set; }

    /// <summary>Its number in the arrangement's sequence (SISJURI <c>SEQUENCIA</c>).</summary>
    public int Number { get; private set; }

    public DateOnly ReferenceStart { get; private set; }
    public DateOnly ReferenceEnd { get; private set; }
    public DateOnly DueDate { get; private set; }
    public decimal BaseValue { get; private set; }

    /// <summary>The corrected value, stored when a correction applies (computed in milestone 3; migrated from <c>VALORATUALIZADO</c>).</summary>
    public decimal? CorrectedValue { get; private set; }

    public string Currency { get; private set; }

    /// <summary>The invoice text (null: the terms' description).</summary>
    public string? Description { get; private set; }

    /// <summary>A note for whoever reviews the Pre-bill (SISJURI <c>INSTRUCOES_REVISOR</c>).</summary>
    public string? ReviewNote { get; private set; }

    public InstalmentStatus Status { get; private set; }

    /// <summary>Approved for billing, when the arrangement's instalments need approval (SISJURI <c>APROVADO</c>).</summary>
    public bool Approved { get; private set; }

    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016).</summary>
    public string? LegacySource { get; private set; }

    public string? LegacyId { get; private set; }

    /// <summary>A billed legacy instalment's invoice (number and office), kept for the Invoices slice.</summary>
    public string? LegacyInvoiceKey { get; private set; }

    /// <summary>The Pre-bill whose Invoices billed it on the platform (invoices.md §3.4 step 6); null while pending, on a Pre-bill, or
    /// billed in the legacy.</summary>
    public Guid? BilledPrebillId { get; private set; }

    /// <summary>
    /// The platform decides its status, so a Pre-load re-run never writes the legacy's over it (ADR-0017): on one of our Pre-bills, or
    /// billed by one of our Invoices (the legacy still shows it pending, and a re-run would otherwise offer it to be billed twice).
    /// </summary>
    public bool OwnedByPlatform => Status == InstalmentStatus.OnPrebill || BilledPrebillId is not null;

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public bool Locked => Status != InstalmentStatus.Pending;

    public static FixedFeeInstalment Create(Guid arrangementId, int number, InstalmentData data, string currency, string user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        ArrangementId = arrangementId,
        Number = number,
        MatterId = data.MatterId,
        ReferenceStart = data.ReferenceStart,
        ReferenceEnd = data.ReferenceEnd,
        DueDate = data.DueDate,
        BaseValue = data.BaseValue,
        Currency = currency,
        Description = Blank(data.Description),
        ReviewNote = Blank(data.ReviewNote),
        Status = InstalmentStatus.Pending,
        CreatedBy = user,
        CreatedAt = now,
        UpdatedBy = user,
        UpdatedAt = now,
    };

    /// <summary>Changes a pending instalment; the caller refuses a locked one first.</summary>
    internal void Set(InstalmentData data, string user, DateTimeOffset now)
    {
        MatterId = data.MatterId;
        ReferenceStart = data.ReferenceStart;
        ReferenceEnd = data.ReferenceEnd;
        DueDate = data.DueDate;
        BaseValue = data.BaseValue;
        Description = Blank(data.Description);
        ReviewNote = Blank(data.ReviewNote);
        Touch(user, now);
    }

    internal void Approve(bool approved, string user, DateTimeOffset now)
    {
        Approved = approved;
        ApprovedBy = approved ? user : null;
        ApprovedAt = approved ? now : null;
        Touch(user, now);
    }

    /// <summary>Put on a Pre-bill by emission (prebill-emission.md §3.4 step 9); <see cref="Release"/> when that Pre-bill is canceled.</summary>
    /// <param name="corrected">What the Pre-bill billed when the arrangement corrects its fixed amounts (billing-methods-m3b.md §3.3):
    /// kept as the corrected value, so the instalment list shows it; null leaves the stored value as it is.</param>
    public void MarkOnPrebill(string user, DateTimeOffset now, decimal? corrected = null)
    {
        Status = InstalmentStatus.OnPrebill;
        if (corrected is { } value)
        {
            CorrectedValue = value;
        }

        Touch(user, now);
    }

    /// <summary>Its Pre-bill was invoiced (invoices.md §3.4 step 6; SISJURI <c>FAT_CONDVENCIMENTOS.SITUACAO = 'F'</c>): locked for good.</summary>
    internal void MarkBilled(Guid prebillId, string user, DateTimeOffset now)
    {
        if (Status == InstalmentStatus.OnPrebill)
        {
            Status = InstalmentStatus.Billed;
            BilledPrebillId = prebillId;
            Touch(user, now);
        }
    }

    /// <summary>
    /// Its Invoices were cancelled (invoices.md §3.7.5): <i>Billed</i> by that Pre-bill → back on it (<i>Cancelar e corrigir</i>), from where
    /// <see cref="Release"/> takes it to <i>Pending</i> (<i>Cancelar e liberar</i>). <see cref="BilledPrebillId"/> is cleared: on a Pre-bill
    /// already makes it the platform's (<see cref="OwnedByPlatform"/>), and a released one is the legacy's to write again.
    /// </summary>
    internal void Unbill(Guid prebillId, string user, DateTimeOffset now)
    {
        if (Status == InstalmentStatus.Billed && BilledPrebillId == prebillId)
        {
            Status = InstalmentStatus.OnPrebill;
            BilledPrebillId = null;
            Touch(user, now);
        }
    }

    /// <param name="restore">The Pre-bill wrote a corrected value (its line has the trace): the value the instalment held before it is
    /// given back, a migrated one included; null leaves the stored value as it is.</param>
    public void Release(string user, DateTimeOffset now, (decimal? Before, bool Wrote)? restore = null)
    {
        if (Status == InstalmentStatus.OnPrebill)
        {
            Status = InstalmentStatus.Pending;
            if (restore is { Wrote: true } r)
            {
                CorrectedValue = r.Before;
            }

            Touch(user, now);
        }
    }

    /// <summary>
    /// The Pre-load: a pending legacy instalment whose row moved to another rule now belongs to that rule's arrangement, under the
    /// next free number there and in its currency (never a second row with the same legacy key).
    /// </summary>
    internal void MoveTo(Guid arrangementId, int number, string currency, string user, DateTimeOffset now)
    {
        ArrangementId = arrangementId;
        Number = number;
        Currency = currency; // billed in its new arrangement's currency
        Touch(user, now);
    }

    /// <summary>The Pre-load: a legacy instalment as SISJURI or LegalDesk 12 has it (ADR-0017); never one <see cref="OwnedByPlatform"/>.</summary>
    public void ApplyLegacy(string source, string id, InstalmentStatus status, bool approved, decimal? correctedValue, string? invoiceKey)
    {
        if (OwnedByPlatform)
        {
            throw new InvalidOperationException($"Instalment {Id} is the platform's ({Status}); the Pre-load must not apply the legacy's status.");
        }

        LegacySource = source;
        LegacyId = id;
        Status = status;
        Approved = approved;
        CorrectedValue = correctedValue;
        LegacyInvoiceKey = invoiceKey;
    }

    private void Touch(string user, DateTimeOffset now)
    {
        UpdatedBy = user;
        UpdatedAt = now;
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>An instalment as sent or as generated.</summary>
public sealed record InstalmentData(
    Guid MatterId, DateOnly ReferenceStart, DateOnly ReferenceEnd, DateOnly DueDate, decimal BaseValue, string? Description = null, string? ReviewNote = null);

/// <summary>
/// "Generate instalments" (spec billing-arrangements.md §4.1), as SISJURI's "Parcelar" does (<c>CasoCondicoesTipoFatFA.pas:171-225</c>):
/// due dates from the first due date every <see cref="FixedFeeTerms.PeriodicityMonths"/> months while they are on or before the
/// reference end (the reference end filters due dates; the reference start is required but, as in SISJURI, not read), each for the
/// base value. Each instalment's reference period runs from the first day of the previous due date's month to the day before the
/// first day of its own due date's month; the first one's starts at the first day of the month before the first due date, whatever
/// the periodicity (owner decision 2026-12-02, SISJURI <c>:204</c>). Pure: no I/O, no clock.
/// </summary>
public static class FixedFeeSchedule
{
    /// <summary>At most this many instalments in one generation (50 years monthly), so a typo can't create millions.</summary>
    public const int MaxInstalments = 600;

    public static IReadOnlyList<InstalmentData> Generate(FixedFeeTerms terms, Guid matterId)
    {
        if (terms.MissingForInstalments().Count > 0 || terms.PeriodicityMonths <= 0)
        {
            return [];
        }

        var p = terms.PeriodicityMonths!.Value;
        var first = terms.FirstDueDate!.Value;
        var end = terms.ReferenceEnd!.Value;
        var list = new List<InstalmentData>();
        var start = FirstPeriodStart(terms);
        for (var k = 0; list.Count < MaxInstalments; k++)
        {
            var due = first.AddMonths(k * p);
            if (due > end)
            {
                break;
            }

            var periodEnd = Months.Start(due).AddDays(-1);
            list.Add(new InstalmentData(matterId, start <= periodEnd ? start : Months.Start(periodEnd), periodEnd, due, terms.BaseValue!.Value, terms.Description));
            start = Months.Start(due);
        }

        return list;
    }

    /// <summary>
    /// Where the first instalment's reference period starts: the first day of the month before the first due date, whatever the
    /// periodicity, as SISJURI's <c>vVencOld := StartOfTheMonth(IncMonth(DATA_VENC, -1))</c> (<c>CasoCondicoesTipoFatFA.pas:204</c>;
    /// owner decision 2026-12-02, prebill-emission.md §8 question 3).
    /// </summary>
    public static DateOnly FirstPeriodStart(FixedFeeTerms terms) => Months.Start(terms.FirstDueDate!.Value.AddMonths(-1));
}
