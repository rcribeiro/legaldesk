using System.Globalization;
using LegalDesk.Modules.Legal.Application;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Legal.Preload;

/// <summary>
/// Pre-load of LegalDesk 12's Offices, Practice Areas and sub-areas, Practice Groups and Client Groups as Reference Lists
/// (docs/specs/pilot-fields.md §5), matched by legacy key so it runs again. The code is <c>SIGLA</c>, or <c>CODIGO</c> when
/// there is none; names and active flags are kept as they are (ADR-0017), duplicates included. Reports carry legacy IDs only.
/// </summary>
internal sealed class ReferenceListsPreload(LegalDbContext db, LegalClock clock) : IPreloadStep
{
    private const string Actor = "migration";
    internal const string OfficeSource = "ldesk.cad_escritorio";
    internal const string PracticeAreaSource = "ldesk.cad_areajuridica";
    internal const string PracticeSubareaSource = "ldesk.cad_subareajuridica";
    internal const string PracticeGroupSource = "ldesk.cad_grupojuridico";
    internal const string ClientGroupSource = "ldesk.cad_grupoempresa";

    public string Name => "legal.reference-lists";

    /// <summary>Before Clients and Matters (100) and Professionals (200), whose rows point at these entries.</summary>
    public int Order => 90;

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        "CAD_ESCRITORIO.ID_ESCRITORIO", "CAD_ESCRITORIO.SIGLA", "CAD_ESCRITORIO.CODIGO", "CAD_ESCRITORIO.NOME", "CAD_ESCRITORIO.ATIVO",
        "CAD_AREAJURIDICA.ID_AREAJURIDICA", "CAD_AREAJURIDICA.SIGLA", "CAD_AREAJURIDICA.CODIGO", "CAD_AREAJURIDICA.NOME", "CAD_AREAJURIDICA.ATIVO",
        "CAD_SUBAREAJURIDICA.ID_SUBAREAJURIDICA", "CAD_SUBAREAJURIDICA.ID_AREAJURIDICA", "CAD_SUBAREAJURIDICA.SIGLA", "CAD_SUBAREAJURIDICA.CODIGO",
        "CAD_SUBAREAJURIDICA.NOME", "CAD_SUBAREAJURIDICA.ATIVO",
        "CAD_GRUPOJURIDICO.ID_GRUPOJURIDICO", "CAD_GRUPOJURIDICO.SIGLA", "CAD_GRUPOJURIDICO.CODIGO", "CAD_GRUPOJURIDICO.NOME", "CAD_GRUPOJURIDICO.ATIVO",
        "CAD_GRUPOEMPRESA.ID_GRUPOEMPRESA", "CAD_GRUPOEMPRESA.CODIGO", "CAD_GRUPOEMPRESA.NOME",
    ];

    /// <summary>The lists and their SISJURI v11 counterparts, archived with every column (ADR-0030).</summary>
    public IReadOnlyCollection<string> ArchivedTables { get; } =
    [
        "CAD_ESCRITORIO", "CAD_AREAJURIDICA", "CAD_SUBAREAJURIDICA", "CAD_GRUPOJURIDICO", "CAD_GRUPOEMPRESA",
        "RCR.ESCRITORIO", "RCR.SETOR", "RCR.GRUPOEMP", "SSJR.CAD_AREA", "SSJR.CAD_SUBAREA",
    ];

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var s = context.Source.Schema;
        await LoadAsync(context, "office", OfficeSource, db.Offices,
            $"SELECT id_escritorio AS id, sigla, codigo, nome, ativo FROM {s}.cad_escritorio ORDER BY id_escritorio", ct);
        var areas = await LoadAsync(context, "practice-area", PracticeAreaSource, db.PracticeAreas,
            $"SELECT id_areajuridica AS id, sigla, codigo, nome, ativo FROM {s}.cad_areajuridica ORDER BY id_areajuridica", ct);
        await LoadAsync(context, "practice-subarea", PracticeSubareaSource, db.PracticeSubareas,
            $"SELECT id_subareajuridica AS id, id_areajuridica AS area, sigla, codigo, nome, ativo FROM {s}.cad_subareajuridica ORDER BY id_subareajuridica", ct,
            (entry, row, report, id) =>
            {
                if (Text(row, "AREA") is { } area && areas.TryGetValue(area, out var areaId))
                {
                    entry.PracticeAreaId = areaId;
                    return true;
                }

                report.Problem("subarea-without-area", id); // ID_AREAJURIDICA is NOT NULL with a foreign key: a damaged copy
                return false;
            });
        await LoadAsync(context, "practice-group", PracticeGroupSource, db.PracticeGroups,
            $"SELECT id_grupojuridico AS id, sigla, codigo, nome, ativo FROM {s}.cad_grupojuridico ORDER BY id_grupojuridico", ct);
        await LoadAsync(context, "client-group", ClientGroupSource, db.ClientGroups,
            $"SELECT id_grupoempresa AS id, CAST(NULL AS VARCHAR2(20)) AS sigla, codigo, nome, 'S' AS ativo FROM {s}.cad_grupoempresa ORDER BY id_grupoempresa", ct);
        if (!context.DryRun)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>One list: every row created or updated by legacy key. Returns the legacy ID → id of every entry, also in a dry run.</summary>
    private async Task<Dictionary<string, Guid>> LoadAsync<T>(
        PreloadContext context, string entity, string source, DbSet<T> set, string sql, CancellationToken ct,
        Func<T, IReadOnlyDictionary<string, object?>, EntityReport, string, bool>? bind = null)
        where T : ReferenceListEntry, new()
    {
        var report = context.Report.For(entity);
        var existing = await set.Where(e => e.LegacySource == source).ToDictionaryAsync(e => e.LegacyId!, StringComparer.Ordinal, ct);
        var ids = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var codes = new List<string?>();
        var names = new List<(Guid Area, string Name)>();
        var now = clock.Now;
        await foreach (var row in context.Source.QueryAsync(sql, ct))
        {
            report.CountRead();
            var id = Text(row, "ID")!;
            var name = Text(row, "NOME") ?? id; // NOT NULL in LegalDesk 12
            var data = new ReferenceEntryData(
                Clip(Text(row, "SIGLA") ?? Text(row, "CODIGO"), ReferenceListEntry.CodeMaxLength), Clip(name, ReferenceListEntry.NameMaxLength)!, null, null,
                !string.Equals(Text(row, "ATIVO"), "N", StringComparison.OrdinalIgnoreCase));
            if (existing.TryGetValue(id, out var entry))
            {
                // An entry a Tenant Admin changed since it was migrated keeps the Tenant's code, names and active flag: the
                // migration never loses the customer's work. Otherwise the legacy values win; translations are always the Tenant's.
                if (entry.UpdatedBy == Actor)
                {
                    entry.Update(data with { NameEn = entry.NameEn, NameEs = entry.NameEs }, Actor, now);
                }
                else
                {
                    report.Count("kept:changed-by-tenant");
                }

                report.CountUpdated();
            }
            else
            {
                entry = new T();
                entry.Initialize(Actor, now);
                if (bind is not null && !bind(entry, row, report, id))
                {
                    continue;
                }

                entry.Update(data, Actor, now);
                entry.SetLegacyKey(source, id);
                set.Add(entry);
                report.CountCreated();
            }

            ids[id] = entry.Id;
            report.Count(entry.Active ? "active:yes" : "active:no");
            codes.Add(entry.Code?.ToUpperInvariant());
            names.Add((entry is PracticeSubarea sub ? sub.PracticeAreaId : Guid.Empty, entry.NameSearch));
        }

        // Duplicates are migrated as they are (the screens refuse new ones): the Migration Report counts them, so a Tenant
        // Admin knows to rename them (docs/specs/pilot-fields.md §5).
        var duplicateCodes = codes.Where(c => c is not null).GroupBy(c => c).Sum(g => g.Count() - 1);
        var duplicateNames = names.GroupBy(n => n).Sum(g => g.Count() - 1);
        if (duplicateCodes > 0)
        {
            report.Totals["duplicate:code"] = duplicateCodes;
        }

        if (duplicateNames > 0)
        {
            report.Totals["duplicate:name"] = duplicateNames;
        }

        return ids;
    }

    private static string? Text(IReadOnlyDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var value) && value is not null and not DBNull && Convert.ToString(value, CultureInfo.InvariantCulture) is { } text
            && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;

    private static string? Clip(string? value, int max) => value is { Length: var n } && n > max ? value[..max] : value;
}
