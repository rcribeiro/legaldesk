using System.Text;
using System.Text.Json;
using LegalDesk.Modules.TimeExpense.Domain;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// The official UTBMS Code Sets shipped with the product (ADR-0037 §1): <c>Data/Utbms/seed-sets.json</c> names each set and
/// the dated CSV files (<c>type,code,name,phase</c>) it is made of. Read once per process.
/// </summary>
public static class EbillingSeedSets
{
    private static readonly Lazy<IReadOnlyList<EbillingSeedSet>> Loaded = new(Load);

    public static IReadOnlyList<EbillingSeedSet> All => Loaded.Value;

    public static EbillingSeedSet? Find(string key) => All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<EbillingSeedSet> Load()
    {
        using var manifest = JsonDocument.Parse(Read("seed-sets.json"));
        var sets = new List<EbillingSeedSet>();
        foreach (var set in manifest.RootElement.GetProperty("sets").EnumerateArray())
        {
            var codes = set.GetProperty("files").EnumerateArray().SelectMany(f => ParseCsv(Read(f.GetString()!))).ToList();
            sets.Add(new EbillingSeedSet(
                set.GetProperty("key").GetString()!, set.GetProperty("name").GetString()!, set.GetProperty("description").GetString(),
                set.GetProperty("source").GetString()!, set.GetProperty("version").GetString()!, set.GetProperty("notice").GetString()!, codes));
        }

        return sets;
    }

    private static string Read(string file)
    {
        using var stream = typeof(EbillingSeedSets).Assembly.GetManifestResourceStream("Utbms." + file)
            ?? throw new InvalidOperationException($"The seed file {file} is not embedded (TimeExpense.csproj, Data/Utbms).");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>A header line, then <c>type,code,name,phase</c> with the name in double quotes (it may hold commas).</summary>
    internal static IEnumerable<EbillingSeedCode> ParseCsv(string csv)
    {
        foreach (var line in csv.Split('\n').Skip(1).Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0))
        {
            var first = line.IndexOf(',', StringComparison.Ordinal);
            var second = line.IndexOf(',', first + 1);
            var open = line.IndexOf('"', second + 1);
            var close = line.LastIndexOf('"');
            var phase = line[(close + 2)..].Trim();
            yield return new EbillingSeedCode(
                Enum.Parse<EbillingCodeType>(line[..first]), line[(first + 1)..second], line[(open + 1)..close].Replace("\"\"", "\"", StringComparison.Ordinal),
                phase.Length == 0 ? null : phase);
        }
    }
}
