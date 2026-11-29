using System.Text.Json;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Configuration.Domain;
using LegalDesk.Platform.Configuration.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LegalDesk.Platform.Configuration.Application;

/// <summary>Draft, publish, history and rollback of the current Tenant's configuration (ADR-0019), and its Tenant Settings (ADR-0035).</summary>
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

    /// <summary>Publishes the draft if it is current and valid.</summary>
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

        var problems = await validator.ValidateForPublishAsync(draft.Document, cancellationToken);
        if (problems.Count > 0)
        {
            return PublishResult.Invalid(problems);
        }

        var number = await NextNumberAsync(cancellationToken);
        current?.Supersede();
        draft.Publish(number, user, clock.GetUtcNow(), comment);
        await SaveAndForgetCacheAsync(cancellationToken);
        return PublishResult.Published(number);
    }

    /// <summary>Publishes a copy of an earlier version as a new version. Any draft is left as it is.</summary>
    public async Task<PublishResult?> RollbackAsync(int number, string? comment, string user, CancellationToken cancellationToken)
    {
        var target = await db.Versions.AsNoTracking().FirstOrDefaultAsync(v => v.Number == number, cancellationToken);
        if (target is null)
        {
            return null;
        }

        // Entities and their fields may have changed since: the old version must still be valid.
        var problems = await validator.ValidateForPublishAsync(target.Document, cancellationToken);
        if (problems.Count > 0)
        {
            return PublishResult.Invalid(problems);
        }

        var current = await Published().FirstOrDefaultAsync(cancellationToken);
        var next = await NextNumberAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var copy = ConfigurationVersion.NewDraft(target.Document, current?.Number ?? 0, user, now);
        current?.Supersede();
        copy.Publish(next, user, now, comment ?? $"Rollback to version {number}");
        db.Versions.Add(copy); // inserted already published, so it never collides with an existing draft
        await SaveAndForgetCacheAsync(cancellationToken);
        return PublishResult.Published(next);
    }

    public async Task<TenantSettingValues> GetAsync(CancellationToken cancellationToken)
    {
        var published = await GetPublishedAsync(cancellationToken);
        return validator.SettingsOf(published.Version, published.Document);
    }

    public async Task<TenantSettingsChange> ChangeAsync(
        int? basedOn, IReadOnlyDictionary<string, JsonElement> values, string user, string? comment, CancellationToken cancellationToken)
    {
        var current = await Published().FirstOrDefaultAsync(cancellationToken);
        var number = current?.Number ?? 0;
        if (basedOn is { } b && b != number)
        {
            return TenantSettingsChange.Conflict($"Version {number} was published after you loaded the settings (version {b}). Reload them and try again.");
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
        if (Canonical(settings) == Canonical(document.Settings))
        {
            return TenantSettingsChange.Published(number, changed: false);
        }

        // Only the settings are new; the rest was valid when it was published, but entities may have changed since.
        var problems = await validator.ValidateForPublishAsync(changed, cancellationToken);
        if (problems.Count > 0)
        {
            return TenantSettingsChange.Invalid(problems);
        }

        var next = await NextNumberAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var version = ConfigurationVersion.NewDraft(changed, number, user, now);
        current?.Supersede();
        version.Publish(next, user, now, comment ?? "Tenant Settings changed");
        db.Versions.Add(version); // inserted already published, like a rollback: any draft is left as it is
        try
        {
            await SaveAndForgetCacheAsync(cancellationToken);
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

    /// <summary>Settings as text in key order, so equal settings compare equal whatever order they were written in.</summary>
    private static string Canonical(IReadOnlyDictionary<string, JsonElement>? settings) =>
        string.Join('\n', (settings ?? new Dictionary<string, JsonElement>()).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value.GetRawText()}"));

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
