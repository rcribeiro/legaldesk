using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Platform.Configuration.WorkflowTemplates;

/// <summary>
/// The interview file as written in the repository (<c>WorkflowTemplates/interview.json</c>, <c>workflow-template-interview.schema.json</c>;
/// docs/specs/workflow-templates.md §3.10): five questions whose answers pick a template and add adjustments to its grants. Read strictly
/// like a template file; released and versioned like one (ADR-0059 §9).
/// </summary>
public sealed record InterviewFile(
    int Version,
    IReadOnlyDictionary<string, string> Pending,
    IReadOnlyList<InterviewQuestion> Questions,
    [property: JsonPropertyName("$schema")] string? Schema = null)
{
    public static InterviewFile Parse(string json) =>
        JsonSerializer.Deserialize<InterviewFile>(json, WorkflowTemplateFile.Strict) ?? throw new JsonException("The interview file is empty.");
}

/// <summary>
/// One question. <paramref name="PendingNote"/>: said under the question while any of <paramref name="PendingKeys"/> has not shipped
/// ("vale quando a dispensa de revisão estiver disponível").
/// </summary>
public sealed record InterviewQuestion(
    string Key, LocalizedText Text, LocalizedText? PendingNote, IReadOnlyList<string> PendingKeys, IReadOnlyList<InterviewAnswer> Answers);

/// <summary>
/// One answer. The first question's answers name the <paramref name="Template"/>; the others list, per template key, the grants they add
/// to or remove from built-in Profiles (family wildcards allowed for keys not shipped yet).
/// </summary>
public sealed record InterviewAnswer(
    string Key, LocalizedText Text, LocalizedText Explanation, string? Template,
    IReadOnlyDictionary<string, IReadOnlyList<InterviewAnswerGrants>> Adjustments);

public sealed record InterviewAnswerGrants(string Profile, IReadOnlyList<string> Add, IReadOnlyList<string> Remove);

/// <summary>One adjustment of a plan: what one answer changes on one built-in Profile, beyond the chosen template.</summary>
public sealed record InterviewAdjustment(string Question, string Answer, string Profile, IReadOnlyList<string> Add, IReadOnlyList<string> Remove);

/// <summary>What a set of answers gives: a template and its adjustments, or why the answers are refused.</summary>
public sealed record InterviewPlan(string? TemplateKey, IReadOnlyList<InterviewAdjustment> Adjustments, string? Problem = null)
{
    /// <summary>Permissions the adjustments change ("3 ajustes (7 permissões)").</summary>
    public int Permissions => Adjustments.Sum(a => a.Add.Count + a.Remove.Count);
}

/// <summary>
/// The released interview, parsed once per process like the templates (not Tenant data). <see cref="Plan"/> is a pure function of the
/// answers and the files, never of a Tenant's grants (§3.10): every Tenant giving the same answers gets the same plan.
/// </summary>
public sealed class WorkflowTemplateInterview
{
    public const string ResourceName = "WorkflowTemplates.interview.json";

    public WorkflowTemplateInterview(string json)
    {
        Content = json;
        File = InterviewFile.Parse(json);
    }

    public InterviewFile File { get; }

    public string Content { get; }

    public int Version => File.Version;

    /// <summary>The embedded interview file.</summary>
    public static string Embedded()
    {
        var assembly = typeof(WorkflowTemplateInterview).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Whether a question's pending note still applies: one of its keys (or families) has nothing shipped.</summary>
    public static bool StillPending(InterviewQuestion question) =>
        question.PendingKeys.Any(k => !WorkflowTemplateFile.Expand([k], Shipped).Any(Shipped.Contains));

    /// <summary>
    /// The template and adjustments for <paramref name="answers"/> (question key → answer key). Each adjustment keeps only shipped, in-scope
    /// keys that change the template's grant (a "+" on a key it already grants, or a "−" on one it doesn't, is not an item).
    /// </summary>
    public InterviewPlan Plan(IReadOnlyDictionary<string, string>? answers, WorkflowTemplateCatalog catalog)
    {
        if (answers is null || answers.Count != File.Questions.Count)
        {
            return new(null, [], "Answer every question.");
        }

        var chosen = new List<(InterviewQuestion Question, InterviewAnswer Answer)>();
        foreach (var question in File.Questions)
        {
            if (!answers.TryGetValue(question.Key, out var key) || question.Answers.FirstOrDefault(a => a.Key == key) is not { } answer)
            {
                return new(null, [], $"'{question.Key}' has no answer '{(answers.TryGetValue(question.Key, out var k) ? k : "")}'.");
            }

            chosen.Add((question, answer));
        }

        var templateKey = chosen.Select(c => c.Answer.Template).FirstOrDefault(t => t is not null);
        if (templateKey is null || catalog.Find(templateKey) is not { } template)
        {
            return new(null, [], "The answers name no released template.");
        }

        var grants = template.Grants.ToDictionary(g => g.Key, g => g.Value.ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        var adjustments = new List<InterviewAdjustment>();
        foreach (var (question, answer) in chosen)
        {
            if (!answer.Adjustments.TryGetValue(templateKey, out var list))
            {
                continue;
            }

            foreach (var change in list.Where(c => grants.ContainsKey(c.Profile)))
            {
                var set = grants[change.Profile];
                var add = Keys(change.Add, template).Where(set.Add).ToList();
                var remove = Keys(change.Remove, template).Where(set.Remove).ToList();
                if (add.Count + remove.Count > 0)
                {
                    adjustments.Add(new(question.Key, answer.Key, change.Profile, add, remove));
                }
            }
        }

        return new(templateKey, adjustments);
    }

    private static readonly FrozenSet<string> Shipped = Permissions.All.Select(p => p.Key).ToFrozenSet(StringComparer.Ordinal);

    private static IEnumerable<string> Keys(IEnumerable<string> keys, WorkflowTemplate template) =>
        WorkflowTemplateFile.Expand(keys, Shipped).Where(template.Scope.Contains).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
}
