using System.Globalization;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Revisão por caso's two levels (docs/specs/time-review-by-matter.md §3.8, §3.9, §4): the Matters of the User's route with
/// their entries' sums in a period (one grouped query over <c>matter_review_route</c> joined to <c>time_entry</c>, keyset by
/// Matter Code and id, 50 a page), and one Matter's entries (keyset by day, creation and id, newest first). The route read model
/// only lists; actions re-read the Matter (<see cref="TimeReviewService"/>).
/// </summary>
internal sealed class MatterReviewQueries(TimeExpenseDbContext db, IMatterDirectory matters, TimeEntryService entries)
{
    /// <summary>A route with more Matters than this needs a Client, a Matter or a period of at most <see cref="NarrowDays"/> days.</summary>
    public const int LargeRoute = 10_000;

    public const int NarrowDays = 31;

    public async Task<Outcome<MatterReviewPage>> MattersAsync(MatterReviewQuery q, Actor actor, CancellationToken ct)
    {
        if (Period(q.From, q.To) is { } invalid)
        {
            return Outcome<MatterReviewPage>.Invalid(invalid);
        }

        var (start, end) = (q.From!.Value, q.To!.Value);
        var own = await TimeEntryScope.OwnProfessionalIdAsync(db, actor.Login, ct);
        var pageSize = Math.Clamp(q.PageSize, 1, 200);
        // Level 1 lists the User's own route; billing-review-any reaches other Matters through level 2 and the actions.
        if (own is not { } me)
        {
            return Outcome<MatterReviewPage>.Ok(new MatterReviewPage([], new MatterReviewCounts(0, 0), null));
        }

        var routes = db.MatterReviewRoutes.AsNoTracking().Where(r => r.ProfessionalId == me);
        if (q.ClientId is { } client)
        {
            routes = routes.Where(r => r.ClientId == client);
        }

        if (q.MatterId is { } matter)
        {
            routes = routes.Where(r => r.MatterId == matter);
        }

        if (q.OnlyResponsible)
        {
            routes = routes.Where(r => r.Role == MatterReviewRole.Responsible);
        }

        if (q.ClientId is null && q.MatterId is null && end.DayNumber - start.DayNumber >= NarrowDays && await routes.CountAsync(ct) > LargeRoute)
        {
            return Outcome<MatterReviewPage>.Invalid("from", "narrow-the-filter", $"Choose a client or a period of at most {NarrowDays} days.");
        }

        var rows = from e in db.TimeEntries.AsNoTracking()
                   join r in routes on e.MatterId equals r.MatterId
                   where e.WorkedOn >= start && e.WorkedOn <= end
                   select new { e, r.MatterCode, r.Role };
        if (q.ProfessionalId is { } p)
        {
            rows = rows.Where(x => x.e.ProfessionalId == p);
        }

        if (q.ApprovalStatus is { } approval)
        {
            rows = rows.Where(x => x.e.ApprovalStatus == approval);
        }

        // The tabs' counts: one aggregate over the same join, without the page.
        var counts = await rows.GroupBy(x => 1).Select(g => new
        {
            Pending = g.Sum(x => x.e.BillingReviewStatus == BillingReviewStatus.Pending ? 1 : 0),
            Reviewed = g.Sum(x => x.e.BillingReviewStatus == BillingReviewStatus.Reviewed ? 1 : 0),
        }).FirstOrDefaultAsync(ct);
        if (q.Status is { } status)
        {
            rows = rows.Where(x => x.e.BillingReviewStatus == status);
        }

        var grouped = rows.GroupBy(x => new { x.MatterCode, x.e.MatterId, x.Role }).Select(g => new
        {
            g.Key.MatterCode,
            g.Key.MatterId,
            g.Key.Role,
            Entries = g.Count(),
            Worked = g.Sum(x => (long)x.e.WorkedMinutes),
            Billable = g.Sum(x => x.e.Billable ? (long)(x.e.BillableMinutesSet ?? x.e.WorkedMinutes) : 0L),
            Pending = g.Sum(x => x.e.BillingReviewStatus == BillingReviewStatus.Pending ? 1 : 0),
            Reviewed = g.Sum(x => x.e.BillingReviewStatus == BillingReviewStatus.Reviewed ? 1 : 0),
            ApprovalPending = g.Sum(x => x.e.ApprovalStatus == Domain.ApprovalStatus.Pending ? 1 : 0),
            Rejected = g.Sum(x => x.e.ApprovalStatus == Domain.ApprovalStatus.Rejected ? 1 : 0),
            Above = g.Sum(x => (x.e.BillableMinutesSet ?? x.e.WorkedMinutes) > x.e.WorkedMinutes ? 1 : 0),
        });
        if (MatterCursor.Parse(q.After) is { } after)
        {
            grouped = grouped.Where(g => string.Compare(g.MatterCode, after.Code) > 0 || (g.MatterCode == after.Code && g.MatterId.CompareTo(after.Id) > 0));
        }

        var page = await grouped.OrderBy(g => g.MatterCode).ThenBy(g => g.MatterId).Take(pageSize + 1).ToListAsync(ct);
        var shown = page.Take(pageSize).ToList();
        var info = await matters.GetAsync(shown.Select(g => g.MatterId).ToList(), ct);
        var items = shown.Select(g =>
        {
            var m = info.GetValueOrDefault(g.MatterId);
            return new MatterReviewRow(
                new MatterRef(g.MatterId, m?.Number ?? "", m?.Title ?? "", m?.ClientId ?? Guid.Empty, m?.ClientCode ?? "", m?.ClientName ?? "", m?.Closed ?? false, m?.ClosedOn,
                    m?.TimeEntriesBlocked ?? false, g.MatterCode),
                g.Role, g.Entries, g.Worked, g.Billable, g.Pending, g.Reviewed, g.ApprovalPending, g.Rejected, g.Above > 0);
        }).ToList();
        var next = page.Count > pageSize ? new MatterCursor(shown[^1].MatterCode, shown[^1].MatterId).ToString() : null;
        return Outcome<MatterReviewPage>.Ok(new MatterReviewPage(items, new MatterReviewCounts(counts?.Pending ?? 0, counts?.Reviewed ?? 0), next));
    }

    /// <summary>One Matter's entries in a period (level 2): the route on that Matter (read from the Matter now) or <c>billing-review-any</c>.</summary>
    public async Task<Outcome<MatterEntriesPage>> EntriesAsync(MatterEntriesQuery q, Actor actor, CancellationToken ct)
    {
        if (Period(q.From, q.To) is { } invalid)
        {
            return Outcome<MatterEntriesPage>.Invalid(invalid);
        }

        var route = (await matters.ReviewersAsync([q.MatterId], ct)).GetValueOrDefault(q.MatterId);
        if (route is null)
        {
            return Outcome<MatterEntriesPage>.Missing();
        }

        var own = await TimeEntryScope.OwnProfessionalIdAsync(db, actor.Login, ct);
        var role = own is { } me ? route.RoleOf(me) : null;
        if (role is null && !actor.Can(Permissions.TimeEntriesBillingReviewAny))
        {
            return new(default, [new("matterId", "not-your-matter", "You review only the time of the matters you are a reviewer of.")], Forbidden: true);
        }

        var (from, to) = (q.From!.Value, q.To!.Value);
        var query = db.TimeEntries.AsNoTracking().Where(e => e.MatterId == q.MatterId && e.WorkedOn >= from && e.WorkedOn <= to);
        if (q.ProfessionalId is { } p)
        {
            query = query.Where(e => e.ProfessionalId == p);
        }

        if (q.ApprovalStatus is { } approval)
        {
            query = query.Where(e => e.ApprovalStatus == approval);
        }

        if (q.Status is { } status)
        {
            query = query.Where(e => e.BillingReviewStatus == status);
        }

        if (EntryCursor.Parse(q.After) is { } c)
        {
            query = query.Where(e => e.WorkedOn < c.WorkedOn
                || (e.WorkedOn == c.WorkedOn && (e.CreatedAt < c.CreatedAt || (e.CreatedAt == c.CreatedAt && e.Id.CompareTo(c.Id) < 0))));
        }

        var pageSize = Math.Clamp(q.PageSize, 1, 200);
        var rows = await query.OrderByDescending(e => e.WorkedOn).ThenByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id).Take(pageSize + 1).ToListAsync(ct);
        var shown = rows.Take(pageSize).ToList();
        var next = rows.Count > pageSize ? new EntryCursor(shown[^1].WorkedOn, shown[^1].CreatedAt, shown[^1].Id).ToString() : null;
        return Outcome<MatterEntriesPage>.Ok(new MatterEntriesPage(await entries.ReviewerViewsAsync(shown, ct), role, next));
    }

    private static List<FieldProblem>? Period(DateOnly? from, DateOnly? to) =>
        from is null || to is null ? [new("from", "required", "Choose the period to review.")]
        : to < from || to.Value.DayNumber - from.Value.DayNumber >= TimeApprovalService.MaxPeriodDays
            ? [new("to", "invalid-period", $"Choose a period of at most {TimeApprovalService.MaxPeriodDays} days.")]
            : null;

    private sealed record MatterCursor(string Code, Guid Id)
    {
        public override string ToString() => $"{Id:N}_{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Code))}";

        public static MatterCursor? Parse(string? text)
        {
            var parts = text?.Split('_', 2);
            if (parts is not [var id, var code] || !Guid.TryParseExact(id, "N", out var g))
            {
                return null;
            }

            try
            {
                return new MatterCursor(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(code)), g);
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }

    private sealed record EntryCursor(DateOnly WorkedOn, DateTimeOffset CreatedAt, Guid Id)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{WorkedOn:yyyy-MM-dd}_{CreatedAt.UtcTicks}_{Id:N}");

        public static EntryCursor? Parse(string? text)
        {
            var parts = text?.Split('_');
            return parts is [var d, var t, var i]
                && DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                && long.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks is > 0 and < 3155378975999999999
                && Guid.TryParseExact(i, "N", out var id)
                ? new EntryCursor(day, new DateTimeOffset(ticks, TimeSpan.Zero), id)
                : null;
        }
    }
}

/// <summary>Level 1's filters (§3.9): period (required, ≤ 366 days), Billing Review status, Client, Matter, Professional, quality status, only as Responsible Partner.</summary>
public sealed record MatterReviewQuery(
    DateOnly? From, DateOnly? To, BillingReviewStatus? Status, Guid? ClientId, Guid? MatterId, Guid? ProfessionalId, ApprovalStatus? ApprovalStatus, bool OnlyResponsible,
    string? After, int PageSize);

/// <summary>One Matter of the route with its entries' sums in the period; <paramref name="AboveWorked"/> when any entry bills more than worked.</summary>
public sealed record MatterReviewRow(
    MatterRef Matter, MatterReviewRole Role, int Entries, long WorkedMinutes, long BillableMinutes, int Pending, int Reviewed, int ApprovalPending, int Rejected, bool AboveWorked);

public sealed record MatterReviewCounts(int Pending, int Reviewed);

public sealed record MatterReviewPage(IReadOnlyList<MatterReviewRow> Items, MatterReviewCounts Counts, string? Next);

public sealed record MatterEntriesQuery(
    Guid MatterId, DateOnly? From, DateOnly? To, BillingReviewStatus? Status, Guid? ProfessionalId, ApprovalStatus? ApprovalStatus, string? After, int PageSize);

/// <summary>A page of a Matter's entries for its reviewer, with the actor's role on it (null: through <c>billing-review-any</c>).</summary>
public sealed record MatterEntriesPage(IReadOnlyList<TimeEntryView> Items, MatterReviewRole? Role, string? Next);
