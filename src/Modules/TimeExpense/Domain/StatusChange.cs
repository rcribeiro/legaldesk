namespace LegalDesk.Modules.TimeExpense.Domain;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<StatusChangeKind>))]
public enum StatusChangeKind
{
    Deactivated,
    Reactivated,

    /// <summary>The Office and Practice Group of one past or current Professional Period were corrected (the reason says which month).</summary>
    PeriodCorrected,
}

/// <summary>
/// One status change of a Professional: who, when and why (ADR-0033). Never edited. Its own history table,
/// <c>professional_status_change</c>, with a foreign key to the Professional (no polymorphic table, ADR-0031).
/// </summary>
public sealed class StatusChange
{
    private StatusChange()
    {
    }

    public Guid Id { get; private set; }
    public Guid ProfessionalId { get; private set; }
    public StatusChangeKind Kind { get; private set; }
    public string Reason { get; private set; } = "";
    public string ChangedBy { get; private set; } = "";
    public DateTimeOffset ChangedAt { get; private set; }

    internal static StatusChange For(Guid professionalId, StatusChangeKind kind, string reason, string user, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("reason-required", "A reason is required.");
        }

        return new StatusChange
        {
            Id = Guid.CreateVersion7(now),
            ProfessionalId = professionalId,
            Kind = kind,
            Reason = reason.Trim(),
            ChangedBy = user,
            ChangedAt = now,
        };
    }
}

/// <summary>A business rule was broken; the code is stable for the UI to translate.</summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
