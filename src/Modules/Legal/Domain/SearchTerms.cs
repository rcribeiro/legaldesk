using System.Text;
using LegalDesk.Platform.Tenancy.Contracts.Lists;

namespace LegalDesk.Modules.Legal.Domain;

/// <summary>
/// The words the Matter picker finds a Matter or Client by (docs/specs/matter-search.md, "Search terms"): the search key
/// of a text (<see cref="ListText.SearchKey"/>: accents removed, upper case), split on anything that is not a letter or a
/// digit, one-letter words and stop words removed, each cut to <see cref="MaxLength"/> characters, distinct. The same
/// function cuts what the User types, so both sides agree.
/// </summary>
public static class SearchTerms
{
    /// <summary>The longest term stored; longer words are cut (a typed prefix of 40 characters is specific enough).</summary>
    public const int MaxLength = 40;

    /// <summary>Words too common to search by (pt-BR and es articles and prepositions), as search keys.</summary>
    public static readonly IReadOnlySet<string> StopWords = new HashSet<string>(StringComparer.Ordinal)
    {
        "DE", "DA", "DO", "DAS", "DOS", "E", "EM", "A", "O", "PARA", "POR", "COM", "Y", "DEL", "LA", "LAS", "LOS", "EL",
    };

    /// <summary>The terms of a title or name: its words, without one-letter words and stop words.</summary>
    public static IReadOnlyList<string> Of(string? text) => Words(text).Where(w => w.Length >= 2 && !StopWords.Contains(w)).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>
    /// The words a User typed, in order, at most <paramref name="max"/>: like <see cref="Of"/>, except that when every word is
    /// a stop word or a single letter they are kept (someone looking for "E" gets it).
    /// </summary>
    public static IReadOnlyList<string> OfQuery(string? text, int max = 5)
    {
        var all = Words(text).Distinct(StringComparer.Ordinal).ToList();
        var useful = all.Where(w => w.Length >= 2 && !StopWords.Contains(w)).ToList();
        return (useful.Count > 0 ? useful : all).Take(max).ToList();
    }

    /// <summary>A code as one term, without separators ("1023/7" → "10237", "ab-12" → "AB12"); null when nothing is left.</summary>
    public static string? OfCode(string? code)
    {
        var key = ListText.SearchKey(code);
        if (key is null)
        {
            return null;
        }

        var builder = new StringBuilder(key.Length);
        foreach (var c in key.Where(char.IsLetterOrDigit))
        {
            builder.Append(c);
        }

        return builder.Length == 0 ? null : Cut(builder.ToString());
    }

    /// <summary>The first string after every string that starts with <paramref name="prefix"/> (byte order), for a range scan.</summary>
    public static string UpperBound(string prefix) => prefix[..^1] + (char)(prefix[^1] + 1);

    private static IEnumerable<string> Words(string? text)
    {
        var key = ListText.SearchKey(text);
        if (key is null)
        {
            yield break;
        }

        var word = new StringBuilder();
        foreach (var c in key)
        {
            if (char.IsLetterOrDigit(c))
            {
                word.Append(c);
            }
            else if (word.Length > 0)
            {
                yield return Cut(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            yield return Cut(word.ToString());
        }
    }

    private static string Cut(string word) => word.Length > MaxLength ? word[..MaxLength] : word;
}
