namespace LegalDesk.Platform.Configuration.Contracts;

/// <summary>
/// Validates a record of a configurable entity against the Tenant's published configuration, before it is saved:
/// Custom Field values (known keys, types, choice options) and the fields the Layout makes required (ADR-0019).
/// Business modules call it from their save path; it never touches their tables.
/// </summary>
public interface IRecordValidator
{
    /// <param name="entity">The configurable entity, e.g. <c>matter</c>.</param>
    /// <param name="record">Standard field values by name, plus <c>custom</c>: Custom Field values by key (plain values:
    /// string, number, bool, ISO date string, list of strings).</param>
    /// <param name="layout">The Layout the record was edited in; <c>default</c> when the screen has no choice.</param>
    /// <returns>Problems with paths such as <c>custom.courtRegion</c> or <c>title</c>; empty when valid.</returns>
    Task<IReadOnlyList<ConfigurationProblem>> ValidateAsync(
        string entity,
        IReadOnlyDictionary<string, object?> record,
        LayoutUser user,
        DateOnly today,
        CancellationToken cancellationToken,
        string layout = "default");
}
