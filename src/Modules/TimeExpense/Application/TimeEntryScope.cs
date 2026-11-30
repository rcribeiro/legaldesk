using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Whose Time Entries a User sees (ADR-0036): everyone's with <c>time-entries.view-all</c> or
/// <c>time-entries.record-for-others</c>, otherwise only the Professional linked to their sign-in. The one rule behind the
/// time entries list and the Home Dashboard's time Datasets (ADR-0040 §1: the same code as the list endpoint).
/// </summary>
internal static class TimeEntryScope
{
    public static bool SeesAll(IReadOnlySet<string>? permissions) =>
        permissions is not null && (permissions.Contains(Permissions.TimeEntriesViewAll) || permissions.Contains(Permissions.TimeEntriesRecordForOthers));

    /// <summary>The Professional whose sign-in is <paramref name="login"/>, if any.</summary>
    public static async Task<Guid?> OwnProfessionalIdAsync(TimeExpenseDbContext db, string login, CancellationToken ct)
    {
        var normalized = Professional.NormalizeLogin(login);
        return normalized is null ? null : await db.Professionals.AsNoTracking().Where(p => p.Login == normalized).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
    }
}
