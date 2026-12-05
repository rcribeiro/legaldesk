using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Platform.Configuration.WorkflowTemplates;

/// <summary>
/// A Workflow Template file as written in the repository (<c>WorkflowTemplates/&lt;key&gt;.json</c>, <c>workflow-template.schema.json</c>;
/// ADR-0059 §1, §7; docs/specs/workflow-templates.md §3.1). Read strictly: an unknown or missing property fails the load.
/// </summary>
public sealed record WorkflowTemplateFile(
    string Key,
    int Version,
    LocalizedText Name,
    LocalizedText Summary,
    IReadOnlyList<string> Scope,
    IReadOnlyList<string> OutOfScope,
    IReadOnlyDictionary<string, string> Pending,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Grants,
    IReadOnlyDictionary<string, JsonElement> Settings,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    internal static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    public static WorkflowTemplateFile Parse(string json) =>
        JsonSerializer.Deserialize<WorkflowTemplateFile>(json, Strict) ?? throw new JsonException("A Workflow Template file is empty.");

    /// <summary>A list of keys with family wildcards (<c>prebills.*</c>) expanded over <paramref name="catalogue"/>.</summary>
    public static IEnumerable<string> Expand(IEnumerable<string> keys, IReadOnlyCollection<string> catalogue) =>
        keys.SelectMany(k => k.EndsWith(".*", StringComparison.Ordinal)
            ? catalogue.Where(c => c.StartsWith(k[..^1], StringComparison.Ordinal))
            : [k]);
}

/// <summary>
/// A Workflow Template as the platform applies it: the file with its pending keys left out, its scope expanded over the shipped
/// Permissions, and only shipped Permissions and Settings (docs/specs/workflow-templates.md §3.1, declared-future keys). Immutable.
/// </summary>
public sealed class WorkflowTemplate
{
    private WorkflowTemplate(WorkflowTemplateFile file, string content, IReadOnlySet<string> permissions)
    {
        File = file;
        Content = content;
        var pending = file.Pending.Keys.ToFrozenSet(StringComparer.Ordinal);
        Scope = WorkflowTemplateFile.Expand(file.Scope, permissions)
            .Where(k => permissions.Contains(k) && !pending.Contains(k)).ToFrozenSet(StringComparer.Ordinal);
        Grants = file.Grants.ToFrozenDictionary(
            g => g.Key,
            g => (IReadOnlySet<string>)g.Value.Where(Scope.Contains).ToFrozenSet(StringComparer.Ordinal),
            StringComparer.Ordinal);
        Settings = file.Settings.Where(s => !pending.Contains(s.Key)).ToFrozenDictionary(s => s.Key, s => s.Value.Clone(), StringComparer.Ordinal);
    }

    public WorkflowTemplateFile File { get; }

    public string Key => File.Key;

    public int Version => File.Version;

    /// <summary>The file's text as released: stored on each application (workflow-templates.md §3.6).</summary>
    public string Content { get; }

    /// <summary>The shipped, non-pending Permissions the template governs.</summary>
    public IReadOnlySet<string> Scope { get; }

    /// <summary>Per built-in Profile key, the in-scope Permissions it grants. Every other in-scope Permission is not granted.</summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> Grants { get; }

    /// <summary>The non-pending template-eligible Settings and their values.</summary>
    public IReadOnlyDictionary<string, JsonElement> Settings { get; }

    /// <summary>
    /// The (built-in Profile, Permission) items an interview answer set rather than the file (docs/specs/workflow-templates.md §3.10):
    /// their baseline is recorded with the <c>interview</c> origin. Empty for a plain template.
    /// </summary>
    public IReadOnlySet<(string Profile, string Permission)> InterviewItems { get; private init; } = FrozenSet<(string, string)>.Empty;

    /// <summary>This template with an interview's adjustments applied to its grants (each already in scope, shipped and not a no-op).</summary>
    public WorkflowTemplate WithAdjustments(IEnumerable<InterviewAdjustment> adjustments)
    {
        var grants = Grants.ToDictionary(g => g.Key, g => g.Value.ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        var items = new HashSet<(string, string)>();
        foreach (var a in adjustments)
        {
            var set = grants[a.Profile];
            foreach (var p in a.Add)
            {
                set.Add(p);
                items.Add((a.Profile, p));
            }

            foreach (var p in a.Remove)
            {
                set.Remove(p);
                items.Add((a.Profile, p));
            }
        }

        return new WorkflowTemplate(this, grants.ToFrozenDictionary(g => g.Key, g => (IReadOnlySet<string>)g.Value.ToFrozenSet(StringComparer.Ordinal), StringComparer.Ordinal))
        {
            InterviewItems = items.ToFrozenSet(),
        };
    }

    private WorkflowTemplate(WorkflowTemplate source, IReadOnlyDictionary<string, IReadOnlySet<string>> grants)
    {
        File = source.File;
        Content = source.Content;
        Scope = source.Scope;
        Grants = grants;
        Settings = source.Settings;
    }

    /// <summary>Whether the template grants <paramref name="permission"/> to the built-in Profile <paramref name="builtInKey"/>.</summary>
    public bool Has(string builtInKey, string permission) => Grants.TryGetValue(builtInKey, out var set) && set.Contains(permission);

    public static WorkflowTemplate From(string json, IReadOnlySet<string> permissions) => new(WorkflowTemplateFile.Parse(json), json, permissions);
}

/// <summary>
/// The released Workflow Templates, parsed once per process from the assembly's embedded files into immutable objects. Not Tenant
/// data and not a cache keyed by Tenant (workflow-templates.md §4).
/// </summary>
public sealed class WorkflowTemplateCatalog
{
    /// <summary>The template whose grants the migrations seed: the baseline of an item with no recorded baseline (ADR-0059 §3).</summary>
    public const string CentralizedBilling = "centralized-billing";

    public const string SmallFirm = "small-firm";

    private const string ResourcePrefix = "WorkflowTemplates.";

    public WorkflowTemplateCatalog(IEnumerable<string> files)
    {
        var permissions = Permissions.All.Select(p => p.Key).ToFrozenSet(StringComparer.Ordinal);
        Templates = files.Select(f => WorkflowTemplate.From(f, permissions)).OrderBy(t => t.Key == CentralizedBilling ? 0 : 1).ThenBy(t => t.Key, StringComparer.Ordinal).ToList();
        if (Templates.Select(t => t.Key).Distinct(StringComparer.Ordinal).Count() != Templates.Count)
        {
            throw new InvalidOperationException("Two Workflow Template files have the same key.");
        }

        Centralized = Templates.FirstOrDefault(t => t.Key == CentralizedBilling)
            ?? throw new InvalidOperationException($"The Workflow Template '{CentralizedBilling}' is missing: it is the baseline of every Tenant.");
    }

    /// <summary>The released templates, Faturamento centralizado first.</summary>
    public IReadOnlyList<WorkflowTemplate> Templates { get; }

    public WorkflowTemplate Centralized { get; }

    public WorkflowTemplate? Find(string key) => Templates.FirstOrDefault(t => t.Key == key);

    /// <summary>The files embedded in this assembly (every <c>*.json</c> of the folder except the schemas).</summary>
    public static IReadOnlyList<string> EmbeddedFiles()
    {
        var assembly = typeof(WorkflowTemplateCatalog).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal)
                && !n.EndsWith(".schema.json", StringComparison.Ordinal) && n != WorkflowTemplateInterview.ResourceName)
            .Order(StringComparer.Ordinal)
            .Select(n => Read(assembly, n))
            .ToList();
    }

    private static string Read(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
