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

    /// <summary>At most this many (Professional, days) ranges in one visibility filter; beyond it the filter matches by Professional.</summary>
    public const int MaxRanges = 1_000;

    /// <summary>
    /// The entries the User sees without view-all, as a filter of plain ranges the database serves from the index
    /// <c>time_entry (professional_id, worked_on)</c>: their own Professional's, and, for each Professional they lead, the days
    /// of each period in which they did (ADR-0043 amendment; <see cref="WorkGroupDirectory"/> reads the groups once). A User
    /// who leads no one gets <c>professional_id = me</c> alone. Ranges of one Professional that touch are merged; past
    /// <see cref="MaxRanges"/> (a team far beyond the spec's volumes) each Professional's ranges collapse to its first and last
    /// day, which may show a few extra days and is documented in the spec. Null when the User is no Professional.
    /// </summary>
    public static async Task<Expression<Func<TimeEntry, bool>>?> VisibleAsync(TimeExpenseDbContext db, WorkGroupDirectory directory, string login, CancellationToken ct)
    {
        var authority = await directory.AuthorityAsync(login, WorkGroupPurpose.TimeEntries, ct);
        var own = authority.Own ?? await OwnProfessionalIdAsync(db, login, ct);
        if (own is not { } id)
        {
            return null;
        }

        var ranges = authority.Periods.SelectMany(p => Merge(p.Value).Select(r => (Professional: p.Key, r.From, r.To))).ToList();
        if (ranges.Count > MaxRanges)
        {
            ranges = [.. ranges.GroupBy(r => r.Professional).Select(g => (g.Key, g.Min(r => r.From), g.Any(r => r.To is null) ? null : g.Max(r => r.To)))];
        }

        var entry = Expression.Parameter(typeof(TimeEntry), "e");
        var professional = Expression.Property(entry, nameof(TimeEntry.ProfessionalId));
        var day = Expression.Property(entry, nameof(TimeEntry.WorkedOn));
        Expression body = Expression.Equal(professional, Parameter(id));
        foreach (var (who, from, to) in ranges)
        {
            Expression range = Expression.AndAlso(Expression.Equal(professional, Parameter(who)), Expression.GreaterThanOrEqual(day, Parameter(from)));
            if (to is { } end)
            {
                range = Expression.AndAlso(range, Expression.LessThan(day, Parameter(end)));
            }

            body = Expression.OrElse(body, range);
        }

        return Expression.Lambda<Func<TimeEntry, bool>>(body, entry);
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
