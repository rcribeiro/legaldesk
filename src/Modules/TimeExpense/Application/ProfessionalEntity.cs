using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Contracts.Expressions;

namespace LegalDesk.Modules.TimeExpense.Application;

/// <summary>
/// Professional as a configurable entity (ADR-0019): the standard fields Layouts place and Conditions read
/// (<c>professional.partner</c>, <c>professional.category</c>). Period values are those of the current month.
/// </summary>
internal sealed class ProfessionalEntity : IConfigurableEntity
{
    public const string EntityName = "professional";

    public string Name => EntityName;

    public LocalizedText Label { get; } = new("Profissional", "Timekeeper", "Profesional");

    public IReadOnlyList<ExpressionField> StandardFields { get; } =
    [
        new("initials", ExpressionType.Text),
        new("name", ExpressionType.Text),
        new("displayName", ExpressionType.Text),
        new("barNumber", ExpressionType.Text),
        new("category", ExpressionType.Text),
        new("officeId", ExpressionType.Text),
        new("practiceGroupId", ExpressionType.Text),
        new("partner", ExpressionType.Boolean),
        new("reviewer", ExpressionType.Boolean),
        new("dailyHours", ExpressionType.Number),
        new("startedOn", ExpressionType.Date),
        new("leftOn", ExpressionType.Date),
        new("status", ExpressionType.Text),
        new("login", ExpressionType.Text),
        new("notes", ExpressionType.Text),
    ];
}
