using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.TimeExpense.Contracts;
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
    /// The Rate Table with code <paramref name="code"/>, made if missing (in <paramref name="currency"/>, from
    /// <paramref name="fromMonth"/>), with a rate for every Category of the Tenant: <paramref name="rates"/> by Category code, and
    /// <paramref name="otherRate"/> for a Category it doesn't name (one a Tenant Admin added). On a table that already exists only
    /// the Categories missing from the seed's own version (<paramref name="fromMonth"/>) get a rate there; rates already set, and
    /// other versions (where leaving a Category out is a choice), stay as they are.
    /// </summary>
    public async Task<Guid> EnsureRateTableAsync(
        string code, string name, string currency, DateOnly fromMonth, IReadOnlyDictionary<string, decimal> rates, decimal otherRate, CancellationToken ct)
    {
        var tables = services.GetRequiredService<RateTableService>();
        var categories = await tables.CategoriesAsync(ct);
        decimal RateOf(CategorySummary c) => rates.TryGetValue(c.Code, out var rate) ? rate : otherRate;
        var id = await Db.RateTables.AsNoTracking().Where(t => t.Code == code).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct);
        if (id is null)
        {
            var created = Check(await tables.CreateAsync(new RateTableData(code, name, Active: true), currency, fromMonth, Seed, ct), $"rate table {code}");
            Check(await tables.SetVersionAsync(created.Id, created.Version, fromMonth, categories.Select(c => new CategoryRateInput(c.Id, RateOf(c))).ToList(), Seed, ct),
                $"rates of {code}");
            return created.Id;
        }

        var table = (await tables.GetAsync(id.Value, ct))!;
        var own = table.Versions.FirstOrDefault(v => v.EffectiveFrom == Months.Start(fromMonth));
        var missing = own is null ? new List<CategorySummary>() : categories.Where(c => own.RateFor(c.Id) is null).ToList();
        if (own is not null && missing.Count > 0)
        {
            var wanted = own.Rates.Select(r => new CategoryRateInput(r.CategoryId, r.Rate)).Concat(missing.Select(c => new CategoryRateInput(c.Id, RateOf(c)))).ToList();
            Check(await tables.SetVersionAsync(id.Value, table.Version, own.EffectiveFrom, wanted, Seed, ct), $"missing rates of {code}");
        }

        return id.Value;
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

    /// <summary>
    /// Lowers the overall cap of the arrangement that bills the Matter's fees from <paramref name="seeded"/> (what an earlier seed
    /// set) to <paramref name="amount"/>. A cap anyone changed, or one a Pre-bill already used (reserved or in the Cap Ledger), is
    /// left alone: lowering it then would leave less than nothing remaining.
    /// </summary>
    public async Task EnsureOverallCapAsync(Guid matterId, decimal seeded, decimal amount, CancellationToken ct)
    {
        var id = await Db.Coverage.AsNoTracking().Where(c => c.MatterId == matterId && c.ItemKind == ItemKind.Fees && c.ToMonth == null)
            .Select(c => (Guid?)c.ArrangementId).FirstOrDefaultAsync(ct);
        var arrangement = id is null ? null : await Db.Arrangements.AsNoTracking().FirstAsync(a => a.Id == id, ct);
        if (arrangement is null || arrangement.Caps.OverallAmount != seeded || arrangement.Caps.OpeningConsumed is not null || arrangement.Discounts.Count > 0
            || arrangement.CapReserved != 0 || await Db.CapLedger.AsNoTracking().AnyAsync(e => e.ArrangementId == arrangement.Id, ct))
        {
            return;
        }

        var data = new ArrangementData(arrangement.Name, arrangement.FeeTypeId, arrangement.Currency, arrangement.InvoiceLanguage, arrangement.CoverLetterLanguage,
            arrangement.Narrative, arrangement.Notes, Caps: arrangement.Caps with { OverallAmount = amount });
        var payors = arrangement.Payors.Select(p => new PayorData(p.PersonId, p.AddressId, p.Share, p.PoNumber)).ToList();
        Check(await Arrangements.UpdateAsync(id!.Value, arrangement.Version, data, payors, Seed, ct), $"overall cap of {arrangement.Name}");
    }

    /// <summary>
    /// A volume arrangement for <c>make seed-volume</c>: the Client's arrangement named <paramref name="name"/> billing these Matters'
    /// fees (as <see cref="EnsureSharedArrangementAsync"/>), then its method, currency, Payors and discounts set once, through the
    /// service the screens use. An arrangement that already has that method, currency and as many Payors is left as it is.
    /// </summary>
    public async Task<Guid> EnsureVolumeArrangementAsync(
        Guid clientId, string name, IReadOnlyList<Guid> matterIds, DateOnly fromMonth, string currency, IReadOnlyList<(Guid PersonId, decimal Share)> payors,
        BillingMethod method, IReadOnlyList<DiscountData>? discounts, FixedFeeTerms? fixedFee, MinimumTerms? minimum, CapTerms? caps, CancellationToken ct)
    {
        var id = await EnsureSharedArrangementAsync(clientId, name, matterIds, [ItemKind.Fees], fromMonth, ct);
        var arrangement = await Db.Arrangements.AsNoTracking().FirstAsync(a => a.Id == id, ct);
        var feeType = await Db.FeeTypes.AsNoTracking().Where(t => t.Method == method && t.Active).OrderBy(t => t.Code).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Demo seed: the Tenant has no active {method} Fee Type.");
        if (arrangement.Payors.Count == payors.Count && arrangement.Currency == currency && arrangement.FeeTypeId == feeType)
        {
            return id;
        }

        var data = new ArrangementData(arrangement.Name, feeType, currency, arrangement.InvoiceLanguage, arrangement.CoverLetterLanguage, arrangement.Narrative,
            arrangement.Notes, FixedFee: fixedFee, Discounts: discounts, Minimum: minimum, Caps: caps);
        Check(await Arrangements.UpdateAsync(id, arrangement.Version, data, payors.Select(p => new PayorData(p.PersonId, null, p.Share)).ToList(), Seed, ct,
            confirmCurrency: true, confirmCapCurrency: true), $"terms of {name}");
        return id;
    }

    /// <summary>
    /// Valuations for the volume seed's entries (<c>make seed-volume</c>), set-based: each entry without one copies the engine's valuation
    /// of the template entry of its Professional, with value = rate × minutes / 60 at the valuation's 10 decimals. The volume Matters
    /// share one Rate Table with no Rate Rules, so the rate is the Professional's Category rate whatever the Matter (spec step 12).
    /// PostgreSQL only.
    /// </summary>
    public async Task<int> CopyVolumeValuationsAsync(IReadOnlyList<Guid> templates, string author, CancellationToken ct)
    {
        var db = Db;
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        var columns = await db.Database.SqlQueryRaw<string>(
            "SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'time_entry_valuation' ORDER BY ordinal_position")
            .ToListAsync(ct);
        var valued = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["time_entry_id"] = "e.id",
            ["minutes"] = "e.duration_minutes",
            ["entry_value"] = "ROUND(v.rate_value * e.duration_minutes / 60.0, 10)",
            ["cause"] = "'seed'",
            ["valued_at"] = "now()",
            ["state"] = "'Current'",
            ["frozen_at"] = "NULL",
            ["version"] = "1",
        };
        var select = string.Join(", ", columns.Select(c => valued.TryGetValue(c, out var value) ? value : "v." + c));
        var ids = $"ARRAY[{string.Join(",", templates.Select(t => $"'{t}'"))}]::uuid[]";
        var sql = $"INSERT INTO time_entry_valuation ({string.Join(", ", columns)}) SELECT {select} FROM time_entry e "
            + $"JOIN time_entry t ON t.id = ANY({ids}) AND t.professional_id = e.professional_id "
            + "JOIN time_entry_valuation v ON v.time_entry_id = t.id "
            + "WHERE e.created_by = {0} AND e.id <> ALL(" + ids + ") AND NOT EXISTS (SELECT 1 FROM time_entry_valuation x WHERE x.time_entry_id = e.id)";
        var inserted = await db.Database.ExecuteSqlRawAsync(sql, [author], ct);
        await db.Database.ExecuteSqlRawAsync("ANALYZE time_entry_valuation", ct);
        return inserted;
    }

    /// <summary>Whether every template entry has its engine valuation yet.</summary>
    public async Task<bool> ValuedAsync(IReadOnlyCollection<Guid> entryIds, CancellationToken ct) =>
        await Db.Valuations.AsNoTracking().CountAsync(v => entryIds.Contains(v.TimeEntryId), ct) == entryIds.Count;

    /// <summary>The open (in review) Pre-bills of these arrangements: how a re-run of the volume seed knows what it already made.</summary>
    public async Task<IReadOnlyList<DemoPrebill>> OpenPrebillsAsync(IReadOnlyCollection<Guid> arrangementIds, CancellationToken ct) =>
        await Db.Prebills.AsNoTracking().Where(p => arrangementIds.Contains(p.ArrangementId) && p.State == PrebillState.InReview).OrderBy(p => p.Number)
            .Select(p => new DemoPrebill(p.Id, p.Number, p.ArrangementId, p.LineCount, p.MatterCount, p.Currency, p.Total, p.Version)).ToListAsync(ct);

    /// <summary>Cancels a Pre-bill through the service the screens use (its entries are released): <c>make seed-volume RESET=1</c>.</summary>
    public async Task CancelPrebillAsync(DemoPrebill prebill, CancellationToken ct) =>
        Check(await services.GetRequiredService<LegalDesk.Modules.Billing.Application.Prebills.PrebillService>()
            .CancelAsync(prebill.Id, prebill.Version, "Demonstração: seed-volume RESET=1", Seed, ct), $"cancel of Pre-bill {prebill.Number}");

    /// <summary>
    /// Starts a Pre-bill Batch of these arrangements' fees up to <paramref name="feesTo"/>, as Gerar pré-faturas does: the worker expands
    /// and emits it (set-based emission, ADR-0057 §7). Returns the batch.
    /// </summary>
    public async Task<Guid> StartBatchAsync(IReadOnlyList<Guid> arrangementIds, DateOnly feesTo, string login, CancellationToken ct) =>
        Check(await services.GetRequiredService<LegalDesk.Modules.Billing.Application.Prebills.PrebillBatchService>().StartAsync(
            new LegalDesk.Modules.Billing.Application.Prebills.StartBatch(arrangementIds, null, null, feesTo, null, null), Seed with { Login = login }, null, null, ct),
            "pre-bill batch").Id;

    /// <summary>A batch's state and its units' outcomes (with their error codes), for the seed to wait on and report.</summary>
    public async Task<(PrebillBatchState State, IReadOnlyList<(PrebillUnitOutcome Outcome, string? Error, string? Note)> Units)> BatchAsync(Guid batchId, CancellationToken ct)
    {
        var state = await Db.PrebillBatches.AsNoTracking().Where(b => b.Id == batchId).Select(b => b.State).FirstAsync(ct);
        var units = await Db.PrebillBatchUnits.AsNoTracking().Where(u => u.BatchId == batchId)
            .Select(u => new { u.Outcome, u.ErrorCode, u.Note }).ToListAsync(ct);
        return (state, units.Select(u => (u.Outcome, u.ErrorCode, u.Note)).ToList());
    }

    private async Task<Guid> HourlyAsync(CancellationToken ct) =>
        await Db.FeeTypes.AsNoTracking().Where(t => t.Method == BillingMethod.Hourly && t.Active).OrderBy(t => t.Code).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(ct)
        ?? throw new InvalidOperationException("Demo seed: the Tenant has no active hourly Fee Type.");

    private static T Check<T>(Outcome<T> outcome, string what) => outcome.Value is { } value && outcome.Problems.Count == 0
        ? value
        : throw new InvalidOperationException($"Demo seed: could not save {what}: " +
            string.Join("; ", outcome.Problems.Select(p => $"{p.Path} {p.Code}")) + (outcome.Stale ? " (stale)" : "") + (outcome.Forbidden ? " (forbidden)" : ""));
}

/// <summary>An open Pre-bill as the volume seed reports it.</summary>
public sealed record DemoPrebill(Guid Id, long Number, Guid ArrangementId, int Lines, int Matters, string Currency, decimal Total, int Version);
