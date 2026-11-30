using LegalDesk.Platform.Calendar.Contracts;

namespace LegalDesk.Platform.Calendar.Domain;

/// <summary>
/// State and municipal holidays kept in the repository, each with the primary law it comes from (ADR-0054 §10;
/// <c>Data/holidays-br-YYYYMMDD.csv</c>). Only rows whose law was read at its official source; new rows need the Domain
/// Expert's review. Offered, ticked, to the Offices in that state or Municipality when importing a year.
/// </summary>
public static class CuratedHolidays
{
    public const string Release = "holidays-br-20261201.csv";

    private static readonly Lazy<IReadOnlyList<CuratedHoliday>> All = new(Load);

    public static IReadOnlyList<CuratedHoliday> List => All.Value;

    private static IReadOnlyList<CuratedHoliday> Load()
    {
        var assembly = typeof(CuratedHolidays).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith(Release, StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
        var rows = new List<CuratedHoliday>();
        reader.ReadLine(); // header
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var f = line.Split(';');
            rows.Add(new(Enum.Parse<HolidayScope>(f[0]), Blank(f[1]), Blank(f[2]), int.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(f[4], System.Globalization.CultureInfo.InvariantCulture), f[5], f[6], f[7]));
        }

        return rows;
    }

    private static string? Blank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>A curated yearly holiday: its scope (State or Municipality) and key, day and month, name and law.</summary>
public sealed record CuratedHoliday(HolidayScope Scope, string? Uf, string? MunicipalityCode, int Month, int Day, string Name, string Law, string SourceUrl);
