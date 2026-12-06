namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>
/// Professionals' display names changed (a Professional without one shows its Person's name: see Legal's <c>person-renamed</c>).
/// Time &amp; Expense publishes an outbox message of this kind in the same transaction as the save (ADR-0041 §3), naming the
/// Professionals (<see cref="Professionals"/>, <c>OutboxIds</c>), for a module that mirrors names by record (Billing's Pre-bill sections).
/// </summary>
public static class ProfessionalRenamed
{
    public const string Kind = "professional-renamed";

    public const string Professionals = "professionals";
}
