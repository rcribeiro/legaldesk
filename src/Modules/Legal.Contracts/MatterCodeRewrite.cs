namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// Rewrites every Matter Code after the Tenant Admin changes the format (ADR-0049 §3, docs/specs/matter-numbering.md): in
/// batches of 5,000, in the worker, while search still finds Matters by client code and number. The worker host calls
/// <see cref="RunBatchAsync"/> for each Tenant until it returns 0.
/// </summary>
public interface IMatterCodeRewrite
{
    /// <summary>The format in force and how many Matters already carry it.</summary>
    Task<MatterCodeStatus> StatusAsync(CancellationToken cancellationToken);

    /// <summary>Rewrites up to one batch of Matters still written with another format; returns how many (0: done).</summary>
    Task<int> RunBatchAsync(CancellationToken cancellationToken);
}

/// <summary>The settings screen's "Atualizando códigos: n de N" (done when <paramref name="Rewritten"/> equals <paramref name="Total"/>).</summary>
public sealed record MatterCodeStatus(string Format, long Total, long Rewritten);
