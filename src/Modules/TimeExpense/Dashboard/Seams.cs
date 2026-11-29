using LegalDesk.Modules.TimeExpense.Domain;

namespace LegalDesk.Modules.TimeExpense.Dashboard;

/// <summary>
/// Which days are working days for the Hours Target and Missing Time. Until the business-day calendar is wired in
/// (Calendar.Contracts <c>IBusinessDays</c>, ADR-0042), Monday to Friday with no holidays (decided 2026-11-29,
/// docs/specs/home-dashboard.md §10.1). Replacing this registration switches the Widgets with no change of their own.
/// </summary>
public interface IWorkingDays
{
    Task<Func<DateOnly, bool>> GetAsync(CancellationToken cancellationToken);
}

internal sealed class MondayToFridayWorkingDays : IWorkingDays
{
    public Task<Func<DateOnly, bool>> GetAsync(CancellationToken cancellationToken) => Task.FromResult<Func<DateOnly, bool>>(HoursTarget.MondayToFriday);
}

/// <summary>
/// The first day of a Professional's earliest open period (docs/specs/home-dashboard.md §4, "The Missing Time window"): the
/// Cut-off slice (ADR-0042) fills it with the periods no enabled kind has closed, Cut-off Unlocks included. The Missing Time
/// window runs from there to yesterday, and never before the Professional's first Professional Period.
/// </summary>
public interface IOpenPeriods
{
    Task<DateOnly> FirstOpenDayAsync(Guid professionalId, DateOnly today, CancellationToken cancellationToken);
}

/// <summary>Until a Cut-off exists: the month of yesterday, from the 1st (on the 1st of a month, the whole previous month).</summary>
internal sealed class MonthOfYesterdayOpenPeriods : IOpenPeriods
{
    public Task<DateOnly> FirstOpenDayAsync(Guid professionalId, DateOnly today, CancellationToken cancellationToken) =>
        Task.FromResult(Professional.Month(today.AddDays(-1)));
}
