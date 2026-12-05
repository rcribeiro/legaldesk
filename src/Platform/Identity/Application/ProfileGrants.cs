using System.Data.Common;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Identity.Domain;
using LegalDesk.Platform.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace LegalDesk.Platform.Identity.Application;

/// <summary>
/// Bulk changes of the built-in Profiles' grants in the caller's transaction, with the Profiles screen's rules (ADR-0059 §2,
/// docs/specs/workflow-templates.md §3.5). Used by the Workflow Templates Feature of the Configuration module.
/// </summary>
internal sealed class ProfileGrants(IdentityDbContext db, IdentityClock clock) : IProfileGrants
{
    public async Task<BuiltInProfileGrants> ReadAsync(ProfileGrantsActor actor, DbTransaction? transaction, CancellationToken ct)
    {
        await using var enlisted = await EnlistAsync(transaction, ct);
        var context = enlisted.Context;
        var profiles = await context.Profiles.AsNoTracking().Include(p => p.Permissions)
            .Where(p => p.BuiltInKey != null && !p.AllPermissions).ToListAsync(ct);
        var generation = await context.Generation.AsNoTracking().Where(g => g.Id == AccessGeneration.RowId).Select(g => g.Value).FirstOrDefaultAsync(ct);
        var states = new List<BuiltInProfileState>(profiles.Count);
        foreach (var profile in profiles.OrderBy(p => p.BuiltInKey, StringComparer.Ordinal))
        {
            // One keyed read per Profile (≤ 20) on (profile_id, occurred_at): never a scan of the history.
            var latest = await context.Changes.AsNoTracking().Where(c => c.ProfileId == profile.Id).OrderByDescending(c => c.OccurredAt)
                .Select(c => new { c.OccurredAt, c.ChangedBy }).FirstOrDefaultAsync(ct);
            states.Add(new BuiltInProfileState(
                profile.Id, profile.BuiltInKey!, profile.Name, profile.Version, profile.Granted(), actor.ActsAsAdministrator || !profile.Privileged,
                latest?.OccurredAt, latest?.ChangedBy));
        }

        return new BuiltInProfileGrants(states, generation);
    }

    public async Task<ProfileGrantsResult> ApplyAsync(
        ProfileGrantPlan plan, ProfileGrantsActor actor, string source, DbTransaction transaction, CancellationToken ct)
    {
        var changes = plan.Changes.Where(c => c.Add.Count > 0 || c.Remove.Count > 0).OrderBy(c => c.ProfileId).ToList();
        if (changes.Select(c => c.ProfileId).Distinct().Count() != changes.Count)
        {
            return Invalid("A Profile appears twice in the plan.");
        }

        if (changes.SelectMany(c => c.Add.Concat(c.Remove)).FirstOrDefault(p => !Permissions.IsKnown(p)) is { } unknown)
        {
            return Invalid($"Unknown permission '{unknown}'.");
        }

        await using var enlisted = await EnlistAsync(transaction, ct);
        var context = enlisted.Context;

        // Lock order (workflow-templates.md §3.5): the touched Profiles by id, then the access generation. A no-op UPDATE takes the row
        // lock the same way on PostgreSQL and Oracle.
        foreach (var change in changes)
        {
            await context.Profiles.Where(p => p.Id == change.ProfileId).ExecuteUpdateAsync(s => s.SetProperty(p => p.Version, p => p.Version), ct);
        }

        await context.Generation.Where(g => g.Id == AccessGeneration.RowId).ExecuteUpdateAsync(s => s.SetProperty(g => g.Value, g => g.Value), ct);
        var generation = await context.Generation.AsNoTracking().Where(g => g.Id == AccessGeneration.RowId).Select(g => g.Value).FirstOrDefaultAsync(ct);
        if (generation != plan.AccessGeneration)
        {
            return new(ProfileGrantsOutcome.Stale, 0, 0, "The access changed since it was read.");
        }

        var ids = changes.Select(c => c.ProfileId).ToList();
        var profiles = await context.Profiles.Include(p => p.Permissions).Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var now = clock.Now;
        var changed = 0;
        foreach (var change in changes)
        {
            if (!profiles.TryGetValue(change.ProfileId, out var profile) || profile.Version != change.Version)
            {
                return new(ProfileGrantsOutcome.Stale, 0, 0, "A profile changed since it was read.");
            }

            if (profile.BuiltInKey is null || profile.Locked)
            {
                return Invalid("Only the built-in Profiles other than the Administrator change through a plan.");
            }

            var before = profile.Granted();
            var after = before.Except(change.Remove).Union(change.Add).ToHashSet(StringComparer.Ordinal);
            if (!actor.ActsAsAdministrator && (profile.Privileged || after.Contains(Permissions.ProfilesManage)))
            {
                return new(ProfileGrantsOutcome.AdministratorOnly, 0, 0, "Only a User acting as Administrator may change profiles that manage profiles.");
            }

            // Refused only when this plan breaks the rule (a view taken away or an edit added), never for a state the Tenant made by hand.
            if (ViewFollowsEdit.Missing(after).FirstOrDefault(m => change.Remove.Contains(m.View) || change.Add.Contains(m.Edit)) is { Edit: not null } broken)
            {
                return new(ProfileGrantsOutcome.ViewFollowsEdit, 0, 0, $"'{broken.Edit}' needs '{broken.View}' on {profile.Name}.");
            }

            profile.ChangeGrants(change.Add, change.Remove, actor.Login, now);
            var detail = ProfileService.Diff(before, profile.Granted());
            if (detail.Length == 0)
            {
                continue;
            }

            changed += after.Except(before).Count() + before.Except(after).Count();
            context.Changes.Add(AccessChange.Record(AccessChangeKind.ProfileChanged, actor.Login, now, profile.Id, profile.Name, detail: detail, source: source));
        }

        try
        {
            await context.SaveChangesAsync(ct); // increments the access generation once, in this transaction
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(ProfileGrantsOutcome.Stale, 0, 0, "A profile changed since it was read.");
        }

        return new(ProfileGrantsOutcome.Applied, changed, changes.Count(c => profiles.ContainsKey(c.ProfileId)), null);
    }

    private static ProfileGrantsResult Invalid(string message) => new(ProfileGrantsOutcome.Invalid, 0, 0, message);

    /// <summary>A context of this module on the caller's connection and transaction (as Time &amp; Expense's PrebillItems); else the scoped one.</summary>
    private async Task<Enlisted> EnlistAsync(DbTransaction? transaction, CancellationToken ct)
    {
        if (transaction?.Connection is not { } connection)
        {
            return new Enlisted(db, owned: false);
        }

        var options = db.GetService<IDbContextOptions>();
        var context = (IdentityDbContext)Activator.CreateInstance(db.GetType(), options)!;
        context.Database.SetDbConnection(connection, contextOwnsConnection: false);
        await context.Database.UseTransactionAsync(transaction, ct);
        return new Enlisted(context, owned: true);
    }

    private sealed class Enlisted(IdentityDbContext context, bool owned) : IAsyncDisposable
    {
        public IdentityDbContext Context => context;

        public async ValueTask DisposeAsync()
        {
            if (owned)
            {
                await context.Database.UseTransactionAsync(null);
                await context.DisposeAsync();
            }
        }
    }
}
