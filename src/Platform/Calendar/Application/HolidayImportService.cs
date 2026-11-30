using System.Globalization;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Calendar.Domain;

namespace LegalDesk.Platform.Calendar.Application;

/// <summary>
/// Importing a year's holidays (ADR-0054 §9-§10; docs/specs/firm-holidays-per-office.md §3.7): the preview lists Brazil's national
/// holidays by law (ticked), the days that are holidays only by state or municipal law (unticked suggestions), the curated state
/// and municipal holidays of the places of the Tenant's Offices (ticked) and the lines of a CSV the User sends, each new, already
/// there or refused (with why). The import saves the lines the User ticked through the same rules as typed holidays. No network
/// call.
/// </summary>
internal sealed class HolidayImportService(FirmHolidayService holidays)
{
    /// <summary>The most CSV lines one import reads, and the most characters of CSV text (1 MB).</summary>
    public const int MaxLines = 2000;
    public const int MaxCsvLength = 1_048_576;

    public async Task<Outcome<IReadOnlyList<ImportLine>>> PreviewAsync(int year, string? csv, CancellationToken ct)
    {
        if (year is < BrazilianHolidays.FirstYear or > BrazilianHolidays.LastYear)
        {
            return Outcome<IReadOnlyList<ImportLine>>.Invalid("year", "invalid-year", $"Choose a year from {BrazilianHolidays.FirstYear} to {BrazilianHolidays.LastYear}.");
        }

        if (csv?.Length > MaxCsvLength)
        {
            return Outcome<IReadOnlyList<ImportLine>>.Invalid("csv", "csv-too-large", "Send at most 1 MB of CSV.");
        }

        var lines = new List<ImportLine>();
        lines.AddRange(BrazilianHolidays.National(year).Select(h => Line(ImportOrigin.Law, h.Date, h.Name, HolidayScope.National, h.Law, ticked: true)));
        lines.AddRange(BrazilianHolidays.Suggestions(year).Select(h => Line(ImportOrigin.Suggestion, h.Date, h.Name, HolidayScope.Firm, h.Law, ticked: false)));
        var offices = await holidays.OfficesAsync(ct);
        foreach (var c in CuratedHolidays.List)
        {
            var reaches = c.Scope == HolidayScope.State ? offices.Any(o => o.Uf == c.Uf) : offices.Any(o => o.MunicipalityCode == c.MunicipalityCode);
            if (reaches && c.Day <= DateTime.DaysInMonth(year, c.Month))
            {
                lines.Add(Line(ImportOrigin.Curated, new DateOnly(year, c.Month, c.Day), c.Name, c.Scope, c.Law, ticked: true) with
                {
                    Uf = c.Scope == HolidayScope.State ? c.Uf : null,
                    MunicipalityCode = c.MunicipalityCode,
                });
            }
        }

        var problems = new List<ImportLine>();
        if (!string.IsNullOrWhiteSpace(csv))
        {
            lines.AddRange(ParseCsv(csv, offices, problems));
        }

        var checkedLines = new List<ImportLine>();
        foreach (var line in lines)
        {
            var found = await holidays.CheckAsync(line.ToInput(), ct);
            checkedLines.Add(found switch
            {
                [] => line,
                [{ Code: "duplicate-holiday" }, ..] => line with { Status = ImportStatus.Exists, Ticked = false },
                [var p, ..] => line with { Status = ImportStatus.Refused, Ticked = false, Problem = p.Code, Params = p.Params },
            });
        }

        checkedLines.AddRange(problems);
        return Outcome<IReadOnlyList<ImportLine>>.Ok(checkedLines);
    }

    /// <summary>Saves each line; one line's refusal doesn't stop the others. Every line is answered.</summary>
    public async Task<IReadOnlyList<ImportResult>> ImportAsync(IReadOnlyList<ImportLine> lines, string user, CancellationToken ct)
    {
        var results = new List<ImportResult>();
        foreach (var line in lines.Take(MaxLines + 50))
        {
            var source = line.Origin switch
            {
                ImportOrigin.Law => HolidaySource.Law,
                ImportOrigin.Curated => HolidaySource.Curated,
                _ => HolidaySource.Import,
            };
            var outcome = await holidays.CreateAsync(line.ToInput(), user, ct, source);
            results.Add(outcome.Value is { } h ? new(line.Key, h.Id, null, null) : new(line.Key, null, outcome.Problems.FirstOrDefault()?.Code ?? "conflict", outcome.Problems.FirstOrDefault()?.Params));
        }

        return results;
    }

    private static ImportLine Line(ImportOrigin origin, DateOnly date, string name, HolidayScope scope, string? law, bool ticked) =>
        new($"{origin}:{scope}:{date:yyyy-MM-dd}:{name}", origin, date, false, name, scope, scope == HolidayScope.National ? HolidayScopes.DefaultCountry : null,
            null, null, null, null, false, null, law, ticked, ImportStatus.New, null, null, null);

    /// <summary>
    /// A CSV with a header line, separated by <c>;</c> or <c>,</c>: <c>date</c> (YYYY-MM-DD or DD/MM/YYYY), <c>name</c>,
    /// <c>scope</c> (Firm, National, State, Municipality, Office, or todo, nacional, estadual, municipal, unidade), <c>uf</c>,
    /// <c>municipality_code</c>, <c>office_code</c>, <c>every_year</c>, <c>hours_off</c>, <c>counts_for_deadlines</c>. A line
    /// that can't be read is refused with its line number.
    /// </summary>
    internal static IEnumerable<ImportLine> ParseCsv(string csv, IReadOnlyList<OfficePlace> offices, List<ImportLine> unreadable)
    {
        using var reader = new StringReader(csv);
        var header = reader.ReadLine();
        if (header is null)
        {
            yield break;
        }

        var separator = header.Count(c => c == ';') >= header.Count(c => c == ',') ? ';' : ',';
        var columns = header.Split(separator).Select(h => h.Trim().Trim('"').ToLowerInvariant()).ToList();
        int Col(string name) => columns.IndexOf(name);
        var number = 1;
        var read = 0;
        while (reader.ReadLine() is { } raw && read < MaxLines)
        {
            number++;
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            read++;
            var f = raw.Split(separator).Select(v => v.Trim().Trim('"')).ToList();
            string? Get(string name) => Col(name) is var i and >= 0 && i < f.Count && f[i].Length > 0 ? f[i] : null;
            var key = $"csv:{number}";
            var date = Get("date") is { } d && (DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)
                || DateOnly.TryParseExact(d, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out iso)) ? iso : (DateOnly?)null;
            var scope = Scope(Get("scope"));
            decimal? hours = null;
            var hoursOk = Get("hours_off") is not { } hText || (decimal.TryParse(hText.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var h) && (hours = h) is not null);
            var office = Get("office_code") is { } oc ? offices.FirstOrDefault(o => string.Equals(o.Code, oc, StringComparison.OrdinalIgnoreCase)) : null;
            if (date is null || scope is null || !hoursOk || Get("name") is null || (scope == HolidayScope.Office && office is null))
            {
                unreadable.Add(new(key, ImportOrigin.Csv, date ?? default, false, Get("name") ?? "", scope ?? HolidayScope.Firm, null, null, null, null, null, false,
                    null, null, false, ImportStatus.Refused, "invalid-line", new Dictionary<string, string> { ["line"] = number.ToString(CultureInfo.InvariantCulture) }, number));
                continue;
            }

            yield return new(key, ImportOrigin.Csv, date.Value, Yes(Get("every_year")), Get("name")!, scope.Value,
                scope == HolidayScope.National ? HolidayScopes.DefaultCountry : null, Get("uf")?.ToUpperInvariant(), Get("municipality_code"), office?.Id,
                hours, Yes(Get("counts_for_deadlines")), null, null, true, ImportStatus.New, null, null, number);
        }
    }

    private static HolidayScope? Scope(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "firm" or "todo" or "todo o escritório" or "escritorio" or "escritório" => HolidayScope.Firm,
        "national" or "nacional" => HolidayScope.National,
        "state" or "estadual" => HolidayScope.State,
        "municipality" or "municipal" => HolidayScope.Municipality,
        "office" or "unidade" => HolidayScope.Office,
        null or "" => HolidayScope.Firm,
        _ => null,
    };

    private static bool Yes(string? text) => text?.Trim().ToLowerInvariant() is "s" or "sim" or "y" or "yes" or "true" or "1" or "x";
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ImportOrigin>))]
public enum ImportOrigin
{
    Law,
    Suggestion,
    Curated,
    Csv,
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ImportStatus>))]
public enum ImportStatus
{
    New,
    Exists,
    Refused,
}

/// <summary>One line of an import: what would be created, where it comes from, whether it is ticked, and its status.</summary>
public sealed record ImportLine(
    string Key, ImportOrigin Origin, DateOnly Date, bool EveryYear, string Name, HolidayScope Scope, string? CountryCode, string? Uf,
    string? MunicipalityCode, Guid? OfficeId, decimal? HoursOff, bool CountsForDeadlines, string? Code, string? Law, bool Ticked, ImportStatus Status,
    string? Problem, IReadOnlyDictionary<string, string>? Params, int? CsvLine)
{
    public FirmHolidayInput ToInput() => new(Date, EveryYear, Name, Scope, CountryCode, Uf, MunicipalityCode, OfficeId, HoursOff, CountsForDeadlines, Code);
}

/// <summary>A line's outcome: the holiday created, or why not.</summary>
public sealed record ImportResult(string Key, Guid? Id, string? Problem, IReadOnlyDictionary<string, string>? Params);
