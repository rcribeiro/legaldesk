using System.Text.Json;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Domain;
using LegalDesk.Platform.Configuration.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LegalDesk.Platform.Configuration.Application;

/// <summary>Draft, publish, history and rollback of the current Tenant's configuration (ADR-0019), and its Tenant Settings (ADR-0044).</summary>
internal sealed class ConfigurationService(
    ConfigurationDbContext db,
    ConfigurationValidator validator,
    ITenantContext tenant,
    IMemoryCache cache,
    TimeProvider clock) : IConfigurationReader, ITenantSettings
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);

    public async Task<PublishedConfiguration> GetPublishedAsync(CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheFor;
            var published = await Published().AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            return published is null
                ? new PublishedConfiguration(0, ConfigurationDocument.Empty)
                : new PublishedConfiguration(published.Number!.Value, published.Document);
        }) ?? new PublishedConfiguration(0, ConfigurationDocument.Empty);

    /// <summary>The draft, created from the published version on first use.</summary>
    public async Task<DraftView> GetDraftAsync(string user, CancellationToken cancellationToken)
    {
        var draft = await db.Versions.FirstOrDefaultAsync(v => v.Status == ConfigurationStatus.Draft, cancellationToken);
        if (draft is null)
        {
            var published = await Published().AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            draft = ConfigurationVersion.NewDraft(published?.Document ?? ConfigurationDocument.Empty, published?.Number ?? 0, user, clock.GetUtcNow());
            db.Versions.Add(draft);
            await db.SaveChangesAsync(cancellationToken);
        }
        return View(draft);
    }

    /// <summary>Saves the draft even if it has problems (work in progress); returns them. Null if <paramref name="revision"/> is stale.</summary>
    public async Task<DraftView?> SaveDraftAsync(int revision, ConfigurationDocument document, string user, CancellationToken cancellationToken)
    {
        await GetDraftAsync(user, cancellationToken);
        var draft = await db.Versions.SingleAsync(v => v.Status == ConfigurationStatus.Draft, cancellationToken);
        if (draft.Revision != revision)
        {
            return null;
        }

        draft.Edit(document, user, clock.GetUtcNow());
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }
        return View(draft);
    }

    public async Task DiscardDraftAsync(CancellationToken cancellationToken) =>
        await db.Versions.Where(v => v.Status == ConfigurationStatus.Draft).ExecuteDeleteAsync(cancellationToken);

    /// <summary>
    /// Publishes the draft if it is current and valid. The published Tenant Settings are kept as they are, whatever the draft
    /// holds: settings change only through <see cref="ChangeAsync"/> or an explicit rollback with settings (ADR-0044).
    /// </summary>
    public async Task<PublishResult> PublishAsync(int revision, string? comment, string user, CancellationToken cancellationToken)
    {
        var draft = await db.Versions.FirstOrDefaultAsync(v => v.Status == ConfigurationStatus.Draft, cancellationToken);
        if (draft is null || draft.Revision != revision)
        {
            return PublishResult.Conflict("The draft changed since you loaded it. Reload it and try again.");
        }

        var current = await Published().FirstOrDefaultAsync(cancellationToken);
        if ((current?.Number ?? 0) != draft.BasedOn)
        {
            return PublishResult.Conflict($"Version {current?.Number} was published after this draft was started from version {draft.BasedOn}. Discard the draft or copy your changes into a new one.");
        }

        var keep = draft.Document with { Settings = current?.Document.Settings };
        var problems = await validator.ValidateForPublishAsync(keep, [], cancellationToken);
        if (problems.Count > 0)
        {
            return PublishResult.Invalid(problems);
        }

        var number = await NextNumberAsync(cancellationToken);
        var now = clock.GetUtcNow();
        if (ConfigurationValidator.SettingsDiff(draft.Document, keep).Count > 0)
        {
            draft.Edit(keep, user, now);
        }

        current?.Supersede();
        draft.Publish(number, user, now, comment);
        await SaveAndForgetCacheAsync(cancellationToken);
        return PublishResult.Published(number);
    }

    /// <summary>
    /// Publishes a copy of an earlier version as a new version. Any draft is left as it is. The current Tenant Settings are kept
    /// unless <paramref name="includeSettings"/> asks for the earlier version's too; that change is audited (ADR-0044).
    /// </summary>
    public async Task<PublishResult?> RollbackAsync(int number, string? comment, bool includeSettings, string user, CancellationToken cancellationToken)
    {
        var target = await db.Versions.AsNoTracking().FirstOrDefaultAsync(v => v.Number == number, cancellationToken);
        if (target is null)
        {
            return null;
        }

        var current = await Published().FirstOrDefaultAsync(cancellationToken);
        var before = current?.Document ?? ConfigurationDocument.Empty;
        var document = includeSettings ? target.Document : target.Document with { Settings = before.Settings };
        var diff = ConfigurationValidator.SettingsDiff(before, document);

        // Entities and their fields may have changed since: the old version must still be valid.
        var problems = await validator.ValidateForPublishAsync(document, [.. diff.Select(d => d.Key)], cancellationToken);
        if (problems.Count > 0)
        {
            return PublishResult.Invalid(problems);
        }

        var next = await NextNumberAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var copy = ConfigurationVersion.NewDraft(document, current?.Number ?? 0, user, now);
        current?.Supersede();
        copy.Publish(next, user, now, comment ?? $"Rollback to version {number}");
        db.Versions.Add(copy); // inserted already published, so it never collides with an existing draft
        Audit(next, diff, user, now);
        await SaveAndForgetCacheAsync(cancellationToken);
        return PublishResult.Published(next);
    }

    public async Task<TenantSettingValues> GetAsync(CancellationToken cancellationToken)
    {
        var published = await GetPublishedAsync(cancellationToken);
        return validator.SettingsOf(published.Version, published.Document);
    }

    public async Task<IReadOnlyList<ConfigurationProblem>> WarningsAsync(CancellationToken cancellationToken)
    {
        var values = await GetAsync(cancellationToken);
        return await validator.ModuleProblemsAsync(values, [.. validator.Settings.Keys], cancellationToken);
    }

    /// <summary>The audit of Tenant Settings, newest first (ADR-0044).</summary>
    public async Task<IReadOnlyList<TenantSettingChange>> SettingsHistoryAsync(CancellationToken cancellationToken) =>
        await db.SettingChanges.AsNoTracking().OrderByDescending(c => c.VersionNumber).ThenBy(c => c.Key).ToListAsync(cancellationToken);

    public Task<TenantSettingsChange> ChangeAsync(
        int? basedOn, IReadOnlyDictionary<string, JsonElement> values, string user, string? comment, CancellationToken cancellationToken) =>
        ChangeCoreAsync(basedOn, values, user, comment, source: null, preload: false, inCallersTransaction: false, cancellationToken);

    public Task<TenantSettingsChange> PreloadAsync(IReadOnlyDictionary<string, JsonElement> values, string user, string? comment, CancellationToken cancellationToken) =>
        ChangeCoreAsync(null, values, user, comment, source: null, preload: true, inCallersTransaction: false, cancellationToken);

    /// <summary>
    /// A Workflow Template's Settings, inside the caller's transaction on this context (ADR-0059 §2): locks the published version (the
    /// configuration publish lock, after the Profiles and the access generation), checks it is still <paramref name="basedOn"/>, and
    /// publishes with <paramref name="source"/> on each audit row. Nothing is saved when no value changes. The caller commits and then
    /// calls <see cref="ForgetCache"/>.
    /// </summary>
    internal Task<TenantSettingsChange> ChangeInTransactionAsync(
        int basedOn, IReadOnlyDictionary<string, JsonElement> values, string user, string comment, string source, CancellationToken cancellationToken) =>
        ChangeCoreAsync(basedOn, values, user, comment, source, preload: false, inCallersTransaction: true, cancellationToken);

    /// <summary>The published configuration version, read without the cache (inside a transaction, after its lock).</summary>
    internal async Task<int> PublishedNumberAsync(CancellationToken cancellationToken) =>
        await Published().Select(v => v.Number).FirstOrDefaultAsync(cancellationToken) ?? 0;

    /// <summary>The published Tenant Settings, read without the cache.</summary>
    internal async Task<TenantSettingValues> PublishedSettingsAsync(CancellationToken cancellationToken)
    {
        var published = await Published().AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return validator.SettingsOf(published?.Number ?? 0, published?.Document ?? ConfigurationDocument.Empty);
    }

    internal void ForgetCache() => cache.Remove(CacheKey);

    private async Task<TenantSettingsChange> ChangeCoreAsync(
        int? basedOn, IReadOnlyDictionary<string, JsonElement> values, string user, string? comment, string? source, bool preload, bool inCallersTransaction,
        CancellationToken cancellationToken)
    {
        if (inCallersTransaction)
        {
            // The configuration publish lock: the published row, by a no-op UPDATE (portable, ADR-0026). With no published version yet,
            // the unique version number still refuses a concurrent publish.
            await Published().ExecuteUpdateAsync(u => u.SetProperty(v => v.Revision, v => v.Revision), cancellationToken);
        }

        var current = await Published().FirstOrDefaultAsync(cancellationToken);
        var number = current?.Number ?? 0;
        if (basedOn is { } b && b != number)
        {
            return TenantSettingsChange.Conflict($"Version {number} was published after you loaded the settings (version {b}). Reload them and try again.");
        }

        var now = clock.GetUtcNow();
        if (preload)
        {
            // Every template-eligible value the Pre-load maps is the firm's legacy choice, even one equal to the default (ADR-0059 §8).
            await WorkflowTemplates.WorkflowTemplateModel.RecordPreloadAsync(db, values
                .Where(v => v.Value.ValueKind != JsonValueKind.Null && validator.Settings.TryGetValue(v.Key, out var d) && d.TemplateEligible)
                .Select(v => (v.Key, v.Value.GetRawText())), now, cancellationToken);
        }

        var document = current?.Document ?? ConfigurationDocument.Empty;
        var settings = new Dictionary<string, JsonElement>(document.Settings ?? new Dictionary<string, JsonElement>(), StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            if (value.ValueKind == JsonValueKind.Null)
            {
                settings.Remove(key); // back to the default
            }
            else
            {
                settings[key] = value.Clone();
            }
        }

        var changed = document with { Settings = settings };
        var diff = ConfigurationValidator.SettingsDiff(document, changed);
        if (diff.Count == 0)
        {
            if (preload)
            {
                await db.SaveChangesAsync(cancellationToken); // the baselines alone
            }

            return TenantSettingsChange.Published(number, changed: false);
        }

        // Only the changed settings get the modules' checks: a stale reference elsewhere doesn't block this change.
        var problems = await validator.ValidateForPublishAsync(changed, [.. diff.Select(d => d.Key)], cancellationToken);
        if (problems.Count > 0)
        {
            return TenantSettingsChange.Invalid(problems);
        }

        var next = await NextNumberAsync(cancellationToken);
        var version = ConfigurationVersion.NewDraft(changed, number, user, now);
        current?.Supersede();
        version.Publish(next, user, now, comment ?? "Tenant Settings changed");
        db.Versions.Add(version); // inserted already published, like a rollback: any draft is left as it is
        Audit(next, diff, user, now, source);
        try
        {
            if (inCallersTransaction)
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            else
            {
                await SaveAndForgetCacheAsync(cancellationToken);
            }
        }
        catch (DbUpdateException)
        {
            return TenantSettingsChange.Conflict("Another version was published at the same time. Reload the settings and try again.");
        }

        return TenantSettingsChange.Published(next, changed: true);
    }

    public async Task<IReadOnlyList<VersionSummary>> HistoryAsync(CancellationToken cancellationToken) =>
        await db.Versions.AsNoTracking()
            .Where(v => v.Number != null)
            .OrderByDescending(v => v.Number)
            .Select(v => new VersionSummary(v.Number!.Value, v.Status, v.PublishedBy!, v.PublishedAt!.Value, v.Comment))
            .ToListAsync(cancellationToken);

    public async Task<ConfigurationDocument?> GetVersionAsync(int number, CancellationToken cancellationToken) =>
        (await db.Versions.AsNoTracking().FirstOrDefaultAsync(v => v.Number == number, cancellationToken))?.Document;

    private void Audit(int version, IReadOnlyList<(string Key, string? Before, string? After)> diff, string user, DateTimeOffset now, string? source = null) =>
        db.SettingChanges.AddRange(diff.Select(d => TenantSettingChange.Create(version, d.Key, d.Before, d.After, user, now, source)));

    private IQueryable<ConfigurationVersion> Published() => db.Versions.Where(v => v.Status == ConfigurationStatus.Published);

    private async Task<int> NextNumberAsync(CancellationToken cancellationToken) =>
        (await db.Versions.MaxAsync(v => v.Number, cancellationToken) ?? 0) + 1;

    private async Task SaveAndForgetCacheAsync(CancellationToken cancellationToken)
    {
        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(CacheKey);
    }

    private string CacheKey => $"configuration:published:{tenant.SchemaName}";

    private DraftView View(ConfigurationVersion draft) =>
        new(draft.Revision, draft.BasedOn, draft.Document, validator.Validate(draft.Document), draft.UpdatedBy, draft.UpdatedAt);
}

public sealed record DraftView(
    int Revision,
    int BasedOn,
    ConfigurationDocument Document,
    IReadOnlyList<ConfigurationProblem> Problems,
    string UpdatedBy,
    DateTimeOffset UpdatedAt);

public sealed record VersionSummary(int Number, ConfigurationStatus Status, string PublishedBy, DateTimeOffset PublishedAt, string? Comment);

public sealed record PublishResult(int? Version, string? ConflictMessage, IReadOnlyList<ConfigurationProblem> Problems)
{
    public static PublishResult Published(int version) => new(version, null, []);
    public static PublishResult Conflict(string message) => new(null, message, []);
    public static PublishResult Invalid(IReadOnlyList<ConfigurationProblem> problems) => new(null, null, problems);
}
