namespace LegalDesk.Platform.Migration.Contracts;

/// <summary>
/// An Intentional Divergence (glossary): a difference from the Legacy Solution's behaviour that a step reports as a warning
/// <paramref name="Code"/>. <paramref name="DecidedIn"/> is a code for the record of the decision, e.g. <c>adr-0030</c> or
/// <c>spec:clients-matters</c> (the Mapping Spec). The explanation and the decision's name, in pt-BR, en and es, live with
/// the report screen (<c>web/src/features/migration-report/messages.ts</c>, keys <c>divergence:*</c> and <c>decision:*</c>).
/// </summary>
public sealed record IntentionalDivergence(string Code, string DecidedIn);

/// <summary>What a Migration Run was (ADR-0017, ADR-0028). Stored as text.</summary>
public static class MigrationRunKind
{
    /// <summary>The dry run: reads and checks everything, writes nothing but this run's summary.</summary>
    public const string ReadinessScan = "readiness-scan";

    /// <summary>The Pre-load of the closed history, weeks before the Cutover; re-runnable.</summary>
    public const string PreLoad = "pre-load";

    /// <summary>The Delta, on the Cutover weekend (not built yet).</summary>
    public const string Delta = "delta";

    /// <summary>A Legacy Archive run recorded before the Migration Report existed: archive counts only.</summary>
    public const string ArchiveOnly = "archive";
}

/// <summary>
/// Keeps every Readiness Scan, Pre-load and Delta run in the Tenant, so the product can show the Migration Report (ADR-0028).
/// Implemented by the Migration module; called by the migration tool.
/// </summary>
public interface IMigrationRunLog
{
    /// <summary>Records that a run of <paramref name="kind"/> (see <see cref="MigrationRunKind"/>) started; returns its id.</summary>
    Task<Guid> StartAsync(string kind, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the run's summary: counts, codes and the legacy IDs of rows left behind, never names or values (ADR-0025).
    /// <paramref name="divergences"/> is every step's catalogue, so each warning code is stored with its decision.
    /// </summary>
    Task FinishAsync(Guid runId, PreloadReport report, IReadOnlyCollection<IntentionalDivergence> divergences, CancellationToken cancellationToken);
}
