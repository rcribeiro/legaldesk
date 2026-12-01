using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application;

/// <summary>A Client's instalment lead days as the API shows them; null days mean the Tenant Setting applies (shown as <c>tenant*</c>).</summary>
public sealed record ClientLeadDaysView(Guid ClientId, int Version, int? LeadDays, int? LeadDaysForeign, int TenantLeadDays, int TenantLeadDaysForeign, bool Migrated);

/// <summary>
/// A Client's own instalment lead days (prebill-emission.md §3.4 step 5; SISJURI's per-Client <c>SUGVENCNAC</c> / <c>SUGVENCINTER</c>):
/// read and changed on the Client's page. Both empty removes the row (the Tenant Settings apply).
/// </summary>
internal sealed class ClientLeadDaysService(BillingDbContext db, BillingClock clock, IClientDirectory clients, LegalDesk.Platform.Configuration.Contracts.ITenantSettings settings)
{
    public async Task<ClientLeadDaysView?> GetAsync(Guid clientId, CancellationToken ct)
    {
        if (!(await clients.GetAsync([clientId], ct)).ContainsKey(clientId))
        {
            return null;
        }

        var row = await db.ClientLeadDays.AsNoTracking().FirstOrDefaultAsync(d => d.ClientId == clientId, ct);
        var values = await settings.GetAsync(ct);
        return new(clientId, row?.Version ?? 0, row?.LeadDays, row?.LeadDaysForeign, (int)values.Integer(FixedFeeSettings.InstalmentLeadDays),
            (int)values.Integer(FixedFeeSettings.InstalmentLeadDaysForeign), row?.LegacySource is not null);
    }

    public async Task<Outcome<ClientLeadDaysView>> SaveAsync(Guid clientId, int version, int? leadDays, int? leadDaysForeign, Actor actor, CancellationToken ct)
    {
        if (!(await clients.GetAsync([clientId], ct)).ContainsKey(clientId))
        {
            return Outcome<ClientLeadDaysView>.Missing();
        }

        var problems = new List<FieldProblem>();
        foreach (var (path, value) in new[] { ("leadDays", leadDays), ("leadDaysForeign", leadDaysForeign) })
        {
            if (value is < 0 or > ClientInstalmentLeadDays.MaxDays)
            {
                problems.Add(new(path, "out-of-range", $"Between 0 and {ClientInstalmentLeadDays.MaxDays} days."));
            }
        }

        if (problems.Count > 0)
        {
            return Outcome<ClientLeadDaysView>.Invalid(problems);
        }

        var row = await db.ClientLeadDays.FirstOrDefaultAsync(d => d.ClientId == clientId, ct);
        if ((row?.Version ?? 0) != version)
        {
            return Outcome<ClientLeadDaysView>.Conflict();
        }

        if (leadDays is null && leadDaysForeign is null)
        {
            if (row is not null)
            {
                db.ClientLeadDays.Remove(row);
            }
        }
        else if (row is null)
        {
            db.ClientLeadDays.Add(ClientInstalmentLeadDays.Create(clientId, leadDays, leadDaysForeign, actor.Login, clock.Now));
        }
        else
        {
            row.Change(leadDays, leadDaysForeign, actor.Login, clock.Now);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Outcome<ClientLeadDaysView>.Conflict(); // another save of the same Client got there first
        }

        return Outcome<ClientLeadDaysView>.Ok((await GetAsync(clientId, ct))!);
    }
}
