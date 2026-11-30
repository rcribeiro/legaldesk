using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Contracts.Expressions;

namespace LegalDesk.Modules.Legal.Application;

/// <summary>Client as a configurable entity: the standard fields Layouts place and Conditions read (<c>client.stage</c>).</summary>
internal sealed class ClientEntity : IConfigurableEntity
{
    public const string EntityName = "client";

    public string Name => EntityName;

    public LocalizedText Label { get; } = new("Cliente", "Client", "Cliente");

    public IReadOnlyList<ExpressionField> StandardFields { get; } =
    [
        new("code", ExpressionType.Text),
        new("kind", ExpressionType.Text),
        new("name", ExpressionType.Text),
        new("tradeName", ExpressionType.Text),
        new("taxId", ExpressionType.Text),
        new("stateRegistration", ExpressionType.Text),
        new("municipalRegistration", ExpressionType.Text),
        new("email", ExpressionType.Text),
        new("phone", ExpressionType.Text),
        new("socialProfiles", ExpressionType.Text), // the main Social Profile's handle; the list is edited in its place (ADR-0035)
        new("stage", ExpressionType.Text),
        new("status", ExpressionType.Text),
        new("openedOn", ExpressionType.Date),
        new("closedOn", ExpressionType.Date),
        new("acceptsNewMatters", ExpressionType.Boolean),
        new("confidential", ExpressionType.Boolean),
        new("notes", ExpressionType.Text),
        new("responsiblePartnerId", ExpressionType.Text),
        new("clientGroupId", ExpressionType.Text),
    ];
}

/// <summary>Matter as a configurable entity (<c>matter.title</c>, <c>matter.client.stage</c>).</summary>
internal sealed class MatterEntity : IConfigurableEntity
{
    public const string EntityName = "matter";

    public string Name => EntityName;

    public LocalizedText Label { get; } = new("Caso", "Matter", "Asunto");

    public IReadOnlyList<ExpressionField> StandardFields { get; } =
    [
        new("number", ExpressionType.Text),
        new("title", ExpressionType.Text),
        new("description", ExpressionType.Text),
        new("status", ExpressionType.Text),
        new("openedOn", ExpressionType.Date),
        new("closedOn", ExpressionType.Date),
        new("confidential", ExpressionType.Boolean),
        new("responsiblePartnerId", ExpressionType.Text),
        new("requestingProfessionalId", ExpressionType.Text),
        new("originatingProfessionalId", ExpressionType.Text),
        new("reviewerProfessionalId", ExpressionType.Text),
        new("officeId", ExpressionType.Text),
        new("practiceAreaId", ExpressionType.Text),
        new("practiceSubareaId", ExpressionType.Text),
        ExpressionField.Record("client",
            new ExpressionField("code", ExpressionType.Text),
            new ExpressionField("name", ExpressionType.Text),
            new ExpressionField("kind", ExpressionType.Text),
            new ExpressionField("stage", ExpressionType.Text)),
    ];
}
