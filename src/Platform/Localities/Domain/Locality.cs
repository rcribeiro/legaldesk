namespace LegalDesk.Platform.Localities.Domain;

/// <summary>A country, by its ISO 3166-1 alpha-2 code, with its pt-BR name (en and es are rendered by the browser).</summary>
public sealed class Country
{
    public string IsoCode { get; private set; } = "";
    public string Name { get; private set; } = "";
}

/// <summary>A Brazilian state or the Federal District: UF (SP), IBGE code (35) and name.</summary>
public sealed class State
{
    public string Uf { get; private set; } = "";
    public string IbgeCode { get; private set; } = "";
    public string Name { get; private set; } = "";
}

/// <summary>
/// A Municipality (glossary), by its 7-digit IBGE code. Never deleted: one a later IBGE release no longer lists (split or
/// merged) stays, inactive, so addresses that point at it keep pointing at something (ADR-0031, ADR-0032).
/// </summary>
public sealed class Municipality
{
    public string IbgeCode { get; private set; } = "";
    public string Name { get; private set; } = "";

    /// <summary>The name as <c>LocalityNames.Normalize</c> writes it, for portable accent- and case-insensitive search.</summary>
    public string SearchName { get; private set; } = "";

    public string Uf { get; private set; } = "";
    public bool Active { get; private set; }
}
