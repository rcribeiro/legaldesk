using System.Globalization;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Notifications.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Time Approval (ADR-0042 §5; docs/specs/timesheet-policies.md, "Time Approval"): approve, reject with Rejection Reasons and
/// undo, one entry or up to <see cref="MaxBulk"/> at once, and the review list. Who: a Leader of the worker in an active Work
/// Group with the time-entries purpose where the worker is a Member and both memberships cover the entry's day (ADR-0043
/// amendment), or a User whose Active Profile has <c>time-entries.approve-any</c>; never one's own entries without it. Billed,
/// written-off, reviewed or pre-billed entries can't change approval (<see cref="TimeEntry.Locked"/>). Never Cut-off checked.
/// </summary>
internal sealed partial class TimeApprovalService(
    TimeExpenseDbContext db, TimeEntryService entries, WorkGroupDirectory directory, TimeExpenseClock clock, ITenantSettings settings, IBusinessDays businessDays,
    INotifications notifications, Microsoft.Extensions.Logging.ILogger<TimeApprovalService> logger, LegalDesk.Modules.Legal.Contracts.IMatterDirectory matters)
{
    /// <summary>At most this many entries per bulk request (the review screen sends at most one page, ≤ 200).</summary>
    public const int MaxBulk = 500;

    /// <summary>At most this many reasons on one rejection.</summary>
    public const int MaxReasons = 50;

    /// <summary>A review period spans at most this many days: every review query is bounded (docs/specs/timesheet-policies.md, "Volumes and performance").</summary>
    public const int MaxPeriodDays = 366;

    public const int NoteMaxLength = TimeEntryApprovalChange.TextMaxLength;

    /// <summary>The kind of the notification a rejection sends the worker.</summary>
    public const string RejectedKind = "time-entries.rejected";

    /// <summary>
    /// The entries the actor may approve in a period, of one status, newest day first, by keyset (<paramref name="q"/>.After is
    /// the last row's cursor), with the count of each status under the same filters.
    /// </summary>
    public async Task<Outcome<ReviewPage>> ReviewAsync(ReviewQuery q, Actor actor, CancellationToken ct)
    {
        if (q.From is not { } from || q.To is not { } to)
        {
            return Outcome<ReviewPage>.Invalid("from", "required", "Choose the period to review.");
        }

        if (to < from || to.DayNumber - from.DayNumber >= MaxPeriodDays)
        {
            return Outcome<ReviewPage>.Invalid("to", "invalid-period", $"Choose a period of at most {MaxPeriodDays} days.");
        }

        Cursor? after = null;
        if (q.After is { Length: > 0 } text && (after = Cursor.Parse(text)) is null)
        {
            return Outcome<ReviewPage>.Invalid("after", "invalid-cursor", "This page link is no longer valid. Start from the first page.");
        }

        var pageSize = Math.Clamp(q.PageSize, 1, 200);
        var empty = new ReviewPage([], new ReviewCounts(0, 0, 0, 0), null);
        var query = db.TimeEntries.AsNoTracking().Where(e => e.WorkedOn >= from && e.WorkedOn <= to);
        if (!actor.Can(Permissions.TimeEntriesApproveAny))
        {
            // Leading a Work Group says whose time; approve or reject on the Active Profile says what (ADR-0036 §11).
            if (!MayReview(actor) || await TimeEntryScope.ApprovableAsync(db, directory, actor.Login, ct, logger) is not { } approvable)
            {
                return Outcome<ReviewPage>.Ok(empty);
            }

            query = query.Where(approvable);
        }

        if (q.ProfessionalId is { } p)
        {
            query = query.Where(e => e.ProfessionalId == p);
        }

        if (q.MatterId is { } m)
        {
            query = query.Where(e => e.MatterId == m);
        }

        if (q.ClientMatterIds is { } clientMatters)
        {
            query = query.WhereMatterIn(clientMatters);
        }

        // "Com resposta": Pending entries the worker resubmitted with a response (only a Pending entry carries one). Counted
        // under the other filters whatever the chosen status, so the chip shows how many wait; an index range read of
        // (has_approval_response, worked_on, …) or of the Leader's branches.
        var withResponse = await query.CountAsync(e => e.HasApprovalResponse && e.ApprovalStatus == ApprovalStatus.Pending, ct);
        if (q.WithResponse)
        {
            query = query.Where(e => e.HasApprovalResponse && e.ApprovalStatus == ApprovalStatus.Pending);
        }

        // One COUNT per status: each an index range read of (approval_status, worked_on, …) or of the Leader's branches.
        var counts = new ReviewCounts(
            await query.CountAsync(e => e.ApprovalStatus == ApprovalStatus.Pending, ct),
            await query.CountAsync(e => e.ApprovalStatus == ApprovalStatus.Rejected, ct),
            await query.CountAsync(e => e.ApprovalStatus == ApprovalStatus.Approved, ct),
            withResponse);

        var status = q.Status;
        var page = query.Where(e => e.ApprovalStatus == status);
        if (after is { } c)
        {
            page = page.Where(e => e.WorkedOn < c.WorkedOn
                || (e.WorkedOn == c.WorkedOn && (e.CreatedAt < c.CreatedAt || (e.CreatedAt == c.CreatedAt && e.Id.CompareTo(c.Id) < 0))));
        }

        var rows = await page.OrderByDescending(e => e.WorkedOn).ThenByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Take(pageSize + 1).ToListAsync(ct);
        var shown = rows.Take(pageSize).ToList();
        var next = rows.Count > pageSize ? new Cursor(shown[^1].WorkedOn, shown[^1].CreatedAt, shown[^1].Id).ToString() : null;
        return Outcome<ReviewPage>.Ok(new ReviewPage(await entries.ViewsOfAsync(shown, actor, ct), counts, next));
    }

    /// <summary>One entry: approve, reject (with reasons and a note) or undo.</summary>
    public async Task<Outcome<TimeEntryView>> ActAsync(Guid id, ApprovalInput input, Actor actor, CancellationToken ct)
    {
        if (input.Version is null)
        {
            return Outcome<TimeEntryView>.Invalid("version", "required", "Send the version read, so a changed entry isn't approved unseen.");
        }

        var result = await ActOnAsync([new ApprovalItem(id, input.Version.Value)], input, actor, ct);
        if (result.Stale)
        {
            return Outcome<TimeEntryView>.Conflict();
        }

        if (result.Problems.Count > 0)
        {
            return Outcome<TimeEntryView>.Invalid(result.Problems);
        }

        var one = result.Value!.Results[0];
        return one switch
        {
            { Ok: true } => Outcome<TimeEntryView>.Ok((await entries.GetAsync(id, actor, CancellationToken.None))!),
            { Code: "not-found" } => Outcome<TimeEntryView>.Missing(),
            { Code: "stale" } => Outcome<TimeEntryView>.Conflict(),
            { Forbidden: true } => new(default, [new("id", one.Code!, one.Message!)], Forbidden: true),
            _ => Outcome<TimeEntryView>.Invalid("id", one.Code!, one.Message!),
        };
    }

    /// <summary>
    /// Up to <see cref="MaxBulk"/> entries: each checked on its own and answered on its own; the ones that pass are saved in one
    /// transaction (LegalDesk 12 approved each selected entry on its own, <c>RevisaoTimesheetViewsController.cs:398-534</c>).
    /// </summary>
    public async Task<Outcome<BulkApprovalResult>> ActOnAsync(IReadOnlyList<ApprovalItem> items, ApprovalInput input, Actor actor, CancellationToken ct)
    {
        if (input.Action is not { } action)
        {
            return Outcome<BulkApprovalResult>.Invalid("action", "required", "Choose approve, reject or undo.");
        }

        if (items.Count == 0)
        {
            return Outcome<BulkApprovalResult>.Invalid("items", "required", "Choose the entries.");
        }

        if (items.Count > MaxBulk)
        {
            return Outcome<BulkApprovalResult>.Invalid("items", "too-many", $"At most {MaxBulk} entries at once.");
        }

        var note = input.Note?.Trim();
        if (note?.Length > NoteMaxLength)
        {
            return Outcome<BulkApprovalResult>.Invalid("note", "too-long", $"At most {NoteMaxLength} characters.");
        }

        List<RejectionReason> reasons = [];
        if (action == ApprovalAction.Reject)
        {
            var ids = (input.ReasonIds ?? []).Distinct().ToList();
            if (ids.Count == 0)
            {
                return Outcome<BulkApprovalResult>.Invalid("reasonIds", "reasons-required", "Choose at least one reason for the rejection.");
            }

            if (ids.Count > MaxReasons)
            {
                return Outcome<BulkApprovalResult>.Invalid("reasonIds", "too-many", $"At most {MaxReasons} reasons.");
            }

            reasons = await db.RejectionReasons.AsNoTracking().Where(r => ids.Contains(r.Id)).OrderBy(r => r.Name).ToListAsync(ct);
            if (reasons.Count != ids.Count || reasons.Any(r => !r.Active))
            {
                return Outcome<BulkApprovalResult>.Invalid("reasonIds", "unknown-reason", "Choose active rejection reasons from the list.");
            }
        }

        var approveAny = actor.Can(Permissions.TimeEntriesApproveAny);
        var permitted = approveAny || actor.Can(action == ApprovalAction.Reject ? Permissions.TimeEntriesReject : Permissions.TimeEntriesApprove);
        var own = await TimeEntryScope.OwnProfessionalIdAsync(db, actor.Login, ct);
        var authority = approveAny ? null : await directory.AuthorityAsync(actor.Login, WorkGroupPurpose.TimeEntries, ct);
        var seesAll = TimeEntryScope.SeesAll(actor.Permissions) || approveAny;
        var now = clock.Now;
        var wanted = items.GroupBy(i => i.Id).Select(g => g.First()).ToList();

        IReadOnlyDictionary<Guid, LegalDesk.Modules.Legal.Contracts.MatterReviewers>? routes = null;
        for (var attempt = 0; ; attempt++)
        {
            var ids = wanted.Select(i => i.Id).ToList();
            var loaded = await db.TimeEntries.WhereIn(e => e.Id, ids).ToDictionaryAsync(e => e.Id, ct);
            var currentReasons = (await db.TimeEntryRejectionReasons.WhereIn(r => r.TimeEntryId, ids).ToListAsync(ct)).ToLookup(r => r.TimeEntryId);
            // The Matter route (ADR-0053 §3): read from the Matters now, never from the read model.
            routes = approveAny || own is null ? null : await matters.ReviewersAsync(loaded.Values.Select(e => e.MatterId).Distinct().ToList(), ct);
            var results = new List<ApprovalItemResult>(wanted.Count);
            var done = new List<TimeEntry>();
            foreach (var item in wanted)
            {
                var result = Check(item, loaded.GetValueOrDefault(item.Id));
                if (result is not null)
                {
                    results.Add(result);
                    continue;
                }

                var entry = loaded[item.Id];
                db.TimeEntryRejectionReasons.RemoveRange(currentReasons[entry.Id]); // the current reasons go with any change of state
                Apply(entry, action, reasons, note, actor.Login, now);
                done.Add(entry);
                results.Add(new ApprovalItemResult(entry.Id, true, entry.ApprovalStatus, null, null));
            }

            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                // One of them changed between reading and saving (milliseconds): read again; it then answers stale. Still
                // changing after three tries: the request as a whole is stale (409), nothing saved.
                db.ChangeTracker.Clear();
                if (attempt < 2)
                {
                    continue;
                }

                return Outcome<BulkApprovalResult>.Conflict();
            }

            // Committed: what follows never turns the saved actions into an error, even if the request is cancelled now.
            db.ChangeTracker.Clear();
            var versions = done.Count == 0
                ? new Dictionary<Guid, int>()
                : await db.TimeEntries.AsNoTracking().WhereIn(e => e.Id, done.Select(e => e.Id).ToList()).ToDictionaryAsync(e => e.Id, e => e.Version, CancellationToken.None);
            results = results.Select(r => r.Ok ? r with { Version = versions.GetValueOrDefault(r.Id) } : r).ToList();
            if (action == ApprovalAction.Reject && done.Count > 0)
            {
                await NotifyRejectedAsync(done, CancellationToken.None);
            }

            return Outcome<BulkApprovalResult>.Ok(new BulkApprovalResult(results, done.Count));
        }

        ApprovalItemResult? Check(ApprovalItem item, TimeEntry? entry)
        {
            if (entry is null)
            {
                return Refused(item.Id, "not-found", "This time entry no longer exists.");
            }

            var onRoute = own is { } me && routes?.GetValueOrDefault(entry.MatterId)?.RoleOf(me) is not null;
            var mayApprove = approveAny || onRoute || authority?.MayApprove(entry.ProfessionalId, entry.WorkedOn) == true;
            var sees = seesAll || onRoute || entry.ProfessionalId == own || authority?.On(entry.ProfessionalId, entry.WorkedOn) is not null;
            if (!sees)
            {
                return Refused(item.Id, "not-found", "This time entry no longer exists.");
            }

            if (entry.ProfessionalId == own && own is not null && !approveAny)
            {
                return Refused(item.Id, "cannot-approve-own", "You can't approve or reject your own time. Ask your Work Group's leader.", forbidden: true);
            }

            if (!permitted)
            {
                return Refused(item.Id, "approval-not-permitted", action == ApprovalAction.Reject
                    ? "Your profile doesn't allow rejecting time. Ask a Tenant Admin for a profile that does."
                    : "Your profile doesn't allow approving time. Ask a Tenant Admin for a profile that does.", forbidden: true);
            }

            if (!mayApprove)
            {
                return Refused(item.Id, "not-your-team", "You approve only the time of the members you lead in a Work Group for time entries, or of the matters you review.", forbidden: true);
            }

            if (entry.Version != item.Version)
            {
                return Refused(item.Id, "stale", "This time entry changed since you loaded it. Reload and try again.");
            }

            if (entry.Locked)
            {
                return Refused(item.Id, "entry-locked", "This time entry is billed, written off, reviewed or on a pre-bill: its approval can't change.");
            }

            var allowed = action == ApprovalAction.Undo ? entry.ApprovalStatus != ApprovalStatus.Pending : entry.ApprovalStatus == ApprovalStatus.Pending;
            return allowed
                ? null
                : Refused(item.Id, "invalid-approval-status", action == ApprovalAction.Undo ? "This time entry is already pending." : $"This time entry is {entry.ApprovalStatus.ToString().ToLowerInvariant()}: undo it first.");
        }
    }

    private static ApprovalItemResult Refused(Guid id, string code, string message, bool forbidden = false) => new(id, false, null, code, message, Forbidden: forbidden);

    /// <summary>Whether the Active Profile may act on the review screen at all: approve, reject or approve anyone's time.</summary>
    public static bool MayReview(Actor actor) =>
        actor.Can(Permissions.TimeEntriesApprove) || actor.Can(Permissions.TimeEntriesReject) || actor.Can(Permissions.TimeEntriesApproveAny);

    private void Apply(TimeEntry entry, ApprovalAction action, IReadOnlyList<RejectionReason> reasons, string? note, string user, DateTimeOffset now)
    {
        switch (action)
        {
            case ApprovalAction.Approve:
                entry.Approve(user, now);
                db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.Of(entry.Id, "approve", entry.ApprovalStatus, null, null, user, now));
                break;
            case ApprovalAction.Reject:
                entry.Reject(note, user, now);
                db.TimeEntryRejectionReasons.AddRange(reasons.Select(r => TimeEntryRejectionReason.Of(entry.Id, r.Id)));
                db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.Of(entry.Id, "reject", entry.ApprovalStatus, string.Join("; ", reasons.Select(r => r.Name)), note, user, now));
                break;
            default:
                entry.Undo();
                db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.Of(entry.Id, "undo", entry.ApprovalStatus, null, null, user, now));
                break;
        }
    }

    /// <summary>One notice per worker who has a sign-in: how many entries were rejected and the last day to fix them.</summary>
    private async Task NotifyRejectedAsync(IReadOnlyList<TimeEntry> rejected, CancellationToken ct)
    {
        try
        {
            var workers = rejected.Select(e => e.ProfessionalId).Distinct().ToList();
            var people = await db.Professionals.AsNoTracking().WhereIn(p => p.Id, workers).Where(p => p.Login != null).ToListAsync(ct);
            var logins = people.ToDictionary(p => p.Id, p => p.Login!);
            var calendars = await businessDays.GetAllAsync(ct);
            var days = await GraceWindow.DaysAsync(settings, ct);
            foreach (var group in rejected.GroupBy(e => e.ProfessionalId))
            {
                if (!logins.TryGetValue(group.Key, out var login))
                {
                    continue;
                }

                // Each entry's Grace Window ends on its month's Office calendar (ADR-0054 §5): the notice gives the earliest.
                var worker = people.First(p => p.Id == group.Key);
                var lastDay = group.Select(e =>
                {
                    var calendar = calendars.For(worker.PeriodFor(e.WorkedOn).OfficeId);
                    return calendar.AddBusinessDays(calendar.DayOf(e.RejectedAt!.Value), days);
                }).Min();
                await notifications.NotifyAsync(new Notice(login, RejectedKind, new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["count"] = group.Count().ToString(CultureInfo.InvariantCulture),
                    ["fixBy"] = lastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                }, "/time-entries?range=all&f=approvalStatus:in:Rejected"), ct);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The rejection is saved; a notification that fails never undoes it.
            LogNotifyFailed(logger, e);
        }
    }

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Error, Message = "Rejected time entries were saved, but notifying their workers failed")]
    private static partial void LogNotifyFailed(Microsoft.Extensions.Logging.ILogger logger, Exception exception);

    /// <summary>An entry's approval history, newest first (at most 200 rows), when the actor sees the entry.</summary>
    public async Task<IReadOnlyList<ApprovalChangeView>?> HistoryAsync(Guid id, Actor actor, CancellationToken ct)
    {
        if (await entries.GetAsync(id, actor, ct) is null)
        {
            return null;
        }

        return await db.TimeEntryApprovalChanges.AsNoTracking().Where(c => c.TimeEntryId == id)
            .OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id).Take(200)
            .Select(c => new ApprovalChangeView(c.Action, c.Status, c.Reasons, c.Text, c.ChangedBy, c.ChangedAt, c.Kind, c.Changes)).ToListAsync(ct);
    }

    /// <summary>The keyset position of a review row: its day, when it was created and its id.</summary>
    private sealed record Cursor(DateOnly WorkedOn, DateTimeOffset CreatedAt, Guid Id)
    {
        public override string ToString() =>
            string.Create(CultureInfo.InvariantCulture, $"{WorkedOn:yyyy-MM-dd}_{CreatedAt.UtcTicks}_{Id:N}");

        public static Cursor? Parse(string text)
        {
            var parts = text.Split('_');
            return parts.Length == 3
                && DateOnly.TryParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks is > 0 and < 3155378975999999999
                && Guid.TryParseExact(parts[2], "N", out var id)
                ? new Cursor(day, new DateTimeOffset(ticks, TimeSpan.Zero), id)
                : null;
        }
    }
}

/// <summary>What a reviewer sends: the action, and for a rejection its reasons and an optional note.</summary>
public sealed record ApprovalInput(ApprovalAction? Action, int? Version, IReadOnlyList<Guid>? ReasonIds, string? Note);

public sealed record ApprovalItem(Guid Id, int Version);

/// <summary>
/// One entry's answer in a bulk action: done (with its new status and version) or refused with a code (<c>not-found</c>,
/// <c>stale</c>, <c>cannot-approve-own</c>, <c>not-your-team</c>, <c>entry-locked</c>, <c>invalid-approval-status</c>).
/// </summary>
public sealed record ApprovalItemResult(Guid Id, bool Ok, ApprovalStatus? Status, string? Code, string? Message, int? Version = null, bool Forbidden = false);

public sealed record BulkApprovalResult(IReadOnlyList<ApprovalItemResult> Results, int Done);

/// <summary>
/// The review list's filters: a status, a period (required, ≤ 366 days), and optionally a Professional, a Matter or a Client
/// (its Matters' ids), and only the entries resubmitted with a response (<see cref="WithResponse"/>, "Com resposta").
/// </summary>
public sealed record ReviewQuery(
    ApprovalStatus Status, DateOnly? From, DateOnly? To, Guid? ProfessionalId, Guid? MatterId, IReadOnlyCollection<Guid>? ClientMatterIds, string? After, int PageSize,
    bool WithResponse = false);

/// <summary>The count of each status under the filters, and of the Pending entries with a worker's response (the chip).</summary>
public sealed record ReviewCounts(int Pending, int Rejected, int Approved, int WithResponse);

/// <summary>A page of the review list: the entries, the count of each status, and the cursor of the next page (null on the last).</summary>
public sealed record ReviewPage(IReadOnlyList<TimeEntryView> Items, ReviewCounts Counts, string? Next);

/// <summary>A history row: quality or billing (<paramref name="Kind"/>), with the fields changed as JSON (<paramref name="Changes"/>).</summary>
public sealed record ApprovalChangeView(
    string Action, ApprovalStatus Status, string? Reasons, string? Text, string ChangedBy, DateTimeOffset ChangedAt, ReviewKind Kind = ReviewKind.Quality,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(RawJsonConverter))] string? Changes = null);

/// <summary>Writes a stored JSON text as JSON (not as a quoted string).</summary>
internal sealed class RawJsonConverter : System.Text.Json.Serialization.JsonConverter<string?>
{
    public override string? Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options) =>
        System.Text.Json.JsonDocument.ParseValue(ref reader).RootElement.GetRawText();

    public override void Write(System.Text.Json.Utf8JsonWriter writer, string? value, System.Text.Json.JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteRawValue(value);
        }
    }
}
