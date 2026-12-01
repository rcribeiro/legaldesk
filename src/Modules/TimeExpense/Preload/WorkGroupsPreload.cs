using System.Globalization;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of LegalDesk 12's Work Groups (ADR-0043 §7; docs/specs/work-groups.md, "Pre-load"): <c>CAD_GRUPOTS</c> one to one,
/// purposes from its flags, and the members from <c>CAD_GRUPOTSPROFISSIONAL</c> (<c>TIPO</c> R = Leader, I = Member). Matched by
/// legacy key, so it runs again: until the Cutover LegalDesk 12 is authoritative (ADR-0017) and each run sets every group's
/// settings and members as they are there, recording what changed in the group's history. SISJURI's hierarchy already
/// arrives flattened through LegalDesk 12. <c>GRUPO_OPORTUNIDADES</c> and <c>ASSUNTO_JURIDICO</c> have no reader in
/// LegalDesk 12 and are archived only. Reports carry legacy IDs only, never names (ADR-0025).
/// </summary>
internal sealed class WorkGroupsPreload(TimeExpenseDbContext db, IDataIssues dataIssues, TimeExpenseClock clock, IUserDirectory users) : IPreloadStep
{
    internal const string GroupSource = "ldesk.cad_grupots";
    private const string ProfessionalSource = "ldesk.cad_profissional";
    private const string Migration = "migration";

    public string Name => "time-expense.work-groups";

    /// <summary>After the Professionals (200) it links to.</summary>
    public int Order => 220;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "CAD_GRUPOTS.ID_GRUPOTS", "CAD_GRUPOTS.NOME", "CAD_GRUPOTS.RESP_INCLUI", "CAD_GRUPOTS.RESP_ALTERA", "CAD_GRUPOTS.RESP_EXCLUI",
        "CAD_GRUPOTS.RESP_VISUAL", "CAD_GRUPOTS.GRUPO_INCLUI", "CAD_GRUPOTS.GRUPO_ALTERA", "CAD_GRUPOTS.GRUPO_EXCLUI",
        "CAD_GRUPOTS.GRUPO_TIMESHEET", "CAD_GRUPOTS.GRUPO_DESPESA", "CAD_GRUPOTS.GRUPO_AGENDA", "CAD_GRUPOTS.GRUPO_AGEND_FERIAS",
        "CAD_GRUPOTS.RH", "CAD_GRUPOTS.CONTROLE_PRAZO", "CAD_GRUPOTS.EQUIPE_JURIDICA",
        "CAD_GRUPOTSPROFISSIONAL.ID_GRUPOTSPROF", "CAD_GRUPOTSPROFISSIONAL.ID_GRUPOTS", "CAD_GRUPOTSPROFISSIONAL.ID_PROFISSIONAL",
        "CAD_GRUPOTSPROFISSIONAL.TIPO",
    ];

    public IReadOnlyCollection<string> ArchivedTables { get; } = ["CAD_GRUPOTS", "CAD_GRUPOTSPROFISSIONAL", "RCR.GRUPOSTS", "RCR.TS_GTSEXCEPTS"];

    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        // Leaders' rights over members now apply only through the group's purpose (ADR-0043 §4).
        new("work-group-member-rights-purpose", "adr-0043"),
        // An expenses-only group with rights over members: LegalDesk 12 let its leaders change members' time too (§4).
        new("work-group-member-rights-expenses-only", "adr-0043"),
        // A legacy group with no purpose at all (only the archived flags): kept with none, so it grants nothing.
        new("work-group-no-purpose", "adr-0043"),
        // A Professional twice in one legacy group: one membership, Leader if either row was (ADR-0043 amendment).
        new("work-group-duplicate-member", "adr-0043"),
        new("work-group-mutual-approval", "adr-0043"),
        // Leaders of a time-entries group whose sign-ins hold no Profile that approves (or, with rights over members, edits the
        // team's time): leading is scope, the Profile is authority (ADR-0043 amendment 2026-12-01). For the Tenant Admin to decide.
        new("work-group-leader-cannot-approve", "adr-0043"),
        new("work-group-leader-cannot-edit-team", "adr-0043"),
        new("work-group-leader-cannot-unlock", "adr-0043"),
        // A Leader whose sign-in acts only with the default Profile (no Profile given): the Tenant Admin chooses one for them.
        new("work-group-leader-default-profile", "adr-0043"),
        // A group migrated earlier that LegalDesk 12 no longer has: deactivated, never deleted.
        new("work-group-deleted-in-source", "adr-0043"),
    ];

    /// <summary>
    /// The first day of every migrated membership: in LegalDesk 12 a membership covered all time, so a migrated one covers
    /// every migrated day (docs/specs/work-groups.md, "Pre-load"). LegalDesk 12's own date (<c>DATA_INCLUSAO</c>) stays in the
    /// group's history row and in the Legacy Archive.
    /// </summary>
    internal static readonly DateOnly JoinedFloor = new(1900, 1, 1);

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var report = context.Report.For("work-group");
        var schema = context.Source.Schema;
        var legacyGroups = new List<LegacyGroup>();
        await foreach (var row in context.Source.QueryAsync(
            $"SELECT g.id_grupots, g.nome, g.resp_inclui, g.resp_altera, g.resp_exclui, g.resp_visual, g.grupo_inclui, g.grupo_altera, g.grupo_exclui, " +
            $"g.grupo_timesheet, g.grupo_despesa, g.grupo_agenda, g.grupo_agend_ferias, g.rh, g.controle_prazo, g.equipe_juridica " +
            $"FROM {schema}.cad_grupots g ORDER BY g.id_grupots", ct))
        {
            report.CountRead();
            legacyGroups.Add(LegacyGroup.Of(row));
        }

        var members = new Dictionary<string, List<(string Id, string ProfessionalId, string? Type, DateOnly? Since)>>(StringComparer.Ordinal);
        await foreach (var row in context.Source.QueryAsync(
            $"SELECT m.id_grupotsprof, m.id_grupots, m.id_profissional, m.tipo, " +
            $"TO_CHAR(m.data_inclusao AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD') AS desde " +
            $"FROM {schema}.cad_grupotsprofissional m ORDER BY m.id_grupots, m.id_grupotsprof", ct))
        {
            var groupId = Text(row["ID_GRUPOTS"])!;
            if (!members.TryGetValue(groupId, out var list))
            {
                members[groupId] = list = [];
            }

            var since = Text(row["DESDE"]) is { } d ? DateOnly.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture) : (DateOnly?)null;
            list.Add((Text(row["ID_GRUPOTSPROF"])!, Text(row["ID_PROFISSIONAL"])!, Text(row["TIPO"])?.ToUpperInvariant(), since));
        }

        var migrated = await db.Professionals.AsNoTracking().Where(p => p.LegacySource == ProfessionalSource)
            .Select(p => new { p.LegacyId, p.Id, p.Login }).ToListAsync(ct);
        var professionals = migrated.ToDictionary(p => p.LegacyId!, p => p.Id, StringComparer.Ordinal);
        var logins = migrated.Where(p => p.Login is not null).ToDictionary(p => p.Id, p => p.Login!);
        var mayApprove = await users.MayEverAsync(logins.Values.ToList(), TeamReview.ApprovalPermissions, ct);
        var mayEditTeam = await users.MayEverAsync(logins.Values.ToList(), [Permissions.TimeEntriesEditTeam], ct);
        var mayUnlock = await users.MayEverAsync(logins.Values.ToList(), [Permissions.TimeEntriesUnlockTeamPeriods, Permissions.TimeEntriesUnlockPeriods], ct);
        var defaultOnly = await users.DefaultOnlyAsync(logins.Values.ToList(), ct);
        var existingIds = await db.WorkGroups.AsNoTracking().Where(g => g.LegacySource == GroupSource)
            .Select(g => new { g.LegacyId, g.Id }).ToDictionaryAsync(g => g.LegacyId!, g => g.Id, StringComparer.Ordinal, ct);
        var issues = new List<DataIssueInput>();
        var ids = new List<Guid>();
        var today = clock.Today;
        foreach (var legacy in legacyGroups)
        {
            var data = legacy.ToData();
            if (legacy.MemberRightsWithoutPurpose)
            {
                report.Warning("work-group-member-rights-purpose", legacy.Id);
            }

            if (legacy.MemberRightsExpensesOnly)
            {
                report.Warning("work-group-member-rights-expenses-only", legacy.Id);
            }

            if (data.Purposes.Count == 0)
            {
                report.Warning("work-group-no-purpose", legacy.Id);
            }

            var wanted = new List<(Guid Professional, WorkGroupRole Role, DateOnly Since)>();
            var groupIssues = new List<(string Code, string LegacyId, string Value)>();
            var legacyDates = new List<string>();
            var duplicated = false;
            foreach (var (memberId, professionalLegacyId, type, since) in members.GetValueOrDefault(legacy.Id) ?? [])
            {
                if (!professionals.TryGetValue(professionalLegacyId, out var professionalId))
                {
                    // The membership can't point at a Professional that doesn't exist: the group keeps the others, with a Data Issue.
                    groupIssues.Add((TimeExpenseDataIssues.WorkGroupUnknownProfessional, memberId, professionalLegacyId));
                    continue;
                }

                if (type is not ("R" or "I"))
                {
                    groupIssues.Add((TimeExpenseDataIssues.WorkGroupUnknownRole, memberId, type ?? ""));
                }

                var role = type == "R" ? WorkGroupRole.Leader : WorkGroupRole.Member;
                if (wanted.Any(w => w.Professional == professionalId && w.Role == role))
                {
                    // The same role twice in one group: one membership. Leader and Member at once are two memberships, as in
                    // LegalDesk 12 (ADR-0043 amendment "Leader and Member at once").
                    duplicated = true;
                    continue;
                }

                wanted.Add((professionalId, role, JoinedFloor));
                if (since is { } added)
                {
                    legacyDates.Add($"{memberId} {added:yyyy-MM-dd}");
                }
            }

            if (duplicated)
            {
                report.Warning("work-group-duplicate-member", legacy.Id); // once per group
            }

            if (MutualApproval(data, wanted.Select(w => (w.Professional, w.Role))))
            {
                // Two people approve each other's time through this group (LegalDesk 12 allowed it): kept, and shown.
                report.Warning("work-group-mutual-approval", legacy.Id);
            }

            if (data.Active && data.Purposes.Contains(WorkGroupPurpose.TimeEntries))
            {
                // A Leader without a sign-in (or whose sign-in holds no such Profile) can't act on the team's time.
                var leaders = wanted.Where(w => w.Role == WorkGroupRole.Leader).Select(w => w.Professional).Distinct().ToList();
                bool Lacks(Guid professional, IReadOnlySet<string> may) => !logins.TryGetValue(professional, out var login) || !may.Contains(login);
                if (leaders.Any(l => Lacks(l, mayApprove)))
                {
                    report.Warning("work-group-leader-cannot-approve", legacy.Id);
                }

                if (data.LeadersOverMembers.Count > 0 && leaders.Any(l => Lacks(l, mayEditTeam)))
                {
                    report.Warning("work-group-leader-cannot-edit-team", legacy.Id);
                }

                if (data.LeadersOverMembers.Contains(WorkGroupRight.Change) && leaders.Any(l => Lacks(l, mayUnlock)))
                {
                    report.Warning("work-group-leader-cannot-unlock", legacy.Id);
                }

                if (leaders.Any(l => logins.TryGetValue(l, out var login) && defaultOnly.Contains(login)))
                {
                    report.Warning("work-group-leader-default-profile", legacy.Id);
                }
            }

            if (context.DryRun)
            {
                (existingIds.ContainsKey(legacy.Id) ? (Action)report.CountUpdated : report.CountCreated)();
                foreach (var (code, legacyId, _) in groupIssues)
                {
                    report.Issue(code, legacyId);
                }

                continue;
            }

            // One transaction per group (its row, members and history), as the Spec says.
            var group = existingIds.TryGetValue(legacy.Id, out var id) ? await db.WorkGroups.FirstAsync(g => g.Id == id, ct) : null;
            var now = clock.Now;
            if (group is null)
            {
                group = WorkGroup.Create(data, Migration, now);
                group.SetLegacyKey(GroupSource, legacy.Id);
                group.SetMembers(wanted.Select(w => (w.Professional, w.Role)), today, Migration, now);
                foreach (var membership in group.Memberships)
                {
                    membership.SetJoinedOn(wanted.First(w => w.Professional == membership.ProfessionalId && w.Role == membership.Role).Since);
                }

                db.WorkGroups.Add(group);
                db.WorkGroupChanges.Add(WorkGroupChange.Of(group.Id,
                    "Pre-load: created from LegalDesk 12" + (legacyDates.Count > 0 ? $"; added there on: {string.Join(", ", legacyDates)}" : ""), Migration, now));
                report.CountCreated();
            }
            else
            {
                // Until the Cutover LegalDesk 12 is authoritative (ADR-0017): its settings and members replace the Tenant's edits,
                // the active flag included. A run that changes nothing leaves the group, its version and its history alone.
                var before = State(group);
                var target = data with { Active = true };
                if (Settings(group) != Settings(target))
                {
                    group.Update(target, Migration, now);
                }

                // Current memberships only: one the source dropped earlier and adds again starts over from the floor.
                var known = group.Memberships.Where(m => m.LeftOn is null).Select(m => m.Id).ToHashSet();
                group.SetMembers(wanted.Select(w => (w.Professional, w.Role)), today, Migration, now);
                foreach (var membership in group.Memberships.Where(m => !known.Contains(m.Id)))
                {
                    // A membership new to the group covers all migrated days; a role swapped for the other (the old one ended
                    // by this load) starts today.
                    if (!group.Memberships.Any(m => known.Contains(m.Id) && m.ProfessionalId == membership.ProfessionalId && m.LeftOn is not null))
                    {
                        membership.SetJoinedOn(wanted.First(w => w.Professional == membership.ProfessionalId && w.Role == membership.Role).Since);
                    }
                }

                if (before != State(group))
                {
                    db.WorkGroupChanges.Add(WorkGroupChange.Of(group.Id, "Pre-load: updated from LegalDesk 12", Migration, now));
                }

                report.CountUpdated();
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            ids.Add(group.Id);
            foreach (var (code, legacyId, value) in groupIssues)
            {
                report.Issue(code, legacyId);
                issues.Add(new DataIssueInput(TimeExpenseDataIssues.WorkGroup, group.Id, code, legacyId, value));
            }
        }

        // Groups migrated earlier that LegalDesk 12 no longer has: deactivated with a history row, never deleted.
        var inSource = legacyGroups.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (legacyId, groupId) in existingIds.Where(e => !inSource.Contains(e.Key)))
        {
            report.Warning("work-group-deleted-in-source", legacyId);
            if (context.DryRun)
            {
                continue;
            }

            var gone = await db.WorkGroups.FirstAsync(g => g.Id == groupId, ct);
            if (gone.Active)
            {
                var now = clock.Now;
                gone.Update(new WorkGroupData(gone.Name, false, gone.Purposes, gone.LeadersOverMembers, gone.LeadersSeeLeaders, gone.LeadersOverLeaders), Migration, now);
                db.WorkGroupChanges.Add(WorkGroupChange.Of(gone.Id, "Pre-load: deactivated, no longer in LegalDesk 12", Migration, now));
                await db.SaveChangesAsync(ct);
            }

            db.ChangeTracker.Clear();
        }

        if (context.DryRun)
        {
            return;
        }

        await dataIssues.SyncMigrationIssuesAsync(TimeExpenseDataIssues.WorkGroup, ids, issues, ct);
        report.Totals["active"] = await db.WorkGroups.LongCountAsync(g => g.LegacySource == GroupSource && g.Active, ct);

        // Readiness (docs/specs/access-by-permission.md §3.6, records-for-others-unscoped): Users who record for others without
        // view-all and lead no time-entries group see only what they record (ADR-0036 §11). A count, never their names (ADR-0025).
        var recorders = await users.HoldingAsync([Permissions.TimeEntriesRecordForOthers], ct);
        var seeAll = await users.MayEverAsync(recorders.ToList(), [Permissions.TimeEntriesViewAll, Permissions.TimeEntriesApproveAny], ct);
        var leaderLogins = (await db.WorkGroups.AsNoTracking().Where(g => g.Active && g.ForTimeEntries).ToListAsync(ct))
            .SelectMany(g => g.Members.Where(m => m.Role == WorkGroupRole.Leader).Select(m => m.ProfessionalId)).Distinct().ToList();
        var leading = (await db.Professionals.AsNoTracking().WhereIn(p => p.Id, leaderLogins).Where(p => p.Login != null).Select(p => p.Login!).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        report.Totals["recordsForOthersUnscoped"] = recorders.Count(l => !seeAll.Contains(l) && !leading.Contains(l));
    }

    private static string Settings(WorkGroup g) =>
        $"{g.Name}|{g.Active}|{string.Join(' ', g.Purposes.Order())}|{string.Join(' ', g.LeadersOverMembers.Order())}|{g.LeadersSeeLeaders}|{string.Join(' ', g.LeadersOverLeaders.Order())}";

    private static string Settings(WorkGroupData d) =>
        $"{d.Name}|{d.Active}|{string.Join(' ', d.Purposes.Order())}|{string.Join(' ', d.LeadersOverMembers.Order())}|{d.LeadersSeeLeaders}|" +
        $"{string.Join(' ', (d.LeadersSeeLeaders ? d.LeadersOverLeaders.Order() : Enumerable.Empty<WorkGroupRight>()))}";

    /// <summary>Everything a run may change, to tell whether it changed anything (and so needs a history row).</summary>
    private static string State(WorkGroup group) =>
        $"{Settings(group)}|{string.Join(' ', group.Members.OrderBy(m => m.ProfessionalId).Select(m => $"{m.ProfessionalId}:{m.Role}"))}";

    private static string? Text(object? value) => value is null or DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim();

    private sealed record LegacyGroup(
        string Id, string Name, bool RespInclui, bool RespAltera, bool RespExclui, bool RespVisual, bool GrupoInclui, bool GrupoAltera, bool GrupoExclui,
        bool Timesheet, bool Despesa, bool Agenda, bool Ferias, bool Rh, bool Prazo, bool Equipe)
    {
        public static LegacyGroup Of(IReadOnlyDictionary<string, object?> row)
        {
            bool Flag(string column) => string.Equals(Text(row[column]), "S", StringComparison.OrdinalIgnoreCase);
            var name = Text(row["NOME"]) ?? "";
            // Cut to the column and trimmed as saving trims, so an unchanged legacy name compares equal on the next run.
            return new(Text(row["ID_GRUPOTS"])!, (name.Length > WorkGroup.NameMaxLength ? name[..WorkGroup.NameMaxLength] : name).Trim(),
                Flag("RESP_INCLUI"), Flag("RESP_ALTERA"), Flag("RESP_EXCLUI"), Flag("RESP_VISUAL"), Flag("GRUPO_INCLUI"), Flag("GRUPO_ALTERA"), Flag("GRUPO_EXCLUI"),
                Flag("GRUPO_TIMESHEET"), Flag("GRUPO_DESPESA"), Flag("GRUPO_AGENDA"), Flag("GRUPO_AGEND_FERIAS"), Flag("RH"), Flag("CONTROLE_PRAZO"), Flag("EQUIPE_JURIDICA"));
        }

        /// <summary>Rights over members on, but neither the time-entries nor the expenses purpose: LegalDesk 12 applied them anyway.</summary>
        public bool MemberRightsWithoutPurpose => (GrupoInclui || GrupoAltera || GrupoExclui) && !Timesheet && !Despesa;

        /// <summary>An expenses-only group with rights over members: LegalDesk 12 applied them to time entries too.</summary>
        public bool MemberRightsExpensesOnly => (GrupoInclui || GrupoAltera || GrupoExclui) && !Timesheet && Despesa;

        public WorkGroupData ToData()
        {
            var purposes = new HashSet<WorkGroupPurpose>();
            void Add(bool on, WorkGroupPurpose p)
            {
                if (on)
                {
                    purposes.Add(p);
                }
            }

            Add(Timesheet, WorkGroupPurpose.TimeEntries);
            Add(Despesa, WorkGroupPurpose.Expenses);
            Add(Agenda, WorkGroupPurpose.Agenda);
            Add(Prazo, WorkGroupPurpose.Deadlines);
            Add(Ferias, WorkGroupPurpose.Vacation);
            Add(Rh, WorkGroupPurpose.Hr);
            Add(Equipe, WorkGroupPurpose.LegalTeam);
            static HashSet<WorkGroupRight> Rights(bool record, bool change, bool delete)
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

            return new WorkGroupData(Name.Length == 0 ? Id : Name, true, purposes, Rights(GrupoInclui, GrupoAltera, GrupoExclui), RespVisual,
                Rights(RespInclui, RespAltera, RespExclui));
        }
    }

    /// <summary>
    /// Whether the group lets two Professionals approve each other's time (ADR-0043 amendment "Leader and Member at once"): a
    /// time-entries group with two Professionals who are both Leader and Member, or with two Leaders when Leaders see each
    /// other and may change each other's time.
    /// </summary>
    internal static bool MutualApproval(WorkGroupData data, IEnumerable<(Guid Professional, WorkGroupRole Role)> members)
    {
        if (!data.Purposes.Contains(WorkGroupPurpose.TimeEntries))
        {
            return false;
        }

        var list = members.ToList();
        var leaders = list.Where(m => m.Role == WorkGroupRole.Leader).Select(m => m.Professional).ToHashSet();
        var both = list.Where(m => m.Role == WorkGroupRole.Member).Select(m => m.Professional).Count(leaders.Contains);
        return both >= 2 || (data.LeadersSeeLeaders && data.LeadersOverLeaders.Contains(WorkGroupRight.Change) && leaders.Count >= 2);
    }
}
