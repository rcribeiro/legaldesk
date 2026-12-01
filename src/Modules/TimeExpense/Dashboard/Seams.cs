using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Dashboard;

/// <summary>
/// Which days are working days for the Hours Target and Missing Time: the Business Days of each Office's calendar (and the
/// Tenant calendar for days without an Office), Monday to Friday without the Firm Holidays that reach it, partial days
/// included (<see cref="CalendarWorkingDays"/>, ADR-0042, ADR-0054; docs/specs/home-dashboard.md §10.1).
/// </summary>
public interface IWorkingDays
{
    Task<BusinessCalendars> GetAsync(CancellationToken cancellationToken);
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

/// <summary>Every calendar of the Tenant (Calendar.Contracts <c>IBusinessDays</c>): weekends and the Firm Holidays of each Office excluded.</summary>
internal sealed class CalendarWorkingDays(IBusinessDays businessDays) : IWorkingDays
{
    public Task<BusinessCalendars> GetAsync(CancellationToken cancellationToken) => businessDays.GetAllAsync(cancellationToken);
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
        if (rules.Count == 0)
        {
            return monthOfYesterday;
        }

        // The Professional's calendar this month: the Office of the Professional Period of yesterday (ADR-0054 §5).
        var professional = await db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == professionalId, cancellationToken);
        var calendar = await businessDays.GetAsync(professional?.PeriodFor(today.AddDays(-1)).OfficeId, cancellationToken);
        if (CutoffRules.ClosedThrough(rules, now, calendar) is not { } closedThrough)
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
