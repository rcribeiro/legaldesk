using LegalDesk.Modules.Billing.Application.Invoices;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The issue job's checkpoints for one test host (invoices.md §3.4.3 item iv): <see cref="At"/> is called at each
/// <see cref="IssueCheckpoint"/> with the Pre-bill's id. Registered per factory, so a hook never reaches another test's jobs.
/// </summary>
internal sealed class TestCheckpoints : IIssueCheckpoints
{
    public Func<string, Guid, Task>? At { get; set; }

    public Task AtAsync(string point, Guid prebillId) => At is { } hook ? hook(point, prebillId) : Task.CompletedTask;
}
