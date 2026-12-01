using System.Globalization;
using LegalDesk.Platform.Calendar.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Calendar.Application;

/// <summary>
/// The Calendar's Data Issue codes (ADR-0028): a migrated Firm Holiday whose legacy value couldn't be kept as it was. Saving the
/// holiday validly settles them.
/// </summary>
internal static class CalendarDataIssues
{
    public const string Holiday = "firm-holiday";

    /// <summary><c>QUANTIDADE_HORAS</c> outside (0, 24) after rounding to two decimals: migrated as a whole day.</summary>
    public const string HoursInvalid = "holiday-hours-invalid";

    /// <summary><c>CODIGO</c> longer than 50 characters: migrated without a code.</summary>
    public const string CodeTooLong = "holiday-code-too-long";
}

/// <summary>Labels and links of Firm Holidays in the Data Issues list.</summary>
internal sealed class CalendarDataIssueRecords(CalendarDbContext db) : IDataIssueRecords
{
    public IReadOnlyCollection<string> Entities { get; } = [CalendarDataIssues.Holiday];

    public async Task<IReadOnlyDictionary<Guid, DataIssueRecord>> DescribeAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken ct)
    {
        var result = new Dictionary<Guid, DataIssueRecord>();
        foreach (var chunk in recordIds.Chunk(500))
        {
            foreach (var h in await db.FirmHolidays.AsNoTracking().Where(h => chunk.Contains(h.Id)).Select(h => new { h.Id, h.Date, h.EveryYear, h.Name }).ToListAsync(ct))
            {
                var day = h.EveryYear ? h.Date.ToString("dd/MM", CultureInfo.InvariantCulture) : h.Date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                result[h.Id] = new($"{day} · {h.Name}", h.EveryYear ? "/firm-holidays" : $"/firm-holidays?year={h.Date.Year}");
            }
        }

        return result;
    }

    /// <summary>Holidays keep no count of their issues: their list is a year's, short, and has no "with issues" filter.</summary>
    public Task OpenIssuesChangedAsync(string entity, IReadOnlyDictionary<Guid, int> openIssues, CancellationToken ct) => Task.CompletedTask;
}
