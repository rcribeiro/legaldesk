using System.Globalization;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>
/// A Matter's own Billing Arrangement (ADR-0045 §2): created with the Matter, covering every kind of item from its opening
/// month, named after it, with the Client's Person paying 100% at its main address; and, for the Pre-load, each migrated
/// Matter's own arrangement with its legacy Payor (§10).
/// </summary>
internal sealed class MatterBillingSetup(BillingDbContext db, BillingClock clock) : IMatterBillingSetup
{
    private const string MigrationActor = "migration";

    public async Task OnMatterCreatedAsync(NewMatter matter, string user, CancellationToken ct)
    {
        var name = await FreeNameAsync(matter.ClientId, OwnName(matter.Number, matter.Title), ct);
        var data = new ArrangementData(name, await DefaultFeeTypeAsync(ct), BillingArrangement.DefaultCurrency, BillingArrangement.DefaultLanguage, null, null, null);
        var code = (await db.NextAsync(BillingArrangementService.CodeCounter, ct)).ToString(CultureInfo.InvariantCulture);
        var now = clock.Now;
        var arrangement = BillingArrangement.Create(matter.ClientId, code, data, [new PayorData(matter.ClientPersonId, matter.ClientMainAddressId, 100m)], user, now);
        foreach (var kind in Enum.GetValues<ItemKind>())
        {
            var row = BillingCoverage.Create(arrangement.Id, matter.MatterId, kind, matter.OpenedOn, null, user, now);
            arrangement.AddCoverage(row);
            db.Coverage.Add(row);
        }

        db.Arrangements.Add(arrangement);
        db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.Created, null, null, user, now));
        await db.SaveChangesAsync(ct);
    }

    public async Task SyncMigratedMattersAsync(IReadOnlyList<MigratedMatter> matters, CancellationToken ct)
    {
        var feeType = await DefaultFeeTypeAsync(ct);
        foreach (var batch in matters.Chunk(500))
        {
            var keys = batch.Select(m => m.LegacyId).ToList();
            var sources = batch.Select(m => m.LegacySource).Distinct().ToList();
            var existing = await db.Arrangements.Where(a => sources.Contains(a.LegacySource!) && keys.Contains(a.LegacyId!))
                .ToDictionaryAsync(a => (a.LegacySource!, a.LegacyId!), ct);
            var now = clock.Now;
            foreach (var m in batch)
            {
                var payor = new PayorData(m.PayorPersonId, m.PayorAddressId, 100m);
                if (existing.TryGetValue((m.LegacySource, m.LegacyId), out var arrangement))
                {
                    // Re-run: the legacy Payor again; settings and coverage the Tenant changed since stay as they are.
                    var current = arrangement.Payors.Select(p => (p.PersonId, p.AddressId, p.Share)).ToList();
                    if (current.Count != 1 || current[0] != (payor.PersonId, payor.AddressId, 100m))
                    {
                        arrangement.SetPayors([payor], now);
                        arrangement.Touch(MigrationActor, now);
                    }

                    continue;
                }

                var name = await FreeNameAsync(m.ClientId, OwnName(m.Number, m.Title), ct);
                var code = (await db.NextAsync(BillingArrangementService.CodeCounter, ct)).ToString(CultureInfo.InvariantCulture);
                var data = new ArrangementData(name, feeType, BillingArrangement.DefaultCurrency, BillingArrangement.DefaultLanguage, null, null, null);
                arrangement = BillingArrangement.Create(m.ClientId, code, data, [payor], MigrationActor, now);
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

    /// <summary>The name, or the name with " (2)", " (3)"... when the Client already has an arrangement by it.</summary>
    private async Task<string> FreeNameAsync(Guid clientId, string name, CancellationToken ct)
    {
        var candidate = name;
        for (var n = 2; await db.Arrangements.AnyAsync(a => a.ClientId == clientId && a.NameKey == candidate.ToLowerInvariant(), ct)
            || db.Arrangements.Local.Any(a => a.ClientId == clientId && a.NameKey == candidate.ToLowerInvariant()); n++)
        {
            var suffix = $" ({n})";
            candidate = (name.Length + suffix.Length > BillingArrangement.NameMaxLength ? name[..(BillingArrangement.NameMaxLength - suffix.Length)] : name) + suffix;
        }

        return candidate;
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
    public async Task OnPersonsMergedAsync(Guid keptPersonId, IReadOnlyCollection<Guid> mergedPersonIds, CancellationToken ct)
    {
        var merged = mergedPersonIds.Where(id => id != keptPersonId).ToHashSet();
        if (merged.Count == 0)
        {
            return;
        }

        var now = clock.Now;
        foreach (var arrangement in await db.Arrangements.Where(a => a.Payors.Any(p => merged.Contains(p.PersonId))).ToListAsync(ct))
        {
            if (arrangement.MovePayors(merged, keptPersonId))
            {
                arrangement.Touch("person-merge", now);
                db.ArrangementChanges.Add(ArrangementChange.Record(arrangement.Id, ArrangementChangeKind.PayorsMerged, null, null, "person-merge", now));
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
