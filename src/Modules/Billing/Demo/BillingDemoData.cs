using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Application.Invoices;
using LegalDesk.Modules.Billing.Application.Prebills;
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
            // Billed from the office of the first Matter's own arrangement (the Matter's Office).
            var first = matterIds[0];
            var office = await Db.Coverage.AsNoTracking().Where(c => c.MatterId == first && c.ItemKind == ItemKind.Fees)
                .Join(Db.Arrangements, c => c.ArrangementId, a => a.Id, (c, a) => a.BillingOfficeId).FirstOrDefaultAsync(ct);
            var data = new ArrangementData(name, await HourlyAsync(ct), BillingArrangement.DefaultCurrency, BillingArrangement.DefaultLanguage, null, null,
                "Dados sintéticos de demonstração.")
            { BillingOfficeId = office };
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
    /// Valuations for the volume seed's entries (<c>make seed-volume</c>), exactly as the engine writes them, set-based: the engine runs once
    /// per distinct (billed as, Matter, month, Billable Time, billable) of the entries without a valuation (≈ Professionals × Matters × a
    /// few times, not one per entry), and one <c>INSERT … SELECT</c> joins each entry to its result. Rate, value, trace and fingerprint are
    /// the engine's, so a later revaluation (nightly, a rule change) finds nothing changed. PostgreSQL only.
    /// </summary>
    public async Task<int> ValueVolumeAsync(string author, CancellationToken ct)
    {
        var db = Db;
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            const string pending = "FROM time_entry e WHERE e.created_by = {0} AND NOT EXISTS (SELECT 1 FROM time_entry_valuation x WHERE x.time_entry_id = e.id)";
            var combos = await db.Database.SqlQueryRaw<VolumeCombo>(
                "SELECT DISTINCT e.billed_as_professional_id AS billed_as, e.matter_id, CAST(date_trunc('month', e.worked_on) AS date) AS month, "
                + "COALESCE(e.billable_minutes, e.duration_minutes) AS minutes, e.billable " + pending, author).ToListAsync(ct);
            if (combos.Count == 0)
            {
                return 0;
            }

            var rounding = BillingSettings.Of(await services.GetRequiredService<LegalDesk.Platform.Configuration.Contracts.ITenantSettings>().GetAsync(ct));
            var context = await services.GetRequiredService<RateContextLoader>().LoadAsync([.. combos.Select(c => c.MatterId).Distinct()], ct);
            var history = await services.GetRequiredService<IProfessionalPeriods>().CategoriesAsync([.. combos.Select(c => c.BilledAs).Distinct()], ct);
            var now = services.GetRequiredService<BillingClock>().Now;
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TEMP TABLE volume_valuation (billed_as uuid, matter_id uuid, month date, minutes int, billable boolean, rate numeric(24,10), currency varchar(10), "
                + "entry_minutes int, entry_value numeric(24,10), category_id uuid, invoice_category_id uuid, trace text, fingerprint varchar(64), engine_version varchar(20), "
                + "problem varchar(60), version int) ON COMMIT PRESERVE ROWS", ct);
            foreach (var chunk in combos.Chunk(500))
            {
                var values = new List<string>();
                var parameters = new List<object>();
                foreach (var c in chunk)
                {
                    var category = history.TryGetValue(c.BilledAs, out var ps) ? PeriodCategory.For(ps, c.Month) : null;
                    var v = TimeEntryValuation.From(Guid.Empty, ValuationEngine.Evaluate(new(c.BilledAs, category, c.MatterId, c.Month, c.Minutes, c.Billable), context, rounding),
                        ValuationState.Current, "seed", now);
                    object?[] row = [c.BilledAs, c.MatterId, c.Month, c.Minutes, c.Billable, v.Rate, v.Currency, v.Minutes, v.Value, v.CategoryId, v.InvoiceCategoryId, v.Trace,
                        v.Fingerprint, v.EngineVersion, v.Problem, v.Version];
                    var cells = new List<string>();
                    foreach (var cell in row)
                    {
                        if (cell is null)
                        {
                            cells.Add("NULL"); // a typed column takes an untyped NULL; EF has no mapping for DBNull parameters
                            continue;
                        }

                        cells.Add($"{{{parameters.Count}}}");
                        parameters.Add(cell);
                    }

                    values.Add($"({string.Join(", ", cells)})");
                }

                var insert = $"INSERT INTO volume_valuation VALUES {string.Join(", ", values)}"; // placeholders only: every value is a parameter
                await db.Database.ExecuteSqlRawAsync(insert, parameters, ct);
            }

            var columns = await db.Database.SqlQueryRaw<string>(
                "SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'time_entry_valuation' ORDER BY ordinal_position")
                .ToListAsync(ct);
            var source = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["time_entry_id"] = "e.id",
                ["rate_value"] = "c.rate",
                ["currency"] = "c.currency",
                ["minutes"] = "c.entry_minutes",
                ["entry_value"] = "c.entry_value",
                ["category_id"] = "c.category_id",
                ["invoice_category_id"] = "c.invoice_category_id",
                ["trace"] = "c.trace",
                ["fingerprint"] = "c.fingerprint",
                ["engine_version"] = "c.engine_version",
                ["problem"] = "c.problem",
                ["state"] = "'Current'",
                ["valued_at"] = "now()",
                ["cause"] = "'seed'",
                ["frozen_at"] = "NULL",
                ["version"] = "c.version",
            };
            var unknown = columns.Where(c => !source.ContainsKey(c)).ToList();
            if (unknown.Count > 0)
            {
                throw new InvalidOperationException($"seed-volume: time_entry_valuation has columns the seed doesn't fill: {string.Join(", ", unknown)}.");
            }

            var sql = $"INSERT INTO time_entry_valuation ({string.Join(", ", columns)}) SELECT {string.Join(", ", columns.Select(c => source[c]))} "
                + "FROM time_entry e JOIN volume_valuation c ON c.billed_as = e.billed_as_professional_id AND c.matter_id = e.matter_id "
                + "AND c.month = CAST(date_trunc('month', e.worked_on) AS date) AND c.minutes = COALESCE(e.billable_minutes, e.duration_minutes) AND c.billable = e.billable "
                + "WHERE e.created_by = {0} AND NOT EXISTS (SELECT 1 FROM time_entry_valuation x WHERE x.time_entry_id = e.id)"; // identifiers from the catalogue
            // The worker may value some of these entries meanwhile (a new Matter's rate terms publish a revaluation of its entries): the same
            // engine, the same result. A row it wrote between the NOT EXISTS and the insert fails the statement on the key: run it again.
            var inserted = 0;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    inserted = await db.Database.ExecuteSqlRawAsync(sql, [author], ct);
                    break;
                }
                catch (Npgsql.PostgresException e) when (attempt < 5 && e.SqlState == "23505")
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), ct);
                }
            }

            await db.Database.ExecuteSqlRawAsync("DROP TABLE volume_valuation", ct);
            await db.Database.ExecuteSqlRawAsync("ANALYZE time_entry_valuation", ct);
            return inserted;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>One distinct valuation input of the volume entries (columns in the model's snake_case).</summary>
    private sealed class VolumeCombo
    {
        public Guid BilledAs { get; init; }
        public Guid MatterId { get; init; }
        public DateOnly Month { get; init; }
        public int Minutes { get; init; }
        public bool Billable { get; init; }
    }

    /// <summary>
    /// Names the Default Pre-bill Reviewer (ADR-0060) where the Tenant has none yet, so Pre-bill Batches may start and no demo section is
    /// left <i>Sem revisor</i>. Returns the problems when the Professional may not review (the caller logs them).
    /// </summary>
    public async Task<IReadOnlyList<string>> EnsureDefaultPrebillReviewerAsync(Guid professionalId, CancellationToken ct)
    {
        var settings = services.GetRequiredService<LegalDesk.Platform.Configuration.Contracts.ITenantSettings>();
        if ((await settings.GetAsync(ct)).Id(LegalDesk.Modules.Billing.Application.Prebills.PrebillReviewerSettings.DefaultReviewer) is not null)
        {
            return [];
        }

        var change = await settings.ChangeAsync(null, new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
        {
            [LegalDesk.Modules.Billing.Application.Prebills.PrebillReviewerSettings.DefaultReviewer] = LegalDesk.Platform.Configuration.Contracts.TenantSettingValues.ToJson(professionalId),
        }, Seed.Login, "Demonstração: revisor padrão de pré-faturas", ct);
        return change.Problems.Select(p => $"{p.Code}: {p.Message}").ToList();
    }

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

    /// <summary>
    /// The office's active Standard series of <paramref name="document"/>, made from number 1 when the office has none of that document and
    /// kind (an inactive one is kept as the Tenant left it, and null returned). Through the series admin's service.
    /// </summary>
    public async Task<Guid?> EnsureSeriesAsync(Guid officeId, SeriesDocument document, string? prefix, CancellationToken ct)
    {
        var found = await Db.InvoiceSeries.AsNoTracking().Where(s => s.OfficeId == officeId && s.Document == document && s.Kind == SeriesKind.Standard)
            .Select(s => new { s.Id, s.Active }).FirstOrDefaultAsync(ct);
        if (found is not null)
        {
            return found.Active ? found.Id : null;
        }

        return Check(await services.GetRequiredService<InvoiceSeriesService>()
            .CreateAsync(new InvoiceSeriesNew(officeId, document, SeriesKind.Standard, 1, null, prefix), Seed, ct), $"{document} series").Id;
    }

    /// <summary>
    /// Every office with an active draft series gets an active standard Invoice series too (the eyeball test of 2026-12-05: a demo office
    /// that issues Drafts but no Invoices made the Invoice issue refuse <c>no-series</c>). Returns the offices given one.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> EnsureInvoiceSeriesWhereDraftsAsync(CancellationToken ct)
    {
        var offices = await Db.InvoiceSeries.AsNoTracking().Where(s => s.Document == SeriesDocument.Draft && s.Active)
            .Where(s => !Db.InvoiceSeries.Any(i => i.OfficeId == s.OfficeId && i.Document == SeriesDocument.Invoice && i.Kind == SeriesKind.Standard))
            .Select(s => s.OfficeId).Distinct().ToListAsync(ct);
        foreach (var office in offices)
        {
            await EnsureSeriesAsync(office, SeriesDocument.Invoice, null, ct);
        }

        return offices;
    }

    /// <summary>
    /// The Matter's own arrangement with these Payors, each billed from its own office when given (invoices.md §3.3, the Payor's
    /// <see cref="PayorOverrides.BillingOfficeId"/>), set when the Payors or their offices differ.
    /// </summary>
    public async Task<Guid> EnsurePayorOfficesAsync(Guid matterId, IReadOnlyList<(Guid PersonId, decimal Share, Guid? OfficeId)> payors, CancellationToken ct)
    {
        var id = await Db.Coverage.AsNoTracking().Where(c => c.MatterId == matterId && c.ItemKind == ItemKind.Fees && c.ToMonth == null)
            .Select(c => (Guid?)c.ArrangementId).FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Demo seed: the Matter {matterId} has no arrangement for its fees.");
        var arrangement = await Db.Arrangements.AsNoTracking().FirstAsync(a => a.Id == id, ct);
        var same = arrangement.FeeTypeId is not null && arrangement.Payors.Count == payors.Count
            && payors.All(p => arrangement.Payors.Any(x => x.PersonId == p.PersonId && x.Share == p.Share && x.BillingOfficeOverrideId == p.OfficeId));
        if (same)
        {
            return id;
        }

        var data = new ArrangementData(arrangement.Name, arrangement.FeeTypeId ?? await HourlyAsync(ct), arrangement.Currency, arrangement.InvoiceLanguage,
            arrangement.CoverLetterLanguage, arrangement.Narrative, arrangement.Notes);
        Check(await Arrangements.UpdateAsync(id, arrangement.Version, data,
                payors.Select(p => new PayorData(p.PersonId, null, p.Share, Overrides: p.OfficeId is { } o ? new PayorOverrides(BillingOfficeId: o) : null)).ToList(), Seed, ct),
            $"payors of {arrangement.Name}");
        return id;
    }

    /// <summary>The arrangement's latest Pre-bill that is not canceled, if any.</summary>
    public async Task<DemoPrebill?> LatestPrebillAsync(Guid arrangementId, CancellationToken ct) =>
        await Db.Prebills.AsNoTracking().Where(p => p.ArrangementId == arrangementId && p.State != PrebillState.Canceled).OrderByDescending(p => p.Number)
            .Select(p => new DemoPrebill(p.Id, p.Number, p.ArrangementId, p.LineCount, p.MatterCount, p.Currency, p.Total, p.Version) { State = p.State })
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Concludes every section of the Pre-bill as <paramref name="reviewerLogin"/> (their Section Reviewer), through the review service.
    /// Returns the codes of the sections it refused (empty when all were concluded); <c>recalculating</c> asks the caller to try again.
    /// </summary>
    public async Task<IReadOnlyList<string>> ConcludeSectionsAsync(Guid prebillId, string reviewerLogin, CancellationToken ct)
    {
        var open = await Db.PrebillMatters.AsNoTracking()
            .Where(s => s.PrebillId == prebillId && s.State != PrebillSectionState.Concluded && s.State != PrebillSectionState.ConcludedWithRestrictions)
            .OrderBy(s => s.Position).Select(s => s.MatterId).Take(PrebillSectionReview.MaxBulk).ToListAsync(ct);
        if (open.Count == 0)
        {
            return [];
        }

        var outcome = await services.GetRequiredService<PrebillSectionReview>().BulkAsync(prebillId, SectionAction.Conclude,
            new SectionSelection(open, null, null, open.Count), new SectionActRequest(), Seed with { Login = reviewerLogin }, ct);
        return outcome.Value is { } done
            ? done.Items.Where(i => !i.Ok).Select(i => i.Code ?? "refused").ToList()
            : outcome.Problems.Select(p => p.Code).DefaultIfEmpty(outcome.Stale ? "stale" : "refused").ToList();
    }

    /// <summary>Forwards a reviewed Pre-bill for <paramref name="document"/> as <paramref name="login"/>; returns the refusal code, or null when forwarded.</summary>
    public async Task<string?> ForwardAsync(Guid prebillId, SeriesDocument document, string login, CancellationToken ct)
    {
        var version = await Db.Prebills.AsNoTracking().Where(p => p.Id == prebillId).Select(p => p.Version).FirstAsync(ct);
        var outcome = await services.GetRequiredService<DraftInvoiceService>().ForwardAsync(prebillId, version, document, Seed with { Login = login }, ct);
        return outcome.Value is not null && outcome.Problems.Count == 0 ? null : outcome.Problems.Select(p => p.Code).FirstOrDefault() ?? "stale";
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
public sealed record DemoPrebill(Guid Id, long Number, Guid ArrangementId, int Lines, int Matters, string Currency, decimal Total, int Version)
{
    public PrebillState State { get; init; } = PrebillState.InReview;
}
