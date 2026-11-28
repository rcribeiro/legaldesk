namespace LegalDesk.Architecture.Tests;

/// <summary>
/// ADR-0007: modules talk to each other only through Contracts.
/// <list type="bullet">
/// <item>A module may reference any module's <c>.Contracts</c> (including its own), never another module itself.</item>
/// <item>A <c>.Contracts</c> project may reference only other <c>.Contracts</c> projects.</item>
/// </list>
/// Hosts (LegalDesk.Host.*) compose modules and are exempt.
/// </summary>
public static class ModuleBoundaryRule
{
    private static readonly string[] ModulePrefixes = ["LegalDesk.Platform.", "LegalDesk.Modules."];
    private const string ContractsSuffix = ".Contracts";

    public static bool IsModule(string assembly) =>
        ModulePrefixes.Any(prefix => assembly.StartsWith(prefix, StringComparison.Ordinal));

    public static bool IsContracts(string assembly) => assembly.EndsWith(ContractsSuffix, StringComparison.Ordinal);

    public static bool IsAllowed(string from, string to) =>
        !IsModule(from) || !IsModule(to) || IsContracts(to);

    public static IReadOnlyList<string> Violations(IEnumerable<(string From, string To)> references) =>
        references
            .Where(r => !IsAllowed(r.From, r.To))
            .Select(r => $"{r.From} -> {r.To}")
            .Distinct()
            .OrderBy(v => v, StringComparer.Ordinal)
            .ToList();
}
