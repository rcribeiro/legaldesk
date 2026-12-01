namespace LegalDesk.Platform.Migration.Contracts;

/// <summary>
/// The one definition of an open legacy pre-bill, shared by the Pre-load steps (docs/specs/prebill-emission.md §6.3; ADR-0055 §6).
/// LegalDesk 12 <c>FAT_PREFATURA.SITUACAO</c> (<c>Model/Models/PreFatura.cs:95</c>: <c>(FT)|P|R|D|F|C|A</c>): pending, reviewed, being
/// unlocked, to bill and under analysis are open; canceled (<c>C</c>) and invoiced (<c>FT</c>) are closed.
/// </summary>
public static class LegacyPrebills
{
    public const string Canceled = "C";

    public const string Invoiced = "FT";

    public static readonly IReadOnlyList<string> OpenSituations = ["P", "R", "D", "F", "A"];

    public static bool IsOpen(string? situation) => situation is not null && OpenSituations.Contains(situation);
}
