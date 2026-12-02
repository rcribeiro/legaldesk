using LegalDesk.Modules.Billing.Domain;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// One legacy pre-bill compared in a Pre-bill Parity Run (table <c>prebill_parity_unit</c>; docs/specs/prebill-emission.md §7.1).
/// Codes and legacy keys only (ADR-0025); the last two runs are kept.
/// </summary>
public sealed class PrebillParityUnitRow
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public DateTimeOffset RunAt { get; set; }

    /// <summary><c>rcr.pre_fatura:&lt;numero&gt;</c>.</summary>
    public string UnitKey { get; set; } = "";

    /// <summary>The legacy pre-bill number, for the keyset of the flagged list.</summary>
    public long Number { get; set; }

    public ParityUnitKind Kind { get; set; }

    public string? Situation { get; set; }
    public DateOnly? Month { get; set; }
    public string? ClientCode { get; set; }
    public string? Currency { get; set; }
    public string Outcome { get; set; } = "";
    public string? Reason { get; set; }
    public decimal LegacyTotal { get; set; }
    public decimal OurTotal { get; set; }
    public int Lines { get; set; }
    public int DifferingLines { get; set; }

    /// <summary>The migrated arrangement's discount differs from the legacy Caso's (a counted check, not the outcome); null when not checked.</summary>
    public bool? TermsDiffer { get; set; }

    /// <summary>The unit's Matters route to more than one migrated arrangement (a counted check); null when not checked.</summary>
    public bool? GroupingDiffers { get; set; }
}

/// <summary>A Matter's or Payor's amounts of a unit, legacy and ours (table <c>prebill_parity_amount</c>).</summary>
public sealed class PrebillParityAmountRow
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public Guid UnitId { get; set; }

    public ParityLevel Level { get; set; }

    /// <summary>The Caso's code (client/caso) or the Payor's legacy key.</summary>
    public string LegacyKey { get; set; } = "";

    public Guid? MatterId { get; set; }
    public decimal LegacyGross { get; set; }
    public decimal OurGross { get; set; }
    public decimal LegacyDiscounts { get; set; }
    public decimal OurDiscounts { get; set; }

    /// <summary>The legacy side is SISJURI's formula on an open pre-bill, not an issued invoice.</summary>
    public bool Predicted { get; set; }
}

/// <summary>A line of a unit whose value differs, or that has no migrated entry (table <c>prebill_parity_line</c>; at most 200 per unit).</summary>
public sealed class PrebillParityLineRow
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public Guid UnitId { get; set; }
    public string LegacyId { get; set; } = "";
    public Guid? TimeEntryId { get; set; }
    public Guid MatterId { get; set; }
    public decimal LegacyValue { get; set; }
    public decimal? OurValue { get; set; }
    public string Outcome { get; set; } = "";
}
