using System.Globalization;
using System.Text;

namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// How lists compare text: as Brazilian users type it, ignoring case and accents ("jose" finds "José"), the same on PostgreSQL,
/// Oracle and in memory (ADR-0026, docs/ux/list-parity.md). In the database, a text field a list searches or sorts by keeps a
/// <b>search key</b> next to it (<c>name_search</c> beside <c>name</c>): <see cref="SearchKey"/> of the value, written by the
/// application whenever the value changes, never by the database (ADR-0003).
/// </summary>
public static class ListText
{
    /// <summary>In-memory lists order text like this: Portuguese, ignoring case and accents.</summary>
    public static readonly StringComparer Comparer =
        StringComparer.Create(CultureInfo.GetCultureInfo("pt-BR"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    /// <summary>The letters <see cref="BackfillSql"/> maps, and what they become; the same as <see cref="SearchKey"/> does to them.</summary>
    private const string Accented = "ÁÀÂÃÄÅÉÈÊËÍÌÎÏÓÒÔÕÖÚÙÛÜÇÑÝáàâãäåéèêëíìîïóòôõöúùûüçñýÿ";

    private const string Plain = "AAAAAAEEEEIIIIOOOOOUUUUCNYaaaaaaeeeeiiiiooooouuuucnyy";

    /// <summary>
    /// The search key of a text: trimmed, accents removed and upper-cased ("  José " → "JOSE"); null for null or blank. A
    /// condition's value goes through the same function before it is compared with a search key.
    /// </summary>
    public static string? SearchKey(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    /// <summary>The escape character of <see cref="Contains"/> patterns: pass it to <c>EF.Functions.Like</c>.</summary>
    public const string LikeEscape = "\\";

    /// <summary>
    /// A LIKE pattern that finds <paramref name="text"/> anywhere, with <c>%</c>, <c>_</c> and the escape character typed by the
    /// User matched literally (escape with <see cref="LikeEscape"/>, the same on PostgreSQL and Oracle).
    /// </summary>
    public static string Contains(string text) =>
        "%" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";

    /// <summary>
    /// SQL that fills a new search key column for the rows already in a table, the same on PostgreSQL and Oracle (pass the
    /// names as each database spells them). It maps the accented letters Portuguese and Spanish use, exactly as
    /// <see cref="SearchKey"/> does; any rarer letter is corrected the next time the application saves the row. Released
    /// migrations call it: never change the SQL it returns (a new mapping means a new method and a new migration).
    /// </summary>
    public static string BackfillSql(string table, string source, string target, bool oracle) =>
        $"UPDATE {table} SET {target} = {SearchKeySql(source, oracle)} WHERE LENGTH(TRIM({source})) > 0";

    /// <summary>
    /// The SQL expression <see cref="BackfillSql"/> sets: the search key of <paramref name="source"/>, for a migration that
    /// computes it while it inserts (one pass over a large table instead of an INSERT and an UPDATE). Same frozen mapping.
    /// </summary>
    public static string SearchKeySql(string source, bool oracle) =>
        $"UPPER(TRANSLATE(TRIM({source}), {Literal(Accented, oracle)}, {Literal(Plain, oracle)}))";

    private static string Literal(string text, bool oracle) => oracle ? $"N'{text}'" : $"'{text}'";
}
