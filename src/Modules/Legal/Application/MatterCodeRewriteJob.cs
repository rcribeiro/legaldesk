using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.Jobs.Contracts;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>
/// Rewrites Matter Codes after a format change (ADR-0049 §3) on the worker's job runner (ADR-0047): every 30 s per Tenant, up to
/// 20 batches of 5,000 (100,000 Matters, about 20 s), so one Tenant's rewrite never holds the others' periodic jobs for long; 3
/// million Matters take about 15 minutes. Idempotent: a batch only reads Matters still in another format, and a Tenant with
/// nothing to rewrite costs one index probe.
/// </summary>
internal sealed class MatterCodeRewriteJob(IMatterCodeRewrite rewrite) : IPeriodicJob
{
    private const int BatchesPerRun = 20;

    public string Name => "legal.matter-code-rewrite";

    public TimeSpan Interval => TimeSpan.FromSeconds(30);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        for (var i = 0; i < BatchesPerRun && await rewrite.RunBatchAsync(cancellationToken) > 0; i++)
        {
        }
    }
}
