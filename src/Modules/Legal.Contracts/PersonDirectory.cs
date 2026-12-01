namespace LegalDesk.Modules.Legal.Contracts;

/// <summary>
/// Read access to Persons for the modules whose roles point at them (ADR-0024, ADR-0033), e.g. a Professional in
/// Time &amp; Expense. Persons are created and edited only through Legal's own API.
/// </summary>
public interface IPersonDirectory
{
    /// <summary>The Persons with these ids (merged ones included, with <see cref="PersonSummary.MergedIntoId"/>).</summary>
    Task<IReadOnlyDictionary<Guid, PersonSummary>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Persons that are not merged whose name contains <paramref name="text"/> (ignoring case) or whose CPF/CNPJ starts with
    /// its digits, ordered by name. Without <paramref name="fullTaxIds"/> (the User lacks <c>persons.view-tax-ids</c>) a CPF never
    /// matches and every CPF in the results is masked (<c>***.456.789-**</c>); a CNPJ is public company data (ADR-0036 §11, LGPD).
    /// </summary>
    Task<IReadOnlyList<PersonSummary>> SearchAsync(string text, int limit, bool fullTaxIds, CancellationToken cancellationToken);

    /// <summary>
    /// Pre-load: the Persons migrated from these legacy rows (e.g. source <c>ldesk.cad_pessoa</c>), by legacy ID. A Person
    /// the Tenant merged resolves to the one it was merged into (ADR-0028).
    /// </summary>
    Task<IReadOnlyDictionary<string, Guid>> FindByLegacyIdsAsync(string legacySource, IReadOnlyCollection<string> legacyIds, CancellationToken cancellationToken);

    /// <summary>The addresses of these Persons, main first (e.g. to choose a Payor's billing address, ADR-0045 §4).</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<PersonAddressSummary>>> AddressesAsync(IReadOnlyCollection<Guid> personIds, CancellationToken cancellationToken);

    /// <summary>
    /// The e-mails, phones and addresses of these Persons, main first, archived ones included and flagged (ADR-0035 §3): a role
    /// (an Invoice Contact, ADR-0035 §7) shows and validates its choices with them; an archived one falls back to the main one.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, PersonContactPoints>> ContactPointsAsync(IReadOnlyCollection<Guid> personIds, CancellationToken cancellationToken);
}

/// <summary>A Person's Contact Points as other modules see them (ADR-0035 §1).</summary>
public sealed record PersonContactPoints(
    Guid PersonId, IReadOnlyList<ContactPointSummary> Emails, IReadOnlyList<ContactPointSummary> Phones, IReadOnlyList<ContactPointSummary> Addresses);

/// <summary>One Contact Point, as one line ("maria@contabil.example (Financeiro)"); <paramref name="Archived"/> ones are never offered.</summary>
public sealed record ContactPointSummary(Guid Id, string Label, bool Main, bool Archived);

/// <summary>An address of a Person, as one line ("Rua Exemplo, 100 – São Paulo/SP").</summary>
public sealed record PersonAddressSummary(Guid Id, Guid PersonId, string Label, bool Main);

/// <summary>A Person as other modules see it. <paramref name="Kind"/> is Individual, Company or Foreign.</summary>
public sealed record PersonSummary(Guid Id, string Kind, string Name, string? TaxId, string? Email, Guid? MergedIntoId);

/// <summary>Names shared with other modules.</summary>
public static class PersonKinds
{
    public const string Individual = "Individual";
    public const string Company = "Company";
    public const string Foreign = "Foreign";
}

/// <summary>Legacy sources of Legal's migrated rows (ADR-0016), for other modules' Pre-load steps.</summary>
public static class LegalLegacySources
{
    /// <summary>Persons migrated from LegalDesk 12 <c>CAD_PESSOA</c>.</summary>
    public const string Person = "ldesk.cad_pessoa";

    /// <summary>Clients migrated from LegalDesk 12 <c>CAD_CLIENTE</c>.</summary>
    public const string Client = "ldesk.cad_cliente";

    /// <summary>Matters migrated from LegalDesk 12 <c>CAD_CASO</c>.</summary>
    public const string Matter = "ldesk.cad_caso";
}
