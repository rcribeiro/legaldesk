using System.Globalization;
using LegalDesk.Platform.Migration.Contracts;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// How Billing's Pre-load steps match SISJURI's codes with LegalDesk 12's (spec migration-clients-matters.md, "Legacy codes").
/// SISJURI keeps Client and Caso codes as numbers (<c>RCR.CLIENTE.COD_CLIENTE NUMBER(10)</c>, <c>RCR.PASTA.COD_CLIENTE NUMBER(10)</c>,
/// <c>RCR.PASTA.PASTA NUMBER(9)</c>); LegalDesk 12 keeps them as text (<c>LDESK.CAD_CLIENTE.CODIGO</c>, <c>LDESK.CAD_CASO.CODIGO</c>
/// and <c>CAD_CASO.COD_CLIENTE</c>, all <c>VARCHAR2(50)</c>), which its sync may pad ('0001'), next to numeric copies
/// (<c>CAD_CLIENTE.COD_CLIENTE</c>, <c>CAD_CASO.COD_CASO</c>) when the code is numeric. So every key is compared normalised on both
/// sides, and LegalDesk 12's numeric column is preferred when it is filled.
/// <para>
/// One instance per run: the Clients it resolves are kept (code → LegalDesk 12 ids, at most the run's distinct Clients, about
/// 100 bytes each: 5 MB for 50,000 Clients), so <c>CAD_CLIENTE</c> is read once per Client, not once per page.
/// </para>
/// </summary>
internal sealed class LegacyCodes(ILegacySource source)
{
    public const int PageSize = 500;

    private readonly Dictionary<string, List<string>> clients = new(StringComparer.Ordinal);
    private readonly HashSet<string> ambiguous = new(StringComparer.Ordinal);

    /// <summary>A code as a key: trimmed, and without leading zeros when numeric ('0001' and 1 are the same Caso).</summary>
    public static string Code(string? text)
    {
        var t = text?.Trim() ?? "";
        return t.Length > 0 && t.All(char.IsAsciiDigit) ? (t.TrimStart('0') is { Length: > 0 } n ? n : "0") : t;
    }

    public static string CasoKey(string client, string caso) => $"{Code(client)}/{Code(caso)}";

    /// <summary>
    /// Whether a SISJURI Client code names two LegalDesk 12 Clients with different codes ('0102' and '102'): the caller applies nothing to
    /// either and reports it. Branches of one Client (the same code, another <c>LOJA</c>) are not ambiguous.
    /// </summary>
    public bool IsAmbiguous(string code) => ambiguous.Contains(Code(code));

    /// <summary>
    /// The LegalDesk 12 Clients (<c>id_cliente</c>) of SISJURI Client codes, by normalised code. Codes not seen before are read by
    /// <c>CAD_CLIENTE.COD_CLIENTE</c> (numeric) and by <c>CODIGO</c> without leading zeros, 500 codes per query, once per run.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, List<string>>> ClientsAsync(IEnumerable<string> codes, CancellationToken ct)
    {
        var wanted = codes.Select(Code).Distinct(StringComparer.Ordinal).ToList();
        var missing = wanted.Where(c => !clients.ContainsKey(c)).ToList();
        var s = source.Schema;
        var raw = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var chunk in missing.Where(IsNumber).Chunk(PageSize))
        {
            await ReadAsync($"SELECT c.id_cliente, c.cod_cliente, c.codigo FROM {s}.cad_cliente c WHERE c.cod_cliente IN ({string.Join(", ", chunk)})", raw, ct);
        }

        // By the text code too, for every new code: a padded twin ('0102' next to '102') shows up as ambiguous. CAD_CLIENTE is small.
        foreach (var chunk in missing.Chunk(PageSize))
        {
            await ReadAsync($"SELECT c.id_cliente, c.cod_cliente, c.codigo FROM {s}.cad_cliente c WHERE NVL(LTRIM(c.codigo, '0'), '0') IN ({InList(chunk)})", raw, ct);
        }

        foreach (var code in missing)
        {
            clients.TryAdd(code, []); // not found: remembered too
            if (raw.TryGetValue(code, out var texts) && texts.Count > 1)
            {
                ambiguous.Add(code);
            }
        }

        return wanted.ToDictionary(c => c, c => clients[c], StringComparer.Ordinal);
    }

    /// <summary>
    /// The LegalDesk 12 Casos (<c>id_caso</c>) of SISJURI Casos, keyed by <see cref="CasoKey"/>: the Client as SISJURI codes it, the Caso
    /// by <c>CAD_CASO.COD_CASO</c> when filled, else its <c>CODIGO</c> without leading zeros. Read by the Clients' <c>ID_CLIENTE</c>
    /// (indexed) and only for the given Caso codes, 500 Clients per query, so a page reads about its own Casos. A Caso whose own
    /// <c>COD_CLIENTE</c> names another Client is left out; a key two Casos share keeps both (ambiguous: the caller leaves it alone).
    /// </summary>
    public async Task<Dictionary<string, List<string>>> CasosAsync(IEnumerable<(string Client, string Caso)> casos, CancellationToken ct)
    {
        var wanted = casos.Select(c => (Client: Code(c.Client), Caso: Code(c.Caso))).Distinct().ToList();
        var byClient = await ClientsAsync(wanted.Select(c => c.Client), ct);
        var codeOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (code, ids) in byClient)
        {
            foreach (var id in ids)
            {
                codeOf[id] = code;
            }
        }

        var casoCodes = wanted.Select(c => c.Caso).Distinct(StringComparer.Ordinal).ToList();
        var numbers = casoCodes.Where(IsNumber).ToList();
        var byCode = $"NVL(LTRIM(c.codigo, '0'), '0') IN ({InList(casoCodes)})";
        var filter = numbers.Count > 0 ? $"(c.cod_caso IN ({string.Join(", ", numbers)}) OR {byCode})" : byCode;
        var want = wanted.Select(c => CasoKey(c.Client, c.Caso)).ToHashSet(StringComparer.Ordinal);
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var s = source.Schema;
        foreach (var chunk in codeOf.Keys.Chunk(PageSize))
        {
            await foreach (var r in source.QueryAsync(
                $"SELECT c.id_caso, c.id_cliente, c.cod_cliente, c.cod_caso, c.codigo FROM {s}.cad_caso c WHERE c.id_cliente IN ({InList(chunk)}) AND {filter}", ct))
            {
                if (Text(r, "ID_CASO") is { } id && codeOf.TryGetValue(Text(r, "ID_CLIENTE") ?? "", out var client)
                    && (Text(r, "COD_CLIENTE") is not { } own || Code(own) == client))
                {
                    var key = CasoKey(client, Text(r, "COD_CASO") ?? Text(r, "CODIGO") ?? "");
                    if (want.Contains(key))
                    {
                        (result.TryGetValue(key, out var list) ? list : result[key] = []).Add(id);
                    }
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Every LegalDesk 12 Caso by <see cref="CasoKey"/>, for a step that needs them all at once (rates): <c>CAD_CLIENTE</c> once (id →
    /// code, numeric column first), then <c>CAD_CASO</c> streamed; the Client is the Caso's own <c>COD_CLIENTE</c> when filled, else its
    /// Client's. Memory: one key and id per Caso (about 120 bytes: 120 MB for a million Casos, as the step held before).
    /// </summary>
    public static async Task<Dictionary<string, List<string>>> AllCasosAsync(ILegacySource source, CancellationToken ct)
    {
        var s = source.Schema;
        var clientCode = new Dictionary<string, string>(StringComparer.Ordinal);
        await foreach (var r in source.QueryAsync($"SELECT c.id_cliente, c.cod_cliente, c.codigo FROM {s}.cad_cliente c", ct))
        {
            if (Text(r, "ID_CLIENTE") is { } id)
            {
                clientCode[id] = Code(Text(r, "COD_CLIENTE") ?? Text(r, "CODIGO"));
            }
        }

        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        await foreach (var r in source.QueryAsync($"SELECT c.id_caso, c.id_cliente, c.cod_cliente, c.cod_caso, c.codigo FROM {s}.cad_caso c", ct))
        {
            var client = Text(r, "COD_CLIENTE") ?? clientCode.GetValueOrDefault(Text(r, "ID_CLIENTE") ?? "");
            if (Text(r, "ID_CASO") is { } id && client is not null)
            {
                var key = CasoKey(client, Text(r, "COD_CASO") ?? Text(r, "CODIGO") ?? "");
                (result.TryGetValue(key, out var list) ? list : result[key] = []).Add(id);
            }
        }

        return result;
    }

    internal static string InList(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"'{v.Replace("'", "''", StringComparison.Ordinal)}'"));

    private async Task ReadAsync(string sql, Dictionary<string, HashSet<string>> raw, CancellationToken ct)
    {
        await foreach (var r in source.QueryAsync(sql, ct))
        {
            // The numeric column first; a row found by it keeps its own text code for the ambiguity check.
            var code = Code(Text(r, "COD_CLIENTE") ?? Text(r, "CODIGO"));
            if (Text(r, "ID_CLIENTE") is not { } id)
            {
                continue;
            }

            var list = clients.TryGetValue(code, out var l) ? l : clients[code] = [];
            if (!list.Contains(id, StringComparer.Ordinal))
            {
                list.Add(id);
            }

            (raw.TryGetValue(code, out var texts) ? texts : raw[code] = new(StringComparer.Ordinal)).Add(Text(r, "CODIGO") ?? "");
        }
    }

    private static bool IsNumber(string code) => code.Length is > 0 and <= 18 && code.All(char.IsAsciiDigit);

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } t ? t : null;
}
