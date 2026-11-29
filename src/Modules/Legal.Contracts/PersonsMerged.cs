namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// Persons were merged into one (ADR-0028). Every module that references Persons implements this and moves its references
/// from the merged Persons to the kept one (ADR-0031: the merged Persons stay as tombstones, so nothing dangles meanwhile).
/// </summary>
public interface IPersonsMergedHandler
{
    Task OnPersonsMergedAsync(Guid keptPersonId, IReadOnlyCollection<Guid> mergedPersonIds, CancellationToken cancellationToken);
}
