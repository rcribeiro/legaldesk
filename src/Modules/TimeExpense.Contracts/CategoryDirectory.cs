namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>
/// Read access to Categories for Billing, whose Rate Tables give an hourly rate per Category (ADR-0039). Categories are created and
/// changed only through Time &amp; Expense.
/// </summary>
public interface ICategoryDirectory
{
    /// <summary>Every Category of the Tenant, active or not, ordered by code.</summary>
    Task<IReadOnlyList<CategorySummary>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>A Category as other modules see it; <paramref name="LegacyId"/> is its legacy key when it was migrated.</summary>
public sealed record CategorySummary(Guid Id, string Code, string Name, bool Active, string? LegacyId);
