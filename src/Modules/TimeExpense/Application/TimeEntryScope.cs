using System.Linq.Expressions;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Whose Time Entries a User sees (ADR-0036): everyone's with <c>time-entries.view-all</c> or
/// <c>time-entries.record-for-others</c>, otherwise the Professional linked to their sign-in and the team they lead through
/// Work Groups with the time-entries purpose, on the days they led them (ADR-0043). The one rule behind the
/// time entries list and the Home Dashboard's time Datasets (ADR-0040 §1: the same code as the list endpoint).
/// </summary>
internal static class TimeEntryScope
{
    public static bool SeesAll(IReadOnlySet<string>? permissions) =>
        permissions is not null && (permissions.Contains(Permissions.TimeEntriesViewAll) || permissions.Contains(Permissions.TimeEntriesRecordForOthers));

    /// <summary>
    /// The entries the User sees without view-all, as one filter the database runs (no list of ids, so no Oracle IN limit):
    /// their own Professional's, and those of a day on which, in an active time-entries group, the User led and the entry's
    /// Professional was a member (or a fellow leader, when the group's leaders see each other), both memberships covering the
    /// day (ADR-0043 amendment). An inactive Professional sees only their own. Null when the User is no Professional.
    /// </summary>
    public static async Task<Expression<Func<TimeEntry, bool>>?> VisibleAsync(TimeExpenseDbContext db, string login, CancellationToken ct)
    {
        var normalized = Professional.NormalizeLogin(login);
        var own = normalized is null
            ? null
            : await db.Professionals.AsNoTracking().Where(p => p.Login == normalized).Select(p => new { p.Id, p.Status }).FirstOrDefaultAsync(ct);
        if (own is null)
        {
            return null;
        }

        var id = own.Id;
        if (own.Status != ProfessionalStatus.Active)
        {
            return e => e.ProfessionalId == id;
        }

        var groups = db.WorkGroups;
        return e => e.ProfessionalId == id
            || groups.Any(g => g.Active && g.ForTimeEntries
                && g.Memberships.Any(l => l.ProfessionalId == id && l.Role == WorkGroupRole.Leader && l.JoinedOn <= e.WorkedOn && (l.LeftOn == null || e.WorkedOn < l.LeftOn))
                && g.Memberships.Any(m => m.ProfessionalId == e.ProfessionalId && m.JoinedOn <= e.WorkedOn && (m.LeftOn == null || e.WorkedOn < m.LeftOn)
                    && (m.Role == WorkGroupRole.Member || g.LeadersSeeLeaders)));
    }

    /// <summary>The Professional whose sign-in is <paramref name="login"/>, if any.</summary>
    public static async Task<Guid?> OwnProfessionalIdAsync(TimeExpenseDbContext db, string login, CancellationToken ct)
    {
        var normalized = Professional.NormalizeLogin(login);
        return normalized is null ? null : await db.Professionals.AsNoTracking().Where(p => p.Login == normalized).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
    }
}
