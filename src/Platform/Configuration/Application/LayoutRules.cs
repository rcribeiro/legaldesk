using System.Collections;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Contracts.Expressions;
using Microsoft.Extensions.Logging;

namespace LegalDesk.Platform.Configuration.Application;

/// <summary>Server side of <see cref="ILayoutRules"/>; the browser twin is web/src/configuration/layout-rules.ts.</summary>
internal sealed partial class LayoutRules(IExpressionEngine expressions, ILogger<LayoutRules> logger) : ILayoutRules
{
    public IReadOnlyDictionary<string, FieldState> Evaluate(LayoutContext context)
    {
        var variables = Variables(context);
        var customFields = context.Configuration.CustomFields.Where(f => f.Entity == context.Entity.Name).ToDictionary(f => "custom." + f.Key);
        var states = new Dictionary<string, FieldState>(StringComparer.Ordinal);

        foreach (var section in context.Layout.Sections)
        {
            var sectionVisible = Holds(section.VisibleWhen, variables, fallback: true);
            foreach (var field in section.Fields)
            {
                var visible = sectionVisible && Holds(field.VisibleWhen, variables, fallback: true);
                var required = visible && ((customFields.TryGetValue(field.Field, out var custom) && custom.Required) || Holds(field.RequiredWhen, variables, fallback: false, absent: false));
                var readOnly = visible && Holds(field.ReadOnlyWhen, variables, fallback: false, absent: false);
                states[field.Field] = new FieldState(visible, required, readOnly);
            }
        }
        return states;
    }

    public IReadOnlyList<string> MissingRequired(LayoutContext context) =>
        Evaluate(context).Where(s => s.Value.Required && IsEmpty(ValueOf(context.Record, s.Key))).Select(s => s.Key).ToList();

    /// <summary>The record with every standard and Custom Field present (null when absent), plus user and today.</summary>
    private static Dictionary<string, object?> Variables(LayoutContext context)
    {
        var record = context.Entity.StandardFields.ToDictionary(f => f.Name, f => context.Record.GetValueOrDefault(f.Name));
        var given = context.Record.GetValueOrDefault("custom") as IReadOnlyDictionary<string, object?> ?? new Dictionary<string, object?>();
        record["custom"] = context.Configuration.CustomFields
            .Where(f => f.Entity == context.Entity.Name)
            .ToDictionary(f => f.Key, f => given.GetValueOrDefault(f.Key));
        return new Dictionary<string, object?>
        {
            [context.Entity.Name] = record,
            ["user"] = new Dictionary<string, object?> { ["id"] = context.User.Id, ["login"] = context.User.Login, ["roles"] = context.User.Roles.ToList() },
            ["today"] = context.Today,
        };
    }

    private bool Holds(string? condition, Dictionary<string, object?> variables, bool fallback, bool absent = true)
    {
        if (string.IsNullOrWhiteSpace(condition))
        {
            return absent;
        }

        try
        {
            return expressions.EvaluateCondition(condition, variables);
        }
        catch (ExpressionException e)
        {
            LogConditionFailed(e.Message);
            return fallback;
        }
    }

    private static object? ValueOf(IReadOnlyDictionary<string, object?> record, string field) =>
        field.StartsWith("custom.", StringComparison.Ordinal)
            ? (record.GetValueOrDefault("custom") as IReadOnlyDictionary<string, object?>)?.GetValueOrDefault(field["custom.".Length..])
            : record.GetValueOrDefault(field);

    private static bool IsEmpty(object? value) => value switch
    {
        null => true,
        string s => string.IsNullOrWhiteSpace(s),
        ICollection c => c.Count == 0,
        _ => false,
    };

    [LoggerMessage(LogLevel.Warning, "A Layout Condition failed at runtime and its default was used: {Reason}")]
    private partial void LogConditionFailed(string reason);
}
