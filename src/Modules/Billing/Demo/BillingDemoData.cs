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

    /// <summary>
    /// The Rate Table with code <paramref name="code"/> (made if missing, in <paramref name="currency"/>, with these hourly rates per
    /// Category from <paramref name="fromMonth"/>). A table that already exists is kept as it is, its rates included.
    /// </summary>
    public async Task<Guid> EnsureRateTableAsync(
        string code, string name, string currency, DateOnly fromMonth, IReadOnlyList<(Guid CategoryId, decimal Rate)> rates, CancellationToken ct)
    {
        if (await Db.RateTables.AsNoTracking().Where(t => t.Code == code).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        var tables = services.GetRequiredService<RateTableService>();
        var table = Check(await tables.CreateAsync(new RateTableData(code, name, Active: true), currency, fromMonth, Seed, ct), $"rate table {code}");
        Check(await tables.SetVersionAsync(table.Id, table.Version, fromMonth, rates.Select(r => new CategoryRateInput(r.CategoryId, r.Rate)).ToList(), Seed, ct),
            $"rates of {code}");
        return table.Id;
    }

    /// <summary>The Client's default Rate Table, set only when the Client has none (so new Matters start with it).</summary>
    public async Task EnsureClientRateDefaultAsync(Guid clientId, Guid rateTableId, CancellationToken ct)
    {
        if (await Db.ClientRateDefaults.AsNoTracking().AnyAsync(d => d.ClientId == clientId, ct))
        {
            return;
        }

        Check(await services.GetRequiredService<MatterRateTermsService>().SaveClientDefaultAsync(clientId, 0, rateTableId, Seed, ct), $"default rate table of {clientId}");
    }

    /// <summary>The Matter's Rate Terms: the table from <paramref name="fromMonth"/>, added only when the Matter has no terms yet.</summary>
    public async Task EnsureMatterRateTermsAsync(Guid matterId, Guid rateTableId, DateOnly fromMonth, CancellationToken ct)
    {
        if (await Db.MatterRateTerms.AsNoTracking().AnyAsync(t => t.MatterId == matterId, ct))
        {
            return;
        }

        Check(await services.GetRequiredService<MatterRateTermsService>().SaveAsync(
            matterId, [new MatterRateTermsInput(null, 0, fromMonth, rateTableId, HourlyTariff.None, null, null)], [], Seed, ct), $"rate terms of {matterId}");
    }

    /// <summary>
    /// Sets the billing method of the arrangement that bills the Matter's fees (its own) to the first active Fee Type of
    /// <paramref name="method"/>, with these terms. Only an arrangement still as the Matter got it (billed by the hour, no fixed fee,
    /// no caps) is changed: one a User or an earlier run changed is left alone.
    /// </summary>
    public async Task EnsureMethodAsync(
        Guid matterId, BillingMethod method, FixedFeeTerms? fixedFee, MinimumTerms? minimum, CapTerms? caps, CancellationToken ct)
    {
        var id = await Db.Coverage.AsNoTracking().Where(c => c.MatterId == matterId && c.ItemKind == ItemKind.Fees && c.ToMonth == null)
            .Select(c => (Guid?)c.ArrangementId).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Demo seed: the Matter {matterId} has no arrangement for its fees.");
        var arrangement = await Db.Arrangements.AsNoTracking().FirstAsync(a => a.Id == id, ct);
        var hourly = await HourlyAsync(ct);
        if ((arrangement.FeeTypeId is { } feeType && feeType != hourly) || arrangement.FixedFee.BaseValue is not null || arrangement.Caps.OverallAmount is not null)
        {
            return;
        }

        var target = await Db.FeeTypes.AsNoTracking().Where(t => t.Method == method && t.Active).OrderBy(t => t.Code).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Demo seed: the Tenant has no active {method} Fee Type.");
        var data = new ArrangementData(arrangement.Name, target, arrangement.Currency, arrangement.InvoiceLanguage, arrangement.CoverLetterLanguage,
            arrangement.Narrative, arrangement.Notes, FixedFee: fixedFee, Minimum: minimum, Caps: caps);
        var payors = arrangement.Payors.Select(p => new PayorData(p.PersonId, p.AddressId, p.Share, p.PoNumber)).ToList();
        Check(await Arrangements.UpdateAsync(id, arrangement.Version, data, payors, Seed, ct), $"method of {arrangement.Name}");
    }

    private async Task<Guid> HourlyAsync(CancellationToken ct) =>
        await Db.FeeTypes.AsNoTracking().Where(t => t.Method == BillingMethod.Hourly && t.Active).OrderBy(t => t.Code).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct)
        ?? throw new InvalidOperationException("Demo seed: the Tenant has no active hourly Fee Type.");

    private static T Check<T>(Outcome<T> outcome, string what) => outcome.Value is { } value && outcome.Problems.Count == 0
        ? value
        : throw new InvalidOperationException($"Demo seed: could not save {what}: " +
            string.Join("; ", outcome.Problems.Select(p => $"{p.Path} {p.Code}")) + (outcome.Stale ? " (stale)" : "") + (outcome.Forbidden ? " (forbidden)" : ""));
}
