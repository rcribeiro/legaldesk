using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Dashboard;

/// <summary>
/// Which days are working days for the Hours Target and Missing Time: the business days of the Tenant's calendar, Monday to
/// Friday without Firm Holidays (<see cref="CalendarWorkingDays"/>, ADR-0042; docs/specs/home-dashboard.md §10.1).
/// </summary>
public interface IWorkingDays
{
    Task<Func<DateOnly, bool>> GetAsync(CancellationToken cancellationToken);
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

/// <summary>The business days of the Tenant's calendar (Calendar.Contracts <c>IBusinessDays</c>): weekends and Firm Holidays excluded.</summary>
internal sealed class CalendarWorkingDays(IBusinessDays businessDays) : IWorkingDays
{
    public async Task<Func<DateOnly, bool>> GetAsync(CancellationToken cancellationToken) => (await businessDays.GetAsync(cancellationToken)).IsBusinessDay;
}

/// <summary>
/// The Missing Time window's start from the Cut-off (docs/specs/home-dashboard.md §4; ADR-0042): the first day no enabled kind
/// has closed, or earlier when a Cut-off Unlock in force reopens older days of this Professional. Exemptions of the User don't
/// widen it. Without a Cut-off, or before it closed anything, the month of yesterday as before.
/// </summary>
internal sealed class CutoffOpenPeriods(ITenantSettings settings, IBusinessDays businessDays, TimeExpenseDbContext db, TimeExpenseClock clock) : IOpenPeriods
{
    public async Task<DateOnly> FirstOpenDayAsync(Guid professionalId, DateOnly today, CancellationToken cancellationToken)
    {
        var monthOfYesterday = Professional.Month(today.AddDays(-1));
        var rules = await CutoffPolicy.ReadAsync(settings, cancellationToken);
        var now = clock.Now;
        if (rules.Count == 0 || CutoffRules.ClosedThrough(rules, now, await businessDays.GetAsync(cancellationToken)) is not { } closedThrough)
        {
            return monthOfYesterday;
        }

        // A Professional has a handful of unlocks at most: the earliest reopened day is taken in memory (portable, ADR-0026).
        var unlockedFrom = (await db.CutoffUnlocks.AsNoTracking()
            .Where(u => u.ProfessionalId == professionalId && u.EndedAt == null && u.Until > now)
            .Select(u => u.From).ToListAsync(cancellationToken)).Where(f => f <= closedThrough).Select(f => (DateOnly?)f).Min();
        var firstOpen = closedThrough.AddDays(1);
        return unlockedFrom is { } from && from < firstOpen ? from : firstOpen;
    }
}
