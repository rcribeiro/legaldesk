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
/// </summary>
internal static class LegacyCodes
{
    public const int PageSize = 500;

    /// <summary>A code as a key: trimmed, and without leading zeros when numeric ('0001' and 1 are the same Caso).</summary>
    public static string Code(string? text)
    {
        var t = text?.Trim() ?? "";
        return t.Length > 0 && t.All(char.IsAsciiDigit) ? (t.TrimStart('0') is { Length: > 0 } n ? n : "0") : t;
    }

    public static string CasoKey(string client, string caso) => $"{Code(client)}/{Code(caso)}";

    /// <summary>
    /// The LegalDesk 12 Clients (<c>id_cliente</c>) of SISJURI Client codes, by normalised code: through <c>CAD_CLIENTE.COD_CLIENTE</c>
    /// (numeric) when filled, else its <c>CODIGO</c> without leading zeros. A code two Clients share keeps both (the caller decides).
    /// One query per 500 codes; <c>CAD_CLIENTE</c> is read by the numeric column or by the normalised text.
    /// </summary>
    public static async Task<Dictionary<string, List<string>>> ClientsAsync(ILegacySource source, IEnumerable<string> codes, CancellationToken ct)
    {
        var s = source.Schema;
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var chunk in codes.Select(Code).Distinct(StringComparer.Ordinal).Chunk(PageSize))
        {
            var texts = InList(chunk);
            var numbers = string.Join(", ", chunk.Where(c => c.All(char.IsAsciiDigit) && c.Length <= 18));
            var byNumber = numbers.Length > 0 ? $"c.cod_cliente IN ({numbers}) OR " : "";
            await foreach (var r in source.QueryAsync(
                $"SELECT c.id_cliente, c.cod_cliente, c.codigo FROM {s}.cad_cliente c WHERE {byNumber}NVL(LTRIM(c.codigo, '0'), '0') IN ({texts})", ct))
            {
                var code = Code(Text(r, "COD_CLIENTE") ?? Text(r, "CODIGO"));
                if (chunk.Contains(code, StringComparer.Ordinal) && Text(r, "ID_CLIENTE") is { } id)
                {
                    (result.TryGetValue(code, out var list) ? list : result[code] = []).Add(id);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// The LegalDesk 12 Casos (<c>id_caso</c>) of SISJURI Clients, keyed by <see cref="CasoKey"/>: the Client as SISJURI codes it, the
    /// Caso by <c>CAD_CASO.COD_CASO</c> when filled, else its <c>CODIGO</c> without leading zeros. A key two Casos share keeps both
    /// (ambiguous: the caller leaves it alone). Clients first (<see cref="ClientsAsync"/>), then their Casos by <c>id_cliente</c> (indexed),
    /// 500 at a time; a Caso whose own <c>COD_CLIENTE</c> names another Client is left out.
    /// </summary>
    public static async Task<Dictionary<string, List<string>>> CasosAsync(ILegacySource source, IEnumerable<string> clientCodes, CancellationToken ct)
    {
        var s = source.Schema;
        var clients = await ClientsAsync(source, clientCodes, ct);
        var codeOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (code, ids) in clients)
        {
            foreach (var id in ids)
            {
                codeOf[id] = code;
            }
        }

        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var chunk in codeOf.Keys.Chunk(PageSize))
        {
            await foreach (var r in source.QueryAsync($"SELECT c.id_caso, c.id_cliente, c.cod_cliente, c.cod_caso, c.codigo FROM {s}.cad_caso c WHERE c.id_cliente IN ({InList(chunk)})", ct))
            {
                // The Caso's own SISJURI Client code, when its sync filled it, must agree with its Client's (normalised).
                if (Text(r, "ID_CASO") is { } id && codeOf.TryGetValue(Text(r, "ID_CLIENTE") ?? "", out var client)
                    && (Text(r, "COD_CLIENTE") is not { } own || Code(own) == client))
                {
                    var key = CasoKey(client, Text(r, "COD_CASO") ?? Text(r, "CODIGO") ?? "");
                    (result.TryGetValue(key, out var list) ? list : result[key] = []).Add(id);
                }
            }
        }

        return result;
    }

    internal static string InList(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"'{v.Replace("'", "''", StringComparison.Ordinal)}'"));

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } t ? t : null;
}
