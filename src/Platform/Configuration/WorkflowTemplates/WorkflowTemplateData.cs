using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Configuration.WorkflowTemplates;

/// <summary>
/// One confirmed apply of a Workflow Template (docs/specs/workflow-templates.md §3.6): what changed, what was kept, by whom, when, and
/// the file as applied. Append-only: never updated or deleted.
/// </summary>
public sealed class WorkflowTemplateApplication
{
    public const int IdempotencyKeyMaxLength = 301; // sign-in (≤ 200) + ':' + the client's key (≤ 100)

    private WorkflowTemplateApplication()
    {
        TemplateKey = AppliedBy = ItemsApplied = ItemsKept = TemplateContent = ResultingState = "";
    }

    public Guid Id { get; private set; }
    public string TemplateKey { get; private set; }
    public int TemplateVersion { get; private set; }
    public string AppliedBy { get; private set; }
    public DateTimeOffset AppliedAt { get; private set; }

    /// <summary>JSON: the items applied, each <c>{ profile, permission | setting, from, to }</c>.</summary>
    public string ItemsApplied { get; private set; }

    /// <summary>JSON: the items the Tenant Admin left unticked, same shape.</summary>
    public string ItemsKept { get; private set; }

    /// <summary>JSON: the template file as applied.</summary>
    public string TemplateContent { get; private set; }

    /// <summary>
    /// JSON: the resulting in-scope state (ADR-0059 §2), <c>{ profiles: { builtInKey: [Permission] }, settings: { key: value } }</c>: each
    /// built-in Profile's in-scope Permissions and each template Setting's value after the apply.
    /// </summary>
    public string ResultingState { get; private set; }

    /// <summary>The configuration version in effect after the apply.</summary>
    public int ConfigurationVersion { get; private set; }

    /// <summary>The interview's version and answers (JSON <c>{ question: answer }</c>) when the template came from it (§3.10); else null.</summary>
    public int? InterviewVersion { get; private set; }

    public string? InterviewAnswers { get; private set; }

    /// <summary><c>login:key</c> of the request's <c>Idempotency-Key</c>, so a retried apply gets the first answer.</summary>
    public string? IdempotencyKey { get; private set; }

    public static WorkflowTemplateApplication Record(
        WorkflowTemplate template, string user, DateTimeOffset now, string itemsApplied, string itemsKept, string resultingState, int configurationVersion, string? idempotencyKey,
        int? interviewVersion = null, string? interviewAnswers = null) => new()
        {
            Id = Guid.CreateVersion7(now),
            TemplateKey = template.Key,
            TemplateVersion = template.Version,
            AppliedBy = user,
            AppliedAt = now,
            ItemsApplied = itemsApplied,
            ItemsKept = itemsKept,
            TemplateContent = template.Content,
            ResultingState = resultingState,
            ConfigurationVersion = configurationVersion,
            IdempotencyKey = idempotencyKey,
            InterviewVersion = interviewVersion,
            InterviewAnswers = interviewAnswers,
        };
}

/// <summary>Where an item's baseline value came from (ADR-0059 §3).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BaselineOrigin>))]
public enum BaselineOrigin
{
    /// <summary>A template application set it (ticked, or already equal).</summary>
    Template,

    /// <summary>An interview adjustment set it (§3.10).</summary>
    Interview,

    /// <summary>The Pre-load mapped it from a legacy preference: the firm chose it, whatever the value.</summary>
    Preload,
}

/// <summary>
/// The value the platform last set for one in-scope grant of a built-in Profile, or one template-eligible Setting, and where it came
/// from (docs/specs/workflow-templates.md §3.6). An item whose current value differs from it, or whose origin is the Pre-load, is a
/// firm adjustment (<i>ajuste do escritório</i>) and is never undone by default.
/// </summary>
public sealed class WorkflowTemplateBaseline
{
    /// <summary>The subject of a Setting's row; a grant's subject is its built-in Profile's key.</summary>
    public const string SettingsSubject = "settings";

    public const int ValueMaxLength = 2000;

    private WorkflowTemplateBaseline()
    {
        Subject = Item = Value = "";
    }

    /// <summary>A built-in Profile's <c>built_in_key</c>, or <see cref="SettingsSubject"/>.</summary>
    public string Subject { get; private set; }

    /// <summary>A Permission key or a Setting key.</summary>
    public string Item { get; private set; }

    /// <summary><c>true</c>/<c>false</c> for a grant; the Setting's value as JSON text.</summary>
    public string Value { get; private set; }

    public BaselineOrigin Origin { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }

    /// <summary>The application that recorded it; null for the Pre-load.</summary>
    public Guid? ApplicationId { get; private set; }

    public static WorkflowTemplateBaseline Create(string subject, string item) => new() { Subject = subject, Item = item };

    public void Set(string value, BaselineOrigin origin, DateTimeOffset now, Guid? applicationId)
    {
        Value = value;
        Origin = origin;
        RecordedAt = now;
        ApplicationId = applicationId;
    }

    public static string Grant(bool granted) => granted ? "true" : "false";
}

/// <summary>The Workflow Templates tables of the Configuration module (both providers, ADR-0026).</summary>
internal static class WorkflowTemplateModel
{
    public static void Configure(ModelBuilder modelBuilder, DbContext context)
    {
        var application = modelBuilder.Entity<WorkflowTemplateApplication>();
        application.ToTable(context.PortableTable("workflow_template_application"));
        application.HasKey(a => a.Id);
        application.Property(a => a.Id).ValueGeneratedNever();
        application.Property(a => a.TemplateKey).HasMaxLength(40);
        application.Property(a => a.AppliedBy).HasMaxLength(200);
        application.JsonColumn(a => a.ItemsApplied, context, "items_applied");
        application.JsonColumn(a => a.ItemsKept, context, "items_kept");
        application.JsonColumn(a => a.TemplateContent, context, "template_content");
        application.JsonColumn(a => a.ResultingState, context, "resulting_state");
        application.JsonColumn(a => a.InterviewAnswers, context, "interview_answers");
        application.Property(a => a.IdempotencyKey).HasMaxLength(WorkflowTemplateApplication.IdempotencyKeyMaxLength);
        application.HasIndex(a => new { a.AppliedAt, a.Id }); // the history, newest first, a keyset page at a time (ADR-0048)
        application.HasIndex(a => a.IdempotencyKey).IsUnique(); // one column: many NULLs are allowed on both databases

        var baseline = modelBuilder.Entity<WorkflowTemplateBaseline>();
        baseline.ToTable(context.PortableTable("workflow_template_baseline"), t => t.HasAllowedValues<BaselineOrigin>(context, "origin"));
        baseline.HasKey(b => new { b.Subject, b.Item });
        baseline.Property(b => b.Subject).HasMaxLength(40);
        baseline.Property(b => b.Item).HasMaxLength(100);
        baseline.Property(b => b.Value).HasPortableName(context, "baseline_value").HasMaxLength(WorkflowTemplateBaseline.ValueMaxLength);
        baseline.Property(b => b.Origin).HasConversion<string>().HasMaxLength(20);
    }

    /// <summary>
    /// Records the Pre-load's template-eligible Settings as baselines of origin <see cref="BaselineOrigin.Preload"/>, whatever their value
    /// (ADR-0059 §8). Tracked only: the caller saves in its own unit of work.
    /// </summary>
    public static async Task RecordPreloadAsync(DbContext db, IEnumerable<(string Key, string Value)> settings, DateTimeOffset now, CancellationToken ct)
    {
        var wanted = settings.ToList();
        if (wanted.Count == 0)
        {
            return;
        }

        var keys = wanted.Select(w => w.Key).ToList();
        var rows = await db.Set<WorkflowTemplateBaseline>()
            .Where(b => b.Subject == WorkflowTemplateBaseline.SettingsSubject && keys.Contains(b.Item)).ToDictionaryAsync(b => b.Item, ct);
        foreach (var (key, value) in wanted)
        {
            if (!rows.TryGetValue(key, out var row))
            {
                row = WorkflowTemplateBaseline.Create(WorkflowTemplateBaseline.SettingsSubject, key);
                db.Add(row);
            }

            row.Set(value, BaselineOrigin.Preload, now, null);
        }
    }
}
