using System.Globalization;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// The legacy offices as platform Offices, for an arrangement's billing office (docs/specs/billing-arrangements.md §8). Legal's Pre-load
/// brought every <c>LDESK.CAD_ESCRITORIO</c> row over as an Office keyed by its <c>ID_ESCRITORIO</c>; SISJURI names an office by its
/// number (<c>ORGNCODIG</c>), which the LegalDesk 12 sync wrote into <c>CAD_ESCRITORIO.CODIGO</c> ("Instalação LegalDesk 05 - Sync com
/// Sisjuri.sql":4480, as <see cref="InvoiceSeriesPreload"/> reads it). A firm has a few dozen offices: read once per run, whole.
/// </summary>
internal sealed class LegacyOffices
{
    /// <summary>Where Legal's Pre-load keeps migrated Offices (ReferenceListsPreload.OfficeSource).</summary>
    public const string OfficeSource = "ldesk.cad_escritorio";

    /// <summary>The Migration Report Problem and the Data Issue code (on the arrangement) of an office the platform can't name.</summary>
    public const string NotMigrated = Application.BillingDataIssues.BillingOfficeNotMigrated;

    private readonly Dictionary<long, string> legacyByNumber;
    private readonly HashSet<string> legacyIds;
    private readonly IReadOnlyDictionary<string, Guid> platform;

    private LegacyOffices(Dictionary<long, string> legacyByNumber, HashSet<string> legacyIds, IReadOnlyDictionary<string, Guid> platform)
    {
        this.legacyByNumber = legacyByNumber;
        this.legacyIds = legacyIds;
        this.platform = platform;
    }

    /// <param name="dryRun">The Readiness Scan: Offices aren't brought over yet, so only whether the legacy office exists is known.</param>
    public static async Task<LegacyOffices> LoadAsync(PreloadContext context, IReferenceLists referenceLists, bool dryRun, CancellationToken ct)
    {
        var byNumber = new Dictionary<long, string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var r in context.Source.QueryAsync($"SELECT id_escritorio, codigo FROM {context.Source.Schema}.cad_escritorio ORDER BY id_escritorio", ct))
        {
            var id = Convert.ToString(r["ID_ESCRITORIO"], CultureInfo.InvariantCulture)!.Trim();
            ids.Add(id);
            if (long.TryParse(Convert.ToString(r["CODIGO"], CultureInfo.InvariantCulture)?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            {
                byNumber.TryAdd(n, id); // the first by id when two rows share a number, as InvoiceSeriesPreload
            }
        }

        var platform = dryRun || ids.Count == 0
            ? new Dictionary<string, Guid>()
            : await referenceLists.FindByLegacyIdsAsync(ReferenceList.Office, OfficeSource, [.. ids], ct);
        return new(byNumber, ids, platform);
    }

    /// <summary>SISJURI's office number (<c>ORGNCODIG</c>) as an Office: null and <c>Known</c> false when the platform has none for it.</summary>
    public (Guid? Office, bool Known) ByNumber(long number, bool dryRun) =>
        legacyByNumber.TryGetValue(number, out var id) ? ById(id, dryRun) : (null, false);

    /// <summary>A LegalDesk 12 office id (<c>ID_ESCRITORIO</c>) as an Office.</summary>
    public (Guid? Office, bool Known) ById(string id, bool dryRun) =>
        platform.TryGetValue(id, out var office) ? (office, true) : (null, dryRun && legacyIds.Contains(id));
}
