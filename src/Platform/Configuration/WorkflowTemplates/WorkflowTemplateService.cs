using System.Text.Json;
using LegalDesk.Platform.Configuration.Application;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LegalDesk.Platform.Configuration.WorkflowTemplates;


/// <summary>An apply as the client sends it (docs/specs/workflow-templates.md §3.5).</summary>
public sealed record ApplyRequest(
    int? Version, IReadOnlyList<string>? SelectedItemIds, long? AccessGeneration, IReadOnlyDictionary<Guid, int>? ProfileVersions, int? ConfigurationVersion,
    int? InterviewVersion = null, IReadOnlyDictionary<string, string>? Answers = null);

/// <summary>Interview answers sent with a preview or a plan (docs/specs/workflow-templates.md §3.10). Never adjustments: the server plans.</summary>
public sealed record InterviewAnswers(int? Version, IReadOnlyDictionary<string, string>? Answers);

/// <summary>The interview as the screen shows it: the questions, each with its answers and, while its keys are pending, its note.</summary>
public sealed record InterviewView(int Version, IReadOnlyList<InterviewQuestionView> Questions);

public sealed record InterviewQuestionView(string Key, LocalizedText Text, LocalizedText? PendingNote, IReadOnlyList<InterviewAnswerView> Answers);

public sealed record InterviewAnswerView(string Key, LocalizedText Text, LocalizedText Explanation);

public enum ApplyOutcome
{
    Applied,
    NotFound,
    Stale,
    AdministratorOnly,
    Invalid,
}

/// <summary>
/// The answer to an apply: the counts for the confirmation banner ("{n} permissões alteradas em {p} perfis e {s} configurações.
/// {k} ajustes do escritório mantidos.").
/// </summary>
public sealed record ApplyResult(
    ApplyOutcome Outcome, Guid? ApplicationId = null, int PermissionsChanged = 0, int ProfilesChanged = 0, int SettingsChanged = 0, int Kept = 0,
    int ConfigurationVersion = 0, IReadOnlyList<ConfigurationProblem>? Problems = null, string? Message = null);

/// <summary>One item of an application's record.</summary>
public sealed record AppliedItem(string? Profile, string? Permission, string? Setting, JsonElement From, JsonElement To);

/// <summary>One application in the history, with its items.</summary>
public sealed record ApplicationView(
    Guid Id, string TemplateKey, int TemplateVersion, string AppliedBy, DateTimeOffset AppliedAt, int ConfigurationVersion,
    IReadOnlyList<AppliedItem> Applied, IReadOnlyList<AppliedItem> Kept, int? InterviewVersion, JsonElement? InterviewAnswers);

public sealed record ApplicationPage(IReadOnlyList<ApplicationView> Items, int? Total, string? Next, int PageSize);

/// <summary>The template the Tenant last applied, whether a newer version exists, and how many firm adjustments it has since.</summary>
public sealed record AppliedState(string TemplateKey, int TemplateVersion, DateTimeOffset AppliedAt, string AppliedBy, bool NewerVersion, int Adjustments);

public sealed record TemplateSummary(
    string Key, int Version, LocalizedText Name, LocalizedText Summary, IReadOnlyList<string> Scope,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Grants, IReadOnlyDictionary<string, JsonElement> Settings, IReadOnlyDictionary<string, string> Pending);

public sealed record TemplatesView(IReadOnlyList<TemplateSummary> Templates, AppliedState? Applied);

/// <summary>
/// Preview and apply of Workflow Templates (ADR-0059 §2; docs/specs/workflow-templates.md §3.5-§3.6). The only code that reads which
/// template a Tenant applied (an architecture test keeps it so): every behaviour comes from Permissions and Settings.
/// </summary>
internal sealed class WorkflowTemplateService(
    ConfigurationDbContext db, ConfigurationService configuration, ConfigurationValidator validator, IProfileGrants grants,
    WorkflowTemplateCatalog catalog, WorkflowTemplateInterview interview, TimeProvider clock)
{
    private const int PageSize = 25;
    private const string IdempotencyIndex = "IX_WORKFLOW_TEMPLATE_APPLICATION_IDEMPOTENCY_KEY";

    public async Task<TemplatesView> ListAsync(ProfileGrantsActor actor, CancellationToken ct)
    {
        var summaries = catalog.Templates.Select(t => new TemplateSummary(
            t.Key, t.Version, t.File.Name, t.File.Summary, t.Scope.Order(StringComparer.Ordinal).ToList(),
            t.Grants.ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Value.Order(StringComparer.Ordinal).ToList()),
            t.Settings, t.File.Pending)).ToList();
        var last = await Applications().OrderByDescending(a => a.AppliedAt).ThenByDescending(a => a.Id)
            .Select(a => new { a.TemplateKey, a.TemplateVersion, a.AppliedAt, a.AppliedBy }).FirstOrDefaultAsync(ct);
        if (last is null)
        {
            return new(summaries, null);
        }

        var template = catalog.Find(last.TemplateKey);
        var adjustments = 0;
        if (template is not null)
        {
            var preview = WorkflowTemplatePlanner.Preview(template, catalog.Centralized, await InputAsync(actor, null, cached: true, ct));
            adjustments = preview.Items.Count(i => i.Custom is not null);
        }

        return new(summaries, new(last.TemplateKey, last.TemplateVersion, last.AppliedAt, last.AppliedBy, template is not null && template.Version > last.TemplateVersion, adjustments));
    }

    public async Task<WorkflowTemplatePreview?> PreviewAsync(string key, ProfileGrantsActor actor, CancellationToken ct) =>
        catalog.Find(key) is { } template
            ? WorkflowTemplatePlanner.Preview(template, catalog.Centralized, await InputAsync(actor, null, cached: true, ct))
            : null;

    /// <summary>The questions and answers in the three languages; a pending note only while its keys haven't shipped.</summary>
    public InterviewView Interview() => new(interview.Version, interview.File.Questions.Select(q => new InterviewQuestionView(
        q.Key, q.Text, WorkflowTemplateInterview.StillPending(q) ? q.PendingNote : null,
        q.Answers.Select(a => new InterviewAnswerView(a.Key, a.Text, a.Explanation)).ToList())).ToList());

    /// <summary>The template and adjustments the answers give; refused for an old interview version or an unknown answer.</summary>
    public ApplyResult? Plan(InterviewAnswers request, out InterviewPlan? plan)
    {
        plan = null;
        if (request.Version != interview.Version)
        {
            return new(ApplyOutcome.Stale, Message: "A newer version of the questions was released. Answer them again.");
        }

        plan = interview.Plan(request.Answers, catalog);
        return plan.Problem is { } problem ? Invalid("answers", "invalid-answer", problem) : null;
    }

    /// <summary>
    /// The template as these answers adjust it (or as released, without answers); a refusal when the answers are stale, invalid or point
    /// to another template.
    /// </summary>
    private (WorkflowTemplate? Template, ApplyResult? Refusal) Resolve(WorkflowTemplate template, int? interviewVersion, IReadOnlyDictionary<string, string>? answers)
    {
        if (answers is null)
        {
            return (template, null);
        }

        if (Plan(new(interviewVersion, answers), out var plan) is { } refusal)
        {
            return (null, refusal);
        }

        return plan!.TemplateKey == template.Key
            ? (template.WithAdjustments(plan.Adjustments), null)
            : (null, Invalid("answers", "invalid-answer", $"These answers choose '{plan.TemplateKey}', not '{template.Key}'."));
    }

    /// <summary>The preview of a template as the interview's answers adjust it (§3.10).</summary>
    public async Task<(WorkflowTemplatePreview? Preview, ApplyResult? Refusal)> PreviewAsync(string key, InterviewAnswers request, ProfileGrantsActor actor, CancellationToken ct)
    {
        if (catalog.Find(key) is not { } released)
        {
            return (null, new(ApplyOutcome.NotFound));
        }

        var (template, refusal) = Resolve(released, request.Version, request.Answers ?? new Dictionary<string, string>());
        if (refusal is not null)
        {
            return (null, refusal);
        }

        var input = await InputAsync(actor, null, cached: true, ct) with { FromInterview = true };
        return (WorkflowTemplatePlanner.Preview(template!, catalog.Centralized, input), null);
    }

    public async Task<ApplyResult> ApplyAsync(string key, ApplyRequest request, ProfileGrantsActor actor, string? idempotencyKey, CancellationToken ct)
    {
        if (catalog.Find(key) is not { } template)
        {
            return new(ApplyOutcome.NotFound);
        }

        if (idempotencyKey is { Length: > 100 })
        {
            return Invalid("Idempotency-Key", "too-long", "At most 100 characters.");
        }

        var composite = idempotencyKey is null ? null : $"{actor.Login}:{idempotencyKey}";
        if (composite is not null && await ReplayAsync(composite, key, ct) is { } replay)
        {
            return replay; // a retry gets the first answer
        }

        if (request.Version is null || request.AccessGeneration is null || request.ConfigurationVersion is null || request.ProfileVersions is null)
        {
            return Invalid("version", "required", "Send the template version and the versions the preview read.");
        }

        if (request.Version != template.Version)
        {
            return new(ApplyOutcome.Stale, Message: "A newer version of this template was released since the preview.");
        }

        var fromInterview = request.Answers is not null;
        var (adjusted, refusal) = Resolve(template, request.InterviewVersion, request.Answers);
        if (refusal is not null)
        {
            return refusal;
        }

        template = adjusted!;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var dbTransaction = transaction.GetDbTransaction();

        // Recompute the preview from the state read in this transaction: the client sends only the ids it ticked, never items.
        var input = await InputAsync(actor, dbTransaction, cached: false, ct) with { FromInterview = fromInterview };
        var preview = WorkflowTemplatePlanner.Preview(template, catalog.Centralized, input);
        var byId = preview.Items.ToDictionary(i => i.Id, StringComparer.Ordinal);
        var selected = (request.SelectedItemIds ?? []).Distinct(StringComparer.Ordinal).ToList();
        if (selected.Any(id => !byId.ContainsKey(id)))
        {
            return new(ApplyOutcome.Stale, Message: "The profiles or settings changed since the preview.");
        }

        if (selected.Any(id => byId[id].Disabled is not null))
        {
            return new(ApplyOutcome.AdministratorOnly, Message: "Only a User acting as Administrator may change profiles that manage profiles.");
        }

        var chosen = selected.Select(id => byId[id]).ToList();
        var now = clock.GetUtcNow();
        var source = $"workflow-template:{template.Key}@{template.Version}";

        // 1-2. Profiles, then the access generation: locked, checked against the versions the preview read, written.
        var grantChanges = chosen.Where(i => i.Profile is not null).GroupBy(i => i.Profile!.Id).Select(g => new ProfileGrantChange(
            g.Key,
            request.ProfileVersions.TryGetValue(g.Key, out var v) ? v : -1,
            g.Where(i => i.Kind == PreviewItemKind.Grant).Select(i => i.Permission!).ToHashSet(StringComparer.Ordinal),
            g.Where(i => i.Kind == PreviewItemKind.Revoke).Select(i => i.Permission!).ToHashSet(StringComparer.Ordinal))).ToList();
        var granted = await grants.ApplyAsync(
            new ProfileGrantPlan(grantChanges, request.AccessGeneration.Value), actor, source, dbTransaction, ct);
        switch (granted.Outcome)
        {
            case ProfileGrantsOutcome.Stale:
                return new(ApplyOutcome.Stale, Message: "The profiles changed since the preview.");
            case ProfileGrantsOutcome.AdministratorOnly:
                return new(ApplyOutcome.AdministratorOnly, Message: granted.Message);
            case ProfileGrantsOutcome.ViewFollowsEdit:
                return Invalid("selectedItemIds", "view-follows-edit", granted.Message ?? "A permission would be left without the view it needs.");
            case ProfileGrantsOutcome.Invalid:
                return Invalid("selectedItemIds", "invalid-plan", granted.Message ?? "The plan is not valid.");
        }

        // 3. The configuration publish lock, its version, the Settings re-validated by their modules, one version published.
        var settings = chosen.Where(i => i.Kind == PreviewItemKind.Setting).ToDictionary(i => i.Setting!, i => i.Target, StringComparer.Ordinal);
        var configurationVersion = request.ConfigurationVersion.Value;
        if (settings.Count > 0)
        {
            var change = await configuration.ChangeInTransactionAsync(
                request.ConfigurationVersion.Value, settings, actor.Login, $"Workflow Template {template.Key} (version {template.Version})", source, ct);
            if (change.ConflictMessage is not null)
            {
                return new(ApplyOutcome.Stale, Message: "The settings changed since the preview.");
            }

            if (change.Version is not { } published)
            {
                return new(ApplyOutcome.Invalid, Problems: change.Problems, Message: "Some settings need attention.");
            }

            configurationVersion = published;
        }
        else if (await configuration.PublishedNumberAsync(ct) != request.ConfigurationVersion)
        {
            return new(ApplyOutcome.Stale, Message: "The settings changed since the preview.");
        }

        // 4. The application row and the baselines.
        var kept = preview.Items.Where(i => !selected.Contains(i.Id)).ToList();
        var application = WorkflowTemplateApplication.Record(
            template, actor.Login, now, Serialize(chosen), Serialize(kept), ResultingState(template, input, chosen), configurationVersion, composite,
            fromInterview ? interview.Version : null, fromInterview ? JsonSerializer.Serialize(request.Answers, ConfigurationDbContext.Json) : null);
        db.Add(application);
        await RecordBaselinesAsync(template, input, kept, application.Id, now, ct);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException e) when (DbErrors.UniqueIndexOf(e) is { } index)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            if (composite is not null && index == IdempotencyIndex && await ReplayAsync(composite, key, ct) is { } first)
            {
                return first; // the same apply sent twice at once: the first one committed
            }

            // A baseline row written concurrently (a Pre-load recording its Settings): the state moved since the preview.
            return new(ApplyOutcome.Stale, Message: "The profiles or settings changed since the preview.");
        }

        configuration.ForgetCache();
        return new(ApplyOutcome.Applied, application.Id, granted.Changed, granted.Profiles, settings.Count, kept.Count, configurationVersion);
    }

    /// <summary>The applications, newest first, a keyset page of 25 at a time (ADR-0048); the total comes with the first page.</summary>
    public async Task<ApplicationPage?> ApplicationsAsync(string? after, CancellationToken ct)
    {
        var query = Applications();
        if (after is not null)
        {
            if (Cursor.Parse(after) is not { } c)
            {
                return null;
            }

            var (at, id) = c;
            query = query.Where(a => a.AppliedAt <= at && (a.AppliedAt < at || (a.AppliedAt == at && a.Id.CompareTo(id) < 0)));
        }

        int? total = after is null ? await Applications().CountAsync(ct) : null;
        var rows = await query.OrderByDescending(a => a.AppliedAt).ThenByDescending(a => a.Id).Take(PageSize + 1).ToListAsync(ct);
        var items = rows.Take(PageSize).Select(View).ToList();
        return new(items, total, rows.Count > PageSize ? new Cursor(items[^1].AppliedAt, items[^1].Id).ToString() : null, PageSize);
    }

    private IQueryable<WorkflowTemplateApplication> Applications() => db.Set<WorkflowTemplateApplication>().AsNoTracking();

    private async Task<PlannerInput> InputAsync(ProfileGrantsActor actor, System.Data.Common.DbTransaction? transaction, bool cached, CancellationToken ct)
    {
        var profiles = await grants.ReadAsync(actor, transaction, ct);
        var settings = cached ? await configuration.GetAsync(ct) : await configuration.PublishedSettingsAsync(ct);
        var baselines = await db.Set<WorkflowTemplateBaseline>().AsNoTracking()
            .ToDictionaryAsync(b => (b.Subject, b.Item), b => new Baseline(b.Value, b.Origin), ct);
        var lastChanges = new Dictionary<string, (DateTimeOffset, string)>(StringComparer.Ordinal);
        foreach (var key in catalog.Templates.SelectMany(t => t.Settings.Keys).Distinct(StringComparer.Ordinal))
        {
            // ≤ 10 keyed reads on (setting_key, version_number).
            var last = await db.SettingChanges.AsNoTracking().Where(c => c.Key == key).OrderByDescending(c => c.VersionNumber)
                .Select(c => new { c.ChangedAt, c.ChangedBy }).FirstOrDefaultAsync(ct);
            if (last is not null)
            {
                lastChanges[key] = (last.ChangedAt, last.ChangedBy);
            }
        }

        return new(profiles, settings, validator.Settings, baselines, lastChanges);
    }

    /// <summary>
    /// Every in-scope item of every built-in Profile the template covers, and every template Setting, at its resulting value; the items
    /// the Tenant Admin left unticked keep their old row, so they stay firm adjustments (workflow-templates.md §3.6).
    /// </summary>
    private async Task RecordBaselinesAsync(WorkflowTemplate template, PlannerInput input, IReadOnlyList<PreviewItem> kept, Guid applicationId, DateTimeOffset now, CancellationToken ct)
    {
        var keep = kept.Select(i => i.Kind == PreviewItemKind.Setting ? (WorkflowTemplateBaseline.SettingsSubject, i.Setting!) : (i.Profile!.BuiltInKey, i.Permission!)).ToHashSet();
        var rows = await db.Set<WorkflowTemplateBaseline>().ToDictionaryAsync(b => (b.Subject, b.Item), ct);
        void Set(string subject, string item, string value)
        {
            if (keep.Contains((subject, item)))
            {
                return;
            }

            if (!rows.TryGetValue((subject, item), out var row))
            {
                row = WorkflowTemplateBaseline.Create(subject, item);
                db.Add(row);
            }

            var origin = subject != WorkflowTemplateBaseline.SettingsSubject && template.InterviewItems.Contains((subject, item))
                ? BaselineOrigin.Interview
                : BaselineOrigin.Template;
            row.Set(value, origin, now, applicationId);
        }

        foreach (var profile in input.Profiles.Profiles.Where(p => template.Grants.ContainsKey(p.BuiltInKey)))
        {
            foreach (var permission in template.Scope)
            {
                Set(profile.BuiltInKey, permission, WorkflowTemplateBaseline.Grant(template.Has(profile.BuiltInKey, permission)));
            }
        }

        foreach (var (key, value) in template.Settings.Where(s => input.SettingDefinitions.ContainsKey(s.Key)))
        {
            Set(WorkflowTemplateBaseline.SettingsSubject, key, value.GetRawText());
        }
    }

    /// <summary>
    /// The first answer to a retried apply (same sign-in and <c>Idempotency-Key</c>); the same key sent to another template is refused,
    /// never answered with the other template's application.
    /// </summary>
    private async Task<ApplyResult?> ReplayAsync(string composite, string key, CancellationToken ct) =>
        await Applications().FirstOrDefaultAsync(a => a.IdempotencyKey == composite, ct) switch
        {
            null => null,
            { } done when string.Equals(done.TemplateKey, key, StringComparison.Ordinal) => Answer(done),
            _ => Invalid("Idempotency-Key", "idempotency-key-reused", "This Idempotency-Key was already used to apply another template."),
        };

    /// <summary>Each built-in Profile's in-scope Permissions and each template Setting's value after the apply (ADR-0059 §2).</summary>
    private static string ResultingState(WorkflowTemplate template, PlannerInput input, IReadOnlyList<PreviewItem> chosen)
    {
        var profiles = new SortedDictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var profile in input.Profiles.Profiles.Where(p => template.Grants.ContainsKey(p.BuiltInKey)))
        {
            var granted = profile.Granted.Where(template.Scope.Contains).ToHashSet(StringComparer.Ordinal);
            foreach (var item in chosen.Where(i => i.Profile?.BuiltInKey == profile.BuiltInKey))
            {
                _ = item.Kind == PreviewItemKind.Grant ? granted.Add(item.Permission!) : granted.Remove(item.Permission!);
            }

            profiles[profile.BuiltInKey] = granted.Order(StringComparer.Ordinal).ToList();
        }

        var settings = new SortedDictionary<string, JsonElement?>(StringComparer.Ordinal);
        foreach (var key in template.Settings.Keys.Where(input.SettingDefinitions.ContainsKey))
        {
            settings[key] = chosen.FirstOrDefault(i => i.Setting == key)?.Target
                ?? (input.Settings.All.TryGetValue(key, out var value) ? value : null);
        }

        return JsonSerializer.Serialize(new { profiles, settings }, ConfigurationDbContext.Json);
    }

    private static string Serialize(IEnumerable<PreviewItem> items) => JsonSerializer.Serialize(
        items.Select(i => new AppliedItem(i.Profile?.BuiltInKey, i.Permission, i.Setting, i.Current, i.Target)), ConfigurationDbContext.Json);

    private static IReadOnlyList<AppliedItem> Items(string json) => JsonSerializer.Deserialize<List<AppliedItem>>(json, ConfigurationDbContext.Json) ?? [];

    private static ApplicationView View(WorkflowTemplateApplication a) => new(
        a.Id, a.TemplateKey, a.TemplateVersion, a.AppliedBy, a.AppliedAt, a.ConfigurationVersion, Items(a.ItemsApplied), Items(a.ItemsKept),
        a.InterviewVersion, a.InterviewAnswers is null ? null : JsonDocument.Parse(a.InterviewAnswers).RootElement.Clone());

    private static ApplyResult Answer(WorkflowTemplateApplication a)
    {
        var applied = Items(a.ItemsApplied);
        var grantsApplied = applied.Where(i => i.Permission is not null).ToList();
        return new(ApplyOutcome.Applied, a.Id, grantsApplied.Count, grantsApplied.Select(i => i.Profile).Distinct(StringComparer.Ordinal).Count(),
            applied.Count(i => i.Setting is not null), Items(a.ItemsKept).Count, a.ConfigurationVersion);
    }

    private static ApplyResult Invalid(string path, string code, string message) =>
        new(ApplyOutcome.Invalid, Problems: [new ConfigurationProblem(path, code, message)], Message: message);

    /// <summary>The last row of a history page, as <c>ticks_id</c>.</summary>
    private readonly record struct Cursor(DateTimeOffset At, Guid Id)
    {
        public override string ToString() => $"{At.UtcTicks}_{Id:N}";

        public static Cursor? Parse(string text) =>
            text.Split('_') is [var ticks, var id] && long.TryParse(ticks, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var t)
                && t >= DateTimeOffset.MinValue.UtcTicks && t <= DateTimeOffset.MaxValue.UtcTicks && Guid.TryParseExact(id, "N", out var g)
                ? new Cursor(new DateTimeOffset(t, TimeSpan.Zero), g)
                : null;
    }
}
