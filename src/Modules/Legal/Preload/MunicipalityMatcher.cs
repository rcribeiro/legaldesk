using System.Text.RegularExpressions;
using LegalDesk.Platform.Localities.Contracts;

namespace LegalDesk.Modules.Legal.Preload;

/// <summary>
/// Matches a LegalDesk 12 city (CAD_CIDADE) to an IBGE Municipality (ADR-0032; docs/specs/migration-clients-matters.md).
/// No legacy column reliably holds the IBGE code, so in order:
/// <list type="number">
/// <item><c>CODIGO_IBGE</c>, when the install has it and someone filled it in (the back-office city form), and the
/// Municipality is in the city's UF when that is known;</item>
/// <item><c>CODIGO</c> or <c>CODIGO2</c> holding a 7-digit IBGE code (the back-office reference data writes it in both),
/// or <c>CODIGO</c> as the Protheus sync writes it, <c>UF_CODMUN</c> (e.g. <c>SP_50308</c>), whose 5 digits follow the
/// state's IBGE code. Both only when the Municipality is in the city's UF, so a SISJURI <c>CIDNCODIGO</c> or another
/// system's number that happens to look like a code is never taken;</item>
/// <item>name and UF, ignoring case, accents and punctuation.</item>
/// </list>
/// </summary>
internal sealed partial class MunicipalityMatcher
{
    private readonly Dictionary<string, MunicipalityView> _byCode;
    private readonly Dictionary<(string Uf, string Name), MunicipalityView> _byName;
    private readonly Dictionary<string, string> _stateCode;

    public MunicipalityMatcher(IEnumerable<MunicipalityView> municipalities)
    {
        var all = municipalities.ToList();
        _byCode = all.ToDictionary(m => m.IbgeCode, StringComparer.Ordinal);
        // Names are unique within a UF in IBGE's division; should an inactive and an active one share a name, the active wins.
        _byName = all.OrderBy(m => m.Active).GroupBy(m => (m.Uf, LocalityNames.Normalize(m.Name)))
            .ToDictionary(g => g.Key, g => g.Last());
        // A Municipality's code starts with its state's IBGE code (35 for SP).
        _stateCode = all.GroupBy(m => m.Uf).ToDictionary(g => g.Key, g => g.First().IbgeCode[..2], StringComparer.Ordinal);
    }

    public MunicipalityMatch Match(LegacyCity city)
    {
        var uf = city.Uf?.Trim().ToUpperInvariant();
        // Typed by hand, so checked against the city's UF too when it is known; a mismatch falls through to the name.
        if (city.IbgeCode?.Trim() is { } ibge && LocalityNames.IsMunicipalityCode(ibge) && _byCode.TryGetValue(ibge, out var byIbge)
            && (string.IsNullOrEmpty(uf) || byIbge.Uf == uf))
        {
            return new(byIbge.IbgeCode, MunicipalityMatchKind.IbgeCode);
        }

        foreach (var candidate in new[] { city.Code, city.Code2 }.Select(c => c?.Trim()).Append(ProtheusCode(city.Code)))
        {
            if (LocalityNames.IsMunicipalityCode(candidate) && _byCode.TryGetValue(candidate!, out var byLegacy) && byLegacy.Uf == uf)
            {
                return new(byLegacy.IbgeCode, MunicipalityMatchKind.LegacyCode);
            }
        }

        if (!string.IsNullOrWhiteSpace(city.Name) && uf is { Length: > 0 }
            && _byName.TryGetValue((uf, LocalityNames.Normalize(city.Name)), out var byName))
        {
            return new(byName.IbgeCode, MunicipalityMatchKind.NameAndUf);
        }

        return new(null, MunicipalityMatchKind.None);
    }

    /// <summary><c>SP_50308</c> (Protheus CC2_EST + CC2_CODMUN) → <c>3550308</c>; null for anything else.</summary>
    private string? ProtheusCode(string? code) =>
        code is not null && ProtheusPattern().Match(code.Trim()) is { Success: true } m && _stateCode.TryGetValue(m.Groups["uf"].Value, out var state)
            ? state + m.Groups["mun"].Value
            : null;

    [GeneratedRegex("^(?<uf>[A-Z]{2})_(?<mun>[0-9]{5})$")]
    private static partial Regex ProtheusPattern();
}

/// <summary>A legacy city as the address query reads it: CAD_CIDADE's codes and name, and its UF.</summary>
internal sealed record LegacyCity(string? IbgeCode, string? Code, string? Code2, string? Name, string? Uf);

internal enum MunicipalityMatchKind
{
    None,
    IbgeCode,
    LegacyCode,
    NameAndUf,
}

internal sealed record MunicipalityMatch(string? Code, MunicipalityMatchKind Kind);
