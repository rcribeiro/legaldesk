using System.Text.Json;
using System.Text.Json.Serialization;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>Whether a valuation follows its inputs or is frozen (ADR-0041 §5: billed, written off or on an approved Pre-bill).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ValuationState>))]
public enum ValuationState
{
    Current,
    Frozen,
}

/// <summary>
/// A Time Entry's current Valuation (glossary; ADR-0041 §2): the result, the trace, the inputs' fingerprint and the engine version,
/// one row per entry (<see cref="TimeEntryId"/> references Time &amp; Expense's entry, ADR-0031). Superseded ones go to
/// <see cref="TimeEntryValuationChange"/>.
/// </summary>
public sealed class TimeEntryValuation
{
    public const int CauseMaxLength = 100;

    private TimeEntryValuation()
    {
        Trace = Fingerprint = EngineVersion = Cause = "";
    }

    public Guid TimeEntryId { get; private set; }
    public decimal Rate { get; private set; }
    public string? Currency { get; private set; }
    public int Minutes { get; private set; }
    public decimal Value { get; private set; }
    public Guid? CategoryId { get; private set; }
    public Guid? InvoiceCategoryId { get; private set; }

    /// <summary>The Valuation Trace as JSON (the engine's steps), or <c>legacy</c> steps for a migrated billed entry.</summary>
    public string Trace { get; private set; }

    public string Fingerprint { get; private set; }
    public string EngineVersion { get; private set; }
    public string? Problem { get; private set; }
    public ValuationState State { get; private set; }
    public DateTimeOffset ValuedAt { get; private set; }

    /// <summary>What triggered it: <c>outbox:{message id}</c>, <c>pre-load</c>, <c>legacy</c>.</summary>
    public string Cause { get; private set; }

    public static TimeEntryValuation From(Guid entryId, ValuationResult result, ValuationState state, string cause, DateTimeOffset now)
    {
        var valuation = new TimeEntryValuation { TimeEntryId = entryId };
        valuation.Apply(result, state, cause, now);
        return valuation;
    }

    /// <summary>A migrated billed entry: the legacy rate and value, frozen (spec, Pre-load).</summary>
    public static TimeEntryValuation Legacy(Guid entryId, decimal rate, decimal value, string? currency, int minutes, DateTimeOffset now) => new()
    {
        TimeEntryId = entryId,
        Rate = rate,
        Value = value,
        Currency = currency,
        Minutes = minutes,
        Trace = JsonSerializer.Serialize(new[] { new TraceStep("legacy", null, null, null, rate) }),
        Fingerprint = "legacy",
        EngineVersion = "legacy",
        State = ValuationState.Frozen,
        ValuedAt = now,
        Cause = "legacy",
    };

    public void Apply(ValuationResult result, ValuationState state, string cause, DateTimeOffset now)
    {
        Rate = result.Rate;
        Currency = result.Currency;
        Minutes = result.Minutes;
        Value = result.Value;
        CategoryId = result.CategoryId;
        InvoiceCategoryId = result.InvoiceCategoryId;
        Trace = JsonSerializer.Serialize(result.Trace);
        Fingerprint = result.Fingerprint;
        EngineVersion = ValuationEngine.Version;
        Problem = result.Problem;
        State = state;
        ValuedAt = now;
        Cause = cause.Length > CauseMaxLength ? cause[..CauseMaxLength] : cause;
    }

    public void Freeze() => State = ValuationState.Frozen;

    public void Thaw() => State = ValuationState.Current;
}

/// <summary>A superseded valuation, kept with when and why it changed (ADR-0041 §2: "why did this value change on 12 March?").</summary>
public sealed class TimeEntryValuationChange
{
    private TimeEntryValuationChange()
    {
        Fingerprint = Cause = NewCause = "";
    }

    public Guid Id { get; private set; }
    public Guid TimeEntryId { get; private set; }
    public decimal Rate { get; private set; }
    public string? Currency { get; private set; }
    public int Minutes { get; private set; }
    public decimal Value { get; private set; }
    public string Fingerprint { get; private set; }
    public DateTimeOffset ValuedAt { get; private set; }
    public string Cause { get; private set; }

    /// <summary>When it was superseded, and by what.</summary>
    public DateTimeOffset SupersededAt { get; private set; }

    public string NewCause { get; private set; }

    public static TimeEntryValuationChange Of(TimeEntryValuation old, string newCause, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        TimeEntryId = old.TimeEntryId,
        Rate = old.Rate,
        Currency = old.Currency,
        Minutes = old.Minutes,
        Value = old.Value,
        Fingerprint = old.Fingerprint,
        ValuedAt = old.ValuedAt,
        Cause = old.Cause,
        SupersededAt = now,
        NewCause = newCause.Length > TimeEntryValuation.CauseMaxLength ? newCause[..TimeEntryValuation.CauseMaxLength] : newCause,
    };
}

