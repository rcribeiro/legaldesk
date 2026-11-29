using System.Globalization;
using System.Text;

namespace LegalDesk.Platform.Localities.Contracts;

/// <summary>
/// Reference data of places (ADR-0032): countries (ISO 3166-1 alpha-2), Brazilian states (UF) and Municipalities, as IBGE
/// identifies them. Read-only; loaded into every Tenant schema by the Localities migrations. Municipalities are never
/// deleted: one IBGE no longer lists is kept, inactive.
/// </summary>
public interface ILocalities
{
    /// <summary>The 27 Brazilian states (26 states and the Federal District), by UF.</summary>
    Task<IReadOnlyList<StateView>> StatesAsync(CancellationToken cancellationToken);

    /// <summary>Every country, by ISO code, with its pt-BR name.</summary>
    Task<IReadOnlyList<CountryView>> CountriesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Active Municipalities whose name contains <paramref name="search"/>, ignoring case and accents, optionally of one
    /// UF; those starting with it first, then by name. At most <paramref name="limit"/> (1 to 100).
    /// </summary>
    Task<IReadOnlyList<MunicipalityView>> SearchMunicipalitiesAsync(string? uf, string? search, int limit, CancellationToken cancellationToken);

    /// <summary>The Municipalities with these IBGE codes (active or not); unknown codes are left out.</summary>
    Task<IReadOnlyDictionary<string, MunicipalityView>> MunicipalitiesAsync(IReadOnlyCollection<string> ibgeCodes, CancellationToken cancellationToken);

    /// <summary>Every Municipality, active or not (about 5,600), e.g. for the Pre-load to match legacy cities.</summary>
    Task<IReadOnlyList<MunicipalityView>> AllMunicipalitiesAsync(CancellationToken cancellationToken);
}

public sealed record CountryView(string IsoCode, string Name);

public sealed record StateView(string Uf, string IbgeCode, string Name);

/// <summary>A Municipality: its 7-digit IBGE code (e.g. 3550308, São Paulo), its name and its state's UF.</summary>
public sealed record MunicipalityView(string IbgeCode, string Name, string Uf, bool Active);

/// <summary>How place names are compared (search and the Pre-load's matching): case, accents and punctuation ignored.</summary>
public static class LocalityNames
{
    /// <summary>
    /// Upper case without accents; apostrophes dropped (<c>Sant'Ana</c> → <c>SANTANA</c>), any other non-alphanumeric
    /// character a space, and spaces collapsed (<c>Embu-Guaçu</c> → <c>EMBU GUACU</c>).
    /// </summary>
    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "";
        }

        var builder = new StringBuilder(name.Length);
        var space = false;
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is '\'' or '’' or '`' or '´')
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(c))
            {
                if (space && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(char.ToUpperInvariant(c));
                space = false;
            }
            else
            {
                space = true;
            }
        }

        return builder.ToString();
    }

    /// <summary>True for a well-formed IBGE Municipality code: 7 digits.</summary>
    public static bool IsMunicipalityCode(string? code) => code is { Length: 7 } && code.All(char.IsAsciiDigit);
}
