using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.Billing.Demo;

/// <summary>
/// The demo Tenant's Billing Arrangements (<c>make seed</c>; SYNTHETIC data only, ADR-0015): Payors on a Matter's own arrangement,
/// and arrangements shared by several Matters or holding one kind of item only. Each method finds what an earlier run made and
/// changes only what differs, through the service the screens use.
/// </summary>
public sealed class BillingDemoData(IServiceProvider services)
{
    private static readonly Actor Seed = new("seed", Permissions.All.Select(p => p.Key).ToHashSet());

    private BillingDbContext Db => services.GetRequiredService<BillingDbContext>();

    private BillingArrangementService Arrangements => services.GetRequiredService<BillingArrangementService>();

    /// <summary>
    /// The arrangement that bills the Matter's fees (its own, made with the Matter): billed by the hour, with these Payors when it
    /// does not have as many yet.
    /// </summary>
    public async Task<Guid> EnsurePayorsAsync(Guid matterId, IReadOnlyList<(Guid PersonId, decimal Share)> payors, CancellationToken ct)
    {
        var id = await Db.Coverage.AsNoTracking().Where(c => c.MatterId == matterId && c.ItemKind == ItemKind.Fees && c.ToMonth == null)
            .Select(c => (Guid?)c.ArrangementId).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Demo seed: the Matter {matterId} has no arrangement for its fees.");
        var arrangement = await Db.Arrangements.AsNoTracking().FirstAsync(a => a.Id == id, ct);
        if (arrangement.Payors.Count == payors.Count && arrangement.FeeTypeId is not null)
        {
            return id;
        }

        var data = new ArrangementData(arrangement.Name, arrangement.FeeTypeId ?? await HourlyAsync(ct), arrangement.Currency, arrangement.InvoiceLanguage,
            arrangement.CoverLetterLanguage, arrangement.Narrative, arrangement.Notes);
        Check(await Arrangements.UpdateAsync(id, arrangement.Version, data, payors.Select(p => new PayorData(p.PersonId, null, p.Share)).ToList(), Seed, ct),
            $"payors of {arrangement.Name}");
        return id;
    }

    /// <summary>
    /// The Client's arrangement named <paramref name="name"/> (made if missing, billed by the hour, the Client paying), billing these
    /// kinds of item of these Matters from <paramref name="fromMonth"/>: the Matters' coverage moves to it, with a reason in the history.
    /// </summary>
    public async Task<Guid> EnsureSharedArrangementAsync(
        Guid clientId, string name, IReadOnlyList<Guid> matterIds, IReadOnlyList<ItemKind> kinds, DateOnly fromMonth, CancellationToken ct)
    {
        var id = await Db.Arrangements.AsNoTracking().Where(a => a.ClientId == clientId && a.Name == name).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct);
        if (id is null)
        {
            var data = new ArrangementData(name, await HourlyAsync(ct), BillingArrangement.DefaultCurrency, BillingArrangement.DefaultLanguage, null, null,
                "Dados sintéticos de demonstração.");
            id = Check(await Arrangements.CreateAsync(clientId, data, null, Seed, ct), $"arrangement {name}").Id;
        }

        foreach (var matterId in matterIds)
        {
            foreach (var kind in kinds)
            {
                var current = await Db.Coverage.AsNoTracking().Where(c => c.MatterId == matterId && c.ItemKind == kind && c.ToMonth == null)
                    .Select(c => (Guid?)c.ArrangementId).FirstOrDefaultAsync(ct);
                if (current != id)
                {
                    Check(await Arrangements.MoveAsync(matterId, new MoveCoverage(kind, id.Value, fromMonth, "Demonstração: faturado pelo acordo " + name), Seed, ct),
                        $"coverage of {kind} to {name}");
                }
            }
        }

        return id.Value;
    }

    private async Task<Guid> HourlyAsync(CancellationToken ct) =>
        await Db.FeeTypes.AsNoTracking().Where(t => t.Method == BillingMethod.Hourly && t.Active).OrderBy(t => t.Code).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct)
        ?? throw new InvalidOperationException("Demo seed: the Tenant has no active hourly Fee Type.");

    private static T Check<T>(Outcome<T> outcome, string what) => outcome.Value is { } value && outcome.Problems.Count == 0
        ? value
        : throw new InvalidOperationException($"Demo seed: could not save {what}: " +
            string.Join("; ", outcome.Problems.Select(p => $"{p.Path} {p.Code}")) + (outcome.Stale ? " (stale)" : "") + (outcome.Forbidden ? " (forbidden)" : ""));
}
