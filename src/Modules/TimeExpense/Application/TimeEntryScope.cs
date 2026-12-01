using System.Linq.Expressions;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Whose Time Entries a User sees (ADR-0036): everyone's with <c>time-entries.view-all</c> or <c>time-entries.approve-any</c>,
/// otherwise the Professional linked to their sign-in and the team they lead through Work Groups with the time-entries purpose,
/// on the days they led them (ADR-0043), plus, with <c>time-entries.record-for-others</c>, the entries they recorded themselves
/// (ADR-0036 §11: recording for others no longer shows everyone's time; docs/specs/access-by-permission.md §3.4). The one rule behind the
/// time entries list and the Home Dashboard's time Datasets (ADR-0040 §1: the same code as the list endpoint).
/// </summary>
internal static class TimeEntryScope
{
    public static bool SeesAll(IReadOnlySet<string>? permissions) =>
        permissions is not null && (permissions.Contains(Permissions.TimeEntriesViewAll)
            || permissions.Contains(Permissions.TimeEntriesApproveAny)); // who may approve anyone's time sees it (ADR-0042 §5)

    /// <summary>With <c>time-entries.record-for-others</c> a User also sees the entries they recorded, for whomever (ADR-0036 §11).</summary>
    public static bool SeesRecorded(IReadOnlySet<string>? permissions) => permissions?.Contains(Permissions.TimeEntriesRecordForOthers) == true;

    /// <summary>At most this many (Professional, days) ranges in one visibility filter; beyond it the exact subquery filter is used.</summary>
    public const int MaxRanges = 1_000;

    /// <summary>How often a User's team needed the subquery filter (a team far beyond the spec's volumes): watch it.</summary>
    private static readonly System.Diagnostics.Metrics.Counter<long> Fallbacks =
        new System.Diagnostics.Metrics.Meter("LegalDesk.TimeExpense").CreateCounter<long>("work_groups.visibility_fallback");

    /// <summary>
    /// The entries the User sees without view-all, as a filter of plain ranges the database serves from the index
    /// <c>time_entry (professional_id, worked_on)</c>: their own Professional's, and, for each Professional they lead, the days
    /// of each period in which they did (ADR-0043 amendment; <see cref="WorkGroupDirectory"/> reads the groups once). A User
    /// who leads no one gets <c>professional_id = me</c> alone. Ranges of one Professional that touch are merged; past
    /// <see cref="MaxRanges"/> (a team far beyond the spec's volumes) the filter is the exact correlated subquery over the
    /// memberships instead: slower, never wider, and counted (<c>work_groups.visibility_fallback</c>) and logged. <paramref name="db"/>
    /// is the context the entries are read from. Null when the User is no Professional.
    /// </summary>
    public static async Task<Expression<Func<TimeEntry, bool>>?> VisibleAsync(
        TimeExpenseDbContext db, WorkGroupDirectory directory, string login, CancellationToken ct, Microsoft.Extensions.Logging.ILogger? logger = null,
        bool recorded = false)
    {
        var authority = await directory.AuthorityAsync(login, WorkGroupPurpose.TimeEntries, ct);
        var own = authority.Own ?? await OwnProfessionalIdAsync(db, login, ct);
        if (own is not { } id)
        {
            // A User who is no Professional (a secretary, say) still sees what they recorded for others.
            return recorded ? RecordedBy(null, login) : null;
        }

        var ranges = authority.Periods.SelectMany(p => Merge(p.Value).Select(r => (Professional: p.Key, r.From, r.To))).ToList();
        if (ranges.Count > MaxRanges)
        {
            Fallback(logger, ranges.Count);
            return recorded ? RecordedBy(Exact(db, id), login) : Exact(db, id);
        }

        return recorded ? RecordedBy(Ranges(id, ranges), login) : Ranges(id, ranges);
    }

    /// <summary><paramref name="visible"/> <c>OR created_by = login</c> (index <c>time_entry (created_by, worked_on)</c>).</summary>
    private static Expression<Func<TimeEntry, bool>> RecordedBy(Expression<Func<TimeEntry, bool>>? visible, string login)
    {
        var entry = visible?.Parameters[0] ?? Expression.Parameter(typeof(TimeEntry), "e");
        Expression mine = Expression.Equal(Expression.Property(entry, nameof(TimeEntry.CreatedBy)), Parameter(login));
        return Expression.Lambda<Func<TimeEntry, bool>>(visible is null ? mine : Expression.OrElse(visible.Body, mine), entry);
    }

    /// <summary>
    /// The entries the User may approve or reject as a Work Group Leader (ADR-0042 §5): those of each Professional they lead as a
    /// <b>Member</b>, or of a fellow Leader when the group lets Leaders see and change each other's time (ADR-0043 amendment
    /// "Leader and Member at once"), in an active time-entries group, on the days both memberships cover; never their own. The same plain ranges as <see cref="VisibleAsync"/>, served by <c>time_entry (professional_id, worked_on)</c>. Null
    /// when they lead no Member (or are no active Professional). <c>time-entries.approve-any</c> is the caller's to check first.
    /// </summary>
    public static async Task<Expression<Func<TimeEntry, bool>>?> ApprovableAsync(
        TimeExpenseDbContext db, WorkGroupDirectory directory, string login, CancellationToken ct, Microsoft.Extensions.Logging.ILogger? logger = null)
    {
        var authority = await directory.AuthorityAsync(login, WorkGroupPurpose.TimeEntries, ct);
        if (authority.Own is not { } id)
        {
            return null;
        }

        var ranges = authority.Periods
            .SelectMany(p => Merge(p.Value.Where(t => t.MayApprove)).Select(r => (Professional: p.Key, r.From, r.To))).ToList();
        if (ranges.Count == 0)
        {
            return null;
        }

        if (ranges.Count > MaxRanges)
        {
            Fallback(logger, ranges.Count);
            var groups = db.WorkGroups;
            return e => e.ProfessionalId != id
                && groups.Any(g => g.Active && g.ForTimeEntries
                    && g.Memberships.Any(l => l.ProfessionalId == id && l.Role == WorkGroupRole.Leader && l.JoinedOn <= e.WorkedOn && (l.LeftOn == null || e.WorkedOn < l.LeftOn))
                    && g.Memberships.Any(m => m.ProfessionalId == e.ProfessionalId && m.JoinedOn <= e.WorkedOn && (m.LeftOn == null || e.WorkedOn < m.LeftOn)
                        && (m.Role == WorkGroupRole.Member || (g.LeadersSeeLeaders && g.LeadersChange))));
        }

        return Ranges(null, ranges);
    }

    private static void Fallback(Microsoft.Extensions.Logging.ILogger? logger, int count)
    {
        Fallbacks.Add(1);
        if (logger is not null)
        {
            Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(logger,
                "Work Group visibility for one User needs {Ranges} ranges (over {Max}): using the subquery filter.", count, MaxRanges);
        }
    }

    /// <summary><c>professional_id = own OR (professional_id = X AND worked_on &gt;= a AND worked_on &lt; b) OR …</c>, all as parameters.</summary>
    private static Expression<Func<TimeEntry, bool>> Ranges(Guid? own, IReadOnlyList<(Guid Professional, DateOnly From, DateOnly? To)> ranges)
    {
        var entry = Expression.Parameter(typeof(TimeEntry), "e");
        var professional = Expression.Property(entry, nameof(TimeEntry.ProfessionalId));
        var day = Expression.Property(entry, nameof(TimeEntry.WorkedOn));
        Expression? body = own is { } id ? Expression.Equal(professional, Parameter(id)) : null;
        foreach (var (who, from, to) in ranges)
        {
            Expression range = Expression.AndAlso(Expression.Equal(professional, Parameter(who)), Expression.GreaterThanOrEqual(day, Parameter(from)));
            if (to is { } end)
            {
                range = Expression.AndAlso(range, Expression.LessThan(day, Parameter(end)));
            }

            body = body is null ? range : Expression.OrElse(body, range);
        }

        return Expression.Lambda<Func<TimeEntry, bool>>(body ?? Expression.Constant(false), entry);
    }

    /// <summary>
    /// The same visibility as a correlated subquery: own entries, or those of a day on which, in an active time-entries group,
    /// the User led and the entry's Professional was a member (or a fellow leader, when leaders see each other).
    /// </summary>
    private static Expression<Func<TimeEntry, bool>> Exact(TimeExpenseDbContext db, Guid id)
    {
        var groups = db.WorkGroups;
        return e => e.ProfessionalId == id
            || groups.Any(g => g.Active && g.ForTimeEntries
                && g.Memberships.Any(l => l.ProfessionalId == id && l.Role == WorkGroupRole.Leader && l.JoinedOn <= e.WorkedOn && (l.LeftOn == null || e.WorkedOn < l.LeftOn))
                && g.Memberships.Any(m => m.ProfessionalId == e.ProfessionalId && m.ProfessionalId != id && m.JoinedOn <= e.WorkedOn && (m.LeftOn == null || e.WorkedOn < m.LeftOn)
                    && (m.Role == WorkGroupRole.Member || g.LeadersSeeLeaders)));
    }

    /// <summary>A value EF sends as a query parameter (a captured field, as a closure would be), never as SQL text.</summary>
    private static MemberExpression Parameter<T>(T value) => Expression.Field(Expression.Constant(new Captured<T>(value)), nameof(Captured<T>.Value));

    private sealed class Captured<T>(T value)
    {
        public readonly T Value = value;
    }

    /// <summary>Overlapping or touching periods as fewer ranges.</summary>
    private static List<(DateOnly From, DateOnly? To)> Merge(IEnumerable<TeamPeriod> periods)
    {
        var merged = new List<(DateOnly From, DateOnly? To)>();
        foreach (var p in periods.OrderBy(p => p.From))
        {
            if (merged.Count > 0 && merged[^1] is var (from, to) && (to is null || p.From <= to))
            {
                merged[^1] = (from, to is null || p.To is null ? null : (p.To > to ? p.To : to));
            }
            else
            {
                merged.Add((p.From, p.To));
            }
        }

        return merged;
    }

    /// <summary>The Professional whose sign-in is <paramref name="login"/>, if any.</summary>
    public static async Task<Guid?> OwnProfessionalIdAsync(TimeExpenseDbContext db, string login, CancellationToken ct)
    {
        var normalized = Professional.NormalizeLogin(login);
        return normalized is null ? null : await db.Professionals.AsNoTracking().Where(p => p.Login == normalized).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
    }
}
