using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Work Groups (ADR-0043; docs/specs/work-groups.md): leaders and members, purposes and rights. Changed by Users with
/// <c>work-groups.manage</c> (the endpoints check it); every change is a <see cref="WorkGroupChange"/> row.
/// </summary>
internal sealed class WorkGroupService(
    TimeExpenseDbContext db, IPersonDirectory persons, TimeExpenseClock clock, WorkGroupDirectory directory, LegalDesk.Platform.DataIssues.Contracts.IDataIssues dataIssues,
    IUserDirectory users)
{
    /// <summary>
    /// The Professionals the User may act for through Work Groups with <paramref name="purpose"/> and <paramref name="right"/>
    /// on some day, their own first (the Timesheet picker, docs/specs/work-groups.md example 5), each with the periods in which
    /// they may (ADR-0043 amendment: the screen checks a row's day against them; the server checks again). Active ones only
    /// unless the right is <see cref="WorkGroupRight.See"/>. <paramref name="ids"/> keeps only those Professionals (the rows a
    /// page shows); <paramref name="membersOnly"/> only the Members the User led (Cut-off Unlocks). A team is at most a few
    /// hundred: filtered in memory, at most <paramref name="limit"/> returned, <c>Total</c> counting them all.
    /// </summary>
    public async Task<ManagedProfessionalPage> ManagedAsync(
        string login, WorkGroupPurpose purpose, WorkGroupRight right, string? search, int limit, IReadOnlyCollection<Guid>? ids, bool membersOnly, CancellationToken ct)
    {
        var authority = await directory.AuthorityAsync(login, purpose, ct);
        var own = authority.Own ?? await TimeEntryScope.OwnProfessionalIdAsync(db, login, ct);
        if (own is null)
        {
            return new ManagedProfessionalPage([], 0);
        }

        var managed = authority.Periods
            .Select(p => (Id: p.Key, Periods: p.Value.Where(x => x.Rights.Contains(right) && (!membersOnly || x.LeadsAsMember)).ToList()))
            .Where(p => p.Periods.Count > 0 && (ids is null || ids.Contains(p.Id)))
            .ToDictionary(p => p.Id, p => p.Periods);
        var wanted = membersOnly || (ids is not null && !ids.Contains(own.Value)) ? managed.Keys.ToList() : managed.Keys.Append(own.Value).ToList();
        var query = db.Professionals.AsNoTracking().WhereIn(p => p.Id, wanted);
        if (right != WorkGroupRight.See)
        {
            query = query.Where(p => p.Status == ProfessionalStatus.Active);
        }

        var professionals = await query.Select(p => new { p.Id, p.PersonId, p.Initials, p.DisplayName, p.Status }).ToListAsync(ct);
        var people = await persons.GetAsync(professionals.Select(p => p.PersonId).Distinct().ToList(), ct);
        var all = new HashSet<WorkGroupRight> { WorkGroupRight.See, WorkGroupRight.Record, WorkGroupRight.Change, WorkGroupRight.Delete };
        var today = clock.Today;
        var rows = professionals.Select(p =>
            {
                var isOwn = p.Id == own;
                var periods = isOwn ? [] : managed[p.Id].Select(x => new ManagedPeriod(x.From, x.To, x.Rights)).ToList();
                var now = isOwn ? null : authority.On(p.Id, today);
                return new ManagedProfessional(
                    p.Id, p.Initials, people.GetValueOrDefault(p.PersonId)?.Name ?? "", p.DisplayName, p.Status, isOwn,
                    isOwn ? all : now?.Rights ?? new HashSet<WorkGroupRight>(), !isOwn && managed[p.Id].Any(x => x.LeadsAsMember), periods);
            })
            .Where(r => string.IsNullOrWhiteSpace(search) || Matches(r, search.Trim()))
            .OrderBy(r => !r.Own).ThenBy(r => r.DisplayName ?? r.Name, ListText.Comparer).ToList();
        return new ManagedProfessionalPage(rows.Take(Math.Clamp(limit, 1, 500)).ToList(), rows.Count);
    }

    private static bool Matches(ManagedProfessional p, string text) =>
        p.Initials.Contains(text, StringComparison.OrdinalIgnoreCase)
        || (ListText.SearchKey(p.Name) ?? "").Contains(ListText.SearchKey(text) ?? "", StringComparison.Ordinal)
        || (p.DisplayName is { } d && (ListText.SearchKey(d) ?? "").Contains(ListText.SearchKey(text) ?? "", StringComparison.Ordinal));

    /// <summary>The fields the Work Groups list may be sorted and filtered by (docs/ux/list-parity.md); filtered in memory, see ListAsync.</summary>
    public static readonly ListFields<WorkGroupListItem> Fields = new ListFields<WorkGroupListItem>()
        .Text("name", g => g.Name, key: g => g.NameSearch)
        .Boolean("active", g => g.Active)
        .Boolean("timeEntries", g => g.Purposes.Contains(WorkGroupPurpose.TimeEntries))
        .Boolean("expenses", g => g.Purposes.Contains(WorkGroupPurpose.Expenses))
        .Boolean("agenda", g => g.Purposes.Contains(WorkGroupPurpose.Agenda))
        .Boolean("deadlines", g => g.Purposes.Contains(WorkGroupPurpose.Deadlines))
        .Boolean("vacation", g => g.Purposes.Contains(WorkGroupPurpose.Vacation))
        .Boolean("hr", g => g.Purposes.Contains(WorkGroupPurpose.Hr))
        .Boolean("legalTeam", g => g.Purposes.Contains(WorkGroupPurpose.LegalTeam))
        .Boolean("leadersSeeLeaders", g => g.LeadersSeeLeaders)
        .Number("leaders", g => g.Leaders)
        .Number("members", g => g.Members)
        .Instant("updatedAt", g => g.UpdatedAt)
        .ThenBy(g => g.Id)
        .SortByDefault("name");

    /// <summary>
    /// The list with status counts and paging. Groups are few (at most a couple of thousand per Tenant, spec "Volumes and
    /// performance"): read whole with their member counts, then filtered and sorted in memory.
    /// </summary>
    public async Task<WorkGroupPage> ListAsync(WorkGroupQuery q, ListCriteria<WorkGroupListItem> criteria, CancellationToken ct)
    {
        var page = Math.Max(q.Page, 1);
        var pageSize = Math.Clamp(q.PageSize, 1, 100);
        var filtered = await FilteredAsync(q, criteria, ct);
        var counts = new WorkGroupCounts(filtered.Count(g => g.Active), filtered.Count(g => !g.Active), filtered.Count);
        if (q.Active is { } active)
        {
            filtered = filtered.Where(g => g.Active == active).ToList();
        }

        var items = criteria.Order(filtered, ListText.Comparer).Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new WorkGroupPage(items, filtered.Count, page, pageSize, counts);
    }

    public async Task<ListExport> ExportAsync(WorkGroupQuery q, ListCriteria<WorkGroupListItem> criteria, CancellationToken ct)
    {
        var filtered = await FilteredAsync(q, criteria, ct);
        var rows = criteria.Order(q.Active is { } active ? filtered.Where(g => g.Active == active) : filtered, ListText.Comparer).ToList();
        return ListExport.Of(rows.Count, () => ListCsv.From(rows), [
            ("name", r => r.Name), ("active", r => r.Active), ("purposes", r => string.Join(' ', r.Purposes.Order())),
            ("leaders_over_members", r => string.Join(' ', r.LeadersOverMembers.Order())), ("leaders_see_leaders", r => r.LeadersSeeLeaders),
            ("leaders_over_leaders", r => string.Join(' ', r.LeadersOverLeaders.Order())), ("leaders", r => r.Leaders), ("members", r => r.Members),
            ("updated_at", r => r.UpdatedAt)]);
    }

    private async Task<List<WorkGroupListItem>> FilteredAsync(WorkGroupQuery q, ListCriteria<WorkGroupListItem> criteria, CancellationToken ct)
    {
        var groups = await db.WorkGroups.AsNoTracking().IgnoreAutoIncludes().Select(g => new
        {
            g.Id,
            g.Name,
            g.NameSearch,
            g.Active,
            g.ForTimeEntries,
            g.ForExpenses,
            g.ForAgenda,
            g.ForDeadlines,
            g.ForVacation,
            g.ForHr,
            g.ForLegalTeam,
            g.MembersRecord,
            g.MembersChange,
            g.MembersDelete,
            g.LeadersSeeLeaders,
            g.LeadersRecord,
            g.LeadersChange,
            g.LeadersDelete,
            g.UpdatedAt,
        }).ToListAsync(ct);
        var counts = (await db.WorkGroups.AsNoTracking().SelectMany(g => g.Memberships.Where(m => m.LeftOn == null).Select(m => new { GroupId = g.Id, m.Role }))
                .GroupBy(m => new { m.GroupId, m.Role }).Select(x => new { x.Key.GroupId, x.Key.Role, Count = x.Count() }).ToListAsync(ct))
            .ToLookup(x => x.GroupId);
        IEnumerable<WorkGroupListItem> rows = groups.Select(g =>
        {
            var purposes = new HashSet<WorkGroupPurpose>();
            Add(purposes, g.ForTimeEntries, WorkGroupPurpose.TimeEntries);
            Add(purposes, g.ForExpenses, WorkGroupPurpose.Expenses);
            Add(purposes, g.ForAgenda, WorkGroupPurpose.Agenda);
            Add(purposes, g.ForDeadlines, WorkGroupPurpose.Deadlines);
            Add(purposes, g.ForVacation, WorkGroupPurpose.Vacation);
            Add(purposes, g.ForHr, WorkGroupPurpose.Hr);
            Add(purposes, g.ForLegalTeam, WorkGroupPurpose.LegalTeam);
            var c = counts[g.Id].ToList();
            return new WorkGroupListItem(g.Id, g.Name, g.NameSearch, g.Active, purposes, Rights(g.MembersRecord, g.MembersChange, g.MembersDelete), g.LeadersSeeLeaders,
                Rights(g.LeadersRecord, g.LeadersChange, g.LeadersDelete),
                c.Where(x => x.Role == WorkGroupRole.Leader).Sum(x => x.Count), c.Where(x => x.Role == WorkGroupRole.Member).Sum(x => x.Count), g.UpdatedAt);
        });

        if (q.Purpose is { } purpose)
        {
            rows = rows.Where(g => g.Purposes.Contains(purpose));
        }

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var key = ListText.SearchKey(q.Search.Trim()) ?? "";
            rows = rows.Where(g => (g.NameSearch ?? "").Contains(key, StringComparison.Ordinal));
        }

        return criteria.Filter(rows).ToList();
    }

    public async Task<WorkGroupView?> GetAsync(Guid id, CancellationToken ct) =>
        await db.WorkGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct) is { } group ? await ViewAsync(group, ct) : null;

    /// <summary>The groups a Professional is in, with their role, by name (the Professional's "Grupos de trabalho" tab).</summary>
    public async Task<IReadOnlyList<ProfessionalWorkGroup>> OfProfessionalAsync(Guid professionalId, CancellationToken ct)
    {
        var groups = await db.WorkGroups.AsNoTracking().Where(g => g.Memberships.Any(m => m.ProfessionalId == professionalId && m.LeftOn == null)).ToListAsync(ct);
        return groups
            .Select(g => new ProfessionalWorkGroup(g.Id, g.Name, g.Active, g.Purposes, g.Members.First(m => m.ProfessionalId == professionalId).Role))
            .OrderBy(g => g.Name, ListText.Comparer).ToList();
    }

    /// <summary>
    /// The group's changes, newest first, a page at a time: <paramref name="before"/> is the previous page's <c>next</c> cursor
    /// (keyset on the history's id, a version-7 Guid in time order, never OFFSET).
    /// </summary>
    public async Task<WorkGroupHistoryPage> HistoryAsync(Guid id, Guid? before, int pageSize, CancellationToken ct)
    {
        var size = Math.Clamp(pageSize, 1, 200);
        var query = db.WorkGroupChanges.AsNoTracking().Where(c => c.WorkGroupId == id);
        if (before is { } cursor && await db.WorkGroupChanges.AsNoTracking().Where(c => c.Id == cursor).Select(c => (DateTimeOffset?)c.ChangedAt).FirstOrDefaultAsync(ct) is { } at)
        {
            query = query.Where(c => c.ChangedAt < at || (c.ChangedAt == at && c.Id.CompareTo(cursor) < 0));
        }

        var rows = await query.OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id).Take(size + 1)
            .Select(c => new { c.Id, c.ChangedAt, c.ChangedBy, c.Change }).ToListAsync(ct);
        var items = rows.Take(size).Select(c => new WorkGroupChangeView(c.ChangedAt, c.ChangedBy, c.Change)).ToList();
        return new WorkGroupHistoryPage(items, rows.Count > size ? rows[size - 1].Id : null);
    }

    public async Task<Outcome<WorkGroupView>> CreateAsync(WorkGroupInput input, IReadOnlyList<WorkGroupMemberInput>? members, Actor actor, CancellationToken ct)
    {
        if (input.Purposes?.Contains(WorkGroupPurpose.LegalTeam) != true)
        {
            return await CreateCoreAsync(input, members, actor, ct);
        }

        // One legal team per Professional: checked and saved under the Professionals' locks, so two saves at once can't both pass.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockProfessionalsAsync(members?.Select(m => m.ProfessionalId) ?? [], ct);
        var outcome = await CreateCoreAsync(input, members, actor, ct);
        if (outcome.Value is not null)
        {
            await transaction.CommitAsync(ct);
        }

        return outcome;
    }

    private async Task<Outcome<WorkGroupView>> CreateCoreAsync(WorkGroupInput input, IReadOnlyList<WorkGroupMemberInput>? members, Actor actor, CancellationToken ct)
    {
        var (data, problems) = await ValidateAsync(input, null, ct);
        var wanted = await ValidateMembersAsync(members ?? [], current: null, (input.Purposes ?? []).ToHashSet(), problems, ct);
        if (problems.Count > 0)
        {
            return Outcome<WorkGroupView>.Invalid(problems);
        }

        var now = clock.Now;
        var group = WorkGroup.Create(data!, actor.Login, now);
        var changes = group.ApplyMembers(wanted, clock.Today, actor.Login, now);
        db.WorkGroups.Add(group);
        var change = "created: " + Describe(group);
        if (changes.Count > 0)
        {
            change += "; " + await DescribeAsync(changes, clock.Today, group.Members.Select(m => m.ProfessionalId).ToHashSet(), ct);
        }

        db.WorkGroupChanges.Add(WorkGroupChange.Of(group.Id, change, actor.Login, now));
        return await SaveAsync(group, ct);
    }

    /// <summary>
    /// Saves the group's settings and, when <paramref name="members"/> is sent, its members, in one save checked against the
    /// version read (the editor's one Save). Each part that changed is a history row.
    /// </summary>
    public async Task<Outcome<WorkGroupView>> UpdateAsync(
        Guid id, int? version, WorkGroupInput? input, IReadOnlyList<WorkGroupMemberInput>? members, Actor actor, CancellationToken ct)
    {
        var legalTeam = input?.Purposes?.Contains(WorkGroupPurpose.LegalTeam) == true
            || await db.WorkGroups.AsNoTracking().AnyAsync(g => g.Id == id && g.ForLegalTeam, ct);
        if (!legalTeam)
        {
            return await UpdateCoreAsync(id, version, input, members, actor, ct);
        }

        // One legal team per Professional: checked and saved under the Professionals' locks (see CreateAsync).
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var ids = members?.Select(m => m.ProfessionalId).ToList()
            ?? (await db.WorkGroups.AsNoTracking().Where(g => g.Id == id)
                .SelectMany(g => g.Memberships.Where(m => m.LeftOn == null).Select(m => (Guid?)m.ProfessionalId)).ToListAsync(ct));
        await LockProfessionalsAsync(ids, ct);
        var outcome = await UpdateCoreAsync(id, version, input, members, actor, ct);
        if (outcome.Value is not null)
        {
            await transaction.CommitAsync(ct);
        }

        return outcome;
    }

    /// <summary>
    /// Locks the Professionals' rows until the transaction ends, in id order, with a no-op UPDATE (the same on PostgreSQL and
    /// Oracle, as <c>TimeEntryService</c> does). Unknown ids lock nothing; validation reports them.
    /// </summary>
    private async Task LockProfessionalsAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        foreach (var professionalId in ids.OfType<Guid>().Distinct().Order())
        {
            await db.Database.ExecuteSqlAsync($"UPDATE professional SET open_data_issues = open_data_issues WHERE id = {professionalId}", ct);
        }
    }

    private async Task<Outcome<WorkGroupView>> UpdateCoreAsync(
        Guid id, int? version, WorkGroupInput? input, IReadOnlyList<WorkGroupMemberInput>? members, Actor actor, CancellationToken ct)
    {
        var group = await db.WorkGroups.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (group is null)
        {
            return Outcome<WorkGroupView>.Missing();
        }

        if (version != group.Version)
        {
            return Outcome<WorkGroupView>.Conflict();
        }

        var problems = new List<FieldProblem>();
        WorkGroupData? data = null;
        if (input is not null)
        {
            (data, var settingsProblems) = await ValidateAsync(input, group, ct);
            problems.AddRange(settingsProblems);
        }

        var purposes = input?.Purposes is { } sent ? sent.ToHashSet() : group.Purposes.ToHashSet();
        var wanted = members is null ? null : await ValidateMembersAsync(members, group, purposes, problems, ct);
        if (members is null && purposes.Contains(WorkGroupPurpose.LegalTeam) && !group.ForLegalTeam
            && (await LegalTeamRepeatsAsync(group.Members.Select((m, i) => (i, m.ProfessionalId)).ToList(), group.Id, ct)).Count > 0)
        {
            problems.Add(new("purposes", "legal-team-duplicate", "Each Professional is in one legal team only, once: fix the members first."));
        }
        if (problems.Count > 0)
        {
            return Outcome<WorkGroupView>.Invalid(problems);
        }

        var now = clock.Now;
        if (data is not null)
        {
            var before = Snapshot(group);
            group.Update(data, actor.Login, now);
            var change = Diff(before, Snapshot(group));
            if (change.Length > 0)
            {
                db.WorkGroupChanges.Add(WorkGroupChange.Of(group.Id, change, actor.Login, now));
            }
        }

        if (wanted is not null)
        {
            var changes = group.ApplyMembers(wanted, clock.Today, actor.Login, now);
            if (changes.Count > 0)
            {
                db.WorkGroupChanges.Add(WorkGroupChange.Of(group.Id, await DescribeAsync(changes, clock.Today, group.Members.Select(m => m.ProfessionalId).ToHashSet(), ct), actor.Login, now));
            }
        }

        var saved = await SaveAsync(group, ct);
        if (saved.Value is not null)
        {
            // A valid member list settles the Pre-load's issues about the group's memberships (ADR-0028).
            await dataIssues.ResolveAsync(TimeExpenseDataIssues.WorkGroup, group.Id, null, actor.Login, ct);
        }

        return saved;
    }

    private async Task<Outcome<WorkGroupView>> SaveAsync(WorkGroup group, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<WorkGroupView>.Conflict();
        }
        catch (DbUpdateException)
        {
            // Another User saved the same name (the native-name unique index) or the same membership in between.
            db.ChangeTracker.Clear();
            return await db.WorkGroups.AsNoTracking().AnyAsync(g => g.Id != group.Id && g.NameSearch == group.NameSearch && g.LegacySource == null, ct)
                ? Outcome<WorkGroupView>.Invalid("name", "duplicate-name", "Another Work Group already has this name.")
                : Outcome<WorkGroupView>.Conflict();
        }

        return Outcome<WorkGroupView>.Ok(await ViewAsync(group, ct));
    }

    /// <summary>
    /// Name required and unique ignoring case among new or renamed groups (LegalDesk 12 had no unique name, so migrated
    /// duplicates stay); at least one purpose; rights over fellow leaders only with "leaders see each other".
    /// </summary>
    private async Task<(WorkGroupData? Data, List<FieldProblem> Problems)> ValidateAsync(WorkGroupInput input, WorkGroup? current, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        var name = input.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            problems.Add(new("name", "required", "The name is required."));
        }
        else if (name.Length > WorkGroup.NameMaxLength)
        {
            problems.Add(new("name", "too-long", $"At most {WorkGroup.NameMaxLength} characters."));
        }
        else if (ListText.SearchKey(current?.Name) != ListText.SearchKey(name))
        {
            // Ignoring case and accents, as the native-name unique index does (search key).
            var key = ListText.SearchKey(name);
            var exceptId = current?.Id;
            if (await db.WorkGroups.AsNoTracking().AnyAsync(g => g.Id != exceptId && g.NameSearch == key, ct))
            {
                problems.Add(new("name", "duplicate-name", "Another Work Group already has this name."));
            }
        }

        var purposes = (input.Purposes ?? []).ToHashSet();
        if (purposes.Count == 0)
        {
            problems.Add(new("purposes", "required", "Choose what the group is used for."));
        }

        var overMembers = (input.LeadersOverMembers ?? []).ToHashSet();
        var overLeaders = (input.LeadersOverLeaders ?? []).ToHashSet();
        if (overMembers.Contains(WorkGroupRight.See) || overLeaders.Contains(WorkGroupRight.See))
        {
            problems.Add(new("leadersOverMembers", "invalid-right", "Rights are record, change and delete; leaders always see their members."));
        }

        var seeLeaders = input.LeadersSeeLeaders ?? false;
        if (!seeLeaders && overLeaders.Count > 0)
        {
            problems.Add(new("leadersOverLeaders", "leaders-rights-need-see", "Rights over other leaders need \"leaders see each other\"."));
        }

        return problems.Count > 0 ? (null, problems) : (new WorkGroupData(name, input.Active ?? true, purposes, overMembers, seeLeaders, overLeaders), problems);
    }

    /// <summary>
    /// Each Professional once; every one exists; one added now must be active (one already there stays, greyed); the dates
    /// make sense and never overlap another membership of the same Professional in the group (<see cref="WorkGroup.MemberProblem(WantedMember, DateOnly)"/>).
    /// </summary>
    private async Task<List<WantedMember>> ValidateMembersAsync(
        IReadOnlyList<WorkGroupMemberInput> members, WorkGroup? current, IReadOnlySet<WorkGroupPurpose> purposes, List<FieldProblem> problems, CancellationToken ct)
    {
        var today = clock.Today;
        var ids = members.Where(m => m.ProfessionalId is not null).Select(m => m.ProfessionalId!.Value).Distinct().ToList();
        var known = await db.Professionals.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Status }).ToDictionaryAsync(p => p.Id, p => p.Status, ct);
        var seen = new HashSet<(Guid, WorkGroupRole)>();
        var parsed = new List<(int Index, WantedMember Member)>();
        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            var path = $"members[{i}]";
            if (member.ProfessionalId is not { } professionalId)
            {
                problems.Add(new($"{path}.professionalId", "required", "Choose the Professional."));
                continue;
            }

            if (member.Role is not { } role)
            {
                problems.Add(new($"{path}.role", "required", "Choose Leader or Member."));
                continue;
            }

            if (!known.TryGetValue(professionalId, out var status))
            {
                problems.Add(new($"{path}.professionalId", "professional-not-found", "This Professional doesn't exist."));
            }
            else if (!seen.Add((professionalId, role)))
            {
                // Leader and Member at once is two memberships (ADR-0043 amendment); the same role twice is a mistake.
                problems.Add(new($"{path}.professionalId", "duplicate-member", "This Professional already has this role in the group."));
            }
            else if (status != ProfessionalStatus.Active && current?.Members.Any(m => m.ProfessionalId == professionalId) != true)
            {
                problems.Add(new($"{path}.professionalId", "inactive-member", "This Professional is inactive and can't join the group."));
            }
            else
            {
                parsed.Add((i, Wanted(member, professionalId, role)));
            }
        }

        var all = parsed.Select(p => p.Member).ToList();
        var wanted = new List<WantedMember>();
        foreach (var (i, w) in parsed)
        {
            if ((current is null ? WorkGroup.MemberProblem([], all, w, today) : current.MemberProblem(all, w, today)) is { } problem)
            {
                problems.Add(new($"members[{i}].{problem.Field}", problem.Code, MemberMessages.GetValueOrDefault(problem.Code, "Check the dates.")));
            }
            else
            {
                wanted.Add(w);
            }
        }

        if (purposes.Contains(WorkGroupPurpose.LegalTeam))
        {
            foreach (var (i, professionalId) in await LegalTeamRepeatsAsync(parsed.Where(p => p.Member.LeftOn is null).Select(p => (p.Index, p.Member.ProfessionalId)).ToList(), current?.Id, ct))
            {
                problems.Add(new($"members[{i}].professionalId", "legal-team-duplicate", "Each Professional is in one legal team only, once."));
            }
        }

        return wanted;
    }

    /// <summary>
    /// LegalDesk 12's one exception (<c>GrupoTrabalhoEquipeJuridicaDuplicidade</c>): in a group used for the legal team
    /// (indicators) a Professional is there once, in one role, and in no other active legal-team group (an inactive group
    /// counts for nothing, ADR-0043 §1). Returns the offending rows.
    /// </summary>
    private async Task<List<(int Index, Guid ProfessionalId)>> LegalTeamRepeatsAsync(IReadOnlyList<(int Index, Guid ProfessionalId)> current, Guid? groupId, CancellationToken ct)
    {
        var ids = current.Select(c => c.ProfessionalId).Distinct().ToList();
        var elsewhere = (await db.WorkGroups.AsNoTracking().Where(g => g.Active && g.ForLegalTeam && g.Id != groupId)
            .SelectMany(g => g.Memberships.Where(m => m.LeftOn == null && ids.Contains(m.ProfessionalId)).Select(m => m.ProfessionalId)).ToListAsync(ct)).ToHashSet();
        return current.Where(c => elsewhere.Contains(c.ProfessionalId) || current.Count(x => x.ProfessionalId == c.ProfessionalId) > 1).ToList();
    }

    private static WantedMember Wanted(WorkGroupMemberInput input, Guid professionalId, WorkGroupRole role) => new(professionalId, role, input.JoinedOn, input.LeftOn);

    private static readonly Dictionary<string, string> MemberMessages = new()
    {
        ["joined-in-future"] = "The first day can't be after today.",
        ["left-in-future"] = "The membership can't end after today: remove the Professional on that day.",
        ["left-before-joined"] = "The membership must end after its first day.",
        ["role-change-before-start"] = "The new role can't start before the current one did: change the first day instead.",
        ["overlapping-membership"] = "This Professional was already in the group on some of these days.",
    };

    /// <summary>At most this many Leaders on the Profiles banner (the total is given).</summary>
    public const int LeadersShown = 100;

    /// <summary>
    /// Current Leaders of active time-entries groups who can't approve (or, in groups with the change right, unlock) their
    /// team's time with any Profile their sign-in holds, or who have no sign-in: leadership is scope, not authority (ADR-0043
    /// amendment 2026-12-01). At most a few thousand memberships; read at once.
    /// </summary>
    public async Task<LeadersWithoutPermissions> LeadersWithoutPermissionsAsync(CancellationToken ct)
    {
        var groups = await db.WorkGroups.AsNoTracking().Where(g => g.Active && g.ForTimeEntries).ToListAsync(ct);
        var leading = groups.SelectMany(g => g.Members.Where(m => m.Role == WorkGroupRole.Leader).Select(m => (Group: g, m.ProfessionalId))).ToList();
        var ids = leading.Select(l => l.ProfessionalId).Distinct().ToList();
        var professionals = await db.Professionals.AsNoTracking().WhereIn(p => p.Id, ids)
            .Select(p => new { p.Id, p.PersonId, p.Initials, p.DisplayName, p.Login, p.Status }).ToListAsync(ct);
        var logins = professionals.Where(p => p.Login is not null).Select(p => p.Login!).ToList();
        var approve = await users.MayEverAsync(logins, TeamReview.ApprovalPermissions, ct);
        var unlock = await users.MayEverAsync(logins, [Permissions.TimeEntriesUnlockTeamPeriods, Permissions.TimeEntriesUnlockPeriods], ct);
        var rows = new List<LeaderWithoutPermissions>();
        foreach (var p in professionals.Where(p => p.Status == ProfessionalStatus.Active))
        {
            var theirs = leading.Where(l => l.ProfessionalId == p.Id).Select(l => l.Group).ToList();
            var cannotApprove = p.Login is null || !approve.Contains(p.Login);
            var cannotUnlock = theirs.Any(g => g.LeadersOverMembers.Contains(WorkGroupRight.Change)) && (p.Login is null || !unlock.Contains(p.Login));
            if (cannotApprove || cannotUnlock)
            {
                rows.Add(new(new WorkGroupProfessional(p.Id, p.Initials, "", p.DisplayName, p.Status), p.Login,
                    theirs.Select(g => g.Name).Order(ListText.Comparer).ToList(), cannotApprove, cannotUnlock));
            }
        }

        var shown = rows.OrderBy(r => r.Professional.Initials, StringComparer.Ordinal).Take(LeadersShown).ToList();
        var people = await persons.GetAsync(professionals.Where(p => shown.Any(r => r.Professional.Id == p.Id)).Select(p => p.PersonId).Distinct().ToList(), ct);
        shown = shown.Select(r => r with
        {
            Professional = r.Professional with { Name = people.GetValueOrDefault(professionals.First(p => p.Id == r.Professional.Id).PersonId)?.Name ?? "" },
        }).ToList();
        return new LeadersWithoutPermissions(shown, rows.Count);
    }

    /// <summary>At most this many ended memberships come with a group (the latest first).</summary>
    public const int PastMembersShown = 200;

    private async Task<WorkGroupView> ViewAsync(WorkGroup group, CancellationToken ct)
    {
        var past = group.PastMembers.Take(PastMembersShown).ToList();
        var ids = group.Members.Concat(past).Select(m => m.ProfessionalId).Distinct().ToList();
        var professionals = await db.Professionals.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.PersonId, p.Initials, p.DisplayName, p.Status, p.Login }).ToListAsync(ct);
        var people = await persons.GetAsync(professionals.Select(p => p.PersonId).Distinct().ToList(), ct);
        // Leading says whose time; approving needs a Profile that allows it (ADR-0043 amendment 2026-12-01). The editor warns.
        var cannotApprove = new List<Guid>();
        if (group.Active && group.ForTimeEntries)
        {
            var leaders = professionals.Where(p => p.Login is not null && group.Members.Any(m => m.Role == WorkGroupRole.Leader && m.ProfessionalId == p.Id)).ToList();
            var may = await users.MayEverAsync(leaders.Select(p => p.Login!).ToList(), TeamReview.ApprovalPermissions, ct);
            cannotApprove = leaders.Where(p => !may.Contains(p.Login!)).Select(p => p.Id).ToList();
        }

        WorkGroupMemberView View(WorkGroupMember m)
        {
            var p = professionals.FirstOrDefault(x => x.Id == m.ProfessionalId);
            return new WorkGroupMemberView(
                new WorkGroupProfessional(m.ProfessionalId, p?.Initials ?? "", people.GetValueOrDefault(p?.PersonId ?? Guid.Empty)?.Name ?? "", p?.DisplayName,
                    p?.Status ?? ProfessionalStatus.Inactive),
                m.Role, m.JoinedOn, m.LeftOn);
        }

        var members = group.Members.Select(View)
            .OrderBy(m => m.Role).ThenBy(m => m.Professional.DisplayName ?? m.Professional.Name, ListText.Comparer).ToList();
        return new WorkGroupView(group.Id, group.Version, group.Name, group.Active, group.Purposes, group.LeadersOverMembers, group.LeadersSeeLeaders,
            group.LeadersOverLeaders, members, past.Select(View).ToList(), group.LegacyId, group.CreatedBy, group.CreatedAt, group.UpdatedBy, group.UpdatedAt,
            cannotApprove);
    }

    /// <summary>
    /// The history text of membership changes, Professionals by initials: <c>members: +BF (Member) -CF DF Member → Leader</c>,
    /// with the day when it isn't today (<c>+BF (Leader) from 2026-10-01</c>, <c>-CF on 2026-11-20</c>, <c>DF from 2026-11-02 → 2026-10-01</c>).
    /// </summary>
    private async Task<string> DescribeAsync(IReadOnlyList<MembershipChange> changes, DateOnly today, IReadOnlySet<Guid> stays, CancellationToken ct)
    {
        var initials = await InitialsAsync(changes.Select(c => c.ProfessionalId), ct);
        string From(DateOnly day) => day == today ? "" : $" from {day:yyyy-MM-dd}";
        string Until(DateOnly? day) => day is { } d ? $" until {d:yyyy-MM-dd}" : "";
        // Removals last, as the history has always written them.
        var parts = changes.OrderBy(c => c.Kind == MembershipChangeKind.Removed).Select(c =>
        {
            var who = initials.GetValueOrDefault(c.ProfessionalId);
            return c.Kind switch
            {
                MembershipChangeKind.Added => $"+{who} ({c.Role}){From(c.Day)}{Until(c.LeftOn)}",
                MembershipChangeKind.RoleChanged => $"{who} {c.FromRole} → {c.Role}{From(c.Day)}{Until(c.LeftOn)}",
                MembershipChangeKind.StartMoved => $"{who} ({c.Role}) from {c.Was:yyyy-MM-dd} → {c.Day:yyyy-MM-dd}",
                MembershipChangeKind.Ended => $"-{who} ({c.Role}) on {c.Day:yyyy-MM-dd}",
                _ => $"-{who}{(stays.Contains(c.ProfessionalId) ? $" ({c.Role})" : "")}{(c.Day == today ? "" : $" on {c.Day:yyyy-MM-dd}")}",
            };
        });
        return "members: " + string.Join(' ', parts);
    }

    private async Task<Dictionary<Guid, string>> InitialsAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return await db.Professionals.AsNoTracking().Where(p => list.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Initials, ct);
    }

    private sealed record GroupSnapshot(string Name, bool Active, IReadOnlySet<WorkGroupPurpose> Purposes, IReadOnlySet<WorkGroupRight> OverMembers, bool SeeLeaders, IReadOnlySet<WorkGroupRight> OverLeaders);

    private static GroupSnapshot Snapshot(WorkGroup g) => new(g.Name, g.Active, g.Purposes, g.LeadersOverMembers, g.LeadersSeeLeaders, g.LeadersOverLeaders);

    private static string Describe(WorkGroup g) =>
        $"{g.Name}; purposes: {string.Join(' ', g.Purposes.Order())}; over members: {List(g.LeadersOverMembers)}; leaders see leaders: {(g.LeadersSeeLeaders ? "yes" : "no")}; over leaders: {List(g.LeadersOverLeaders)}{(g.Active ? "" : "; inactive")}";

    private static string Diff(GroupSnapshot a, GroupSnapshot b)
    {
        var parts = new List<string>();
        if (a.Name != b.Name)
        {
            parts.Add($"name: {a.Name} → {b.Name}");
        }

        if (a.Active != b.Active)
        {
            parts.Add(b.Active ? "reactivated" : "deactivated");
        }

        var purposes = b.Purposes.Except(a.Purposes).Order().Select(p => $"+{p}").Concat(a.Purposes.Except(b.Purposes).Order().Select(p => $"-{p}")).ToList();
        if (purposes.Count > 0)
        {
            parts.Add("purposes: " + string.Join(' ', purposes));
        }

        if (!a.OverMembers.SetEquals(b.OverMembers))
        {
            parts.Add($"over members: {List(a.OverMembers)} → {List(b.OverMembers)}");
        }

        if (a.SeeLeaders != b.SeeLeaders)
        {
            parts.Add($"leaders see leaders: {(b.SeeLeaders ? "yes" : "no")}");
        }

        if (!a.OverLeaders.SetEquals(b.OverLeaders))
        {
            parts.Add($"over leaders: {List(a.OverLeaders)} → {List(b.OverLeaders)}");
        }

        return string.Join("; ", parts);
    }

    private static string List(IReadOnlySet<WorkGroupRight> rights) => rights.Count == 0 ? "none" : string.Join(' ', rights.Order());

    private static void Add(HashSet<WorkGroupPurpose> set, bool on, WorkGroupPurpose purpose)
    {
        if (on)
        {
            set.Add(purpose);
        }
    }

    private static IReadOnlySet<WorkGroupRight> Rights(bool record, bool change, bool delete)
    {
        var rights = new HashSet<WorkGroupRight>();
        if (record)
        {
            rights.Add(WorkGroupRight.Record);
        }

        if (change)
        {
            rights.Add(WorkGroupRight.Change);
        }

        if (delete)
        {
            rights.Add(WorkGroupRight.Delete);
        }

        return rights;
    }
}

public sealed record WorkGroupQuery(string? Search, bool? Active, WorkGroupPurpose? Purpose, int Page, int PageSize);

/// <summary>A group's settings as sent; null lists are empty, a null active flag is active.</summary>
public sealed record WorkGroupInput(
    string? Name, bool? Active, IReadOnlyList<WorkGroupPurpose>? Purposes, IReadOnlyList<WorkGroupRight>? LeadersOverMembers, bool? LeadersSeeLeaders,
    IReadOnlyList<WorkGroupRight>? LeadersOverLeaders);

/// <summary>
/// One member as the editor sends it: <see cref="JoinedOn"/> is the first day (today when new and not sent, unchanged when
/// current; never after today), <see cref="LeftOn"/> ends the membership that day (not after today).
/// </summary>
public sealed record WorkGroupMemberInput(Guid? ProfessionalId, WorkGroupRole? Role, DateOnly? JoinedOn = null, DateOnly? LeftOn = null);

public sealed record WorkGroupListItem(
    Guid Id, string Name, [property: System.Text.Json.Serialization.JsonIgnore] string? NameSearch, bool Active, IReadOnlySet<WorkGroupPurpose> Purposes,
    IReadOnlySet<WorkGroupRight> LeadersOverMembers, bool LeadersSeeLeaders, IReadOnlySet<WorkGroupRight> LeadersOverLeaders, int Leaders, int Members,
    DateTimeOffset UpdatedAt);

public sealed record WorkGroupCounts(int Active, int Inactive, int All);

public sealed record WorkGroupPage(IReadOnlyList<WorkGroupListItem> Items, int Total, int Page, int PageSize, WorkGroupCounts Counts);

public sealed record WorkGroupProfessional(Guid Id, string Initials, string Name, string? DisplayName, ProfessionalStatus Status);

/// <summary>A membership: from <see cref="JoinedOn"/>, until the day before <see cref="LeftOn"/> (null while current).</summary>
public sealed record WorkGroupMemberView(WorkGroupProfessional Professional, WorkGroupRole Role, DateOnly JoinedOn, DateOnly? LeftOn);

public sealed record WorkGroupView(
    Guid Id, int Version, string Name, bool Active, IReadOnlySet<WorkGroupPurpose> Purposes, IReadOnlySet<WorkGroupRight> LeadersOverMembers,
    bool LeadersSeeLeaders, IReadOnlySet<WorkGroupRight> LeadersOverLeaders, IReadOnlyList<WorkGroupMemberView> Members, IReadOnlyList<WorkGroupMemberView> PastMembers, string? LegacyId,
    string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt, IReadOnlyList<Guid> LeadersWhoCannotApprove);

/// <summary>A Leader who can't approve (or unlock) their team's time with any Profile they hold (<see cref="Login"/> null: no sign-in).</summary>
public sealed record LeaderWithoutPermissions(WorkGroupProfessional Professional, string? Login, IReadOnlyList<string> Groups, bool CannotApprove, bool CannotUnlock);

public sealed record LeadersWithoutPermissions(IReadOnlyList<LeaderWithoutPermissions> Items, int Total);

/// <summary>The Permissions that let a Leader act on the team review (ADR-0036 §11).</summary>
public static class TeamReview
{
    public static readonly IReadOnlyList<string> ApprovalPermissions =
        [Permissions.TimeEntriesApprove, Permissions.TimeEntriesReject, Permissions.TimeEntriesApproveAny];
}

public sealed record ProfessionalWorkGroup(Guid Id, string Name, bool Active, IReadOnlySet<WorkGroupPurpose> Purposes, WorkGroupRole Role);

public sealed record WorkGroupHistoryPage(IReadOnlyList<WorkGroupChangeView> Items, Guid? Next);

/// <summary>A Professional the User may act for: <see cref="Rights"/> through Work Groups (all of them for <see cref="Own"/>).</summary>
/// <remarks><see cref="Rights"/> are today's; <see cref="Periods"/> every period with what it allows (To: first day no longer covered).</remarks>
public sealed record ManagedProfessional(
    Guid Id, string Initials, string Name, string? DisplayName, ProfessionalStatus Status, bool Own, IReadOnlySet<WorkGroupRight> Rights, bool LeadsAsMember,
    IReadOnlyList<ManagedPeriod> Periods);

public sealed record ManagedPeriod(DateOnly From, DateOnly? To, IReadOnlySet<WorkGroupRight> Rights);

public sealed record ManagedProfessionalPage(IReadOnlyList<ManagedProfessional> Items, int Total);

public sealed record WorkGroupChangeView(DateTimeOffset ChangedAt, string ChangedBy, string Change);
