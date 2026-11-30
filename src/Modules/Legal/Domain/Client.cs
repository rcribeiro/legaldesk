using System.Text.Json.Nodes;
using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Legal.Domain;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ClientStage>))]
public enum ClientStage
{
    Lead,
    Prospect,
    Active,
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<OpenStatus>))]
public enum OpenStatus
{
    Open,
    Closed,
}

/// <summary>A role of a Person: someone the Tenant represents and bills (glossary: Client, ADR-0024).</summary>
public sealed class Client : IVersioned
{
    private Client()
    {
        Code = CreatedBy = UpdatedBy = "";
        CustomFields = [];
    }

    public Guid Id { get; private set; }

    /// <summary>Sequential per Tenant for new Clients; the legacy code is kept on migration (ADR-0016).</summary>
    public string Code { get; private set; }

    public Guid PersonId { get; private set; }
    public Person Person { get; private set; } = null!;
    public ClientStage Stage { get; private set; }
    public OpenStatus Status { get; private set; }
    public DateOnly OpenedOn { get; private set; }
    public DateOnly? ClosedOn { get; private set; }
    public bool AcceptsNewMatters { get; private set; }
    public bool Confidential { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>
    /// The Professional answerable for the Client (glossary: Responsible Partner), the default for its new Matters. A plain id:
    /// its foreign key to Time &amp; Expense's <c>professional</c> is added by that module's migration <c>ProfessionalReferences</c>
    /// (ADR-0051).
    /// </summary>
    public Guid? ResponsiblePartnerId { get; private set; }

    /// <summary>The Client Group the Client belongs to (a Reference List).</summary>
    public Guid? ClientGroupId { get; private set; }

    public ClientGroup? ClientGroup { get; private set; }

    /// <summary>Where a migrated row came from (ADR-0016), e.g. <c>ldesk.cad_cliente</c>; null for rows created here.</summary>
    public string? LegacySource { get; private set; }

    /// <summary>The legacy primary key; with <see cref="LegacySource"/> it makes the Pre-load re-runnable.</summary>
    public string? LegacyId { get; private set; }

    /// <summary>The Client becomes a role of the kept Person when its Person is merged (ADR-0028).</summary>
    internal void MoveTo(Person person, string user, DateTimeOffset now)
    {
        Person = person;
        PersonId = person.Id;
        UpdatedBy = user;
        UpdatedAt = now;
    }

    internal void SetLegacyKey(string source, string id)
    {
        LegacySource = source;
        LegacyId = id;
    }

    /// <summary>Pre-load only: the Responsible Partner as the legacy system has it (ADR-0017), whatever its role today.</summary>
    internal void ApplyLegacyResponsiblePartner(Guid? professionalId) => ResponsiblePartnerId = professionalId;

    /// <summary>Custom Field values by key (jsonb), validated against the published configuration.</summary>
    public JsonObject CustomFields { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string UpdatedBy { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    /// <summary>Optimistic concurrency (ADR-0026): checked on update, incremented on every save.</summary>
    /// <summary>Open Data Issues of this record (ADR-0028), kept up to date by the Data Issues module, for list filters.</summary>
    public int OpenDataIssues { get; private set; }

    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    public static Client Create(string code, Person person, ClientData data, string user, DateTimeOffset now)
    {
        var client = new Client
        {
            Id = Guid.CreateVersion7(now),
            Code = code,
            PersonId = person.Id,
            Person = person,
            Status = OpenStatus.Open,
            CreatedBy = user,
            CreatedAt = now,
        };
        client.Update(data, user, now);
        return client;
    }

    public void Update(ClientData data, string user, DateTimeOffset now)
    {
        Stage = data.Stage;
        OpenedOn = data.OpenedOn;
        AcceptsNewMatters = data.AcceptsNewMatters;
        Confidential = data.Confidential;
        Notes = string.IsNullOrWhiteSpace(data.Notes) ? null : data.Notes.Trim();
        ResponsiblePartnerId = data.ResponsiblePartnerId;
        ClientGroupId = data.ClientGroupId;
        CustomFields = data.CustomFields?.DeepClone().AsObject() ?? [];
        UpdatedBy = user;
        UpdatedAt = now;
    }

    /// <summary>Pre-load only: the legacy code and status, as they are (ADR-0017).</summary>
    internal void ApplyLegacyState(string code, OpenStatus status, DateOnly? closedOn)
    {
        Code = code;
        Status = status;
        ClosedOn = status == OpenStatus.Closed ? closedOn : null;
    }

    public StatusChange Close(DateOnly closedOn, string reason, string user, DateTimeOffset now)
    {
        if (Status == OpenStatus.Closed)
        {
            throw new DomainException("already-closed", "The Client is already closed.");
        }

        Status = OpenStatus.Closed;
        ClosedOn = closedOn;
        return StatusChange.For(this, StatusChangeKind.Closed, reason, user, now);
    }

    public StatusChange Reopen(string reason, string user, DateTimeOffset now)
    {
        if (Status == OpenStatus.Open)
        {
            throw new DomainException("already-open", "The Client is already open.");
        }

        Status = OpenStatus.Open;
        ClosedOn = null;
        return StatusChange.For(this, StatusChangeKind.Reopened, reason, user, now);
    }
}

public sealed record ClientData(
    ClientStage Stage,
    DateOnly OpenedOn,
    bool AcceptsNewMatters,
    bool Confidential,
    string? Notes,
    JsonObject? CustomFields,
    Guid? ResponsiblePartnerId = null,
    Guid? ClientGroupId = null);
