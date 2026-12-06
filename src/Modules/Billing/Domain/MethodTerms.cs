namespace LegalDesk.Modules.Billing.Domain;

/// <summary>What a Misto fixed fee includes before the excess is billed (glossary: Allowance; spec billing-methods-m3.md §3.2).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<AllowanceKind>))]
public enum AllowanceKind
{
    /// <summary>An amount (SISJURI <c>TIPOCOBEXCE = 'V'</c>, the allowance is <c>VALORBASE</c>).</summary>
    Value,

    /// <summary>A number of hours (SISJURI <c>TIPOCOBEXCE = 'H'</c>, the hours are <c>LIMHORADESC</c>).</summary>
    Hours,
}

/// <summary>How a Valor mínimo period is computed (spec billing-methods-m3.md §3.3).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<MinimumVariant>))]
public enum MinimumVariant
{
    /// <summary>The greater of the hours and the minimum (billing-arrangements.md §4.2; new arrangements).</summary>
    Plain,

    /// <summary>The excess over the minimum plus the minimum less a percentage (SISJURI <c>TIPOCOBEXCE = 'V'</c>, OBJ:12780).</summary>
    MinimumDiscount,

    /// <summary>The minimum plus the hours above an allowance (SISJURI <c>TIPOCOBEXCE = 'H'</c>, OBJ:12778).</summary>
    HourAllowance,
}

/// <summary>
/// A Misto arrangement's excess terms (spec billing-methods-m3.md §3.2), stored as columns of the arrangement. Each value that is
/// there is valid; what is missing keeps the arrangement incomplete (<c>excess-terms</c>).
/// </summary>
public sealed record ExcessTerms
{
    /// <summary>Months in an Excess Period, counted from the fixed reference start (SISJURI <c>PERCOBEXCEDENTE</c>).</summary>
    public int? FrequencyMonths { get; init; }

    public AllowanceKind? AllowanceKind { get; init; }

    /// <summary>The allowance per Excess Period, in the fixed-fee currency, when <see cref="AllowanceKind"/> is Value.</summary>
    public decimal? AllowanceValue { get; init; }

    /// <summary>The hours included per Excess Period, when <see cref="AllowanceKind"/> is Hours.</summary>
    public decimal? AllowanceHours { get; init; }

    public bool IsEmpty => FrequencyMonths is null && AllowanceKind is null && AllowanceValue is null && AllowanceHours is null;

    /// <summary>Whether the Misto arrangement can bill its excess (spec §3.7 <c>excess-terms-incomplete</c>).</summary>
    public bool Complete => FrequencyMonths is not null && AllowanceKind switch
    {
        Domain.AllowanceKind.Value => AllowanceValue is not null,
        Domain.AllowanceKind.Hours => AllowanceHours is not null,
        _ => false,
    };
}

/// <summary>
/// A Valor mínimo arrangement's variant (spec billing-methods-m3.md §3.3); the minimum itself is the fixed-fee base value. A
/// migrated Caso whose <c>LIMHORADESC</c> is null has no variant: it stays incomplete until someone chooses (never a plain minimum).
/// </summary>
public sealed record MinimumTerms
{
    public MinimumVariant? Variant { get; init; }

    /// <summary>The percentage taken off the minimum, for <see cref="MinimumVariant.MinimumDiscount"/> (SISJURI <c>LIMHORADESC</c>).</summary>
    public decimal? DiscountPercent { get; init; }

    /// <summary>The hours the minimum includes, for <see cref="MinimumVariant.HourAllowance"/> (SISJURI <c>LIMHORADESC</c>).</summary>
    public decimal? AllowanceHours { get; init; }

    public bool Complete => Variant switch
    {
        MinimumVariant.Plain => true,
        MinimumVariant.MinimumDiscount => DiscountPercent is not null,
        MinimumVariant.HourAllowance => AllowanceHours is not null,
        _ => false,
    };
}

/// <summary>
/// An hourly arrangement's caps (spec billing-methods-m3.md §3.4-3.5; SISJURI <c>MOEDALIMITEHORA</c>, <c>VALORLIMITEHORA</c>,
/// <c>SALDOINICIALHORA</c>, <c>VALORLIMITEFAT</c>). The running amounts (reserved, carried) are not terms: emission writes them.
/// </summary>
public sealed record CapTerms
{
    /// <summary>The caps' currency; both caps share it (null: the arrangement's currency).</summary>
    public string? Currency { get; init; }

    /// <summary>The overall cap (<c>VALORLIMITEHORA</c>).</summary>
    public decimal? OverallAmount { get; init; }

    /// <summary>What was consumed of the overall cap before the platform (<c>SALDOINICIALHORA</c> plus SISJURI's invoiced, at the Pre-load).</summary>
    public decimal? OpeningConsumed { get; init; }

    /// <summary>The per-invoice cap (<c>VALORLIMITEFAT</c>).</summary>
    public decimal? InvoiceAmount { get; init; }
}

/// <summary>The overall cap's remaining (billing-methods-m3.md §3.4; SISJURI <c>RCR.LIMITE</c>: never below zero).</summary>
public static class CapMath
{
    /// <summary>Null without an overall cap, or while SISJURI's consumption of a migrated cap is still to come (unknown, not zero).</summary>
    public static decimal? Remaining(decimal? cap, decimal? opening, decimal? legacyConsumed, bool fromPreload, decimal reserved) =>
        cap is not { } amount || (fromPreload && legacyConsumed is null)
            ? null
            : Math.Max(amount - (opening ?? 0m) - (legacyConsumed ?? 0m) - reserved, 0m);
}

/// <summary>Which rule a <see cref="BillingPeriod"/> belongs to.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BillingPeriodKind>))]
public enum BillingPeriodKind
{
    /// <summary>A Misto Excess Period.</summary>
    Excess,

    /// <summary>A Valor mínimo Minimum Period.</summary>
    Minimum,
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BillingPeriodState>))]
public enum BillingPeriodState
{
    Open,
    OnPrebill,
    Billed,
}

/// <summary>
/// One Excess Period or Minimum Period of an arrangement, with where its billing is (glossary: Excess Period, Minimum Period;
/// spec billing-methods-m3.md §3.6). Created when emission bills it or the Pre-load brings it; cancelling its Pre-bill reopens it.
/// </summary>
public sealed class BillingPeriod
{
    private BillingPeriod()
    {
    }

    public Guid Id { get; private set; }
    public Guid ArrangementId { get; private set; }
    public BillingPeriodKind Kind { get; private set; }

    /// <summary>First month (day 1).</summary>
    public DateOnly FromMonth { get; private set; }

    /// <summary>Last month (day 1), inclusive.</summary>
    public DateOnly ToMonth { get; private set; }

    public BillingPeriodState State { get; private set; }
    public Guid? PrebillId { get; private set; }

    /// <summary>What the period's Pre-bill billed for it (the excess, or the minimum's result), for late-entry adjustments.</summary>
    public decimal? BilledAmount { get; private set; }

    public string? LegacySource { get; private set; }
    public string? LegacyId { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static BillingPeriod Create(Guid arrangementId, BillingPeriodKind kind, DateOnly fromMonth, DateOnly toMonth, DateTimeOffset now, Guid? id = null) => new()
    {
        Id = id ?? Guid.CreateVersion7(now),
        ArrangementId = arrangementId,
        Kind = kind,
        FromMonth = Months.Start(fromMonth),
        ToMonth = Months.Start(toMonth),
        State = BillingPeriodState.Open,
        UpdatedAt = now,
    };

    internal void PutOnPrebill(Guid prebillId, decimal amount, DateTimeOffset now)
    {
        State = BillingPeriodState.OnPrebill;
        PrebillId = prebillId;
        BilledAmount = amount;
        UpdatedAt = now;
    }

    /// <summary>Its Pre-bill was invoiced (invoices.md §3.4 step 6; billing-methods-m3.md §3.3): <i>Billed</i>, never offered again.</summary>
    internal void MarkBilled(DateTimeOffset now)
    {
        if (State == BillingPeriodState.OnPrebill)
        {
            State = BillingPeriodState.Billed;
            UpdatedAt = now;
        }
    }

    /// <summary>Its Pre-bill's Invoices were cancelled to correct it (invoices.md §3.7.5): <i>Billed</i> → back on that Pre-bill.</summary>
    internal void Unbill(DateTimeOffset now)
    {
        if (State == BillingPeriodState.Billed)
        {
            State = BillingPeriodState.OnPrebill;
            UpdatedAt = now;
        }
    }

    internal void Reopen(DateTimeOffset now)
    {
        State = BillingPeriodState.Open;
        PrebillId = null;
        BilledAmount = null;
        UpdatedAt = now;
    }

    /// <summary>
    /// The Pre-load: a period SISJURI already invoiced (ADR-0016: matched by legacy key on re-runs). Never one on or billed by one of our
    /// Pre-bills (<see cref="PrebillId"/> set): the platform decides that one's state, so a re-run never offers it again (no double billing).
    /// </summary>
    internal void ApplyLegacy(string source, string id, decimal? billedAmount, DateTimeOffset now)
    {
        if (PrebillId is not null)
        {
            throw new InvalidOperationException($"Billing Period {Id} is on or billed by Pre-bill {PrebillId}; the Pre-load must not apply the legacy's state.");
        }

        LegacySource = source;
        LegacyId = id;
        State = BillingPeriodState.Billed;
        BilledAmount = billedAmount;
        UpdatedAt = now;
    }
}

/// <summary>What a <see cref="CapLedgerEntry"/> did to the arrangement's cap or carried balance (spec billing-methods-m3.md §3.4-3.5).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<CapLedgerKind>))]
public enum CapLedgerKind
{
    /// <summary>A Pre-bill reserved part of the overall cap.</summary>
    Reserve,

    /// <summary>A cancelled Pre-bill gave its reservation back.</summary>
    Release,

    /// <summary>A Pre-bill above the per-invoice cap carried its excess forward.</summary>
    Carry,

    /// <summary>A Pre-bill under the per-invoice cap drew from the carried balance (negative). The Pre-load brings SISJURI's balance as a Carry with a legacy key; its consumed amount goes into <see cref="CapTerms.OpeningConsumed"/>.</summary>
    Draw,

    /// <summary>
    /// The Pre-bill was invoiced: its net reservation became consumption (invoices.md §3.4 step 6; billing-methods-m3.md §7 question 4,
    /// decided (a)). Informational: it moves neither the reserved amount nor the remaining, which already count it.
    /// </summary>
    Consume,

    /// <summary>
    /// <i>Cancelar e corrigir</i> turned the Pre-bill's consumption back into a reservation (invoices.md §3.7.2, §3.7.5): minus what its
    /// <see cref="Consume"/> and earlier Unconsume rows add up to. Informational like Consume: the reservation was never released.
    /// </summary>
    Unconsume,
}

/// <summary>
/// One movement of an arrangement's overall cap or Carried Balance (glossary: Cap Ledger; spec billing-methods-m3.md §3.6).
/// Append-only: a cancellation writes a reversing row. The arrangement keeps the running sums (<see cref="BillingArrangement.CapReserved"/>,
/// <see cref="BillingArrangement.CarriedBalance"/>) and a nightly check recomputes them from here.
/// </summary>
public sealed class CapLedgerEntry
{
    private CapLedgerEntry()
    {
        Currency = CreatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid ArrangementId { get; private set; }
    public Guid? PrebillId { get; private set; }
    public CapLedgerKind Kind { get; private set; }

    /// <summary>Signed: what it adds to the reserved amount or the carried balance, in <see cref="Currency"/>.</summary>
    public decimal Amount { get; private set; }

    public string Currency { get; private set; }
    public DateTimeOffset At { get; private set; }
    public string CreatedBy { get; private set; }
    public string? LegacySource { get; private set; }
    public string? LegacyId { get; private set; }

    public static CapLedgerEntry Create(Guid arrangementId, Guid? prebillId, CapLedgerKind kind, decimal amount, string currency, string user, DateTimeOffset now,
        (string Source, string Id)? legacy = null) => new()
        {
            Id = Guid.CreateVersion7(now),
            ArrangementId = arrangementId,
            PrebillId = prebillId,
            Kind = kind,
            Amount = amount,
            Currency = currency,
            At = now,
            CreatedBy = user,
            LegacySource = legacy?.Source,
            LegacyId = legacy?.Id,
        };
}
