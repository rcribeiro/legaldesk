namespace LegalDesk.Modules.TimeExpense.Contracts;

/// <summary>The Tenant's Code Sets (ADR-0037 §1) as other modules see them; Billing checks a Profile's set with it.</summary>
public interface IEbillingCodeSets
{
    /// <summary>The sets with these ids that exist; unknown ids are left out.</summary>
    Task<IReadOnlyDictionary<Guid, CodeSetRef>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}

/// <summary>A Code Set: its id, key (copied onto entries), name and whether it can still be chosen for a Profile.</summary>
public sealed record CodeSetRef(Guid Id, string Key, string Name, bool Active);
