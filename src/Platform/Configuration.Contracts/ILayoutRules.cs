namespace LegalDesk.Platform.Configuration.Contracts;

/// <summary>
/// Applies a Layout's Conditions to one record: which fields are visible, required and read-only (ADR-0019, ADR-0023).
/// The browser runs the same rules (web/src/configuration/layout-rules.ts); tests/conformance/layouts.json keeps them identical.
/// <list type="bullet">
/// <item>A hidden section hides its fields; a hidden field is never required.</item>
/// <item>Required = a required Custom Field, or <c>requiredWhen</c> holds.</item>
/// <item>Fields of the entity that the record lacks are passed as null, so <c>matter.closingDate != null</c> works.</item>
/// <item>A Condition that fails at runtime falls back to the default (visible, not required, editable) and is logged.</item>
/// </list>
/// </summary>
public interface ILayoutRules
{
    /// <summary>The state of every field placed in the Layout, keyed by field (<c>status</c>, <c>custom.courtRegion</c>).</summary>
    IReadOnlyDictionary<string, FieldState> Evaluate(LayoutContext context);

    /// <summary>Visible required fields that are empty (null, blank text or an empty list): what blocks saving the record.</summary>
    IReadOnlyList<string> MissingRequired(LayoutContext context);
}

/// <summary>Everything a Layout's Conditions can read.</summary>
/// <param name="Record">Standard field values by name, plus <c>custom</c>: a dictionary of Custom Field values by key.</param>
/// <param name="User">The signed-in User: <c>id</c>, <c>login</c>, <c>roles</c>.</param>
/// <param name="Today">Today in the Tenant's time zone.</param>
public sealed record LayoutContext(
    ConfigurationDocument Configuration,
    Layout Layout,
    IConfigurableEntity Entity,
    IReadOnlyDictionary<string, object?> Record,
    LayoutUser User,
    DateOnly Today);

public sealed record LayoutUser(string Id, string Login, IReadOnlyList<string> Roles);

public sealed record FieldState(bool Visible, bool Required, bool ReadOnly);
