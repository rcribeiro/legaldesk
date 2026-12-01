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

/// <summary>
/// The Categories of Professionals by month, for valuing their time (ADR-0033: the Category of a month comes from the Professional
/// Period of that month, never stored on the entry).
/// </summary>
public interface IProfessionalPeriods
{
    /// <summary>Each Professional's periods (start month and Category), oldest first; Professionals that don't exist are left out.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<PeriodCategory>>> CategoriesAsync(IReadOnlyCollection<Guid> professionalIds, CancellationToken cancellationToken);
}

/// <summary>A Professional Period's first day and Category.</summary>
public sealed record PeriodCategory(DateOnly StartsOn, Guid CategoryId)
{
    /// <summary>
    /// The Category of <paramref name="month"/>: the latest period starting on or before its last day; before the first period, the
    /// first one's (as <c>Professional.PeriodFor</c>).
    /// </summary>
    public static Guid? For(IReadOnlyList<PeriodCategory> periods, DateOnly month)
    {
        if (periods.Count == 0)
        {
            return null;
        }

        var last = new DateOnly(month.Year, month.Month, 1).AddMonths(1).AddDays(-1);
        return (periods.LastOrDefault(p => p.StartsOn <= last) ?? periods[0]).CategoryId;
    }
}
