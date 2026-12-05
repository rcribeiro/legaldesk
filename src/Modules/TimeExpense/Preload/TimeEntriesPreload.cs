using System.Globalization;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Application;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.TimeExpense.Preload;

/// <summary>
/// Pre-load of Activity Types and Time Entries from LegalDesk 12 (docs/specs/time-entries.md, "Pre-load"). Runs after the
/// Professionals step. A firm has hundreds of thousands to millions of entries, so they are streamed and written in batches:
/// each batch is matched by legacy key, saved, its Data Issues synchronised and the change tracker cleared, so memory stays
/// flat. Reports carry codes and legacy IDs only, never narratives (ADR-0025).
/// </summary>
internal sealed class TimeEntriesPreload(
    TimeExpenseDbContext db, TimeExpenseClock clock, IDataIssues dataIssues, IMatterDirectory matters, IPlatformPrebillItems prebillItems) : IPreloadStep
{
    /// <summary>Rows per batch: at most 1,000 legacy keys per lookup, as Oracle's IN lists allow.</summary>
    internal const int BatchSize = 1000;

    private const string Actor = "migration";
    private const string ActivityTypeSource = "ldesk.cad_tipoatividade";
    private const string TimeEntrySource = "ldesk.fat_timesheet";
    private const string ProfessionalSource = "ldesk.cad_profissional";
    private const string RejectionReasonSource = "ldesk.cad_motivo_reprovacao";

    public string Name => "time-expense.time-entries";

    /// <summary>After the Professionals step (order 200): every entry's Professionals must exist.</summary>
    public int Order => 300;

    /// <summary>Every LegalDesk 12 column this step reads (docs/specs/time-entries.md); the rest is archived only.</summary>
    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        .. Columns("CAD_TIPOATIVIDADE", "ID_TIPOATIVIDADE", "DESCRICAO", "ATIVO", "DESCRICAO_PADRAO", "ZERA_TEMPO_REVISADO", "PARTICIPACAO_CLI"),
        .. Columns("FAT_TIMESHEET", "ID_TIMESHEET", "ID_CASO", "DATA", "ID_PROFISSIONAL_TRAB", "ID_PROFISSIONAL_REV", "ID_TIPOATIVIDADE",
            "HORA_TRABALHADA", "HORA_REVISADA", "HORA_PRODUTIVA", "DESCRICAO", "OBSERVACAO", "COBRAVEL", "SITUACAO", "REVISAO_FATURAMENTO", "ID_PREFATURA", "ID_REVISAO_FIXO",
            "FLUXO_APROVACAO", "MOTIVO_REPROVACAO", "ID_PROFISSIONAL_REPROVACAO", "DATA_REPROVACAO", "DATA_REENVIO_REVISAO", "JUSTIFICATIVA_PROFISSIONAL",
            "SITUACAO_JUSTIFICATIVA", "DATA_ALTERACAO", "USUARIO_INCLUSAO"),
        .. Columns("CAD_MOTIVO_REPROVACAO", "ID_MOTIVO_REPROVACAO", "DESCRICAO", "ATIVO"),
        .. Columns("FAT_TIMESHEET_FLUXO_APROV", "ID_TIMESHEET", "ID_MOTIVO_REPROVACAO"),
    ];

    /// <summary>
    /// Time Approval's Intentional Divergences (docs/specs/timesheet-policies.md, "Pre-load"): approval is never Cut-off checked,
    /// self-approval needs a Permission, the Grace Window applies with the monthly close too (reported by the Cut-off step), and
    /// a rejection the worker answered with a justification is Pending again, with that response (no separate decision on it).
    /// </summary>
    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("approval-not-cutoff", "adr-0042"),
        new("self-approval", "adr-0042"),
        new("justified-rejection-pending", "adr-0042"),
        new("billable-time-explicit", "adr-0053"),
        new("approval-route-unknown", "adr-0053"),
        new("entry-owned-by-platform", "spec:prebill-emission"),
    ];

    /// <summary>
    /// A re-run found the legacy row changed for an entry the platform owns, one of our Pre-bills holds or our Invoices billed
    /// (<see cref="OwnedAsync"/>): the entry keeps the platform's state, and the legacy change is reported by its legacy id only.
    /// </summary>
    internal const string PlatformOwnedEntry = "entry-owned-by-platform";

    /// <summary>
    /// The legacy tables of time entries and Activity Types, archived with every column (ADR-0030;
    /// docs/legacy/professionals-time-mapping.md): shared entries, rejection reasons and their catalogue, day pending items,
    /// values per payor, cut-off exceptions and one-off unblocks, timers, favourite Matters, Activity Type names per language
    /// and practice areas, and the SISJURI v11 counterparts. The cut-off log stays out (a log). Pre-bill links, hours balances
    /// and per-Matter activity exceptions belong to Billing.
    /// </summary>
    public IReadOnlyCollection<string> ArchivedTables { get; } =
    [
        "FAT_TIMESHEETVINCULADO", "FAT_TIMESHEET_FLUXO_APROV", "CAD_MOTIVO_REPROVACAO", "FAT_TIMESHEET_PENDENCIA", "FAT_TIMESHEET_PAGADOR",
        "FAT_EXCECAO_CORTE_TIMESHEET", "SIS_TSMONITOR_DESBLOQUEIO", "SIS_CRONOMETRO", "FAT_CASO_FAVORITO",
        "CAD_IDIOMA_ATIVIDADE", "CAD_AREA_ATIVIDADE",
        "CAD_AGENDAMENTO_FERIAS", // vacation requests: archived; approved ones still to fill become Scheduled Vacations in a later step
        "RCR.TIME_SHEET", "RCR.ATIVIDADE",
    ];

    private static IEnumerable<string> Columns(string table, params string[] columns) => columns.Select(c => $"{table}.{c}");

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        db.SuppressOutbox = true; // Billing's Parity Run values every migrated entry (ADR-0041 §7)
        var s = context.Source.Schema;
        var activityTypes = await LoadActivityTypesAsync(context, s, ct);
        var reasons = await LoadRejectionReasonsAsync(context, s, ct);
        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
        }

        // Professionals are few (thousands) and migrated by the previous step: one map for the whole run.
        var known = await db.Professionals.AsNoTracking().Where(p => p.LegacySource == ProfessionalSource)
            .Select(p => new { p.LegacyId, p.Id, p.Login, p.Initials }).ToListAsync(ct);
        var professionals = known.ToDictionary(p => p.LegacyId!, p => p.Id, StringComparer.Ordinal);
        // Who rejected, as this platform names a User: the reviewer's sign-in; without one, ldesk:<legacy id> (see Approval).
        var reviewers = known.Where(p => p.Login is not null).ToDictionary(p => p.LegacyId!, p => p.Login!, StringComparer.Ordinal);
        db.ChangeTracker.Clear();

        var report = context.Report.For("time-entry");
        var legacyMinutes = 0m;
        var legacyBillableMinutes = 0m;
        var legacyProductiveMinutes = 0m;
        // The entries the platform owns, from every batch (≤ the Tenant's pre-billed and platform-billed entries, 16 B each and
        // the set's overhead), so the rejection-reason pass leaves theirs alone too.
        var owned = new HashSet<Guid>();
        var batch = new List<Row>(BatchSize);
        await foreach (var values in context.Source.QueryAsync($"""
            SELECT t.id_timesheet, t.id_caso, TO_CHAR(t.data, 'YYYY-MM-DD') AS dia, t.id_profissional_trab, t.id_profissional_rev,
                   t.id_tipoatividade, t.hora_trabalhada, t.hora_revisada, t.hora_produtiva, t.descricao, t.observacao, t.cobravel, t.situacao, t.revisao_faturamento,
                   t.id_prefatura, t.id_revisao_fixo, t.fluxo_aprovacao, t.motivo_reprovacao, t.id_profissional_reprovacao,
                   TO_CHAR(t.data_reprovacao, 'YYYY-MM-DD"T"HH24:MI:SS.FF3TZH:TZM') AS reprovado_em,
                   TO_CHAR(t.data_reenvio_revisao, 'YYYY-MM-DD"T"HH24:MI:SS.FF3TZH:TZM') AS reenviado_em, t.justificativa_profissional,
                   t.situacao_justificativa, TO_CHAR(t.data_alteracao, 'YYYY-MM-DD"T"HH24:MI:SS.FF3TZH:TZM') AS alterado_em, t.usuario_inclusao,
                   c.id_caso AS caso_legado, pt.id_profissional AS trab_legado, pr.id_profissional AS rev_legado,
                   pf.codigo AS prefatura_codigo, pf.situacao AS prefatura_situacao
            FROM {s}.fat_timesheet t
            LEFT JOIN {s}.cad_caso c ON c.id_caso = t.id_caso
            LEFT JOIN {s}.fat_prefatura pf ON pf.id_prefatura = t.id_prefatura
            LEFT JOIN {s}.cad_profissional pt ON pt.id_profissional = t.id_profissional_trab
            LEFT JOIN {s}.cad_profissional pr ON pr.id_profissional = t.id_profissional_rev
            ORDER BY t.id_timesheet
            """, ct))
        {
            var row = new Row(values);
            legacyMinutes += row.Decimal("HORA_TRABALHADA") ?? 0m;
            legacyBillableMinutes += row.Decimal("HORA_REVISADA") ?? row.Decimal("HORA_TRABALHADA") ?? 0m;
            legacyProductiveMinutes += row.Decimal("HORA_PRODUTIVA") ?? row.Decimal("HORA_TRABALHADA") ?? 0m;
            batch.Add(row);
            if (batch.Count == BatchSize)
            {
                await LoadBatchAsync(context, report, batch, professionals, reviewers, activityTypes, owned, ct);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await LoadBatchAsync(context, report, batch, professionals, reviewers, activityTypes, owned, ct);
        }

        if (_reviewed)
        {
            // LegalDesk 12 reviewed time, so its Tenant meets the new rules: approval is not Cut-off checked (ADR-0042 §3).
            report.Warning("approval-not-cutoff", "FAT_TIMESHEET.FLUXO_APROVACAO");
        }

        if (_approvedReviewed)
        {
            // LegalDesk 12 has one status for both screens: an Approved entry is Approved and Reviewed here, exactly as frozen as
            // it was (LancamentoRevisado.cs:57-87; docs/specs/time-review-by-matter.md §6, ADR-0053 §10).
            report.Warning("approval-route-unknown", "FAT_TIMESHEET.FLUXO_APROVACAO");
        }

        if (_billableSet)
        {
            // A reviewer revised time in LegalDesk 12: here a revised time stays set even if typed equal to the worked time later
            // (LegalDesk 12 resumes following it, TimesheetHoraRevisada.cs:88-95; docs/specs/time-review-by-matter.md §6).
            report.Warning("billable-time-explicit", "FAT_TIMESHEET.HORA_REVISADA");
        }

        await LoadEntryReasonsAsync(context, s, reasons, owned, ct);

        report.Totals["legacyMinutes"] = (long)Math.Ceiling(legacyMinutes);
        report.Totals["legacyBillableMinutes"] = (long)Math.Ceiling(legacyBillableMinutes);
        report.Totals["legacyProductiveMinutes"] = (long)Math.Ceiling(legacyProductiveMinutes);
        report.Totals["productiveAboveWorked"] = _productiveAboveWorked; // also in a Readiness Scan (dry run)
        report.Totals["billableZeroWithWork"] = _billedNothing; // also in a Readiness Scan (dry run)
        if (!context.DryRun)
        {
            await TotalsAsync(report, ct);
        }
    }

    private async Task<Dictionary<string, Guid>> LoadActivityTypesAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var report = context.Report.For("activity-type");
        var existing = await db.ActivityTypes.Where(t => t.LegacySource == ActivityTypeSource).ToDictionaryAsync(t => t.LegacyId!, ct);
        var result = new Dictionary<string, Guid>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync($"SELECT a.id_tipoatividade, a.descricao, a.ativo, a.descricao_padrao, a.zera_tempo_revisado, a.participacao_cli FROM {s}.cad_tipoatividade a ORDER BY a.id_tipoatividade", ct))
        {
            var row = new Row(values);
            report.CountRead();
            var legacyId = row.Text("ID_TIPOATIVIDADE")!;
            // DESCRICAO is NOT NULL VARCHAR2(100) in LegalDesk 12, as long as the name here.
            var data = new ActivityTypeData(row.Text("DESCRICAO") ?? legacyId[..Math.Min(legacyId.Length, ActivityType.NameMaxLength)], row.Text("ATIVO") != "N",
                row.Text("DESCRICAO_PADRAO"), // the Default Narrative (docs/specs/timesheet-productivity.md §3.5); per-language texts stay archived
                row.Text("ZERA_TEMPO_REVISADO") == "S", // zeroes Billable Time when given on a Pre-bill (prebill-review.md §3.4)
                                                        // LegalDesk 12's "participação do cliente" (NOT NULL, default 'S'): only 'S' keeps the type's lines out of Edit Total,
                                                        // as AlteraValorCaso reads it (prebill-review.md §3.5 rule 1, §6).
                row.Text("PARTICIPACAO_CLI") == "S");
            if (existing.TryGetValue(legacyId, out var type))
            {
                type.Update(data, Actor, clock.Now);
                report.CountUpdated();
            }
            else
            {
                type = ActivityType.Create(data, Actor, clock.Now);
                type.SetLegacyKey(ActivityTypeSource, legacyId);
                db.ActivityTypes.Add(type);
                report.CountCreated();
            }

            result[legacyId] = type.Id;
        }

        return result;
    }

    /// <summary>Whether any legacy entry was approved or rejected (the Tenant used LegalDesk 12's review).</summary>
    private bool _reviewed;

    /// <summary>An Approved legacy entry was found: migrated Approved and Reviewed (warning <c>approval-route-unknown</c>).</summary>
    private bool _approvedReviewed;

    /// <summary>Rejection Reasons (<c>CAD_MOTIVO_REPROVACAO</c>), matched by legacy key; legacy id → id here.</summary>
    private async Task<Dictionary<string, Guid>> LoadRejectionReasonsAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var report = context.Report.For("rejection-reason");
        var existing = context.DryRun
            ? new Dictionary<string, RejectionReason>(StringComparer.Ordinal)
            : await db.RejectionReasons.Where(r => r.LegacySource == RejectionReasonSource).ToDictionaryAsync(r => r.LegacyId!, StringComparer.Ordinal, ct);
        var result = new Dictionary<string, Guid>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync(
            $"SELECT r.id_motivo_reprovacao, r.descricao, r.ativo FROM {s}.cad_motivo_reprovacao r ORDER BY r.id_motivo_reprovacao", ct))
        {
            var row = new Row(values);
            report.CountRead();
            var legacyId = row.Text("ID_MOTIVO_REPROVACAO")!;
            // DESCRICAO is NOT NULL VARCHAR2(200) in LegalDesk 12, as long as the name here.
            var name = row.Text("DESCRICAO") ?? legacyId[..Math.Min(legacyId.Length, RejectionReason.NameMaxLength)];
            var active = row.Text("ATIVO") != "N";
            if (existing.TryGetValue(legacyId, out var reason))
            {
                if (reason.Name != name || reason.Active != active)
                {
                    reason.Update(name, active, Actor, clock.Now);
                }

                report.CountUpdated();
            }
            else
            {
                reason = RejectionReason.Create(name, active, Actor, clock.Now);
                reason.SetLegacyKey(RejectionReasonSource, legacyId);
                if (!context.DryRun)
                {
                    db.RejectionReasons.Add(reason);
                }

                report.CountCreated();
            }

            result[legacyId] = reason.Id;
        }

        return result;
    }

    /// <summary>
    /// The current reasons of rejected entries (<c>FAT_TIMESHEET_FLUXO_APROV</c>), streamed in key order and written per batch:
    /// each batch's entries get exactly the legacy reasons (the entry pass cleared every migrated entry's reasons first).
    /// </summary>
    private async Task LoadEntryReasonsAsync(PreloadContext context, string s, Dictionary<string, Guid> reasons, HashSet<Guid> owned, CancellationToken ct)
    {
        var report = context.Report.For("time-entry-rejection-reason");
        var batch = new List<(string Entry, string Reason)>(BatchSize);
        async Task FlushAsync()
        {
            if (context.DryRun)
            {
                report.AddCreated(batch.Count);
                batch.Clear();
                return;
            }

            var keys = batch.Select(b => b.Entry).Distinct().ToList();
            var entries = new Dictionary<string, Guid>(StringComparer.Ordinal);
            foreach (var chunk in keys.Chunk(500))
            {
                foreach (var e in await db.TimeEntries.AsNoTracking().Where(e => e.LegacySource == TimeEntrySource && chunk.Contains(e.LegacyId!))
                    .Select(e => new { e.LegacyId, e.Id }).ToListAsync(ct))
                {
                    // An entry the platform owns kept its reasons (its batch didn't clear them): none are written again.
                    if (!owned.Contains(e.Id))
                    {
                        entries[e.LegacyId!] = e.Id;
                    }
                }
            }

            foreach (var (entry, reason) in batch.Distinct())
            {
                // An entry its own pass left out already has its problem; a reason LegalDesk 12's foreign key guarantees.
                if (entries.TryGetValue(entry, out var entryId) && reasons.TryGetValue(reason, out var reasonId))
                {
                    db.TimeEntryRejectionReasons.Add(TimeEntryRejectionReason.Of(entryId, reasonId));
                    report.CountCreated();
                }
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            batch.Clear();
        }

        await foreach (var values in context.Source.QueryAsync($"""
            SELECT DISTINCT f.id_timesheet, f.id_motivo_reprovacao
            FROM {s}.fat_timesheet_fluxo_aprov f
            JOIN {s}.fat_timesheet x ON x.id_timesheet = f.id_timesheet
            WHERE x.fluxo_aprovacao = 'R'
            ORDER BY f.id_timesheet, f.id_motivo_reprovacao
            """, ct))
        {
            var row = new Row(values);
            report.CountRead();
            batch.Add((row.Text("ID_TIMESHEET")!, row.Text("ID_MOTIVO_REPROVACAO")!));
            if (batch.Count == BatchSize)
            {
                await FlushAsync();
            }
        }

        if (batch.Count > 0)
        {
            await FlushAsync();
        }
    }

    private async Task LoadBatchAsync(
        PreloadContext context, EntityReport report, List<Row> rows, Dictionary<string, Guid> professionals, Dictionary<string, string> reviewers,
        Dictionary<string, Guid> activityTypes, HashSet<Guid> ownedSoFar, CancellationToken ct)
    {
        var keys = rows.Select(r => r.Text("ID_TIMESHEET")!).ToList();
        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, rows.Select(r => r.Text("ID_CASO")).OfType<string>().ToList(), ct);
        var existing = new Dictionary<string, TimeEntry>(StringComparer.Ordinal);
        if (!context.DryRun)
        {
            foreach (var chunk in keys.Chunk(500))
            {
                foreach (var entry in await db.TimeEntries.Where(e => e.LegacySource == TimeEntrySource && chunk.Contains(e.LegacyId!)).ToListAsync(ct))
                {
                    existing[entry.LegacyId!] = entry;
                }
            }
        }

        // Entries the platform owns stay as the platform has them (#331 review; as #323 does for instalments): no field, approval,
        // rejection reason or Data Issue of theirs changes on a re-run. Checked again inside the batch's transaction (below).
        var owned = new HashSet<Guid>(await OwnedAsync(existing.Values, ct));
        var issues = new List<DataIssueInput>();
        var migrated = new List<Guid>();
        foreach (var row in rows)
        {
            report.CountRead();
            var legacyId = row.Text("ID_TIMESHEET")!;

            // Every reference is NOT NULL with a foreign key in LegalDesk 12. A missing one means the referenced Matter or
            // Professional was refused by its own step (already a blocking problem) or a damaged copy: the row can't exist here
            // (ADR-0031 consequences), and a placeholder Matter or Professional would invent billing data. In a dry run nothing
            // was written by the earlier steps, so only a reference missing in the legacy database itself counts.
            var problem = Missing(context, row, matterIds, professionals, activityTypes);
            if (problem is not null)
            {
                report.Problem(problem, legacyId);
                continue;
            }

            if (row.Date("DIA") is not { } workedOn)
            {
                report.Problem("missing-date", legacyId); // DATA is NOT NULL: a damaged copy
                continue;
            }

            if (context.DryRun)
            {
                report.CountCreated();
                var dryFindings = Findings(row, out _, out _, out _, out _, out var dryStatus);
                foreach (var code in dryFindings)
                {
                    report.Issue(code.Code, legacyId);
                }

                if (LegacyPrebill(row, dryStatus) is { } dryPrebill)
                {
                    report.Issue(dryPrebill.Code, legacyId);
                }

                Approval(row, legacyId, report, reviewers, out _);
                continue;
            }

            var found = Findings(row, out var minutes, out var billableMinutes, out var productiveMinutes, out var narrative, out var status);
            var approval = Approval(row, legacyId, report, reviewers, out var approvalIssue);
            if (approvalIssue is { } unknown)
            {
                found.Add(unknown);
            }

            var worker = professionals[row.Text("ID_PROFISSIONAL_TRAB")!];
            var data = new TimeEntryData(worker, matterIds[row.Text("ID_CASO")!], activityTypes[row.Text("ID_TIPOATIVIDADE")!], workedOn, minutes, narrative,
                row.Text("OBSERVACAO"), row.Text("COBRAVEL") != "N");
            var billedAs = professionals[row.Text("ID_PROFISSIONAL_REV")!];
            var reviewed = row.Text("REVISAO_FATURAMENTO") == "S";
            // An open legacy pre-bill is not migrated (ADR-0055 §6): its entries are Unbilled and not on a Pre-bill, with a Data
            // Issue naming it, so the first batch bills them again. The fixed-fee review lock stays (docs/specs/prebill-emission.md §6.3).
            var onPreBill = row.Text("ID_REVISAO_FIXO") is not null;
            if (LegacyPrebill(row, status) is { } prebill)
            {
                found.Add((prebill.Code, prebill.Value));
                onPreBill |= prebill.Locked;
            }

            var fingerprint = Fingerprint(data, billedAs, status, reviewed, onPreBill, billableMinutes, productiveMinutes, approval);
            if (existing.TryGetValue(legacyId, out var entry) && owned.Contains(entry.Id))
            {
                // The legacy row against what the last run applied, never against the entry: a Pre-bill review edit here is no
                // change in the legacy. An entry loaded before fingerprints existed has none and reports nothing. Counted as updated
                // (the instalments' precedent), so the step's reconciliation balances. The literal code is what the catalogue test reads.
                if (entry.LegacyFingerprint is { } applied && applied != fingerprint)
                {
                    report.Warning("entry-owned-by-platform", legacyId);
                }

                report.Count(PlatformOwnedEntry);
                report.CountUpdated();
                continue;
            }

            if (entry is not null)
            {
                if (!Same(entry, data, billedAs, status, reviewed, onPreBill, billableMinutes, productiveMinutes, approval.Status == ApprovalStatus.Approved))
                {
                    entry.ApplyLegacy(data, billedAs, status, reviewed, onPreBill, clock.Now, billableMinutes, approval.Status == ApprovalStatus.Approved, productiveMinutes);
                }

                if (!SameApproval(entry, approval))
                {
                    entry.ApplyLegacyApproval(approval.Status, approval.RejectedBy, approval.RejectedAt, approval.Note, approval.ResubmittedAt, approval.Response);
                }

                entry.SetLegacyRecorder(row.Text("USUARIO_INCLUSAO"));
                if (entry.LegacyFingerprint != fingerprint)
                {
                    entry.SetLegacyFingerprint(fingerprint);
                }

                report.CountUpdated();
            }
            else
            {
                entry = TimeEntry.FromLegacy(TimeEntrySource, legacyId, clock.Now);
                entry.SetLegacyRecorder(row.Text("USUARIO_INCLUSAO"));
                entry.ApplyLegacy(data, billedAs, status, reviewed, onPreBill, clock.Now, billableMinutes, approval.Status == ApprovalStatus.Approved, productiveMinutes);
                entry.ApplyLegacyApproval(approval.Status, approval.RejectedBy, approval.RejectedAt, approval.Note, approval.ResubmittedAt, approval.Response);
                entry.SetLegacyFingerprint(fingerprint);
                db.TimeEntries.Add(entry);
                report.CountCreated();
            }

            migrated.Add(entry.Id);
            foreach (var (code, value) in found)
            {
                report.Issue(code, legacyId);
                issues.Add(new DataIssueInput(TimeExpenseDataIssues.TimeEntry, entry.Id, code, legacyId, value));
            }
        }

        if (!context.DryRun)
        {
            // The current rejection reasons follow the legacy rows: cleared here, in the batch's transaction, and written again
            // by LoadEntryReasonsAsync, never for an entry the platform owns.
            await using (var transaction = await db.Database.BeginTransactionAsync(ct))
            {
                // The reasons' delete is the one write the entry's Version doesn't guard. So the entries that have reasons (read by
                // the reasons' primary key, 500 a statement) are locked and their ownership read again: one a Pre-bill took since
                // the first read is left alone (its pending writes dropped, its reasons and Data Issues untouched), and no link can
                // commit before this batch does, since linking writes the same rows. An entry without reasons takes no lock: a link
                // committed in between fails the save on its Version. A failed save fails the run, which the operator runs again
                // (ADR-0017); nothing retries by itself.
                var withReasons = await WithReasonsAsync(existing.Values.Where(e => !owned.Contains(e.Id)).Select(e => e.Id).ToList(), ct);
                if (withReasons.Count > 0)
                {
                    await LockAsync(withReasons, ct);
                    foreach (var taken in await OwnedNowAsync(withReasons, ct))
                    {
                        owned.Add(taken);
                        db.Entry(existing.Values.First(e => e.Id == taken)).State = EntityState.Detached;
                        migrated.Remove(taken);
                        issues.RemoveAll(i => i.RecordId == taken);
                    }

                    var cleared = withReasons.Where(id => !owned.Contains(id)).ToList();
                    if (cleared.Count > 0)
                    {
                        await db.TimeEntryRejectionReasons.WhereIn(r => r.TimeEntryId, cleared).ExecuteDeleteAsync(ct);
                    }
                }

                ownedSoFar.UnionWith(owned);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }

            // Data Issues for the Tenant (ADR-0028), per batch: issues no longer raised for these entries were fixed in the legacy.
            await dataIssues.SyncMigrationIssuesAsync(TimeExpenseDataIssues.TimeEntry, migrated, issues, ct);
            db.ChangeTracker.Clear();
        }

        context.Progress($"time-entry: {report.Read} read");
    }

    /// <summary>
    /// Of these existing entries, those the platform owns: billed by our Invoices (<see cref="TimeEntry.InvoiceRef"/>), or on one of our
    /// Pre-bills. <c>OnPreBill</c> alone can't tell ours from a legacy pre-bill's, so Billing is asked about those (one indexed query
    /// per 500, only for entries with the flag).
    /// </summary>
    private async Task<IReadOnlySet<Guid>> OwnedAsync(IEnumerable<TimeEntry> entries, CancellationToken ct)
    {
        var owned = new HashSet<Guid>();
        var onPrebill = new List<Guid>();
        foreach (var e in entries)
        {
            if (e.InvoiceRef is not null)
            {
                owned.Add(e.Id);
            }
            else if (e.OnPreBill)
            {
                onPrebill.Add(e.Id);
            }
        }

        if (onPrebill.Count > 0)
        {
            owned.UnionWith(await prebillItems.HeldAsync(onPrebill, ct));
        }

        return owned;
    }

    /// <summary>Of these entries, those with rejection reasons, in id order: the reasons' primary key, 500 ids a statement.</summary>
    private async Task<IReadOnlyList<Guid>> WithReasonsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var found = new HashSet<Guid>();
        foreach (var chunk in ids.Chunk(500))
        {
            found.UnionWith(await db.TimeEntryRejectionReasons.AsNoTracking().Where(r => chunk.Contains(r.TimeEntryId)).Select(r => r.TimeEntryId).Distinct().ToListAsync(ct));
        }

        return found.Order().ToList();
    }

    /// <summary>
    /// The entries' row locks until the batch commits: a no-op UPDATE of their Version, the same on PostgreSQL and Oracle (the
    /// <c>TimerService.LockAsync</c> pattern), in id order, 500 a statement. Linking an entry to a Pre-bill updates the same row, so it
    /// waits for this batch.
    /// </summary>
    private async Task LockAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        foreach (var chunk in ids.Chunk(500))
        {
            await db.TimeEntries.Where(e => chunk.Contains(e.Id)).ExecuteUpdateAsync(u => u.SetProperty(e => e.Version, e => e.Version), ct);
        }
    }

    /// <summary>
    /// Of these entries, those the platform owns as the database has them now (not the batch's tracked copies): one query for the
    /// entries flagged billed or on a pre-bill, then Billing for the flagged ones.
    /// </summary>
    private async Task<IReadOnlySet<Guid>> OwnedNowAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var owned = new HashSet<Guid>();
        var onPrebill = new List<Guid>();
        foreach (var chunk in ids.Chunk(500))
        {
            foreach (var e in await db.TimeEntries.AsNoTracking().Where(e => chunk.Contains(e.Id) && (e.OnPreBill || e.InvoiceRef != null))
                .Select(e => new { e.Id, Billed = e.InvoiceRef != null }).ToListAsync(ct))
            {
                if (e.Billed)
                {
                    owned.Add(e.Id);
                }
                else
                {
                    onPrebill.Add(e.Id);
                }
            }
        }

        if (onPrebill.Count > 0)
        {
            owned.UnionWith(await prebillItems.HeldAsync(onPrebill, ct));
        }

        return owned;
    }

    /// <summary>
    /// A fingerprint of the legacy row's facts as the Pre-load applies them (<see cref="TimeEntry.LegacyFingerprint"/>): the first
    /// <see cref="TimeEntry.LegacyFingerprintLength"/> hex characters of the SHA-256 of the values, invariant, separated by U+001F.
    /// </summary>
    private static string Fingerprint(
        TimeEntryData d, Guid billedAs, BillingStatus status, bool reviewed, bool onPreBill, int? billableMinutes, int? productiveMinutes, LegacyApproval a)
    {
        var text = string.Join('\u001f', [
            d.ProfessionalId.ToString(), d.MatterId.ToString(), d.ActivityTypeId.ToString(), d.WorkedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            d.Minutes.ToString(CultureInfo.InvariantCulture), d.Narrative ?? "", d.Note ?? "", d.Billable ? "1" : "0", billedAs.ToString(), status.ToString(),
            reviewed ? "1" : "0", onPreBill ? "1" : "0", billableMinutes?.ToString(CultureInfo.InvariantCulture) ?? "", productiveMinutes?.ToString(CultureInfo.InvariantCulture) ?? "",
            a.Status.ToString(), a.RejectedBy ?? "", a.RejectedAt?.ToString("O", CultureInfo.InvariantCulture) ?? "", a.Note ?? "",
            a.ResubmittedAt?.ToString("O", CultureInfo.InvariantCulture) ?? "", a.Response ?? "",
        ]);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..TimeEntry.LegacyFingerprintLength];
    }

    private static string? Missing(
        PreloadContext context, Row row, IReadOnlyDictionary<string, Guid> matterIds, Dictionary<string, Guid> professionals, Dictionary<string, Guid> activityTypes)
    {
        bool Known(string column, string legacyColumn, IReadOnlyDictionary<string, Guid> map) =>
            context.DryRun ? row.Text(legacyColumn) is not null : row.Text(column) is { } id && map.ContainsKey(id);

        if (!Known("ID_CASO", "CASO_LEGADO", matterIds))
        {
            return "matter-not-migrated";
        }

        if (!Known("ID_PROFISSIONAL_TRAB", "TRAB_LEGADO", professionals))
        {
            return "professional-not-migrated";
        }

        if (!Known("ID_PROFISSIONAL_REV", "REV_LEGADO", professionals))
        {
            return "billed-as-professional-not-migrated";
        }

        return row.Text("ID_TIPOATIVIDADE") is { } type && activityTypes.ContainsKey(type) ? null : "activity-type-not-migrated";
    }

    /// <summary>
    /// The values as this platform keeps them, and the Data Issues for the ones that had to be repaired. Legacy minutes are
    /// kept as they are (not rounded to the billing increment), only made whole and kept within one day. The revised time
    /// (<c>HORA_REVISADA</c>) becomes the Billable Time: null (follows the worked time) when equal to <c>HORA_TRABALHADA</c>
    /// as legacy decimals, otherwise repaired the same way (docs/specs/time-review-by-matter.md §6). The productive time
    /// (<c>HORA_PRODUTIVA</c>) becomes the Productive Time by the same rule (docs/specs/time-entries.md, amendment 2026-12-02); one
    /// above the worked time is kept, with a Data Issue.
    /// </summary>
    private List<(string Code, string? Value)> Findings(
        Row row, out int minutes, out int? billableMinutes, out int? productiveMinutes, out string narrative, out BillingStatus status)
    {
        var found = new List<(string Code, string? Value)>();
        var legacy = row.Decimal("HORA_TRABALHADA") ?? 0m;
        var text = legacy.ToString(CultureInfo.InvariantCulture);
        var whole = Math.Ceiling(legacy); // the legacy rounds time up, never down (RN-200)
        if (whole != legacy)
        {
            found.Add((TimeExpenseDataIssues.FractionalMinutes, text));
        }

        if (whole <= 0)
        {
            found.Add((TimeExpenseDataIssues.ZeroDuration, text));
            whole = 0;
        }
        else if (whole > TimeEntryRules.MinutesPerDay)
        {
            found.Add((TimeExpenseDataIssues.DurationOver24h, text));
            whole = TimeEntryRules.MinutesPerDay;
        }

        minutes = (int)whole;
        billableMinutes = null;
        if (row.Decimal("HORA_REVISADA") is { } revised && revised != legacy)
        {
            if (revised == 0m && legacy > 0m)
            {
                _billedNothing++; // bills nothing: counted for the Readiness Scan, so the firm can confirm it before the Cutover
            }

            billableMinutes = WholeBillableMinutes(revised, found);
            _billableSet = true;
        }

        productiveMinutes = null;
        // Compared as whole minutes after the same repair as the worked time: 30.5 worked and 31 productive is the same time.
        if (row.Decimal("HORA_PRODUTIVA") is { } productive && Math.Clamp(Math.Ceiling(productive), 0m, TimeEntryRules.MinutesPerDay) != minutes)
        {
            productiveMinutes = WholeMinutes(productive, found, TimeExpenseDataIssues.FractionalProductiveMinutes, TimeExpenseDataIssues.ProductiveMinutesOutOfRange);
            if (productiveMinutes > minutes)
            {
                // LegalDesk 12 with VALIDA_TEMPO_PRODUTIVO = N (its default, Dados Oficiais.sql:7085) accepted it; kept, and flagged.
                found.Add((TimeExpenseDataIssues.ProductiveAboveWorked, productive.ToString(CultureInfo.InvariantCulture)));
                _productiveAboveWorked++;
            }
        }

        narrative = row.Text("DESCRICAO") ?? "";
        if (narrative.Length == 0)
        {
            found.Add((TimeExpenseDataIssues.NarrativeMissing, null));
        }
        else if (narrative.Length > TimeEntry.NarrativeMaxLength)
        {
            found.Add((TimeExpenseDataIssues.NarrativeTooLong, null)); // the text itself is the Tenant's; never copied into the issue
            narrative = narrative[..TimeEntry.NarrativeMaxLength];
        }

        switch (row.Text("SITUACAO"))
        {
            case "P":
                status = BillingStatus.Unbilled;
                break;
            case "F":
                status = BillingStatus.Billed;
                break;
            case "W":
                status = BillingStatus.WrittenOff;
                break;
            default:
                found.Add((TimeExpenseDataIssues.UnknownBillingStatus, row.Text("SITUACAO")));
                status = BillingStatus.Billed; // locked: never edit an entry whose billing state is unknown
                break;
        }

        return found;
    }

    /// <summary>Whether any legacy entry had a revised time other than its worked time (a reviewer changed what is billed).</summary>
    private bool _billableSet;

    /// <summary>Legacy entries with worked time whose revised time is zero: they migrate billing nothing.</summary>
    private long _billedNothing;

    /// <summary>
    /// A legacy revised time as whole minutes: a fraction rounded up (never re-rounded to the increment), below 0 kept as 0 and
    /// over 24 hours as 24 hours, each repair a Data Issue with the legacy value.
    /// </summary>
    private static int WholeBillableMinutes(decimal revised, List<(string Code, string? Value)> found) =>
        WholeMinutes(revised, found, TimeExpenseDataIssues.FractionalBillableMinutes, TimeExpenseDataIssues.BillableMinutesOutOfRange);

    /// <summary>Legacy entries whose productive time is above the worked time (Data Issue <c>productive-above-worked</c>).</summary>
    private long _productiveAboveWorked;

    /// <summary>A legacy time as whole minutes (fraction up, kept within 0 to 24 hours), each repair a Data Issue with the legacy value.</summary>
    private static int WholeMinutes(decimal legacy, List<(string Code, string? Value)> found, string fractionalCode, string outOfRangeCode)
    {
        var text = legacy.ToString(CultureInfo.InvariantCulture);
        var whole = Math.Ceiling(legacy);
        if (whole != legacy)
        {
            found.Add((fractionalCode, text));
        }

        if (whole is < 0 or > TimeEntryRules.MinutesPerDay)
        {
            found.Add((outOfRangeCode, text));
            whole = Math.Clamp(whole, 0, TimeEntryRules.MinutesPerDay);
        }

        return (int)whole;
    }

    /// <summary>An entry's approval as LegalDesk 12 has it (<c>FLUXO_APROVACAO</c> P / A / R).</summary>
    private sealed record LegacyApproval(ApprovalStatus Status, string? RejectedBy, DateTimeOffset? RejectedAt, string? Note, DateTimeOffset? ResubmittedAt, string? Response);

    /// <summary>
    /// The approval state (docs/specs/timesheet-policies.md, "Pre-load"): P (or none) Pending, A Approved, R Rejected with the
    /// reviewer, when, the reviewer's note (<c>MOTIVO_REPROVACAO</c>); <c>DATA_REENVIO_REVISAO</c> is the resubmission and
    /// <c>JUSTIFICATIVA_PROFISSIONAL</c> the worker's response; an R the worker justified and LegalDesk 12 still waits on
    /// (<c>SITUACAO_JUSTIFICATIVA</c> P) is Pending, resubmitted with that response. Anything else is Pending with a Data Issue. A rejection by the
    /// entry's own worker is reported (<c>self-approval</c>): here it needs <c>time-entries.approve-any</c>. LegalDesk 12 keeps
    /// no approver, so a migrated approval has none.
    /// </summary>
    private LegacyApproval Approval(Row row, string legacyId, EntityReport report, Dictionary<string, string> reviewers, out (string Code, string? Value)? issue)
    {
        issue = null;
        var resubmitted = row.Instant("REENVIADO_EM");
        var response = Clip(row.Text("JUSTIFICATIVA_PROFISSIONAL"));
        var code = row.Text("FLUXO_APROVACAO");
        switch (code)
        {
            case null or "P":
                return new(ApprovalStatus.Pending, null, null, null, resubmitted, response);
            case "A":
                _reviewed = true;
                _approvedReviewed = true;
                return new(ApprovalStatus.Approved, null, null, null, null, null);
            case "R":
                _reviewed = true;
                var reviewer = row.Text("ID_PROFISSIONAL_REPROVACAO");
                if (reviewer is not null && reviewer == row.Text("ID_PROFISSIONAL_TRAB"))
                {
                    report.Warning("self-approval", legacyId);
                }

                var rejectedBy = reviewer is null ? null : reviewers.GetValueOrDefault(reviewer) ?? $"ldesk:{reviewer}";
                var rejectedAt = row.Instant("REPROVADO_EM");
                var note = Clip(row.Text("MOTIVO_REPROVACAO"));
                if (response is not null && row.Text("SITUACAO_JUSTIFICATIVA") is null or "P")
                {
                    // The worker answered the rejection with a justification and LegalDesk 12 waits for the reviewer's decision
                    // on it (TimesheetViewsController.cs:239-260 leaves such an entry R). Here an answered rejection is a
                    // resubmission: Pending with the response, the rejection kept so the reviewer sees why it came back. LegalDesk
                    // 12 keeps no date of the justification: its resubmission date, else the rejection's, else the row's last
                    // change (which any later edit moves), else the entry's day.
                    report.Warning("justified-rejection-pending", legacyId);
                    var answeredAt = resubmitted ?? rejectedAt ?? row.Instant("ALTERADO_EM")
                        ?? new DateTimeOffset(row.Date("DIA")!.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                    return new(ApprovalStatus.Pending, rejectedBy, rejectedAt, note, answeredAt, response);
                }

                // A justification the reviewer already decided on (SITUACAO_JUSTIFICATIVA not P) left the entry Rejected: here a
                // Rejected entry carries no response (the next save asks for one); the text stays in the Legacy Archive.
                return new(ApprovalStatus.Rejected, rejectedBy, rejectedAt, note, resubmitted, null);
            default:
                issue = (TimeExpenseDataIssues.UnknownApprovalStatus, code);
                return new(ApprovalStatus.Pending, null, null, null, resubmitted, response);
        }
    }

    private static string? Clip(string? text) =>
        text is { Length: > TimeEntryApprovalChange.TextMaxLength } ? text[..TimeEntryApprovalChange.TextMaxLength] : text;

    private static bool SameApproval(TimeEntry e, LegacyApproval a) =>
        e.ApprovalStatus == a.Status && e.ApprovedBy is null && e.RejectedBy == a.RejectedBy && e.RejectedAt == a.RejectedAt
        && e.RejectionNote == (string.IsNullOrWhiteSpace(a.Note) ? null : a.Note.Trim()) && e.ResubmittedAt == a.ResubmittedAt
        && e.ApprovalResponse == (string.IsNullOrWhiteSpace(a.Response) ? null : a.Response.Trim());

    /// <summary>
    /// The legacy pre-bill an Unbilled entry is on (LegalDesk 12 <c>FAT_PREFATURA</c>), as a Data Issue with "number/situation"
    /// (its id when the pre-bill row is missing). An open one (<see cref="LegacyPrebills.IsOpen"/>) is not migrated, so the entry is
    /// free: <c>on-open-legacy-prebill</c>. A canceled one doesn't hold it: nothing. Any other (invoiced, unknown, missing) keeps it
    /// locked as on a Pre-bill, so it can never be billed twice: <c>on-closed-legacy-prebill</c>. Null when it is on none or billed.
    /// </summary>
    private static (string Code, string Value, bool Locked)? LegacyPrebill(Row row, BillingStatus status)
    {
        if (status != BillingStatus.Unbilled || row.Text("ID_PREFATURA") is not { } id)
        {
            return null;
        }

        var situation = row.Text("PREFATURA_SITUACAO");
        var value = $"{row.Text("PREFATURA_CODIGO") ?? id}/{situation ?? "?"}";
        return situation == LegacyPrebills.Canceled ? null
            : LegacyPrebills.IsOpen(situation) ? (TimeExpenseDataIssues.OnOpenLegacyPrebill, value, false)
            : (TimeExpenseDataIssues.OnClosedLegacyPrebill, value, true);
    }

    private static bool Same(
        TimeEntry e, TimeEntryData d, Guid billedAs, BillingStatus status, bool reviewed, bool onPreBill, int? billableMinutes, int? productiveMinutes, bool approved) =>
        e.BillingReviewed == (approved || reviewed) &&
        e.BillableMinutesSet == billableMinutes && e.ProductiveMinutesSet == productiveMinutes && e.ProfessionalId == d.ProfessionalId && e.MatterId == d.MatterId && e.ActivityTypeId == d.ActivityTypeId && e.WorkedOn == d.WorkedOn
        && e.WorkedMinutes == d.Minutes && e.Narrative == (string.IsNullOrWhiteSpace(d.Narrative) ? null : d.Narrative.Trim()) && e.Note == (string.IsNullOrWhiteSpace(d.Note) ? null : d.Note.Trim())
        && e.Billable == d.Billable && e.BilledAsProfessionalId == billedAs && e.BillingStatus == status && e.FixedFeeReviewed == reviewed && e.OnPreBill == onPreBill;

    /// <summary>Reconciliation totals in the new database, counted there (never by loading the entries).</summary>
    private async Task TotalsAsync(EntityReport report, CancellationToken ct)
    {
        var migrated = db.TimeEntries.Where(e => e.LegacySource == TimeEntrySource);
        // Billable Time beside Worked Time (docs/specs/time-review-by-matter.md §6): it differs from legacyBillableMinutes exactly
        // by the repaired values.
        var groups = await migrated.GroupBy(e => e.BillingStatus).Select(g => new
        {
            g.Key,
            Count = g.LongCount(),
            Minutes = g.Sum(e => (long)e.WorkedMinutes),
            Billable = g.Sum(e => (long)(e.BillableMinutesSet ?? e.WorkedMinutes)),
        }).ToListAsync(ct);
        foreach (var g in groups)
        {
            report.Totals[$"status:{g.Key}"] = g.Count;
            report.Totals[$"minutes:{g.Key}"] = g.Minutes;
            report.Totals[$"billableMinutes:{g.Key}"] = g.Billable;
        }

        report.Totals["minutes"] = groups.Sum(g => g.Minutes);
        report.Totals["billableMinutes"] = groups.Sum(g => g.Billable);
    }

    /// <summary>A legacy row with typed accessors; blank strings read as null.</summary>
    private sealed record Row(IReadOnlyDictionary<string, object?> Values)
    {
        public string? Text(string column) =>
            Values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;

        public decimal? Decimal(string column) =>
            Values.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;

        /// <summary>
        /// An instant sent as ISO 8601 with its offset (<c>TO_CHAR(…, 'YYYY-MM-DD"T"HH24:MI:SS.FF3TZH:TZM')</c>), in UTC: the same
        /// instant, as both databases store it (Npgsql writes only UTC offsets).
        /// </summary>
        public DateTimeOffset? Instant(string column) =>
            Text(column) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToUniversalTime() : null;

        public DateOnly? Date(string column) =>
            Text(column) is { } s && DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }
}

/// <summary>Time &amp; Expense alone (no Billing module): no platform Pre-bill holds anything. Billing replaces it.</summary>
internal sealed class NoPlatformPrebillItems : IPlatformPrebillItems
{
    public Task<IReadOnlySet<Guid>> HeldAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());
}
