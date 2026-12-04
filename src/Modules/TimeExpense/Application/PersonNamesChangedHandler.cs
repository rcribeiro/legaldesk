using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Messaging.Contracts;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Legal renamed a Person (<see cref="PersonNamesChanged"/>): a Professional without a display name shows its Person's name in the
/// review grid's choices, so their version stamp moves and the next read loads the new name. Idempotent: one more increment is harmless.
/// </summary>
internal sealed class PersonNamesChangedHandler(TimeExpenseDbContext db) : IOutboxHandler
{
    public string Kind => PersonNamesChanged.Kind;

    public async Task<bool> HandleAsync(OutboxMessage message, Func<Task> saveProgress, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        await db.BumpChoicesGenerationAsync(cancellationToken);
        return true;
    }
}
