using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Calendar.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>The limits of the Timesheet's batch tools (docs/specs/timesheet-productivity.md §3), one place for the product owner to change.</summary>
public static class TimeEntryBatches
{
    /// <summary>Entries one request may create: repeat on business days, copy last week, vacations.</summary>
    public const int MaxItems = 62;

    /// <summary>Matters one entry may be copied to at once.</summary>
    public const int MaxMatters = 50;
}

/// <summary>
/// Copying entries (docs/specs/timesheet-productivity.md §3.2): repeat one on the business days of a range, and copy a week to
/// another. Each copy is saved on its own through <see cref="TimeEntryService.CopyAsync"/>, under every rule of a new entry; the
/// answer lists each one, saved or refused with its problems, so the screen can offer the refused ones again (LegalDesk 12
/// <c>ReplicarTsData</c> also saves each day in its own transaction and goes on, TimesheetViewsController.cs:794-839).
/// Business days are those of the Office calendar of each day's Professional Period (ADR-0054 §5); a partial holiday counts.
/// </summary>
internal sealed class TimeEntryCopies(TimeEntryService entries, TimeExpenseDbContext db, IBusinessDays businessDays)
{
    private static readonly IReadOnlyDictionary<string, string> DaysParams =
        new Dictionary<string, string> { ["days"] = TimeEntryBatches.MaxItems.ToString(System.Globalization.CultureInfo.InvariantCulture) };

    private static readonly IReadOnlyDictionary<string, string> MaxParams =
        new Dictionary<string, string> { ["max"] = TimeEntryBatches.MaxItems.ToString(System.Globalization.CultureInfo.InvariantCulture) };

    public async Task<Outcome<CopyBatch>> RepeatAsync(Guid id, RepeatInput input, Actor actor, CancellationToken ct)
    {
        if (input.From is not { } from || input.To is not { } to)
        {
            return Outcome<CopyBatch>.Invalid(input.From is null ? "from" : "to", "required", "Choose the first and last day.");
        }

        if (to < from)
        {
            return Outcome<CopyBatch>.Invalid("to", "invalid-range", "The last day is before the first.");
        }

        if (to.DayNumber - from.DayNumber + 1 > TimeEntryBatches.MaxItems)
        {
            return Outcome<CopyBatch>.Invalid([new("to", "range-too-long", $"Repeat over at most {TimeEntryBatches.MaxItems} days at a time.", DaysParams)]);
        }

        var weekdays = input.Weekdays ?? [];
        if (weekdays.Any(d => d is < 1 or > 7))
        {
            return Outcome<CopyBatch>.Invalid("weekdays", "invalid-weekday", "Weekdays are 1 (Monday) to 7 (Sunday).");
        }

        if (await entries.SourceAsync(id, actor, ct) is not { } source)
        {
            return Outcome<CopyBatch>.Missing();
        }

        var workingDay = await WorkingDaysAsync(source.ProfessionalId, ct);
        var days = new List<DateOnly>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (day != source.WorkedOn && (weekdays.Count == 0 || weekdays.Contains(IsoWeekday(day))) && (input.IncludeNonBusinessDays || workingDay(day)))
            {
                days.Add(day);
            }
        }

        if (days.Count == 0)
        {
            return Outcome<CopyBatch>.Invalid("from", "no-days", "No day in this range matches: choose other days or include non-business days.");
        }

        var items = new List<CopyItem>(days.Count);
        using (entries.Batch())
        {
            foreach (var day in days)
            {
                items.Add(await CopyOneAsync(source, day, actor, ct));
            }
        }

        return Outcome<CopyBatch>.Ok(new CopyBatch(items));
    }

    /// <summary>
    /// Copies each entry of a Professional's week (Monday to Sunday) to the same weekday of another week. A day that is not a
    /// business day in the target week is refused (<c>not-business-day</c>) and offered again with the others.
    /// </summary>
    public async Task<Outcome<CopyBatch>> CopyWeekAsync(CopyWeekInput input, Actor actor, CancellationToken ct)
    {
        if (input.ProfessionalId is not { } professionalId)
        {
            return Outcome<CopyBatch>.Invalid("professionalId", "required", "Choose the timekeeper.");
        }

        if (input.FromWeek is not { } fromWeek || input.ToWeek is not { } toWeek)
        {
            return Outcome<CopyBatch>.Invalid(input.FromWeek is null ? "fromWeek" : "toWeek", "required", "Choose both weeks.");
        }

        if (fromWeek.DayOfWeek != DayOfWeek.Monday || toWeek.DayOfWeek != DayOfWeek.Monday)
        {
            return Outcome<CopyBatch>.Invalid(fromWeek.DayOfWeek != DayOfWeek.Monday ? "fromWeek" : "toWeek", "not-a-monday", "A week starts on Monday.");
        }

        if (fromWeek == toWeek)
        {
            return Outcome<CopyBatch>.Invalid("toWeek", "same-week", "Choose another week to copy to.");
        }

        var sources = await entries.SourcesAsync(professionalId, fromWeek, fromWeek.AddDays(6), TimeEntryBatches.MaxItems, actor, ct);
        if (sources.Count > TimeEntryBatches.MaxItems)
        {
            return Outcome<CopyBatch>.Invalid([new("fromWeek", "too-many", $"That week has more than {TimeEntryBatches.MaxItems} entries: copy them a few days at a time.", MaxParams)]);
        }

        if (sources.Count == 0)
        {
            return Outcome<CopyBatch>.Invalid("fromWeek", "nothing-to-copy", "That week has no entries you can copy.");
        }

        var workingDay = await WorkingDaysAsync(professionalId, ct);
        var shift = toWeek.DayNumber - fromWeek.DayNumber;
        var items = new List<CopyItem>(sources.Count);
        using (entries.Batch())
        {
            foreach (var source in sources)
            {
                var day = source.WorkedOn.AddDays(shift);
                items.Add(workingDay(day)
                    ? await CopyOneAsync(source, day, actor, ct)
                    : new CopyItem(source.Id, day, false, null, [new("workedOn", "not-business-day", "This day is not a business day.")]));
            }
        }

        return Outcome<CopyBatch>.Ok(new CopyBatch(items));
    }

    /// <summary>The Professional's working days: business days or partial holidays of each month's Office calendar.</summary>
    private async Task<Func<DateOnly, bool>> WorkingDaysAsync(Guid professionalId, CancellationToken ct)
    {
        var professional = await db.Professionals.AsNoTracking().FirstOrDefaultAsync(p => p.Id == professionalId, ct);
        var calendars = await businessDays.GetAllAsync(ct);
        return day =>
        {
            var calendar = calendars.For(professional is null || professional.Periods.Count == 0 ? null : professional.PeriodFor(day).OfficeId);
            return calendar.IsBusinessDay(day) || calendar.PartialHoursOff(day) is not null;
        };
    }

    /// <summary>
    /// One copy, saved in its own transaction. A database refusal (a concurrent save, a constraint, a lock timeout) fails this copy only: its
    /// transaction is rolled back, the tracked changes are dropped and the batch goes on.
    /// </summary>
    private async Task<CopyItem> CopyOneAsync(TimeEntry source, DateOnly day, Actor actor, CancellationToken ct)
    {
        try
        {
            return Item(source.Id, day, await entries.CopyAsync(source, day, actor, ct, quiet: true));
        }
        catch (Exception e) when (e is DbUpdateException or System.Data.Common.DbException)
        {
            // A constraint, a lock timeout or a deadlock (the provider's own exception): this copy only.
            db.ChangeTracker.Clear();
            return new CopyItem(source.Id, day, false, null, [new("workedOn", "conflict", "This copy couldn't be saved now; try again.")]);
        }
    }

    private static int IsoWeekday(DateOnly day) => day.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)day.DayOfWeek;

    private static CopyItem Item(Guid sourceId, DateOnly day, Outcome<TimeEntryView> outcome) =>
        new(sourceId, day, outcome.Value is not null, outcome.Value?.Id, outcome.Problems);
}

/// <summary><paramref name="Weekdays"/>: ISO weekdays (1 Monday … 7 Sunday) to keep; none keeps every day.</summary>
public sealed record RepeatInput(DateOnly? From, DateOnly? To, IReadOnlyList<int>? Weekdays, bool IncludeNonBusinessDays);

/// <summary>Two Mondays: the week to copy and the week to copy it to.</summary>
public sealed record CopyWeekInput(Guid? ProfessionalId, DateOnly? FromWeek, DateOnly? ToWeek);

/// <summary>One copy: its source, its day, and the new entry or why it was refused.</summary>
public sealed record CopyItem(Guid SourceId, DateOnly WorkedOn, bool Ok, Guid? EntryId, IReadOnlyList<FieldProblem> Problems);

public sealed record CopyBatch(IReadOnlyList<CopyItem> Items)
{
    public int Created => Items.Count(i => i.Ok);
}
