using System.Text.Json;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// A Pre-bill reviewer's edits of the entries on it (docs/specs/prebill-review.md §3.1, §3.4; ADR-0057 §1-§2b), on a context enlisted in
/// Billing's transaction. The same rules and refusals as <i>Revisão por caso</i> (<see cref="TimeReviewService"/>): Billable Time typed and
/// rounded up to the Billing Increment, a justification for a cut when the Tenant asks for one, Productive Time never above the Worked
/// Time, a Narrative not blank and at most 4,000 characters, an active billed-as Professional and never on one's own time; plus, on the
/// Pre-bill only, the day and the Activity Type, also on Approved entries and never Cut-off checked. One read of the entries (IN lists of
/// 500), one of the Activity Types and Professionals they name, one save: O(entries).
/// </summary>
internal static class PrebillEntryEdits
{
    public const int MaxEntries = 500;

    public static async Task<IReadOnlyList<PrebillEditResult>> ApplyAsync(
        TimeExpenseDbContext db, PrebillEdit edit, int increment, bool justifyCuts, CancellationToken ct)
    {
        if (edit.Items.Count > MaxEntries)
        {
            throw new ArgumentException($"At most {MaxEntries} entries per act.", nameof(edit));
        }

        var ids = edit.Items.Select(i => i.EntryId).Distinct().Order().ToList();
        var loaded = new Dictionary<Guid, TimeEntry>(ids.Count);
        foreach (var chunk in ids.Chunk(QueryableIn.ChunkSize))
        {
            var list = chunk.ToList();
            foreach (var e in await db.TimeEntries.Where(e => list.Contains(e.Id)).ToListAsync(ct))
            {
                loaded[e.Id] = e;
            }
        }

        // The Activity Types (current ones for activity-zeroes-time, the new one, the originals) and the billed-as Professionals.
        var typeIds = loaded.Values.Select(e => e.ActivityTypeId)
            .Concat(edit.ActivityTypeId is { } t ? [t] : [])
            .Concat(edit.Items.Select(i => i.Original?.ActivityTypeId).OfType<Guid>())
            .Distinct().ToList();
        var types = await db.ActivityTypes.AsNoTracking().Where(a => typeIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => (a.Active, a.ZeroesBillableTime), ct);
        var professionalIds = (edit.ProfessionalId is { } p ? [p] : Array.Empty<Guid>())
            .Concat(edit.Items.Select(i => i.Original?.BilledAsProfessionalId).OfType<Guid>()).Distinct().ToList();
        var statuses = professionalIds.Count == 0 ? new Dictionary<Guid, ProfessionalStatus>()
            : await db.Professionals.AsNoTracking().Where(x => professionalIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Status, ct);
        var texts = edit.Action == PrebillEditActions.RestoreOriginal ? await OriginalTextsAsync(db, edit, ct) : OriginalTexts.None;

        var results = new List<PrebillEditResult>(edit.Items.Count);
        foreach (var item in edit.Items.DistinctBy(i => i.EntryId))
        {
            var entry = loaded.GetValueOrDefault(item.EntryId);
            if (entry is null)
            {
                results.Add(Refused(item.EntryId, "not-found", "This time entry no longer exists."));
                continue;
            }

            var before = Facts(entry);
            var refusal = Who(edit, entry) ?? (item.Version is { } v && v != entry.Version
                ? ("stale", "This time entry changed since you loaded it. Reload and try again.")
                : null);
            var kept = new List<string>();
            var back = false;
            refusal ??= Apply(db, edit, item, entry, types, statuses, texts, increment, justifyCuts, kept, ref back);
            if (refusal is { } r)
            {
                if (db.Entry(entry).State == EntityState.Modified)
                {
                    await db.Entry(entry).ReloadAsync(ct); // a check after the change refused it: nothing of it is saved
                }

                results.Add(Refused(entry.Id, r.Code, r.Message));
                continue;
            }

            results.Add(new PrebillEditResult(entry.Id, null, null, before, null) { Kept = kept.Count > 0 ? kept : null, BackToOriginal = back });
        }

        await db.SaveChangesAsync(ct);
        return results.Select(r => r.Ok ? r with { After = Facts(loaded[r.EntryId]) } : r).ToList();
    }

    /// <summary>The facts a line is valued from and shows.</summary>
    public static PrebillEntryFacts Facts(TimeEntry e) => new(
        e.MatterId, e.ProfessionalId, e.BilledAsProfessionalId, e.WorkedOn, e.ActivityTypeId, e.WorkedMinutes, e.BillableMinutesSet, e.ProductiveMinutesSet,
        e.Billable, e.Narrative, e.ApprovalStatus.ToString(), e.BillingReviewStatus.ToString(), e.Version);

    /// <summary>One's own time (ADR-0053 §6; the codes of <i>Revisão por caso</i>): billed-as never; the rest only on one's own sections.</summary>
    private static (string Code, string Message)? Who(PrebillEdit edit, TimeEntry entry)
    {
        if (edit.OwnProfessionalId is not { } own || entry.ProfessionalId != own)
        {
            return null;
        }

        var billedAs = edit.Action == PrebillEditActions.SetBilledAs
            || (edit.Action == PrebillEditActions.RestoreOriginal && edit.Items.FirstOrDefault(i => i.EntryId == entry.Id)?.Original is { } o
                && o.BilledAsProfessionalId != entry.BilledAsProfessionalId && (edit.RestoreFields?.Contains(PrebillRestoreFields.BilledAs) ?? true)
                && (edit.OnlyFields?.Contains(PrebillRestoreFields.BilledAs) ?? true));
        if (billedAs)
        {
            return ("billed-as-own-time", "You can't change who your own time is billed as. Ask another reviewer.");
        }

        if (edit.OwnTimeMatters.Contains(entry.MatterId))
        {
            return null;
        }

        return edit.Action is PrebillEditActions.SetBillableTime or PrebillEditActions.SetBillable or PrebillEditActions.SetProductiveTime or PrebillEditActions.RestoreOriginal
            ? ("billable-own-time", "You decide how your own time is billed only on the matters you review.")
            : ("cannot-review-own", "You review your own time only on the matters you review.");
    }

    private static (string Code, string Message)? Apply(
        TimeExpenseDbContext db, PrebillEdit edit, PrebillEditItem item, TimeEntry entry, IReadOnlyDictionary<Guid, (bool Active, bool Zeroes)> types,
        IReadOnlyDictionary<Guid, ProfessionalStatus> statuses, OriginalTexts texts, int increment, bool justifyCuts, List<string> kept, ref bool back)
    {
        var (user, now) = (edit.User, edit.Now);
        var changes = new List<FieldChange>();
        string? text = null;
        try
        {
            switch (edit.Action)
            {
                case PrebillEditActions.MarkReviewed:
                    if (entry.ApprovalStatus == ApprovalStatus.Rejected)
                    {
                        return ("entry-rejected", "This time entry was rejected and is about to change: review it after its timekeeper fixes it.");
                    }

                    entry.MarkBillingReviewed(user, now, viaPrebill: true);
                    changes.Add(new("billingReviewStatus", nameof(BillingReviewStatus.Pending), nameof(BillingReviewStatus.Reviewed)));
                    break;
                case PrebillEditActions.UndoReview:
                    entry.UndoBillingReview(user, now, viaPrebill: true);
                    changes.Add(new("billingReviewStatus", nameof(BillingReviewStatus.Reviewed), nameof(BillingReviewStatus.Pending)));
                    break;
                case PrebillEditActions.SetBillableTime:
                    if (ZeroesTime(types, entry))
                    {
                        return ZeroesTimeRefusal;
                    }

                    var was = entry.BillableMinutes;
                    var wasSet = entry.BillableMinutesSet;
                    // Edit Total gives each entry its own share, already in whole increments; undo puts back a stored value (§3.5, §3.8.7).
                    entry.SetBillableMinutes(item.SetsMinutes ? item.Minutes : edit.Minutes, edit.Source is null ? increment : 1, user, now, viaPrebill: true);
                    if (justifyCuts && edit.Source != PrebillEdit.UndoSource && entry.BillableMinutes < entry.WorkedMinutes && entry.BillableMinutes < was
                        && string.IsNullOrWhiteSpace(edit.Justification))
                    {
                        // LegalDesk 12 JUSTIFICA_CORTE_HORAS: lowering below the Worked Time needs a reason, logged with the cut. An undo
                        // restores the time before an act, so it is exempt (§3.8.7).
                        return ("justification-required", "Explain why the billable time is cut below the time worked.");
                    }

                    text = edit.Justification;
                    changes.Add(new("billableMinutes", wasSet, entry.BillableMinutesSet));
                    if (edit.Source is { } source)
                    {
                        changes.Add(new("source", null, source));
                    }
                    break;
                case PrebillEditActions.SetProductiveTime:
                    var productiveWas = entry.ProductiveMinutesSet;
                    entry.SetProductiveMinutes(edit.Minutes, increment, user, now, viaPrebill: true);
                    changes.Add(new("productiveMinutes", productiveWas, entry.ProductiveMinutesSet));
                    break;
                case PrebillEditActions.EditNarrative:
                    var narrative = edit.Narrative?.Trim() ?? "";
                    if (narrative.Length == 0)
                    {
                        return ("blank", "Describe the work done.");
                    }

                    if (narrative.Length > TimeEntry.NarrativeMaxLength)
                    {
                        return ("too-long", $"At most {TimeEntry.NarrativeMaxLength} characters.");
                    }

                    var old = entry.Narrative;
                    entry.EditNarrative(narrative, user, now, viaPrebill: true);
                    changes.Add(new("narrative", old, entry.Narrative));
                    break;
                case PrebillEditActions.SetBilledAs:
                    if (BilledAsRefusal(edit.ProfessionalId, statuses) is { } badBilledAs)
                    {
                        return badBilledAs;
                    }

                    var previous = entry.BilledAsProfessionalId;
                    entry.SetBilledAs(edit.ProfessionalId!.Value, user, now, viaPrebill: true);
                    changes.Add(new("billedAsProfessionalId", previous, entry.BilledAsProfessionalId));
                    break;
                case PrebillEditActions.SetDay:
                    if (edit.Day is not { } day)
                    {
                        return ("required", "Choose the day.");
                    }

                    var dayWas = entry.WorkedOn;
                    entry.SetDayOnPrebill(day, user, now);
                    changes.Add(new("workedOn", dayWas, day));
                    break;
                case PrebillEditActions.SetActivityType:
                    if (ActivityTypeRefusal(edit.ActivityTypeId, types) is { } badType)
                    {
                        return badType;
                    }

                    var typeWas = entry.ActivityTypeId;
                    var minutesWas = entry.BillableMinutesSet;
                    entry.SetActivityTypeOnPrebill(edit.ActivityTypeId!.Value, types[edit.ActivityTypeId.Value].Zeroes, user, now);
                    changes.Add(new("activityTypeId", typeWas, entry.ActivityTypeId));
                    if (entry.BillableMinutesSet != minutesWas)
                    {
                        changes.Add(new("billableMinutes", minutesWas, entry.BillableMinutesSet));
                    }

                    break;
                case PrebillEditActions.SetBillable:
                    if (edit.Billable is not { } billable)
                    {
                        return ("required", "Say whether the time is billable.");
                    }

                    var billableWas = entry.Billable;
                    entry.SetBillable(billable, user, now, viaPrebill: true);
                    changes.Add(new("billable", billableWas, billable));
                    text = edit.Justification;
                    break;
                case PrebillEditActions.RestoreOriginal:
                    if (item.Original is not { } original)
                    {
                        return ("required", "This line has no original values to go back to.");
                    }

                    return Restore(db, edit, entry, original, statuses, texts, kept, ref back);
                default:
                    return ("invalid-action", "This action isn't known.");
            }
        }
        catch (DomainException e)
        {
            return (e.Code, e.Message);
        }

        db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.OfPrebill(entry.Id, edit.Action, entry.ApprovalStatus, changes, edit.PrebillNumber, edit.RequestKey, text, user, now));
        return null;
    }

    /// <summary>
    /// Back to the line's originals (Billable Time, billable, billed-as, day, Activity Type, Narrative, Productive Time), each only when the User may change
    /// it (<see cref="PrebillEdit.RestoreFields"/>): one history row with what changed; the fields left as they were go to <paramref name="kept"/>.
    /// </summary>
    private static (string Code, string Message)? Restore(
        TimeExpenseDbContext db, PrebillEdit edit, TimeEntry entry, PrebillEntryOriginal original, IReadOnlyDictionary<Guid, ProfessionalStatus> statuses,
        OriginalTexts texts, List<string> kept, ref bool back)
    {
        var (user, now) = (edit.User, edit.Now);
        bool May(string field) => edit.RestoreFields?.Contains(field) ?? true;
        bool Wanted(string field) => edit.OnlyFields?.Contains(field) ?? true;
        var changes = new List<FieldChange>();
        if (entry.BilledAsProfessionalId != original.BilledAsProfessionalId && Wanted(PrebillRestoreFields.BilledAs))
        {
            if (!May(PrebillRestoreFields.BilledAs))
            {
                kept.Add(PrebillRestoreFields.BilledAs);
            }
            else if (BilledAsRefusal(original.BilledAsProfessionalId, statuses) is { } bad)
            {
                return bad;
            }
            else
            {
                changes.Add(new(PrebillRestoreFields.BilledAs, entry.BilledAsProfessionalId, original.BilledAsProfessionalId));
                entry.SetBilledAs(original.BilledAsProfessionalId, user, now, viaPrebill: true);
            }
        }

        if (entry.WorkedOn != original.Day && Wanted(PrebillRestoreFields.Day))
        {
            if (!May(PrebillRestoreFields.Day))
            {
                kept.Add(PrebillRestoreFields.Day);
            }
            else
            {
                changes.Add(new(PrebillRestoreFields.Day, entry.WorkedOn, original.Day));
                entry.SetDayOnPrebill(original.Day, user, now);
            }
        }

        if (entry.ActivityTypeId != original.ActivityTypeId && Wanted(PrebillRestoreFields.ActivityType))
        {
            if (!May(PrebillRestoreFields.ActivityType))
            {
                kept.Add(PrebillRestoreFields.ActivityType);
            }
            else
            {
                changes.Add(new(PrebillRestoreFields.ActivityType, entry.ActivityTypeId, original.ActivityTypeId));
                entry.SetActivityTypeOnPrebill(original.ActivityTypeId, zeroesBillableTime: false, user, now); // the original's minutes follow below
            }
        }

        if (entry.BillableMinutesSet != original.BillableMinutes && Wanted(PrebillRestoreFields.BillableMinutes))
        {
            if (!May(PrebillRestoreFields.BillableMinutes))
            {
                kept.Add(PrebillRestoreFields.BillableMinutes);
            }
            else
            {
                changes.Add(new(PrebillRestoreFields.BillableMinutes, entry.BillableMinutesSet, original.BillableMinutes));
                entry.SetBillableMinutes(original.BillableMinutes, 1, user, now, viaPrebill: true); // already a valid stored value
            }
        }

        if (entry.Billable != original.Billable && Wanted(PrebillRestoreFields.Billable))
        {
            if (!May(PrebillRestoreFields.Billable))
            {
                kept.Add(PrebillRestoreFields.Billable);
            }
            else
            {
                changes.Add(new(PrebillRestoreFields.Billable, entry.Billable, original.Billable));
                entry.SetBillable(original.Billable, user, now, viaPrebill: true);
            }
        }

        if (Wanted(PrebillRestoreFields.Narrative) && texts.Narratives.TryGetValue(entry.Id, out var narrative) && narrative is not null && narrative != entry.Narrative)
        {
            if (!May(PrebillRestoreFields.Narrative))
            {
                kept.Add(PrebillRestoreFields.Narrative);
            }
            else
            {
                changes.Add(new(PrebillRestoreFields.Narrative, entry.Narrative, narrative));
                entry.EditNarrative(narrative, user, now, viaPrebill: true);
            }
        }

        // Productive Time back too (owner, 2026-12-03: back to original means every field), from the entry's history like the Narrative.
        if (Wanted(PrebillRestoreFields.ProductiveMinutes) && texts.ProductiveMinutes.TryGetValue(entry.Id, out var productive) && productive != entry.ProductiveMinutesSet)
        {
            if (!May(PrebillRestoreFields.ProductiveMinutes))
            {
                kept.Add(PrebillRestoreFields.ProductiveMinutes);
            }
            else
            {
                changes.Add(new(PrebillRestoreFields.ProductiveMinutes, entry.ProductiveMinutesSet, productive));
                entry.SetProductiveMinutes(productive, 1, user, now, viaPrebill: true); // already a valid stored value
            }
        }

        // Back to original when every field the line keeps an original of is (nothing kept), and so are the Narrative and the
        // Productive Time when this Pre-bill changed them: the line is then no longer edited (§3.1).
        back = kept.Count == 0
            && entry.BilledAsProfessionalId == original.BilledAsProfessionalId && entry.WorkedOn == original.Day
            && entry.ActivityTypeId == original.ActivityTypeId && entry.BillableMinutesSet == original.BillableMinutes && entry.Billable == original.Billable
            && (!texts.Narratives.TryGetValue(entry.Id, out var n) || n == entry.Narrative)
            && (!texts.ProductiveMinutes.TryGetValue(entry.Id, out var p) || p == entry.ProductiveMinutesSet);
        if (changes.Count == 0)
        {
            // Nothing to put back: the fields were edited back by hand. Done, with no history row, so the line drops its mark.
            return back ? null
                : kept.Count > 0 ? ("restore-not-permitted", $"Your profile doesn't allow putting back what changed on this line: {string.Join(", ", kept)}.")
                : ("already-original", "This line already has its original values.");
        }

        db.TimeEntryApprovalChanges.Add(TimeEntryApprovalChange.OfPrebill(entry.Id, PrebillEditActions.RestoreOriginal, entry.ApprovalStatus, changes, edit.PrebillNumber, edit.RequestKey, null, user, now));
        return null;
    }

    /// <summary>The Narrative and the stored Productive Time each entry had when its line joined, where this Pre-bill changed them.</summary>
    private sealed record OriginalTexts(Dictionary<Guid, string?> Narratives, Dictionary<Guid, int?> ProductiveMinutes)
    {
        public static readonly OriginalTexts None = new([], []);
    }

    /// <summary>
    /// The Narrative and the stored Productive Time each entry had when its line joined: the <c>before</c> of its first change of each on
    /// this Pre-bill since then (§3.1: not copied onto the lines). One read of those rows, by entry and time.
    /// </summary>
    private static async Task<OriginalTexts> OriginalTextsAsync(TimeExpenseDbContext db, PrebillEdit edit, CancellationToken ct)
    {
        var found = new OriginalTexts([], []);
        var joined = edit.Items.Where(i => i.Original is not null).ToDictionary(i => i.EntryId, i => i.Original!.JoinedAt);
        if (joined.Count == 0)
        {
            return found;
        }

        var since = joined.Values.Min();
        foreach (var chunk in joined.Keys.Chunk(QueryableIn.ChunkSize))
        {
            var list = chunk.ToList();
            var rows = await db.TimeEntryApprovalChanges.AsNoTracking()
                .Where(c => list.Contains(c.TimeEntryId) && c.Kind == ReviewKind.Prebill && c.ChangedAt >= since && c.Changes != null)
                .OrderBy(c => c.ChangedAt).ThenBy(c => c.Id)
                .Select(c => new { c.TimeEntryId, c.ChangedAt, c.Changes }).ToListAsync(ct);
            foreach (var row in rows)
            {
                if (row.ChangedAt < joined[row.TimeEntryId]
                    || (found.Narratives.ContainsKey(row.TimeEntryId) && found.ProductiveMinutes.ContainsKey(row.TimeEntryId)))
                {
                    continue;
                }

                using var json = JsonDocument.Parse(row.Changes!);
                var fields = json.RootElement.EnumerateArray().ToList();
                var ours = fields.Any(f => f.GetProperty("field").GetString() == "prebill" && f.GetProperty("after").ToString() == edit.PrebillNumber.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (!ours)
                {
                    continue;
                }

                var narrative = fields.FirstOrDefault(f => f.GetProperty("field").GetString() == "narrative");
                if (narrative.ValueKind == JsonValueKind.Object && !found.Narratives.ContainsKey(row.TimeEntryId))
                {
                    var before = narrative.GetProperty("before");
                    found.Narratives[row.TimeEntryId] = before.ValueKind == JsonValueKind.String ? before.GetString() : null;
                }

                var productive = fields.FirstOrDefault(f => f.GetProperty("field").GetString() == "productiveMinutes");
                if (productive.ValueKind == JsonValueKind.Object && !found.ProductiveMinutes.ContainsKey(row.TimeEntryId))
                {
                    var before = productive.GetProperty("before");
                    found.ProductiveMinutes[row.TimeEntryId] = before.ValueKind == JsonValueKind.Number ? before.GetInt32() : null;
                }
            }
        }

        return found;
    }

    private static bool ZeroesTime(IReadOnlyDictionary<Guid, (bool Active, bool Zeroes)> types, TimeEntry entry) =>
        types.TryGetValue(entry.ActivityTypeId, out var t) && t.Zeroes;

    private static readonly (string, string) ZeroesTimeRefusal =
        ("activity-zeroes-time", "This entry's activity type bills no time: change the activity type to bill it.");

    private static (string Code, string Message)? BilledAsRefusal(Guid? professionalId, IReadOnlyDictionary<Guid, ProfessionalStatus> statuses) => professionalId switch
    {
        null => ("required", "Choose the Professional the time is billed as."),
        { } id when !statuses.TryGetValue(id, out var status) => ("professional-not-found", "This Professional doesn't exist."),
        { } id when statuses[id] != ProfessionalStatus.Active => ("professional-inactive", "This Professional is inactive: time can't be billed as them."),
        _ => null,
    };

    private static (string Code, string Message)? ActivityTypeRefusal(Guid? id, IReadOnlyDictionary<Guid, (bool Active, bool Zeroes)> types) => id switch
    {
        null => ("required", "Choose the activity type."),
        { } t when !types.TryGetValue(t, out var type) => ("activity-type-not-found", "This activity type doesn't exist."),
        { } t when !types[t].Active => ("activity-type-inactive", "This activity type is inactive: choose another one."),
        _ => null,
    };

    private static PrebillEditResult Refused(Guid id, string code, string message) => new(id, code, message, null, null);
}
