using System.Text.Json;
using LegalDesk.Platform.Configuration.WorkflowTemplates;
using LegalDesk.Platform.Identity.Contracts;

namespace LegalDesk.Configuration.Tests;

/// <summary>
/// The interview file and its plans (docs/specs/workflow-templates.md §3.10, §8 step 3b): read strictly, every key shipped or pending,
/// and for all 72 answer combinations one deterministic plan that keeps view follows edit and the billing flow complete.
/// </summary>
public sealed class WorkflowTemplateInterviewTests
{
    private static readonly WorkflowTemplateCatalog Catalog = new(WorkflowTemplateCatalog.EmbeddedFiles());
    private static readonly WorkflowTemplateInterview Interview = new(WorkflowTemplateInterview.Embedded());
    private static readonly HashSet<string> Catalogue = Permissions.All.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void The_interview_is_not_a_template_and_is_read_strictly_like_its_schema()
    {
        Assert.DoesNotContain(Catalog.Templates, t => t.Key.Contains("interview", StringComparison.Ordinal));
        var schema = JsonDocument.Parse(Resource("WorkflowTemplates.workflow-template-interview.schema.json")).RootElement;
        var required = schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Order(StringComparer.Ordinal);
        var properties = typeof(InterviewFile).GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name))
            .Where(n => n != "schema").Order(StringComparer.Ordinal);
        Assert.Equal(properties, required);
        Assert.Throws<JsonException>(() => InterviewFile.Parse(Interview.Content.Replace("\"version\":", "\"extra\": 1, \"version\":", StringComparison.Ordinal)));
    }

    [Fact]
    public void Five_questions_the_first_picks_a_released_template_and_every_key_is_shipped_or_pending()
    {
        var questions = Interview.File.Questions;
        Assert.Equal(["generates", "reviews", "reviewRequired", "issues", "finance"], questions.Select(q => q.Key));
        Assert.All(questions[0].Answers, a => Assert.NotNull(Catalog.Find(a.Template!)));
        Assert.All(questions.Skip(1).SelectMany(q => q.Answers), a => Assert.Null(a.Template));

        var builtIns = BuiltInProfiles.All.Where(k => k != BuiltInProfiles.Administrator).ToHashSet(StringComparer.Ordinal);
        var grants = questions.SelectMany(q => q.Answers).SelectMany(a => a.Adjustments).ToList();
        Assert.All(grants, g => Assert.NotNull(Catalog.Find(g.Key)));
        Assert.All(grants.SelectMany(g => g.Value), g => Assert.Contains(g.Profile, builtIns));
        var keys = grants.SelectMany(g => g.Value).SelectMany(g => g.Add.Concat(g.Remove)).Concat(questions.SelectMany(q => q.PendingKeys)).Distinct();
        Assert.Empty(keys.Where(k => !Catalogue.Contains(k) && !Interview.File.Pending.ContainsKey(k)).Order(StringComparer.Ordinal));
        // The PR that ships a key moves it out of "pending" here too (and raises the interview's version).
        Assert.Empty(Interview.File.Pending.Keys.Where(k => WorkflowTemplateFile.Expand([k], Catalogue).Any(Catalogue.Contains)).Order(StringComparer.Ordinal));
    }

    public static TheoryData<string, string, string, string, string> Combinations()
    {
        var data = new TheoryData<string, string, string, string, string>();
        var q = Interview.File.Questions.Select(x => x.Answers.Select(a => a.Key).ToArray()).ToArray();
        foreach (var a in q[0])
        {
            foreach (var b in q[1])
            {
                foreach (var c in q[2])
                {
                    foreach (var d in q[3])
                    {
                        foreach (var e in q[4])
                        {
                            data.Add(a, b, c, d, e);
                        }
                    }
                }
            }
        }

        return data;
    }

    [Fact]
    public void There_are_72_answer_combinations() => Assert.Equal(72, Combinations().Count);

    [Theory]
    [MemberData(nameof(Combinations))]
    public void Every_answer_combination_gives_one_plan_that_keeps_view_follows_edit_and_the_flow(string q1, string q2, string q3, string q4, string q5)
    {
        var answers = Answers(q1, q2, q3, q4, q5);
        var plan = Interview.Plan(answers, Catalog);
        Assert.Null(plan.Problem);
        Assert.Equal(JsonSerializer.Serialize(plan), JsonSerializer.Serialize(Interview.Plan(answers, Catalog)));

        var template = Catalog.Find(plan.TemplateKey!)!.WithAdjustments(plan.Adjustments);
        foreach (var (profile, granted) in template.Grants)
        {
            Assert.True(!ViewFollowsEdit.Missing(granted).Any(), $"{profile}: {string.Join(", ", ViewFollowsEdit.Missing(granted))}");
        }

        bool Someone(params string[] anyOf) => template.Grants.Values.Any(g => anyOf.Any(g.Contains));
        Assert.True(Someone(Permissions.PrebillBatchesRun));
        Assert.True(Someone(Permissions.PrebillsReviewOwn, Permissions.PrebillsReviewEdit));
        Assert.True(Someone(Permissions.PrebillsForward));
        Assert.True(Someone(Permissions.DraftInvoicesIssue));
        Assert.All(plan.Adjustments, a => Assert.NotEmpty(a.Add.Concat(a.Remove)));
        Assert.All(plan.Adjustments.SelectMany(a => a.Add.Concat(a.Remove)), k => Assert.Contains(k, template.Scope));
    }

    [Fact]
    public void Example_16_small_firm_with_the_shipped_adjustments()
    {
        var plan = Interview.Plan(Answers("lawyers", "matter-lawyers", "optional", "partners", "no"), Catalog);
        Assert.Equal(WorkflowTemplateCatalog.SmallFirm, plan.TemplateKey);
        // Q3's dispensa and Q4's other invoice keys wait for their PRs; what ships today: the lawyer reviews only their Matters and doesn't issue.
        Assert.Equal(
            [("reviews", BuiltInProfiles.Lawyer, "-prebills.review-edit"),
             ("issues", BuiltInProfiles.Lawyer, "-draft-invoices.approve -draft-invoices.cancel -draft-invoices.issue -invoices.issue")],
            plan.Adjustments.Select(a => (a.Question, a.Profile, string.Join(' ', a.Add.Select(k => "+" + k).Concat(a.Remove.Select(k => "-" + k))))));
        Assert.Equal(5, plan.Permissions);
        var template = Catalog.Find(plan.TemplateKey!)!.WithAdjustments(plan.Adjustments);
        Assert.Contains((BuiltInProfiles.Lawyer, Permissions.DraftInvoicesIssue), template.InterviewItems);
        Assert.Contains(Permissions.PrebillsForward, template.Grants[BuiltInProfiles.Lawyer]);
        Assert.Contains(Permissions.InvoicesView, template.Grants[BuiltInProfiles.Lawyer]);
    }

    /// <summary>
    /// What each released interview version plans, for every answer combination, over the shipped Permissions (§3.10, ADR-0059 §9):
    /// a change to the file's mapping, or a key leaving its <c>pending</c> list, changes this hash and needs a new <c>version</c>,
    /// recorded here (keep the old entries).
    /// </summary>
    private static readonly Dictionary<int, string> Released = new()
    {
        [1] = "7759846644B2C6591CD8DE4878CD243EADB3BC9BAD918CB294F555796611AB2B",
        [2] = "C32F255372E6DB3A1E66D996C14AF85EA6EDE815B2C55EDCD9B9EA0E7082CE82", // #313: Edit Total shipped
        [3] = "D7709ECEFCE11FBEF519B343F6BE7F9E677CF928017F40C7BC41BC515DE9FE69", // invoices.md step 4b: invoices.issue shipped
        [4] = "406C61F04FC7BC9A8BE83949DBCE2D8DA02394FAC30B8CF48D13FF3689D57700", // invoices.md §3.7.5: invoices.reissue and invoices.cancel shipped
    };

    [Fact]
    public void What_a_released_interview_version_plans_never_changes_without_a_new_version()
    {
        var plans = new System.Text.StringBuilder();
        foreach (var row in Combinations())
        {
            var (q1, q2, q3, q4, q5) = row.Data;
            var answers = Answers(q1, q2, q3, q4, q5);
            var plan = Interview.Plan(answers, Catalog);
            plans.Append(string.Join('/', answers.Values)).Append(" => ").Append(plan.TemplateKey);
            foreach (var a in plan.Adjustments)
            {
                plans.Append(';').Append(a.Question).Append(':').Append(a.Profile)
                    .Append(string.Concat(a.Add.Select(k => " +" + k))).Append(string.Concat(a.Remove.Select(k => " -" + k)));
            }

            plans.Append('\n');
        }

        // The texts are part of what a version shows, so they count too.
        var texts = JsonSerializer.Serialize(Interview.File.Questions.Select(q => new { q.Key, q.Text, q.PendingNote, Answers = q.Answers.Select(a => new { a.Key, a.Text, a.Explanation }) }));
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(plans + texts)));
        Assert.True(Released.TryGetValue(Interview.Version, out var expected), $"Record version {Interview.Version}: {hash}");
        Assert.True(expected == hash, $"interview.json version {Interview.Version} now plans differently ({hash}): raise its version and record the new hash.");
    }

    [Fact]
    public void An_unknown_or_missing_answer_is_refused()
    {
        Assert.NotNull(Interview.Plan(Answers("lawyers", "nobody", "yes", "partners", "no"), Catalog).Problem);
        Assert.NotNull(Interview.Plan(new Dictionary<string, string> { ["generates"] = "lawyers" }, Catalog).Problem);
        Assert.NotNull(Interview.Plan(null, Catalog).Problem);
    }

    private static Dictionary<string, string> Answers(string q1, string q2, string q3, string q4, string q5) => new(StringComparer.Ordinal)
    {
        ["generates"] = q1,
        ["reviews"] = q2,
        ["reviewRequired"] = q3,
        ["issues"] = q4,
        ["finance"] = q5,
    };

    private static string Resource(string name)
    {
        using var stream = typeof(WorkflowTemplateCatalog).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
