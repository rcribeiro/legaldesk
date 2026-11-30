using System.Globalization;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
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
internal sealed class WorkGroupsPreload(TimeExpenseDbContext db, IDataIssues dataIssues, TimeExpenseClock clock) : IPreloadStep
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
        // A legacy group with no purpose at all (every flag N, or only the archived ones): kept with none, so it grants nothing.
        new("work-group-no-purpose", "adr-0043"),
    ];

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

        var members = new Dictionary<string, List<(string Id, string ProfessionalId, string? Type)>>(StringComparer.Ordinal);
        await foreach (var row in context.Source.QueryAsync(
            $"SELECT m.id_grupotsprof, m.id_grupots, m.id_profissional, m.tipo FROM {schema}.cad_grupotsprofissional m ORDER BY m.id_grupots, m.id_grupotsprof", ct))
        {
            var groupId = Text(row["ID_GRUPOTS"])!;
            if (!members.TryGetValue(groupId, out var list))
            {
                members[groupId] = list = [];
            }

            list.Add((Text(row["ID_GRUPOTSPROF"])!, Text(row["ID_PROFISSIONAL"])!, Text(row["TIPO"])?.ToUpperInvariant()));
        }

        var professionals = await db.Professionals.AsNoTracking().Where(p => p.LegacySource == ProfessionalSource)
            .Select(p => new { p.LegacyId, p.Id }).ToDictionaryAsync(p => p.LegacyId!, p => p.Id, StringComparer.Ordinal, ct);
        var existing = await db.WorkGroups.Where(g => g.LegacySource == GroupSource).ToDictionaryAsync(g => g.LegacyId!, StringComparer.Ordinal, ct);
        var issues = new List<DataIssueInput>();
        var ids = new List<Guid>();
        var now = clock.Now;
        foreach (var legacy in legacyGroups)
        {
            var data = legacy.ToData();
            if (legacy.MemberRightsWithoutPurpose)
            {
                report.Warning("work-group-member-rights-purpose", legacy.Id);
            }

            if (data.Purposes.Count == 0)
            {
                report.Warning("work-group-no-purpose", legacy.Id);
            }

            var wanted = new List<(Guid, WorkGroupRole)>();
            var groupIssues = new List<(string Code, string LegacyId, string Value)>();
            foreach (var (memberId, professionalLegacyId, type) in members.GetValueOrDefault(legacy.Id) ?? [])
            {
                if (!professionals.TryGetValue(professionalLegacyId, out var professionalId))
                {
                    // The membership can't point at a Professional that doesn't exist: the group keeps the others, with a Data Issue.
                    groupIssues.Add((TimeExpenseDataIssues.WorkGroupUnknownProfessional, memberId, professionalLegacyId));
                    continue;
                }

                if (wanted.Any(w => w.Item1 == professionalId))
                {
                    // Twice in one group: the Leader row wins (it gives more), as LegalDesk 12 reads any R row as leading.
                    if (type == "R")
                    {
                        wanted.RemoveAll(w => w.Item1 == professionalId);
                        wanted.Add((professionalId, WorkGroupRole.Leader));
                    }

                    groupIssues.Add((TimeExpenseDataIssues.WorkGroupDuplicateMember, memberId, professionalLegacyId));
                    continue;
                }

                if (type is not ("R" or "I"))
                {
                    groupIssues.Add((TimeExpenseDataIssues.WorkGroupUnknownRole, memberId, type ?? ""));
                }

                wanted.Add((professionalId, type == "R" ? WorkGroupRole.Leader : WorkGroupRole.Member));
            }

            if (context.DryRun)
            {
                (existing.ContainsKey(legacy.Id) ? (Action)report.CountUpdated : report.CountCreated)();
                foreach (var (code, legacyId, _) in groupIssues)
                {
                    report.Issue(code, legacyId);
                }

                continue;
            }

            if (!existing.TryGetValue(legacy.Id, out var group))
            {
                group = WorkGroup.Create(data, Migration, now);
                group.SetLegacyKey(GroupSource, legacy.Id);
                group.SetMembers(wanted, Migration, now);
                db.WorkGroups.Add(group);
                db.WorkGroupChanges.Add(WorkGroupChange.Of(group.Id, "Pre-load: created from LegalDesk 12", Migration, now));
                report.CountCreated();
            }
            else
            {
                var before = State(group);
                group.Update(data with { Active = group.Active }, Migration, now); // LegalDesk 12 can only delete: the Tenant's active flag stays
                group.SetMembers(wanted, Migration, now);
                if (before != State(group))
                {
                    db.WorkGroupChanges.Add(WorkGroupChange.Of(group.Id, "Pre-load: updated from LegalDesk 12", Migration, now));
                }

                report.CountUpdated();
            }

            ids.Add(group.Id);
            foreach (var (code, legacyId, value) in groupIssues)
            {
                report.Issue(code, legacyId);
                issues.Add(new DataIssueInput(TimeExpenseDataIssues.WorkGroup, group.Id, code, legacyId, value));
            }
        }

        if (context.DryRun)
        {
            return;
        }

        await db.SaveChangesAsync(ct);
        await dataIssues.SyncMigrationIssuesAsync(TimeExpenseDataIssues.WorkGroup, ids, issues, ct);
        report.Totals["active"] = await db.WorkGroups.LongCountAsync(g => g.LegacySource == GroupSource && g.Active, ct);
    }

    /// <summary>Everything a run may change, to tell whether it changed anything (and so needs a history row).</summary>
    private static string State(WorkGroup group) =>
        $"{group.Name}|{string.Join(' ', group.Purposes.Order())}|{string.Join(' ', group.LeadersOverMembers.Order())}|{group.LeadersSeeLeaders}|" +
        $"{string.Join(' ', group.LeadersOverLeaders.Order())}|{string.Join(' ', group.Members.OrderBy(m => m.ProfessionalId).Select(m => $"{m.ProfessionalId}:{m.Role}"))}";

    private static string? Text(object? value) => value is null or DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim();

    private sealed record LegacyGroup(
        string Id, string Name, bool RespInclui, bool RespAltera, bool RespExclui, bool RespVisual, bool GrupoInclui, bool GrupoAltera, bool GrupoExclui,
        bool Timesheet, bool Despesa, bool Agenda, bool Ferias, bool Rh, bool Prazo, bool Equipe)
    {
        public static LegacyGroup Of(IReadOnlyDictionary<string, object?> row)
        {
            bool Flag(string column) => string.Equals(Text(row[column]), "S", StringComparison.OrdinalIgnoreCase);
            var name = Text(row["NOME"]) ?? "";
            return new(Text(row["ID_GRUPOTS"])!, name.Length > WorkGroup.NameMaxLength ? name[..WorkGroup.NameMaxLength] : name,
                Flag("RESP_INCLUI"), Flag("RESP_ALTERA"), Flag("RESP_EXCLUI"), Flag("RESP_VISUAL"), Flag("GRUPO_INCLUI"), Flag("GRUPO_ALTERA"), Flag("GRUPO_EXCLUI"),
                Flag("GRUPO_TIMESHEET"), Flag("GRUPO_DESPESA"), Flag("GRUPO_AGENDA"), Flag("GRUPO_AGEND_FERIAS"), Flag("RH"), Flag("CONTROLE_PRAZO"), Flag("EQUIPE_JURIDICA"));
        }

        /// <summary>Rights over members on, but neither the time-entries nor the expenses purpose: LegalDesk 12 applied them anyway.</summary>
        public bool MemberRightsWithoutPurpose => (GrupoInclui || GrupoAltera || GrupoExclui) && !Timesheet && !Despesa;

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
}
