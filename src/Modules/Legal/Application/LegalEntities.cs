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
        new("stage", ExpressionType.Text),
        new("status", ExpressionType.Text),
        new("openedOn", ExpressionType.Date),
        new("closedOn", ExpressionType.Date),
        new("acceptsNewMatters", ExpressionType.Boolean),
        new("confidential", ExpressionType.Boolean),
        new("notes", ExpressionType.Text),
    ];
}
