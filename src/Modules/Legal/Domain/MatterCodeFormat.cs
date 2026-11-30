using System.Globalization;
using System.Text;

namespace LegalDesk.Modules.Legal.Domain;

/// <summary>
/// How a Matter is written everywhere (ADR-0049, Tenant Setting <c>legal.matterCodeFormat</c>): <c>{client}</c> (the
/// Client's code), <c>{number}</c> or <c>{number:N}</c> (the Matter number, zero-padded to at least N digits, 1-9), and
/// literal separators <c>/ - . _</c> and letters (a prefix). Default <c>{client}/{number}</c>.
/// </summary>
public sealed class MatterCodeFormat
{
    public const string Default = "{client}/{number}";

    /// <summary>Longest pattern accepted (the formatted code must fit <see cref="MaxCodeLength"/>).</summary>
    public const int MaxPatternLength = 40;

    /// <summary>Longest Matter Code stored.</summary>
    public const int MaxCodeLength = 120;

    private readonly IReadOnlyList<Token> tokens;

    private MatterCodeFormat(string pattern, IReadOnlyList<Token> tokens)
    {
        Pattern = pattern;
        this.tokens = tokens;
    }

    public string Pattern { get; }

    public bool HasClient => tokens.Any(t => t.Kind == TokenKind.Client);

    private enum TokenKind
    {
        Literal,
        Client,
        Number,
    }

    private sealed record Token(TokenKind Kind, string Text = "", int Pad = 0);

    public static readonly MatterCodeFormat Standard = Parse(Default)!;

    /// <summary>The format of a pattern, or null with the problem code: <c>format-invalid</c>, <c>format-needs-number</c>, <c>format-needs-separator</c>.</summary>
    public static MatterCodeFormat? TryParse(string? pattern, out string? problem)
    {
        problem = null;
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > MaxPatternLength)
        {
            problem = "format-invalid";
            return null;
        }

        var tokens = new List<Token>();
        var literal = new StringBuilder();
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '{')
            {
                var end = pattern.IndexOf('}', i);
                if (end < 0)
                {
                    problem = "format-invalid";
                    return null;
                }

                var name = pattern[(i + 1)..end];
                Token? token = name switch
                {
                    "client" => new Token(TokenKind.Client),
                    "number" => new Token(TokenKind.Number),
                    _ when name.StartsWith("number:", StringComparison.Ordinal) && name.Length == 8 && name[7] is >= '1' and <= '9' =>
                        new Token(TokenKind.Number, Pad: name[7] - '0'),
                    _ => null,
                };
                if (token is null)
                {
                    problem = "format-invalid";
                    return null;
                }

                if (literal.Length > 0)
                {
                    tokens.Add(new Token(TokenKind.Literal, literal.ToString()));
                    literal.Clear();
                }

                tokens.Add(token);
                i = end;
            }
            else if (char.IsAsciiLetter(c) || c is '/' or '-' or '.' or '_')
            {
                literal.Append(c);
            }
            else
            {
                problem = "format-invalid";
                return null;
            }
        }

        if (literal.Length > 0)
        {
            tokens.Add(new Token(TokenKind.Literal, literal.ToString()));
        }

        if (tokens.Count(t => t.Kind == TokenKind.Number) != 1 || tokens.Count(t => t.Kind == TokenKind.Client) > 1)
        {
            problem = "format-needs-number";
            return null;
        }

        // A separator between the client code and the number, so 1023/7 and 102/37 never read the same (ADR-0052).
        var client = tokens.FindIndex(t => t.Kind == TokenKind.Client);
        var number = tokens.FindIndex(t => t.Kind == TokenKind.Number);
        if (client >= 0 && !tokens.Skip(Math.Min(client, number) + 1).Take(Math.Abs(number - client) - 1)
            .Any(t => t.Kind == TokenKind.Literal && t.Text.Any(ch => ch is '/' or '-' or '.' or '_')))
        {
            problem = "format-needs-separator";
            return null;
        }

        return new MatterCodeFormat(pattern, tokens);
    }

    public static MatterCodeFormat? Parse(string? pattern) => TryParse(pattern, out _);

    /// <summary>The Matter Code of a Client's Matter: "1023/7", "1023-007", "104234".</summary>
    public string Format(string clientCode, string number)
    {
        var code = new StringBuilder();
        foreach (var t in tokens)
        {
            code.Append(t.Kind switch
            {
                TokenKind.Client => clientCode,
                TokenKind.Number => number.Length >= t.Pad || !number.All(char.IsAsciiDigit) ? number : number.PadLeft(t.Pad, '0'),
                _ => t.Text,
            });
        }

        return code.ToString();
    }

    /// <summary>
    /// The key that makes Matter Codes unique and lets them be typed with any separator (ADR-0052): upper case, every run of
    /// characters other than A-Z and 0-9 as one "/", none at the ends ("1023-7" and "1023/7" → "1023/7").
    /// </summary>
    public static string Key(string code)
    {
        var key = new StringBuilder(code.Length);
        var pendingSeparator = false;
        foreach (var c in code.ToUpperInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                if (pendingSeparator && key.Length > 0)
                {
                    key.Append('/');
                }

                key.Append(c);
                pendingSeparator = false;
            }
            else
            {
                pendingSeparator = true;
            }
        }

        return key.ToString();
    }

    /// <summary>The numeric value of a number ("007" → 7), for counters; 0 when it doesn't start with digits.</summary>
    public static long Leading(string number) =>
        long.TryParse(new string(number.TakeWhile(char.IsAsciiDigit).Take(18).ToArray()), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
}
