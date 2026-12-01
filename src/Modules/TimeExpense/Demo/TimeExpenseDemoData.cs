using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.TimeExpense.Demo;

/// <summary>
/// The demo Tenant's Categories, Professionals, Work Groups and Time Entries (<c>make seed</c>; SYNTHETIC data only, ADR-0015).
/// Each method finds what an earlier run made and makes it only when missing, through the services the screens use. The seed acts
/// as an Administrator (not subject to the timesheet rules, ADR-0036 §5) but records each entry under the login of whoever would
/// have typed it.
/// </summary>
public sealed class TimeExpenseDemoData(IServiceProvider services)
{
    private static readonly IReadOnlySet<string> Everything = Permissions.All.Select(p => p.Key).ToHashSet();

    private TimeExpenseDbContext Db => services.GetRequiredService<TimeExpenseDbContext>();

    private static Actor As(string login) => new(login, ["tenant-admin", "user"], Everything);

    public async Task<Guid> EnsureCategoryAsync(string code, string name, CancellationToken ct)
    {
        if (await Db.Categories.AsNoTracking().Where(c => c.Code == code).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        return Check(await services.GetRequiredService<CategoryService>().CreateAsync(new CategoryData(code, name, Active: true), As("seed"), ct), $"category {code}").Id;
    }

    /// <summary>The Professional who signs in as <paramref name="login"/>, if any.</summary>
    public async Task<Guid?> FindProfessionalAsync(string login, CancellationToken ct)
    {
        var normalized = Professional.NormalizeLogin(login);
        return await Db.Professionals.AsNoTracking().Where(p => p.Login == normalized).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// The Professional who signs in as <paramref name="login"/>, made if missing on the Person <paramref name="personId"/>. One that
    /// already exists (an earlier run, or a test that linked the login) is kept as it is.
    /// </summary>
    public async Task<Guid> EnsureProfessionalAsync(
        string login, Guid personId, string initials, Guid categoryId, bool partner, bool reviewer, Guid officeId, Guid practiceGroupId, DateOnly startedOn,
        CancellationToken ct)
    {
        var normalized = Professional.NormalizeLogin(login);
        if (await Db.Professionals.AsNoTracking().Where(p => p.Login == normalized || p.PersonId == personId).OrderBy(p => p.Login == normalized ? 0 : 1)
            .Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        var data = new ProfessionalData(initials, null, null, reviewer, startedOn, normalized, "Dados sintéticos de demonstração.", null);
        var period = new PeriodInput(categoryId, partner, 8m, OfficeId: officeId, PracticeGroupId: practiceGroupId);
        return Check(await services.GetRequiredService<ProfessionalService>().CreateAsync(new CreateProfessional(personId, data, period), As("seed"), ct),
            $"professional {login}").Id;
    }

    public async Task<Guid> EnsureActivityTypeAsync(string name, CancellationToken ct)
    {
        if (await Db.ActivityTypes.AsNoTracking().Where(a => a.Name == name).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        return Check(await services.GetRequiredService<ActivityTypeService>().CreateAsync(new ActivityTypeData(name, Active: true), As("seed"), ct), $"activity type {name}").Id;
    }

    /// <summary>
    /// A Work Group for Time Entries named <paramref name="name"/>, made if missing, with its Leaders and Members, every membership
    /// from <paramref name="since"/> (the Professionals' start) so Leaders see their team's earlier time. A group an earlier run made
    /// with later first days (the seed used to start them on the day it ran) gets them moved back; anything else is left as it is.
    /// </summary>
    public async Task<Guid> EnsureWorkGroupAsync(string name, IReadOnlyList<Guid> leaders, IReadOnlyList<Guid> members, DateOnly since, CancellationToken ct)
    {
        var people = leaders.Select(l => new WorkGroupMemberInput(l, WorkGroupRole.Leader, since))
            .Concat(members.Select(m => new WorkGroupMemberInput(m, WorkGroupRole.Member, since))).ToList();
        var existing = await Db.WorkGroups.AsNoTracking().Where(g => g.Name == name)
            .Select(g => new { g.Id, g.Version, Late = g.Memberships.Any(m => m.LeftOn == null && m.JoinedOn > since) })
            .FirstOrDefaultAsync(ct);
        var service = services.GetRequiredService<WorkGroupService>();
        if (existing is null)
        {
            var input = new WorkGroupInput(name, true, [WorkGroupPurpose.TimeEntries], [WorkGroupRight.Record, WorkGroupRight.Change], false, []);
            return Check(await service.CreateAsync(input, people, As("seed"), ct), $"work group {name}").Id;
        }

        if (existing.Late)
        {
            // Only the seeded people, only moved back: a membership someone added or ended on the screen stays as it is.
            var current = await Db.WorkGroups.AsNoTracking().Where(g => g.Id == existing.Id)
                .SelectMany(g => g.Memberships.Where(m => m.LeftOn == null).Select(m => new { m.ProfessionalId, m.Role, m.JoinedOn }))
                .ToListAsync(ct);
            var wanted = current.Select(m => new WorkGroupMemberInput(m.ProfessionalId, m.Role,
                    m.JoinedOn > since && people.Any(p => p.ProfessionalId == m.ProfessionalId && p.Role == m.Role) ? since : m.JoinedOn))
                .ToList();
            Check(await service.UpdateAsync(existing.Id, existing.Version, null, wanted, As("seed"), ct), $"work group {name} first days");
        }

        return existing.Id;
    }

    /// <summary>
    /// The Professional's Time Entries on the Matter, made only when they have none on it yet. <paramref name="recordedBy"/> is who
    /// typed them (a secretary for a partner, say).
    /// </summary>
    public async Task EnsureTimeEntriesAsync(Guid professionalId, Guid matterId, string recordedBy, IReadOnlyList<DemoTimeEntry> entries, CancellationToken ct)
    {
        if (await Db.TimeEntries.AsNoTracking().AnyAsync(e => e.ProfessionalId == professionalId && e.MatterId == matterId, ct))
        {
            return;
        }

        var service = services.GetRequiredService<TimeEntryService>();
        foreach (var e in entries)
        {
            var input = new TimeEntryInput(professionalId, matterId, e.ActivityTypeId, e.WorkedOn, e.Minutes, e.Narrative, null, Billable: true);
            Check(await service.CreateAsync(input, As(recordedBy), ct), $"time entry of {recordedBy} on {e.WorkedOn}");
        }
    }

    private static T Check<T>(Outcome<T> outcome, string what) => outcome.Value is { } value && outcome.Problems.Count == 0
        ? value
        : throw new InvalidOperationException($"Demo seed: could not create {what}: " +
            string.Join("; ", outcome.Problems.Select(p => $"{p.Path} {p.Code}")) + (outcome.Stale ? " (stale)" : "") + (outcome.Forbidden ? " (forbidden)" : ""));
}

/// <summary>One demo Time Entry: the day, the time in minutes and what was done.</summary>
public sealed record DemoTimeEntry(Guid ActivityTypeId, DateOnly WorkedOn, int Minutes, string Narrative);
