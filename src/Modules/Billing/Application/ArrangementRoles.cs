using System.Globalization;
using System.Text.Json.Nodes;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A Matter's own Billing Arrangement (ADR-0045 §2): created with the Matter, covering every kind of item from its opening
/// month, named after it, with the Client's Person paying 100% at its main address; and, for the Pre-load, each migrated
/// Matter's own arrangement with its legacy Payor (§10).
/// </summary>
internal sealed class MatterBillingSetup(
    BillingDbContext db, BillingClock clock, IMatterDirectory matters, IClientDirectory clients, IPersonDirectory persons, MatterRateTermsService rateTerms, ChildCoverage children,
    IDataIssues dataIssues)
    : IMatterBillingSetup
{
    private const string MigrationActor = "migration";

    public async Task OnMatterCreatedAsync(NewMatter matter, string user, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.NextAsync(BillingArrangementService.LockKey(matter.MatterId), ct);
        if (matter.ParentMatterId is not { } parentId || !await JoinParentAsync(matter, parentId, user, ct))
        {
            await CreateOwnAsync(matter, user, ct);
        }

        await rateTerms.AddDefaultTermsAsync(matter.MatterId, matter.ClientId, matter.OpenedOn, user, ct); // the Client's default Rate Table (ADR-0039)
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>
    /// A new child Matter rides its parent (billing-arrangements §2 rule 16): the parent's coverage from the child's opening month on is
    /// copied segment by segment (each row clipped to start no earlier than the opening month, same arrangement and end), so a
    /// backdated child follows every move the parent made since. A kind the parent has no coverage for stays uncovered (the Coverage
    /// Check raises <c>not-covered</c> if work arrives). False when the parent has no coverage from that month at all (the child then
    /// gets its own arrangement, as any Matter, so it is never left with nothing).
    /// </summary>
    private async Task<bool> JoinParentAsync(NewMatter matter, Guid parentId, string user, CancellationToken ct)
    {
        if (await db.Coverage.AnyAsync(c => c.MatterId == matter.MatterId, ct))
        {
            return true; // already done
        }

        var opening = Months.Start(matter.OpenedOn);
        var rows = await db.Coverage.AsNoTracking().Where(c => c.MatterId == parentId && (c.ToMonth == null || c.ToMonth >= opening))
            .OrderBy(c => c.ItemKind).ThenBy(c => c.FromMonth).ToListAsync(ct);
        if (rows.Count == 0)
        {
            return false;
        }

        var now = clock.Now;
        foreach (var group in rows.GroupBy(r => r.ArrangementId))
        {
            var lines = new List<JsonObject>();
            foreach (var r in group)
            {
                var from = r.FromMonth < opening ? opening : r.FromMonth;
                db.Coverage.Add(BillingCoverage.Create(r.ArrangementId, matter.MatterId, r.ItemKind, from, r.ToMonth, user, now));
                lines.Add(HistoryDetail.Coverage(matter.Number, r.ItemKind, null, new CoverageSpan(from, r.ToMonth)));
            }

            db.ArrangementChanges.Add(ArrangementChange.Record(group.Key, ArrangementChangeKind.CoverageMovedIn, ChildCoverage.FollowReason,
                HistoryDetail.Serialize(lines, BillingArrangement.TextMaxLength), user, now));
            if (await db.Arrangements.FindAsync([group.Key], ct) is { } arrangement)
            {
                arrangement.Touch(user, now); // only the rows are added: a parent's arrangement can bill thousands of Matters
            }
        }

        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Rule 16 before a Matter becomes a child: its coverage from the current month on (every future-dated row) must match the parent's,
    /// kind by kind and month by month. Null when it does; else a sentence per kind that differs.
    /// </summary>
    public async Task<string?> ChildCoverageProblemAsync(Guid matterId, Guid parentMatterId, CancellationToken ct)
    {
        var current = Months.Start(clock.Today);
        var rows = await db.Coverage.AsNoTracking().Where(c => (c.MatterId == matterId || c.MatterId == parentMatterId) && (c.ToMonth == null || c.ToMonth >= current))
            .Select(c => new ChildCoverage.Row(c.MatterId, c.ItemKind, c.FromMonth, c.ToMonth, c.ArrangementId)).ToListAsync(ct);
        var wrong = ChildCoverage.Differences([.. rows.Where(r => r.MatterId == matterId)], [.. rows.Where(r => r.MatterId == parentMatterId)], current);
        if (wrong.Count == 0)
        {
            return null;
        }

        var parentCode = (await matters.GetAsync([parentMatterId], ct)).GetValueOrDefault(parentMatterId)?.Code ?? "";
        var billing = await ChildCoverage.ParentArrangementsAsync(db, parentMatterId, current, ct);
        return string.Join(" ", wrong.Select(k => billing.TryGetValue(k, out var a)
            ? $"{k}: {ChildCoverage.Message(parentCode, a.Code, a.Name)}"
            : $"{k}: This Matter is a child of {parentCode}: it is billed by its parent's arrangements."));
    }

    /// <summary>
    /// After Legal saved a Matter as a child (rule 16): under the locks of the Matter and its own sub-Matters, each kind of the parent from
    /// the current month on is followed by all of them, so a race between the check and the save (or a parent that moved meanwhile) never
    /// leaves them elsewhere. Should it fail after Legal's commit, the nightly Coverage Check repairs it (CoverageCheck.RepairChildrenAsync).
    /// </summary>
    public async Task OnParentSetAsync(Guid matterId, Guid parentMatterId, string user, CancellationToken ct)
    {
        // The Matter's own sub-Matters ride it, so they follow too (every level), all under their locks in a fixed order.
        var tree = await children.TreeAsync([matterId], ct);
        var followers = ChildCoverage.Below(tree, matterId).Prepend(matterId).ToList();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var id in followers.Order())
        {
            await db.NextAsync(BillingArrangementService.LockKey(id), ct);
        }

        var current = Months.Start(clock.Today);
        var rows = await db.Coverage.AsNoTracking().Where(c => c.MatterId == parentMatterId && (c.ToMonth == null || c.ToMonth >= current))
            .OrderBy(c => c.ItemKind).ThenBy(c => c.FromMonth).ToListAsync(ct);
        var now = clock.Now;
        foreach (var r in rows)
        {
            await children.FollowAsync(followers, r.ItemKind, r.FromMonth, r.ToMonth, r.ArrangementId, ChildCoverage.FollowReason, user, now, ct);
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    /// <summary>The Matter's own arrangement, created now; null when the Matter already had coverage.</summary>
    private async Task<Guid?> CreateOwnAsync(NewMatter matter, string user, CancellationToken ct)
    {
        if (await db.Coverage.AnyAsync(c => c.MatterId == matter.MatterId, ct))
        {
            return null; // already done (a repair or a retry got there first)
        }

        var name = (await FreeNamesAsync([(matter.ClientId, OwnName(matter.Number, matter.Title))], ct))[0];
        // The billing office is the Matter's Office (BA §1.3: copied from the Client once the Client has one); none leaves the arrangement
        // not ready to bill (billing-office missing) until a User sets it.
        var data = new ArrangementData(name, await DefaultFeeTypeAsync(ct), BillingArrangement.DefaultCurrency, BillingArrangement.DefaultLanguage, null, null, null)
        {
            BillingOfficeId = matter.OfficeId,
        };
        var code = (await db.NextAsync(BillingArrangementService.CodeCounter, ct)).ToString(CultureInfo.InvariantCulture);
        var now = clock.Now;
        var arrangement = BillingArrangement.Create(matter.ClientId, code, data, [new PayorData(matter.ClientPersonId, matter.ClientMainAddressId, 100m)], user, now);
        arrangement.SetPaymentTerms(await ClientPaymentTermsService.DefaultOfAsync(db, matter.ClientId, ct)); // the Client's default (invoices.md §3.5)
        foreach (var kind in Enum.GetValues<ItemKind>())
        {
            var row = BillingCoverage.Create(arrangement.Id, matter.MatterId, kind, matter.OpenedOn, null, user, now);
            arrangement.AddCoverage(row);
            db.Coverage.Add(row);
        }

        db.Arrangements.Add(arrangement);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Created, null, null, user, now));
        await db.SaveChangesAsync(ct);
        return arrangement.Id;
    }

    /// <summary>
    /// Repair (owner decision 2026-11-30: a Matter never stays without an arrangement): a Matter with no coverage at all, e.g.
    /// because its creation saved the Matter but failed before its arrangement, gets its own one now. True when it made one.
    /// </summary>
    public async Task<DateOnly?> EnsureOwnArrangementAsync(Guid matterId, CancellationToken ct)
    {
        if ((await matters.GetAsync([matterId], ct)).GetValueOrDefault(matterId) is not { } matter
            || (await clients.GetAsync([matter.ClientId], ct)).GetValueOrDefault(matter.ClientId) is not { } client)
        {
            return null;
        }

        // Under the Matter's lock, so two checks at once never make two arrangements.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.NextAsync(BillingArrangementService.LockKey(matterId), ct);
        if (await db.Coverage.AnyAsync(c => c.MatterId == matterId, ct))
        {
            return null;
        }

        var main = (await persons.AddressesAsync([client.PersonId], ct)).GetValueOrDefault(client.PersonId)?.FirstOrDefault(a => a.Main)?.Id;
        // A migrated Matter's Office is the legacy Caso's own (SISJURI PASTA.ESCRITORIO), never its office to be billed (ORGNCODIG): its
        // repaired arrangement gets no billing office, with the Pre-load's Data Issue, until a User or the next Pre-load sets it (spec §8).
        var arrangementId = await CreateOwnAsync(
            new NewMatter(matter.Id, matter.Number, matter.Title, matter.OpenedOn, matter.ClientId, client.PersonId, main, OfficeId: matter.LegacyId is null ? matter.OfficeId : null),
            CoverageCheck.SystemUser, ct);

        // The issue that tells the billing team is saved with the arrangement, in one transaction: if either fails, neither is
        // kept and the next check tries again.
        var month = Months.Start(matter.OpenedOn);
        if (arrangementId is { } created
            && !await db.Issues.AnyAsync(i => i.Code == BillingIssue.ArrangementRepaired && i.MatterId == matterId && i.Month == month, ct))
        {
            var issue = BillingIssue.Repaired(matterId, matter.ClientId, created, matter.OpenedOn, CoverageCheck.SystemUser, clock.Now, clock.Today);
            db.Issues.Add(issue);
            db.IssueEvents.Add(BillingIssueEvent.Record(issue.Id, BillingIssueEventKind.Raised, CoverageCheck.SystemUser, clock.Now));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        if (arrangementId is { } repaired && matter.LegacyId is not null)
        {
            await dataIssues.RaiseMigrationIssueAsync(new DataIssueInput(BillingDataIssues.Arrangement, repaired, BillingDataIssues.BillingOfficeNotMigrated, matter.LegacyId, null), ct);
        }

        return matter.OpenedOn;
    }

    public async Task SyncMigratedMattersAsync(IReadOnlyList<MigratedMatter> migrated, CancellationToken ct)
    {
        var feeType = await DefaultFeeTypeAsync(ct);
        foreach (var batch in migrated.Chunk(500))
        {
            var now = clock.Now;
            var sources = batch.Select(m => m.LegacySource).Distinct().ToList();
            var keys = batch.Select(m => m.LegacyId).ToList();
            var byLegacyKey = await db.Arrangements.Where(a => sources.Contains(a.LegacySource!) && keys.Contains(a.LegacyId!))
                .ToDictionaryAsync(a => (a.LegacySource!, a.LegacyId!), ct);

            // Fallback: the Matter's own arrangement without a legacy key (one the data migration made from its Matter Payors, with
            // the Matter's id, or one made in the app); never a second one, which the coverage index would refuse anyway.
            var missing = batch.Where(m => !byLegacyKey.ContainsKey((m.LegacySource, m.LegacyId))).ToList();
            var matterIds = missing.Select(m => m.MatterId).ToList();
            var covered = await db.Coverage.Where(c => matterIds.Contains(c.MatterId)).Select(c => new { c.MatterId, c.ArrangementId, c.ItemKind }).ToListAsync(ct);
            var ownIds = covered.Where(c => c.ItemKind == ItemKind.Fees).Select(c => c.ArrangementId).Distinct().ToList();
            // Only an arrangement that bills this Matter alone is its "own": one shared with other Matters is the Tenant's grouping.
            var candidates = matterIds.Concat(ownIds).Distinct().ToList();
            var shared = (await db.Coverage.Where(c => candidates.Contains(c.ArrangementId)).GroupBy(c => c.ArrangementId)
                .Select(g => new { g.Key, Matters = g.Select(c => c.MatterId).Distinct().Count() }).ToListAsync(ct))
                .Where(x => x.Matters > 1).Select(x => x.Key).ToHashSet();
            var own = await db.Arrangements.Where(a => candidates.Contains(a.Id) && a.LegacyId == null).ToDictionaryAsync(a => a.Id, ct);
            foreach (var id in shared)
            {
                own.Remove(id);
            }

            var toCreate = new List<MigratedMatter>();
            foreach (var m in batch)
            {
                var payor = new PayorData(m.PayorPersonId, m.PayorAddressId, 100m);
                if (!byLegacyKey.TryGetValue((m.LegacySource, m.LegacyId), out var arrangement))
                {
                    arrangement = own.GetValueOrDefault(m.MatterId)
                        ?? covered.Where(c => c.MatterId == m.MatterId && c.ItemKind == ItemKind.Fees).Select(c => own.GetValueOrDefault(c.ArrangementId)).FirstOrDefault(a => a is not null);
                    if (arrangement is not null)
                    {
                        arrangement.SetLegacyKey(m.LegacySource, m.LegacyId);
                        arrangement.Touch(MigrationActor, now);
                    }
                }

                if (arrangement is null)
                {
                    if (!covered.Any(c => c.MatterId == m.MatterId))
                    {
                        toCreate.Add(m);
                    }

                    continue; // the Matter is billed by arrangements the Tenant set up: leave them
                }

                // Re-run: the legacy Payor again, unless a User changed the Payors in the platform since (ADR-0017).
                // Payors a User changed, or that Billing's Pre-load set from the legacy billing data, are not Legal's to restore.
                if (!arrangement.PayorsChangedByUser && !arrangement.PayorsSetByBillingPreload)
                {
                    var current = arrangement.Payors.Select(p => (p.PersonId, p.AddressId, p.Share)).ToList();
                    if (current.Count != 1 || current[0] != (payor.PersonId, payor.AddressId, 100m))
                    {
                        arrangement.SetPayors([payor], now);
                        arrangement.Touch(MigrationActor, now);
                    }
                }
            }

            if (toCreate.Count > 0)
            {
                // Codes reserved for the whole batch, names checked in one query.
                var first = await db.NextRangeAsync(BillingArrangementService.CodeCounter, toCreate.Count, ct);
                var names = await FreeNamesAsync(toCreate.Select(m => (m.ClientId, OwnName(m.Number, m.Title))).ToList(), ct);
                for (var i = 0; i < toCreate.Count; i++)
                {
                    var m = toCreate[i];
                    var data = new ArrangementData(names[i], feeType, BillingArrangement.DefaultCurrency, BillingArrangement.DefaultLanguage, null, null, null);
                    var arrangement = BillingArrangement.Create(m.ClientId, (first + i).ToString(CultureInfo.InvariantCulture), data,
                        [new PayorData(m.PayorPersonId, m.PayorAddressId, 100m)], MigrationActor, now);
                    arrangement.SetLegacyKey(m.LegacySource, m.LegacyId);
                    foreach (var kind in Enum.GetValues<ItemKind>())
                    {
                        var row = BillingCoverage.Create(arrangement.Id, m.MatterId, kind, m.OpenedOn, null, MigrationActor, now);
                        arrangement.AddCoverage(row);
                        db.Coverage.Add(row);
                    }

                    db.Arrangements.Add(arrangement);
                    db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Created, null, null, MigrationActor, now));
                }
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>"0001 – Consultoria Fictícia" (spec §1), cut to the name's length.</summary>
    internal static string OwnName(string number, string title)
    {
        var name = BillingArrangement.Normalize($"{number} – {title}");
        return name.Length <= BillingArrangement.NameMaxLength ? name : name[..BillingArrangement.NameMaxLength].TrimEnd();
    }

    /// <summary>
    /// Each name, or the name with " (2)", " (3)"... when its Client already has an arrangement by it (or an earlier one of these
    /// takes it); the Clients' names are read in one query.
    /// </summary>
    private async Task<IReadOnlyList<string>> FreeNamesAsync(IReadOnlyList<(Guid ClientId, string Name)> wanted, CancellationToken ct)
    {
        var clientIds = wanted.Select(w => w.ClientId).Distinct().ToList();
        var taken = new HashSet<(Guid, string)>();
        foreach (var chunk in clientIds.Chunk(500))
        {
            foreach (var row in await db.Arrangements.AsNoTracking().Where(a => chunk.Contains(a.ClientId)).Select(a => new { a.ClientId, a.NameKey }).ToListAsync(ct))
            {
                taken.Add((row.ClientId, row.NameKey));
            }
        }

        var result = new List<string>();
        foreach (var (clientId, name) in wanted)
        {
            var candidate = name;
            for (var n = 2; taken.Contains((clientId, candidate.ToLowerInvariant())); n++)
            {
                var suffix = $" ({n})";
                candidate = (name.Length + suffix.Length > BillingArrangement.NameMaxLength ? name[..(BillingArrangement.NameMaxLength - suffix.Length)] : name) + suffix;
            }

            taken.Add((clientId, candidate.ToLowerInvariant()));
            result.Add(candidate);
        }

        return result;
    }

    /// <summary>The Fee Type a Matter's own arrangement starts with: the seeded hourly one while active, else the first active hourly one.</summary>
    private async Task<Guid?> DefaultFeeTypeAsync(CancellationToken ct) =>
        await db.FeeTypes.AsNoTracking().Where(t => t.Active && t.Method == BillingMethod.Hourly)
            .OrderBy(t => t.Id == Infrastructure.Migrations.FeeTypesSeed.Hourly ? 0 : 1).ThenBy(t => t.Code)
            .Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
}

/// <summary>
/// Persons were merged (ADR-0028 §5, spec rule 13): Payors move to the kept Person, adding the shares of a Person that paid
/// twice. Legal calls this after its merge commits; a Payor still on a merged Person meanwhile points at its tombstone.
/// </summary>
internal sealed class PersonsMergedHandler(BillingDbContext db, BillingClock clock) : IPersonsMergedHandler
{
    public const string Actor = "person-merge";

    public async Task OnPersonsMergedAsync(Guid keptPersonId, IReadOnlyCollection<Guid> mergedPersonIds, CancellationToken ct)
    {
        var merged = mergedPersonIds.Where(id => id != keptPersonId).ToHashSet();
        if (merged.Count == 0)
        {
            return;
        }

        var now = clock.Now;
        var ids = merged.ToList();
        foreach (var arrangement in await db.Arrangements.Where(a => a.Payors.Any(p => ids.Contains(p.PersonId) || p.Contacts.Any(c => ids.Contains(c.PersonId)))).ToListAsync(ct))
        {
            var notes = new List<string>();
            if (arrangement.MovePayors(merged, keptPersonId, notes))
            {
                arrangement.Touch(Actor, now);
                db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.PayorsMerged, null,
                    notes.Count == 0 ? null : string.Join('\n', notes), Actor, now));
            }
        }

        await db.SaveChangesAsync(ct);
    }
}

/// <summary>What Legal's screens show about Payors (ADR-0031 §4): how many arrangements a Person pays, and whose billing address an address is.</summary>
internal sealed class PersonRoleReferences(BillingDbContext db, IClientDirectory clients) : IPersonRoleReferences
{
    public async Task<IReadOnlyDictionary<Guid, int>> PayorCountsAsync(IReadOnlyCollection<Guid> personIds, CancellationToken ct)
    {
        var ids = personIds.Distinct().ToList();
        return await db.Arrangements.AsNoTracking().SelectMany(a => a.Payors).Where(p => ids.Contains(p.PersonId))
            .GroupBy(p => p.PersonId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
    }

    public async Task<string?> DescribeAddressUseAsync(Guid personId, IReadOnlyCollection<Guid> addressIds, CancellationToken ct)
    {
        var ids = addressIds.ToList();
        var used = await db.Arrangements.AsNoTracking()
            .Where(a => a.Payors.Any(p => p.PersonId == personId && p.AddressId != null && ids.Contains(p.AddressId.Value)))
            .OrderBy(a => a.Code).Select(a => new { a.Code, a.Name, a.ClientId }).FirstOrDefaultAsync(ct);
        if (used is null)
        {
            return null;
        }

        var client = (await clients.GetAsync([used.ClientId], ct)).GetValueOrDefault(used.ClientId);
        return $"This address is the billing address of a Payor of Billing Arrangement {used.Code} – {used.Name}"
            + (client is null ? "" : $" (Client {client.Code})") + ". Change that Payor's address first.";
    }
}

/// <summary>Routing (ADR-0045 §2) for other modules.</summary>
internal sealed class BillingCoverageDirectory(BillingDbContext db) : IBillingCoverage
{
    public async Task<IReadOnlyDictionary<CoverageQuestion, CoveringArrangement?>> ArrangementsForAsync(IReadOnlyCollection<CoverageQuestion> items, CancellationToken ct)
    {
        var matterIds = items.Select(i => i.MatterId).Distinct().ToList();
        var rows = new List<BillingCoverage>();
        foreach (var chunk in matterIds.Chunk(500))
        {
            rows.AddRange(await db.Coverage.AsNoTracking().Where(c => chunk.Contains(c.MatterId)).ToListAsync(ct));
        }

        var arrangementIds = rows.Select(r => r.ArrangementId).Distinct().ToList();
        var arrangements = new Dictionary<Guid, CoveringArrangement>();
        foreach (var chunk in arrangementIds.Chunk(500))
        {
            foreach (var a in await db.Arrangements.AsNoTracking().Where(a => chunk.Contains(a.Id)).Select(a => new CoveringArrangement(a.Id, a.Code, a.Name, a.Active)).ToListAsync(ct))
            {
                arrangements[a.Id] = a;
            }
        }

        var byMatter = rows.ToLookup(r => (r.MatterId, r.ItemKind));
        return items.Distinct().ToDictionary(i => i, i => byMatter[(i.MatterId, i.Kind)].FirstOrDefault(r => r.Covers(i.Day)) is { } row
            ? arrangements.GetValueOrDefault(row.ArrangementId)
            : null);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<MatterArrangement>>> ArrangementsOfMattersAsync(
        IReadOnlyCollection<Guid> matterIds, DateOnly day, CancellationToken ct)
    {
        var month = Months.Start(day);
        var rows = new List<(Guid MatterId, ItemKind Kind, Guid ArrangementId)>();
        foreach (var chunk in matterIds.Distinct().Chunk(500))
        {
            // The unique index (matter_id, item_kind, from_month) serves it.
            rows.AddRange((await db.Coverage.AsNoTracking()
                .Where(c => chunk.Contains(c.MatterId) && c.FromMonth <= month && (c.ToMonth == null || c.ToMonth >= month))
                .Select(c => new { c.MatterId, c.ItemKind, c.ArrangementId }).ToListAsync(ct))
                .Select(c => (c.MatterId, c.ItemKind, c.ArrangementId)));
        }

        var arrangements = new Dictionary<Guid, (string Code, string Name, bool Active)>();
        foreach (var chunk in rows.Select(r => r.ArrangementId).Distinct().Chunk(500))
        {
            foreach (var a in await db.Arrangements.AsNoTracking().Where(a => chunk.Contains(a.Id)).Select(a => new { a.Id, a.Code, a.Name, a.Active }).ToListAsync(ct))
            {
                arrangements[a.Id] = (a.Code, a.Name, a.Active);
            }
        }

        return rows.Where(r => arrangements.ContainsKey(r.ArrangementId)).GroupBy(r => r.MatterId).ToDictionary(
            g => g.Key,
            g => (IReadOnlyList<MatterArrangement>)g.GroupBy(r => r.ArrangementId)
                .Select(a => new MatterArrangement(a.Key, arrangements[a.Key].Code, arrangements[a.Key].Name, arrangements[a.Key].Active,
                    a.Select(r => r.Kind).Distinct().Order().ToList()))
                .OrderBy(a => a.Kinds[0]).ToList());
    }

    public async Task<IReadOnlyList<Guid>> MattersCoveredByAsync(IReadOnlyCollection<Guid> arrangementIds, DateOnly day, int limit, CancellationToken ct)
    {
        var month = Months.Start(day);
        var ids = arrangementIds.Distinct().Take(500).ToList(); // a filter names a few
        return await db.Coverage.AsNoTracking()
            .Where(c => ids.Contains(c.ArrangementId) && c.FromMonth <= month && (c.ToMonth == null || c.ToMonth >= month))
            .Select(c => c.MatterId).Distinct().Take(limit + 1).ToListAsync(ct);
    }

    public async Task<CoveringArrangement?> ArrangementForAsync(Guid matterId, ItemKind kind, DateOnly day, CancellationToken ct)
    {
        var month = Months.Start(day);
        var row = await db.Coverage.AsNoTracking()
            .Where(c => c.MatterId == matterId && c.ItemKind == kind && c.FromMonth <= month && (c.ToMonth == null || c.ToMonth >= month))
            .Select(c => c.ArrangementId).FirstOrDefaultAsync(ct);
        if (row == Guid.Empty)
        {
            return null;
        }

        return await db.Arrangements.AsNoTracking().Where(a => a.Id == row)
            .Select(a => new CoveringArrangement(a.Id, a.Code, a.Name, a.Active)).FirstOrDefaultAsync(ct);
    }
}
