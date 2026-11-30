using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Platform.Localities.Contracts;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>Brazilian addresses and their IBGE Municipality (ADR-0032), through the Localities module's Contracts.</summary>
internal static class AddressRules
{
    public static bool IsBrazilian(AddressData address) =>
        string.IsNullOrWhiteSpace(address.Country) || address.Country.Trim().Equals("BR", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A Brazilian address needs a Municipality when it is new or changed. One already saved without a Municipality (migrated
    /// text that matched none, with Data Issue <c>unknown-municipality</c>) may stay as it is until someone edits it.
    /// </summary>
    public static Func<AddressData, bool> NeedsMunicipality(IEnumerable<Address> saved)
    {
        var withoutMunicipality = saved.Where(a => a.MunicipalityCode is null).ToDictionary(a => a.Id);
        return input => input.Id is not { } id || !withoutMunicipality.TryGetValue(id, out var before) || !before.SamePlaceAs(AsSaved(input));
    }

    /// <summary>
    /// A new or changed foreign address's country must exist. Every Municipality code sent must exist; a new or changed address cannot point at an inactive one (IBGE no longer lists
    /// it). The database refuses an unknown code too (foreign key); this says which field, in the User's terms.
    /// </summary>
    public static async Task<List<FieldProblem>> CheckMunicipalitiesAsync(
        ILocalities localities, PersonData data, IEnumerable<Address> saved, string prefix, CancellationToken ct)
    {
        var problems = new List<FieldProblem>();
        // Archived addresses are kept as they were and not checked (ADR-0035 §3): seen here as Brazilian without a code, they pass.
        var addresses = (data.Addresses ?? []).Select(a => a.Archived ? a with { Country = "BR", MunicipalityCode = null } : a).ToList();

        var unchanged = saved.ToDictionary(a => a.Id);
        bool Unchanged(AddressData a) => a.Id is { } id && unchanged.TryGetValue(id, out var before) && before.SamePlaceAs(AsSaved(a));

        // A foreign address's country must be an ISO 3166-1 country (the validator checked the format). One saved earlier and
        // left unchanged is exempt: a migrated address may hold a legacy code until someone edits it (no country foreign key yet).
        if (addresses.Any(a => !IsBrazilian(a) && !Unchanged(a)))
        {
            var countries = (await localities.CountriesAsync(ct)).Select(c => c.IsoCode).ToHashSet(StringComparer.Ordinal);
            for (var i = 0; i < addresses.Count; i++)
            {
                if (!IsBrazilian(addresses[i]) && !Unchanged(addresses[i])
                    && addresses[i].Country?.Trim().ToUpperInvariant() is { Length: 2 } country && country.All(char.IsAsciiLetter) && !countries.Contains(country))
                {
                    problems.Add(new($"{prefix}.addresses[{i}].country", "invalid-country", "No country has this ISO code."));
                }
            }
        }

        var codes = addresses.Where(IsBrazilian).Select(a => a.MunicipalityCode?.Trim()).OfType<string>().Where(LocalityNames.IsMunicipalityCode).ToList();
        if (codes.Count == 0)
        {
            return problems;
        }

        var known = await localities.MunicipalitiesAsync(codes, ct);
        for (var i = 0; i < addresses.Count; i++)
        {
            var a = addresses[i];
            if (!IsBrazilian(a) || a.MunicipalityCode?.Trim() is not { } code || !LocalityNames.IsMunicipalityCode(code))
            {
                continue;
            }

            if (!known.TryGetValue(code, out var municipality))
            {
                problems.Add(new($"{prefix}.addresses[{i}].municipalityCode", "unknown-municipality", "No Municipality has this IBGE code."));
            }
            else if (!municipality.Active && !Unchanged(a))
            {
                problems.Add(new($"{prefix}.addresses[{i}].municipalityCode", "inactive-municipality",
                    $"{municipality.Name}/{municipality.Uf} no longer exists in IBGE's territorial division. Choose the current Municipality."));
            }
        }

        return problems;
    }

    /// <summary>The city and state to show for each address: its Municipality's, or its own free text.</summary>
    public static async Task<IReadOnlyDictionary<string, MunicipalityView>> MunicipalitiesOfAsync(ILocalities localities, IEnumerable<Address> addresses, CancellationToken ct)
    {
        var codes = addresses.Select(a => a.MunicipalityCode).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return codes.Count == 0 ? new Dictionary<string, MunicipalityView>() : await localities.MunicipalitiesAsync(codes, ct);
    }

    private static Address AsSaved(AddressData input)
    {
        var probe = new Address(Guid.Empty);
        probe.Set(input);
        return probe;
    }
}
