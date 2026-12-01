using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LegalDesk.Host.Migration;

/// <summary>
/// Prints named legacy preferences as aggregates (ADR-0025): per key, the global value and how many exceptions hold each
/// value, never which Client, User, Profile or screen holds it.
/// <list type="bullet">
/// <item>SISJURI: <c>SSJR.CAD_PREFERENCIA</c> (NOME, VALOR, EXCECAO) and its exceptions <c>SSJR.CAD_PREFEXCECAO</c> (VALOR by
/// CODIGO1, or CODIGO1 + CODIGO2), as SISJURI resolves them: the exception's value when the preference allows exceptions
/// (EXCECAO = 'S') and one exists for the code, else the global value (<c>uFuncoesPrefDBXDAO.pas</c> fnQueryPref and
/// fnQueryPrefExcecao; <c>CAD_FN_PREFERENCIA(nome, cod_cliente, …)</c> passes the Client as CODIGO1).</item>
/// <item>LegalDesk 12: <c>SIS_PREFERENCIA</c> (one row per licence) and its exceptions per Profile, User and screen
/// (<c>SIS_PREFERENCIA_PERFIL</c>, <c>_INDIVIDUAL</c>, <c>_TELA</c>; "Instalação LegalDesk 01 - Estrutura Dados.sql":366-500).
/// A lookup preference (TIPO 'L') holds a record id, so its values are never printed.</item>
/// </list>
/// Every query is a SELECT with GROUP BY over these tables only (<see cref="Tables"/>), filtered by the key as a bind
/// parameter; none selects a code column. Values that look like a CPF, CNPJ or e-mail address are masked.
/// </summary>
public sealed partial class LegacySettings(LegacyStructure.Query query, string sisjuriSchema = "SSJR", string legalDeskSchema = "LDESK")
{
    /// <summary>The only tables a settings query may read.</summary>
    public static readonly IReadOnlySet<string> Tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "CAD_PREFERENCIA", "CAD_PREFEXCECAO", "SIS_PREFERENCIA", "SIS_PREFERENCIA_PERFIL", "SIS_PREFERENCIA_INDIVIDUAL", "SIS_PREFERENCIA_TELA",
    };

    public const string SisjuriGlobalSql = "SELECT p.valor, p.excecao, COUNT(*) AS n FROM {ssjr}.cad_preferencia p WHERE p.nome = :key GROUP BY p.valor, p.excecao ORDER BY n DESC";

    public const string SisjuriExceptionsSql = """
        SELECT CASE WHEN e.codigo2 IS NULL THEN 'CODIGO1' ELSE 'CODIGO1+CODIGO2' END AS nivel, e.valor, COUNT(*) AS n
        FROM {ssjr}.cad_prefexcecao e JOIN {ssjr}.cad_preferencia p ON p.id_preferencia = e.id_preferencia
        WHERE p.nome = :key
        GROUP BY CASE WHEN e.codigo2 IS NULL THEN 'CODIGO1' ELSE 'CODIGO1+CODIGO2' END, e.valor
        ORDER BY nivel, n DESC
        """;

    public const string LegalDeskGlobalSql = "SELECT p.valor, p.tipo, COUNT(*) AS n FROM {ldesk}.sis_preferencia p WHERE p.nome = :key GROUP BY p.valor, p.tipo ORDER BY n DESC";

    public const string LegalDeskProfileSql = "SELECT x.valor, COUNT(*) AS n FROM {ldesk}.sis_preferencia_perfil x WHERE x.nome = :key GROUP BY x.valor ORDER BY n DESC";

    public const string LegalDeskUserSql = "SELECT x.valor, COUNT(*) AS n FROM {ldesk}.sis_preferencia_individual x WHERE x.nome = :key GROUP BY x.valor ORDER BY n DESC";

    public const string LegalDeskScreenSql = "SELECT x.valor, COUNT(*) AS n FROM {ldesk}.sis_preferencia_tela x WHERE x.nome = :key GROUP BY x.valor ORDER BY n DESC";

    public static readonly IReadOnlyList<string> Queries =
        [SisjuriGlobalSql, SisjuriExceptionsSql, LegalDeskGlobalSql, LegalDeskProfileSql, LegalDeskUserSql, LegalDeskScreenSql];

    private const int MaxValueLength = 80;

    public async Task WriteAsync(IEnumerable<string> keys, TextWriter output, DateTimeOffset now, CancellationToken ct)
    {
        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
            $"Legacy settings, {now:yyyy-MM-dd HH:mm} (aggregates only: values and counts, never Client, User or Profile codes; ADR-0025)"));
        foreach (var raw in keys)
        {
            var key = raw.Trim().ToUpperInvariant();
            if (!KeyName().IsMatch(key))
            {
                await output.WriteLineAsync($"\n{raw.Trim()}: not a preference name (letters, digits and _ only); skipped");
                continue;
            }

            await output.WriteLineAsync($"\n{key}");
            await SisjuriAsync(key, output, ct);
            await LegalDeskAsync(key, output, ct);
        }
    }

    private async Task SisjuriAsync(string key, TextWriter output, CancellationToken ct)
    {
        var table = $"{sisjuriSchema}.CAD_PREFERENCIA";
        var global = await ReadAsync(SisjuriGlobalSql, key, ct);
        if (global.Error is { } error)
        {
            await output.WriteLineAsync($"  SISJURI {table}: not readable ({error})");
            return;
        }

        if (global.Rows.Count == 0)
        {
            await output.WriteLineAsync($"  SISJURI {table}: not present");
            return;
        }

        var exceptionsAllowed = global.Rows.Any(r => Text(r["EXCECAO"]) == "S");
        await output.WriteLineAsync($"  SISJURI {table}: global {Values(global.Rows, lookup: false)}; exceptions allowed: {(exceptionsAllowed ? "S" : "N")}");
        var exceptions = await ReadAsync(SisjuriExceptionsSql, key, ct);
        if (exceptions.Error is { } exError)
        {
            await output.WriteLineAsync($"    exceptions ({sisjuriSchema}.CAD_PREFEXCECAO): not readable ({exError})");
            return;
        }

        foreach (var level in new[] { "CODIGO1", "CODIGO1+CODIGO2" })
        {
            var rows = exceptions.Rows.Where(r => Text(r["NIVEL"]) == level).ToList();
            var label = level == "CODIGO1" ? "per CODIGO1 (the Client, for CAD_FN_PREFERENCIA)" : "per CODIGO1 + CODIGO2";
            await output.WriteLineAsync($"    {label}: {(rows.Count == 0 ? "none" : Values(rows, lookup: false))}"
                + (rows.Count > 0 && !exceptionsAllowed ? " (ignored: the preference doesn't allow exceptions)" : ""));
        }
    }

    private async Task LegalDeskAsync(string key, TextWriter output, CancellationToken ct)
    {
        var table = $"{legalDeskSchema}.SIS_PREFERENCIA";
        var global = await ReadAsync(LegalDeskGlobalSql, key, ct);
        if (global.Error is { } error)
        {
            await output.WriteLineAsync($"  LegalDesk 12 {table}: not readable ({error})");
            return;
        }

        if (global.Rows.Count == 0)
        {
            await output.WriteLineAsync($"  LegalDesk 12 {table}: not present");
            return;
        }

        var lookup = global.Rows.Any(r => Text(r["TIPO"]) == "L");
        await output.WriteLineAsync($"  LegalDesk 12 {table}: global {Values(global.Rows, lookup)} (one row per licence)");
        foreach (var (sql, label) in new[] { (LegalDeskProfileSql, "per Profile"), (LegalDeskUserSql, "per User"), (LegalDeskScreenSql, "per screen") })
        {
            var rows = await ReadAsync(sql, key, ct);
            await output.WriteLineAsync($"    {label}: " + (rows.Error is { } e ? $"not readable ({e})" : rows.Rows.Count == 0 ? "none" : Values(rows.Rows, lookup)));
        }
    }

    private async Task<(List<IReadOnlyDictionary<string, object?>> Rows, string? Error)> ReadAsync(string sql, string key, CancellationToken ct)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        try
        {
            await foreach (var row in query(Sql(sql), new Dictionary<string, object?> { ["key"] = key }, ct))
            {
                rows.Add(row);
            }

            return (rows, null);
        }
        catch (DbException e)
        {
            return ([], OracleCode().Match(e.Message) is { Success: true } m ? m.Value : e.GetType().Name); // the code only: messages may quote names
        }
    }

    /// <summary>The query with the schemas in place (validated names; table names can't be bind parameters).</summary>
    public string Sql(string template) => template.Replace("{ssjr}", Schema(sisjuriSchema), StringComparison.Ordinal)
        .Replace("{ldesk}", Schema(legalDeskSchema), StringComparison.Ordinal);

    /// <summary>"value" × count, most frequent first; a record id (lookup) or anything like personal data is never printed.</summary>
    private static string Values(IEnumerable<IReadOnlyDictionary<string, object?>> rows, bool lookup) =>
        string.Join(", ", rows.Select(r => $"{Show(r["VALOR"], lookup)} × {Convert.ToInt64(r["N"], CultureInfo.InvariantCulture)}"));

    private static string Show(object? value, bool lookup)
    {
        var text = Text(value);
        if (text is null || text.Length == 0)
        {
            return "(empty)";
        }

        if (lookup)
        {
            return "(a record id)";
        }

        text = PersonalData().Replace(text, "[masked]").Replace('\n', ' ').Replace('\r', ' ');
        return "\"" + (text.Length > MaxValueLength ? text[..MaxValueLength] + "…" : text) + "\"";
    }

    private static string? Text(object? value) => value is null or DBNull ? null : Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim();

    private static string Schema(string name) =>
        SchemaName().IsMatch(name) ? name.ToUpperInvariant() : throw new ArgumentException($"Invalid schema name '{name}'.", nameof(name));

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,49}$")]
    private static partial Regex KeyName();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,29}$")]
    private static partial Regex SchemaName();

    [GeneratedRegex(@"ORA-\d{5}")]
    private static partial Regex OracleCode();

    // CPF, CNPJ (also alphanumeric) and e-mail addresses, as the structure command masks them.
    [GeneratedRegex(@"\d{3}\.?\d{3}\.?\d{3}-?\d{2}|[0-9A-Z]{2}\.?[0-9A-Z]{3}\.?[0-9A-Z]{3}/?[0-9A-Z]{4}-?\d{2}|[^\s""]+@[^\s""]+\.[A-Za-z]{2,}")]
    private static partial Regex PersonalData();
}
