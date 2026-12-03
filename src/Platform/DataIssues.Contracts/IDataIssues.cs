namespace LegalDesk.Platform.DataIssues.Contracts;

/// <summary>
/// Data Issues (glossary; ADR-0028): flags on records migrated with imperfect legacy data. The Tenant owns them: they are
/// resolved by fixing the record (the owning module calls <see cref="ResolveAsync"/> after a valid save) or accepted as they
/// are, with a reason, by a Tenant Admin. One issue per record and code.
/// </summary>
public interface IDataIssues
{
    /// <summary>
    /// The Pre-load's view of <paramref name="entity"/>: <paramref name="issues"/> are raised (or refreshed, reopened when
    /// they had been resolved; an accepted issue stays accepted), and every other open migration issue of the given records
    /// is resolved, because the legacy data was fixed. When several steps raise issues on the same records (e.g. Legal's step
    /// 100 and its Professional references, step 205), each passes <paramref name="owns"/>, the codes it raises, so it never
    /// resolves another step's issues.
    /// </summary>
    Task SyncMigrationIssuesAsync(
        string entity, IReadOnlyCollection<Guid> recordIds, IReadOnlyCollection<DataIssueInput> issues, CancellationToken cancellationToken,
        Func<string, bool>? owns = null);

    /// <summary>
    /// Raises one migration issue outside a Pre-load, e.g. when a Person merge moves migrated data that still has the issue
    /// to the kept record (ADR-0028). An existing issue of that record and code is refreshed: reopened if it was resolved,
    /// while an acceptance stands. A later Pre-load treats it like any other migration issue.
    /// </summary>
    Task RaiseMigrationIssueAsync(DataIssueInput issue, CancellationToken cancellationToken);

    /// <summary>Resolves the record's open issues with these codes (all of them when <paramref name="codes"/> is null).</summary>
    Task ResolveAsync(string entity, Guid recordId, IReadOnlyCollection<string>? codes, string resolvedBy, CancellationToken cancellationToken);

    /// <summary>
    /// Resolves the open issues with these <paramref name="codes"/> of many records at once (a bulk action's batch): one read per
    /// 500 records, one save, one notification.
    /// </summary>
    Task ResolveAsync(string entity, IReadOnlyCollection<Guid> recordIds, IReadOnlyCollection<string> codes, string resolvedBy, CancellationToken cancellationToken);

    /// <summary>The record's issues, open first.</summary>
    Task<IReadOnlyList<DataIssueView>> ForRecordAsync(string entity, Guid recordId, CancellationToken cancellationToken);
}

/// <summary>
/// An issue to raise. <paramref name="LegacyValue"/> is the value the legacy system had (e.g. an invalid CPF): it is the
/// Tenant's own data, shown to its Users, never to engineering or agents (ADR-0025).
/// </summary>
public sealed record DataIssueInput(string Entity, Guid RecordId, string Code, string? LegacyId, string? LegacyValue);

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<DataIssueStatus>))]
public enum DataIssueStatus
{
    Open,
    Resolved,
    Accepted,
}

public sealed record DataIssueView(
    Guid Id, string Entity, Guid RecordId, string Code, DataIssueStatus Status, string? LegacyId, string? LegacyValue,
    DateTimeOffset RaisedAt, DateTimeOffset? ClosedAt, string? ClosedBy, string? Note);

/// <summary>
/// Implemented by each module that owns records with Data Issues: a label and a screen link per record, for the Data Issues
/// list and export (e.g. "100 · Indústria Exemplo", "/clients/{id}").
/// </summary>
public interface IDataIssueRecords
{
    IReadOnlyCollection<string> Entities { get; }

    Task<IReadOnlyDictionary<Guid, DataIssueRecord>> DescribeAsync(string entity, IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken);

    /// <summary>
    /// The number of open issues of these records changed: the module keeps it on its own rows, so its lists can filter by
    /// "Com pendências" without reading another module's tables (ADR-0007).
    /// </summary>
    Task OpenIssuesChangedAsync(string entity, IReadOnlyDictionary<Guid, int> openIssues, CancellationToken cancellationToken);

    /// <summary>
    /// The Permission a User needs to see this entity's issues (their legacy values may be money, e.g. a legacy rate, ADR-0036 §11);
    /// null when anyone who sees the list or the record may.
    /// </summary>
    string? ReadPermission(string entity) => null;

    /// <summary>
    /// The Permission a User needs to see this issue's legacy value as it is (e.g. an invalid CPF needs <c>persons.view-tax-ids</c>,
    /// ADR-0036 §11, LGPD); null when anyone who sees the issue may. Without it the value is shown through
    /// <see cref="MaskLegacyValue"/>, and the list can't be filtered or sorted by legacy value.
    /// </summary>
    string? LegacyValuePermission(string entity, string code) => null;

    /// <summary>Every Permission <see cref="LegacyValuePermission"/> may answer: filtering or sorting by legacy value needs them all.</summary>
    IReadOnlyCollection<string> LegacyValuePermissions => [];

    /// <summary>The legacy value as shown to a User without <see cref="LegacyValuePermission"/>.</summary>
    string? MaskLegacyValue(string entity, string code, string? value) => value;
}

public sealed record DataIssueRecord(string Label, string? Link);
