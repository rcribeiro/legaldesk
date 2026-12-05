using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.TimeExpense.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// A line's history for the review panel (docs/specs/prebill-review-ux-v2.md §2.4 "Lançamento tab", §11 "Detail panel"): who changed
/// what on the line's Time Entry, from what to what, and on which Pre-bill, newest first. The rows are the entry's review history
/// (Time &amp; Expense keeps it, <see cref="IPrebillItems.HistoryAsync"/>), never copied onto the line (ADR-0055 §5). Keyset pages of
/// at most 50 (20 by default), never OFFSET. The ids a change names are named: billed-as Professionals, Activity Types and Matters.
/// History rows carry times, days, names and texts, never an amount, so every User who sees the Pre-bill sees them.
/// </summary>
internal sealed partial class PrebillService
{
    public const int LineHistoryPage = 20;

    /// <summary>Fields a history row carries about itself, not as a change shown: the Pre-bill's number and the act it came from.</summary>
    private const string PrebillField = "prebill";
    private const string SourceField = "source";

    public async Task<Outcome<PrebillLineHistoryPage>> LineHistoryAsync(Guid id, Guid lineId, string? after, int pageSize, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, PrebillEntryHistory.MaxPage);
        var cursor = Cursor.Parse(after);
        if (cursor is null && !string.IsNullOrEmpty(after))
        {
            return InvalidCursor<PrebillLineHistoryPage>();
        }

        // The line by its primary key, on this Pre-bill: one query.
        var line = await db.PrebillLines.AsNoTracking().Where(l => l.Id == lineId && l.PrebillId == id)
            .Select(l => new { l.Kind, l.SourceId }).FirstOrDefaultAsync(ct);
        if (line is null)
        {
            return Outcome<PrebillLineHistoryPage>.Missing();
        }

        // Only time lines come from a Time Entry; an instalment or an adjustment line has no entry history.
        if (line.Kind is not (PrebillLineKind.Time or PrebillLineKind.TimeInFixedFee))
        {
            return Outcome<PrebillLineHistoryPage>.Ok(new PrebillLineHistoryPage([], null, pageSize));
        }

        var history = await items.HistoryAsync(line.SourceId, cursor is { } c ? new PrebillHistoryCursor(c.At, c.Id) : null, pageSize, ct);
        var parsed = history.Rows.Select(r => (Row: r, Changes: ChangesOf(r.Changes))).ToList();

        // The Matters a transfer names: one directory call, only when named (Professionals and Users come named with the history).
        var matterIds = IdsNamed(parsed.SelectMany(p => p.Changes), "matterId");
        var codes = matterIds.Count == 0 ? new Dictionary<Guid, Legal.Contracts.MatterSummary>() : await matters.GetAsync(matterIds, ct);

        string? Label(string field, JsonNode? value)
        {
            if (value is not JsonValue v || !v.TryGetValue<string>(out var text) || !Guid.TryParse(text, out var key))
            {
                return null;
            }

            return field switch
            {
                PrebillRestoreFields.BilledAs => history.ProfessionalNames.GetValueOrDefault(key),
                PrebillRestoreFields.ActivityType => history.ActivityTypeNames.GetValueOrDefault(key),
                "matterId" => codes.GetValueOrDefault(key)?.Code,
                _ => null,
            };
        }

        var rows = parsed.Select(p =>
        {
            long? number = null;
            string? source = null;
            var shown = new List<PrebillLineChangeView>(p.Changes.Count);
            foreach (var (field, before, after) in p.Changes)
            {
                switch (field)
                {
                    case PrebillField:
                        number = after is JsonValue n && n.TryGetValue<long>(out var value) ? value : null;
                        break;
                    case SourceField:
                        source = after is JsonValue s && s.TryGetValue<string>(out var text) ? text : null;
                        break;
                    default:
                        shown.Add(new PrebillLineChangeView(field, before, after, Label(field, before), Label(field, after)));
                        break;
                }
            }

            var by = history.UserNames.GetValueOrDefault(p.Row.ChangedBy.Trim().ToLowerInvariant());
            return new PrebillLineHistoryRow(
                p.Row.Kind, p.Row.Action, p.Row.Status, p.Row.Reasons, p.Row.Text, p.Row.ChangedBy, p.Row.ChangedAt, number, source, shown, by);
        }).ToList();
        var last = history.Rows.Count > 0 ? history.Rows[^1] : null;
        var next = history.More && last is not null ? new Cursor(last.ChangedAt, last.Id).ToString() : null;
        return Outcome<PrebillLineHistoryPage>.Ok(new PrebillLineHistoryPage(rows, next, pageSize));
    }

    /// <summary>A history row's changes (<c>[{ field, before, after }]</c>); none when absent or unreadable.</summary>
    private static List<(string Field, JsonNode? Before, JsonNode? After)> ChangesOf(string? json)
    {
        var list = new List<(string, JsonNode?, JsonNode?)>();
        if (string.IsNullOrEmpty(json))
        {
            return list;
        }

        try
        {
            if (JsonNode.Parse(json) is JsonArray array)
            {
                foreach (var item in array)
                {
                    if (item is JsonObject o && o["field"] is JsonValue f && f.TryGetValue<string>(out var field))
                    {
                        list.Add((field, o["before"]?.DeepClone(), o["after"]?.DeepClone()));
                    }
                }
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // An unreadable row shows without its changes.
        }

        return list;
    }

    private static List<Guid> IdsNamed(IEnumerable<(string Field, JsonNode? Before, JsonNode? After)> changes, string field) =>
        changes.Where(c => c.Field == field)
            .SelectMany(c => new[] { c.Before, c.After })
            .Select(v => v is JsonValue j && j.TryGetValue<string>(out var t) && Guid.TryParse(t, out var g) ? g : (Guid?)null)
            .Where(g => g is not null).Select(g => g!.Value).Distinct().ToList();
}

/// <summary>
/// One field a history row changed: its name as the API names it (<c>billableMinutes</c>, <c>productiveMinutes</c>, <c>billable</c>,
/// <c>billedAsProfessionalId</c>, <c>workedOn</c>, <c>activityTypeId</c>, <c>narrative</c>, <c>matterId</c>, <c>billingReviewStatus</c>),
/// the values before and after (a time null: following the Worked Time), and the names of the ids it holds.
/// </summary>
public sealed record PrebillLineChangeView(string Field, JsonNode? Before, JsonNode? After, string? BeforeLabel, string? AfterLabel);

/// <summary>
/// One step of a line's history: its kind (<c>Quality</c>, <c>Billing</c>, <c>Prebill</c>), the action, the approval status it left, the
/// rejection reasons, the note or justification, who and when, the Pre-bill it was made on and the act it came from (<c>edit-total</c>,
/// <c>undo</c>, <c>prebill-conclude:N</c>), the fields changed, and the name of who changed it when they are a Professional (else
/// <paramref name="ChangedBy"/>, the sign-in name, is shown).
/// </summary>
public sealed record PrebillLineHistoryRow(
    string Kind, string Action, string Status, string? Reasons, string? Text, string ChangedBy, DateTimeOffset ChangedAt, long? PrebillNumber, string? Source,
    IReadOnlyList<PrebillLineChangeView> Changes, string? ChangedByName = null);

public sealed record PrebillLineHistoryPage(IReadOnlyList<PrebillLineHistoryRow> Items, string? Next, int PageSize);
