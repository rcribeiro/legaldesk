using LegalDesk.Platform.Configuration.Contracts.Expressions;
using LegalDesk.Platform.Configuration.Infrastructure.Expressions;

namespace LegalDesk.Configuration.Tests;

/// <summary>The checks a Tenant Admin gets when saving a Condition or Formula.</summary>
public sealed class ExpressionCheckTests
{
    private static readonly IExpressionEngine Engine = new CelExpressionEngine();

    private static readonly ExpressionSchema Schema = new(
        ExpressionField.Record("matter",
            new("status", ExpressionType.Text),
            new("claimValue", ExpressionType.Money),
            new("openingDate", ExpressionType.Date),
            ExpressionField.Record("client", new ExpressionField("name", ExpressionType.Text)),
            ExpressionField.ListOf("parties", new("name", ExpressionType.Text), new("role", ExpressionType.Text))),
        ExpressionField.Record("user", new("login", ExpressionType.Text), new("roles", ExpressionType.List)),
        new("today", ExpressionType.Date));

    [Theory]
    [InlineData("matter.status == 'Closed'")]
    [InlineData("matter.client.name.startsWith('ACME') && matter.claimValue > 500000.0")]
    [InlineData("matter.parties.exists(p, p.role == 'Autor')")]
    [InlineData("matter.parties.all(p, size(p.name) > 0)")]
    [InlineData("matter.parties[0].name == 'Parte A'")]
    [InlineData("'tenant-admin' in user.roles || matter.status != 'Closed'")]
    [InlineData("daysBetween(today, matter.openingDate) <= 5")]
    [InlineData("roundAbnt(matter.claimValue * 0.0465, 2)")]
    [InlineData("matter.status.lowerAscii() == 'open'")]
    [InlineData("has(matter.client)")]
    public void Valid_expressions_have_no_problems(string expression) =>
        Assert.Empty(Engine.Check(expression, Schema));

    [Theory]
    [InlineData("matter.stauts == 'Open'", "unknown-field", "matter.stauts")]
    [InlineData("matter.client.nmae == 'X'", "unknown-field", "matter.client.nmae")]
    [InlineData("case.status == 'Open'", "unknown-field", "case")]
    [InlineData("matter.parties.exists(p, p.rol == 'Autor')", "unknown-field", "p.rol")]
    [InlineData("matter.parties[0].nam == 'X'", "unknown-field", "matter.parties[].nam")]
    [InlineData("matter.status.toUpper() == 'OPEN'", "unknown-function", "toUpper")]
    [InlineData("sql('select 1')", "unknown-function", "sql")]
    [InlineData("matter.status ==", "syntax", null)]
    [InlineData("matter.status == 'Open", "syntax", null)]
    public void Problems_name_the_code_and_path(string expression, string code, string? path)
    {
        var problem = Assert.Single(Engine.Check(expression, Schema));
        Assert.Equal(code, problem.Code);
        Assert.Equal(path, problem.Path);
    }

    [Fact]
    public void Every_unknown_field_is_reported_once()
    {
        var problems = Engine.Check("matter.a == 1 && matter.b == 2 && matter.a == 3", Schema);
        Assert.Equal(["matter.a", "matter.b"], problems.Select(p => p.Path));
    }
}
