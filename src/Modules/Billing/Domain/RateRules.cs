using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>Where a Rate Rule applies, from the farthest to the nearest (ADR-0039 §2). Declared in evaluation order.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RateScope>))]
public enum RateScope
{
    /// <summary>Every Matter that uses the table that month; targets a Professional only (the table's personal rate).</summary>
    RateTable,

    /// <summary>Every Matter of the Client.</summary>
    Client,

    /// <summary>The Matter, and its child Matters that inherit.</summary>
    Matter,
}

/// <summary>Whose rate a Rate Rule adjusts (ADR-0039 §3).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RateTarget>))]
public enum RateTarget
{
    Category,

    /// <summary>Time billed as the Professional (the Time Entry's billed-as Professional).</summary>
    Professional,
}

/// <summary>How a Rate Rule changes the rate (ADR-0039 §4; SISJURI rules F, V, P and C).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RateAdjustment>))]
public enum RateAdjustment
{
    /// <summary>A fixed hourly rate (<c>F</c> "Fixo").</summary>
    Fixed,

    /// <summary>Adds an amount, possibly negative (<c>V</c> "Soma").</summary>
    AddAmount,

    /// <summary>Adds a percentage, at least −100 (<c>P</c> "Porcent.").</summary>
    AddPercent,

    /// <summary>Professional only: ignores the personal rate and earlier Professional rules (<c>C</c> "Categ.").</summary>
    UseCategoryRate,
}

/// <summary>
/// Whether an amount or percentage applies to the value computed so far (stack) or to the value before the earlier adjustments of
/// its kind (replace; SISJURI "Cumulativa?" S/N, ADR-0039 §5).
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RateCombine>))]
public enum RateCombine
{
    Stack,
    Replace,
}

/// <summary>
/// A dated adjustment of the hourly rate for a Category or a Professional, set on a Rate Table, a Client or a Matter (glossary:
/// Rate Rule; ADR-0039). Two rules with the same scope and target never share a month. <see cref="ScopeId"/> is the table, the
/// Client or the Matter; <see cref="TargetId"/> the Category or the Professional (other modules' ids, checked on save).
/// </summary>
public sealed class RateRule : IVersioned
{
    public const int NoteMaxLength = 500;

    private RateRule()
    {
        CreatedBy = UpdatedBy = "";
    }

    public Guid Id { get; private set; }
    public RateScope ScopeKind { get; private set; }
    public Guid ScopeId { get; private set; }
    public RateTarget TargetKind { get; private set; }
    public Guid TargetId { get; private set; }
    public RateAdjustment Adjustment { get; private set; }

    /// <summary>The fixed rate or the amount added, in <see cref="Currency"/>; null for percentages and "use the Category rate".</summary>
    public decimal? Amount { get; private set; }

    /// <summary>The percentage added (4 decimal places, at least −100); null otherwise.</summary>
    public decimal? Percent { get; private set; }

    /// <summary>The currency of <see cref="Amount"/>: the rule applies only to Matters whose table is in it.</summary>
    public string? Currency { get; private set; }

    /// <summary>For amounts and percentages; null for fixed rates and "use the Category rate", which ignore the value so far.</summary>
    public RateCombine? Combine { get; private set; }

    /// <summary>Professional rules only: the Category printed for the Professional on Pre-bills and Invoices (SISJURI "Categoria Nova").</summary>
    public Guid? InvoiceCategoryId { get; private set; }

    /// <summary>The first day of the first month it applies to.</summary>
    public DateOnly StartMonth { get; private set; }

    /// <summary>The first day of the last month it applies to; null while open.</summary>
    public DateOnly? EndMonth { get; private set; }

    public string? Note { get; private set; }

    public string? LegacySource { get; private set; }
    public string? LegacyId { get; private set; }
    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static RateRule Create(RateRuleData data, string user, DateTimeOffset now)
    {
        var rule = new RateRule { Id = Guid.CreateVersion7(now), CreatedBy = user, CreatedAt = now };
        rule.Update(data, user, now);
        return rule;
    }

    /// <summary>Applies already-validated data; fields the adjustment doesn't use are cleared.</summary>
    public void Update(RateRuleData data, string user, DateTimeOffset now)
    {
        ScopeKind = data.ScopeKind;
        ScopeId = data.ScopeId;
        TargetKind = data.TargetKind;
        TargetId = data.TargetId;
        Adjustment = data.Adjustment;
        Amount = data.Adjustment is RateAdjustment.Fixed or RateAdjustment.AddAmount ? data.Amount : null;
        Percent = data.Adjustment == RateAdjustment.AddPercent ? data.Percent : null;
        Currency = data.Adjustment is RateAdjustment.Fixed or RateAdjustment.AddAmount ? data.Currency?.Trim().ToUpperInvariant() : null;
        Combine = data.Adjustment is RateAdjustment.AddAmount or RateAdjustment.AddPercent ? data.Combine ?? RateCombine.Stack : null;
        InvoiceCategoryId = data.TargetKind == RateTarget.Professional ? data.InvoiceCategoryId : null;
        StartMonth = Months.Start(data.StartMonth);
        EndMonth = data.EndMonth is { } end ? Months.Start(end) : null;
        Note = string.IsNullOrWhiteSpace(data.Note) ? null : data.Note.Trim();
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>The rule's data, as <see cref="Update"/> takes it (the Pre-load compares and refreshes migrated rules).</summary>
    public RateRuleData Data => new(ScopeKind, ScopeId, TargetKind, TargetId, Adjustment, Amount, Percent, Currency, Combine, InvoiceCategoryId, StartMonth, EndMonth, Note);

    /// <summary>Whether it applies to <paramref name="month"/>.</summary>
    public bool InForce(DateOnly month) => StartMonth <= Months.Start(month) && (EndMonth is null || EndMonth >= Months.Start(month));

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }
}

public sealed record RateRuleData(
    RateScope ScopeKind, Guid ScopeId, RateTarget TargetKind, Guid TargetId, RateAdjustment Adjustment, decimal? Amount, decimal? Percent,
    string? Currency, RateCombine? Combine, Guid? InvoiceCategoryId, DateOnly StartMonth, DateOnly? EndMonth, string? Note);
