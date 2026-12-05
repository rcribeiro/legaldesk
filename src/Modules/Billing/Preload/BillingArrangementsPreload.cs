using System.Globalization;
using LegalDesk.Modules.Billing.Application;
using LegalDesk.Modules.Billing.Contracts;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Platform.DataIssues.Contracts;
using LegalDesk.Platform.Indicators.Contracts;
using LegalDesk.Platform.Migration.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Preload;

/// <summary>
/// Pre-load of Billing Arrangements from LegalDesk 12 BackOffice's billing rules and of what happens to the legacy pre-bills at the
/// Cutover (docs/specs/billing-arrangements.md §8; docs/specs/prebill-emission.md §6; ADR-0045 §10, ADR-0055 §6). Runs after Legal's
/// step, which gave every migrated Matter its own arrangement with its legacy Payor.
/// <list type="bullet">
/// <item>Each rule (<c>CAD_REGRA_FATURAMENTO</c>) becomes one arrangement, matched by legacy key, with its Payors
/// (<c>_PAGADOR</c>; the Client at 100% when it has none, until a User changes them) and the coverage of its Matters
/// (<c>_CASO</c>): fees from each Matter's coverage as it stands, services when <c>COBRAR_TABELADO = 'S'</c>, expenses when
/// <c>COBRAR_DESPESA = 'S'</c>. A Matter's own arrangement left with no coverage is deactivated.</item>
/// <item>A Matter in two rules goes to the most recently created one, with Data Issue <c>coverage-conflict</c> naming both (never a
/// Problem); a Matter in no rule keeps its own arrangement, with Data Issue <c>arrangement-created</c> (only when the firm used rules).</item>
/// <item>Open legacy pre-bills are not migrated (their entries are Unbilled, Time &amp; Expense's step); the Readiness Scan counts them
/// per situation. A Draft Invoice issued and not yet invoiced or canceled (<c>FAT_PREFATURA_BKO</c> in <c>ME</c>) is the Problem
/// <c>open-legacy-draft-invoice</c>: the firm issues or cancels it before the final delta (ADR-0001).</item>
/// </list>
/// Rules and their Matters are hundreds to tens of thousands of rows: read whole, written in batches of 500 arrangements. Reports carry
/// codes and legacy IDs only (ADR-0025).
/// </summary>
internal sealed partial class BillingArrangementsPreload(
    BillingDbContext db, BillingClock clock, IDataIssues dataIssues, IMatterDirectory matters, IClientDirectory clients, IPersonDirectory persons,
    ICurrencies tenantCurrencies, ICorrectionIndexes correctionIndexes, IReferenceLists referenceLists) : IPreloadStep
{
    /// <summary>Legacy currency codes as ISO codes (Indicators' Pre-load ran first): LegalDesk 12's rules and SISJURI's Casos.</summary>
    private LegacyCurrencies _ld12Currencies = null!, _sisjuriCurrencies = null!;

    public const string RuleSource = "ldesk.cad_regra_faturamento";
    public const string CoverageConflict = MatterPayorIssues.CoverageConflict;
    public const string ArrangementCreated = MatterPayorIssues.ArrangementCreated;
    public const string LegacyRuleNotApplied = MatterPayorIssues.LegacyRuleNotApplied;
    public const string CoverageLeftOnRule = MatterPayorIssues.CoverageLeftOnRule;
    private const string BackOfficePreference = "LD_BACKOFFICE";
    public const string OpenLegacyDraftInvoice = "open-legacy-draft-invoice";
    private const string Actor = "migration";
    public const string InstalmentSource = "ldesk.cad_regra_faturamento_parcela";
    private const string InactiveInLegacy = "Regra inativa no sistema anterior";
    private const string NotTheBackOffice = "O LegalDesk 12 não era o back-office (LD_BACKOFFICE)";
    private const string MatterEntity = MatterPayorIssues.Entity;

    /// <summary>LegalDesk 12's Fee Type codes and the Fee Types the platform seeds for their methods (billing-arrangements §4).</summary>
    private static readonly Dictionary<string, string> FeeTypeCodes = new(StringComparer.Ordinal)
    {
        ["001"] = "HORA",
        ["002"] = "HORA-LG",
        ["003"] = "FIXO",
        ["004"] = "HORA-LF",
        ["005"] = "FIXO",
        ["006"] = "FIXO",
        ["007"] = "MISTO",
        ["009"] = "NCOBRAR",
    };

    public string Name => "billing.arrangements";

    /// <summary>After Legal's Clients and Matters (100) and Professional references (205); before Time Entries (300).</summary>
    public int Order => 250;

    /// <summary>The cap Pre-load's warnings (billing-methods-m3.md §6, §7 question 7).</summary>
    public IReadOnlyCollection<IntentionalDivergence> Divergences { get; } =
    [
        new("cap-consumed-rate-missing", "spec:billing-methods-m3"), // an invoice in another currency with no rate of its own: left out of the consumed amount
        new("cap-shared-by-group", "spec:billing-methods-m3"), // one cap for a group of capped Casos (SISJURI gave each its own)
        new("invoice-cap-balance-orphaned", "spec:billing-methods-m3"), // a balance on a Caso with no per-invoice cap: not brought
        new("cap-threshold", "spec:billing-methods-m3"), // a remaining over 0,00 and up to 1,00: SISJURI's "exhausted", billed here (§7 question 10)
        new("invoice-cap-per-caso", "spec:billing-methods-m3"), // several Casos with a per-invoice cap on one arrangement: one cap per Pre-bill (§7 question 7)
        new("invoice-cap-multipayer-draw", "spec:billing-methods-m3"), // a balance of a multi-payer limit group: drawn on every Pre-bill (§7 question 7)
        new("correction-stale-legacy", "spec:billing-methods-m3b"), // SISJURI's stored corrected value differs from what the terms give: the platform computes it
    ];

    public IReadOnlyCollection<string> MappedColumns { get; } =
    [
        .. Columns("CAD_REGRA_FATURAMENTO", "ID_REGRA_FATURAMENTO", "NOME", "ID_CLIENTE", "ID_MOEDA", "ID_TIPOHONORARIO", "COBRAR_DESPESA", "COBRAR_TABELADO",
            "ID_ESCRITORIO", "ATIVO", "DESCRITIVO", "OBSERVACAO", "DATA_CRIACAO", "ENCERRAMENTO_COBRANCA_HON", "ENCERRAMENTO_COBRANCA_DESP", "ENCERRAMENTO_COBRANCA_TAB"),
        .. Columns("CAD_REGRA_FATURAMENTO_CASO", "ID_REGRA_FATURAMENTO", "ID_CASO"),
        .. Columns("CAD_REGRA_FATURAMENTO_PAGADOR", "ID_REGRA_FATURAMENTO", "ID_PAGADOR", "PERC_DIVISAO"),
        .. Columns("CAD_TIPOHONORARIOS", "ID_TIPOHONORARIO", "CODIGO"),
        .. Columns("CAD_REGRA_FATURAMENTO_PARCELA", "ID_REGRA_FATURAMENTO_PARC", "ID_REGRA_FATURAMENTO", "ID_PREFATURA", "NUMERO_PARCELA", "DATA_VENCIMENTO",
            "DATA_REF_INICIAL", "DATA_REF_FINAL", "VALOR_BASE", "VALOR_ATUALIZADO", "DESCRICAO", "INSTRUCAO_REVISAO", "SITUACAO", "REVISADO"),
        .. Columns("FAT_PREFATURA_BKO", "ID_PREFAT_BKO", "STATUS_PREFATURA"),
        .. Columns("FAT_PREFATURA", "ID_PREFATURA", "CODIGO", "SITUACAO"),
        .. SisjuriColumns,
        "SIS_PREFERENCIA.NOME", "SIS_PREFERENCIA.VALOR",
    ];

    /// <summary>
    /// Billing's legacy tables, archived with every column (ADR-0029/0030; docs/specs/prebill-emission.md §6.3): the rules and their
    /// children, LegalDesk 12's pre-bills and BackOffice revisions, and SISJURI's pre-bills, invoices and their items (read again from
    /// the archive by the Pre-bill Parity Run), and milestone 3's success fees, currencies, indices and alvarás.
    /// </summary>
    public IReadOnlyCollection<string> ArchivedTables { get; } =
    [
        "CAD_REGRA_FATURAMENTO", "CAD_REGRA_FATURAMENTO_CASO", "CAD_REGRA_FATURAMENTO_PAGADOR", "CAD_REGRA_FATURAMENTO_PARCELA", "CAD_REGRA_FATURAMENTO_FIXO",
        "CAD_REGRA_FATURAMENTO_TIPOATIVIDADE", "CAD_REGRA_FATURAMENTO_TIPODESPESA", "CAD_TIPOHONORARIOS",
        "FAT_PREFATURA", "FAT_PREFATURA_BKO", "FAT_PREFAT_REV_BKO", "FAT_PREFAT_REG_BKO", "FAT_PREFAT_CASO_BKO", "FAT_PREFAT_PAG_BKO", "FAT_PREFAT_ITEM_BKO",
        "FAT_PREFAT_TS_BKO",
        "RCR.PRE_FATURA", "RCR.PRE_FATPASTA", "RCR.PRE_TOTADV", "RCR.COBRANCAPREFAT", "SSJR.FAT_PREFATURA_PAGADORES", "RCR.FATURAMINUTA",
        "RCR.FATURA", "RCR.FATPASTA", "RCR.TOTADV", "SSJR.TIME_SHEET_FATURA", "SSJR.CONDVENCIMENTOS_FATURA", "SSJR.FAT_CONDVENCIMENTOS",
        "SSJR.CAD_MULTIPAYER_PASTA", "RCR.COPIAFATURA", "SSJR.CONDVENCIMENTOS_MINUTA", "RCR.CONDICOESCASOSFATURA",
        "SSJR.FAT_SALDOLIMITE", "SSJR.FAT_LIMITE_MULTIPAYER", "SSJR.FAT_PERCENTUAL_RATEIO_FATURA", "SSJR.FAT_CAMBIOFATURA", "RCR.TABCONV", "RCR.TABVAL_D",

        // Milestone 3, second part (billing-methods-m3b.md §6.1): success fees, currencies and indices are archived now, before their
        // mapping steps exist, and the court-release-order module (alvarás), out of scope (§7 question 11), is archived so no row is
        // lost (owner, 2026-12-02).
        "RCR.CONDICAOEXITO", "RCR.DETALHECONDEXITO", "SSJR.CONDICAOEXITO_FATURA", "SSJR.CONDICAOEXITO_MINUTA", "SSJR.CONDICOESCASOSMINUTA",
        "SSJR.FAT_CAMBIOMINUTA", "RCR.MOEDA", "RCR.TABIND", "RCR.TABIND_M",
        "SSJR.FAT_ALVARA", "SSJR.FAT_ALVARA_ENVOLVIDOS", "SSJR.FAT_ALVARA_RESUMO", "SSJR.FAT_ALVARA_FATURA_DESPESA",
    ];

    private static IEnumerable<string> Columns(string table, params string[] columns) => columns.Select(c => $"{table}.{c}");

    public async Task RunAsync(PreloadContext context, CancellationToken ct)
    {
        var s = context.Source.Schema;
        _ld12Currencies = await LegacyCurrencies.LoadAsync(tenantCurrencies, CurrencyLegacySources.LegalDesk12, context, ct);
        _sisjuriCurrencies = await LegacyCurrencies.LoadAsync(tenantCurrencies, CurrencyLegacySources.Sisjuri, context, ct);
        var tables = await TablesAsync(context, s, ct);
        await PrebillsAsync(context, s, tables, ct);
        RulesOutcome? rules = null;
        if (tables.Contains("CAD_REGRA_FATURAMENTO"))
        {
            rules = await RulesAsync(context, s, tables, ct);
        }
        else
        {
            context.Progress("billing.arrangements: no billing rules (LegalDesk 12 without BackOffice)");
        }

        // SISJURI's groups of Casos (RCR.PASTA), for the Matters no active LegalDesk 12 rule bills; they sync their own Data Issues.
        var handled = await GroupsAsync(context, s, rules?.InRule ?? [], ct);

        // LegalDesk 12's children (ID_CASO_MAE) ride their parents' arrangements too (rule 16), last, after every other move.
        var children = await ChildrenRideParentsAsync(context, s, handled, ct);
        if (rules is { MatterIds: { } matterIds } && !context.DryRun)
        {
            await SyncRuleIssuesAsync(matterIds, [.. rules.Issues, .. children.Issues], handled, ct);
        }
        else if (!context.DryRun && children.Records.Count > 0)
        {
            await dataIssues.SyncMigrationIssuesAsync(MatterEntity, children.Records, children.Issues, ct, c => c == MatterPayorIssues.GroupMemberOwnPayors);
        }

        // SISJURI's instalments, on the arrangements the groups and children moves just settled (prebill-emission.md §6.1.1).
        await SisjuriInstalmentsAsync(context, s, ct);

        // SISJURI's cap consumption and carried balances, on the arrangements whose caps the groups set (billing-methods-m3.md §6).
        await SisjuriCapsAsync(context, ct);

        await CountWithoutOfficeAsync(context, s, rules?.InRule ?? [], ct);

        // Currencies with no ISO code (on the arrangements themselves, ADR-0028): raised for the ones flagged now, settled for the others.
        if (!context.DryRun)
        {
            var issues = _currencyIssues.Select(i => new DataIssueInput(BillingDataIssues.Arrangement, i.Key, LegacyCurrencies.NotIso, i.Value.Key, i.Value.Value)).ToList();
            foreach (var chunk in _currencyRecords.Chunk(1000))
            {
                var ids = chunk.ToHashSet();
                await dataIssues.SyncMigrationIssuesAsync(BillingDataIssues.Arrangement, ids, issues.Where(i => ids.Contains(i.RecordId)).ToList(), ct,
                    c => c == LegacyCurrencies.NotIso);
            }

            // Billing offices the platform can't name (spec §8): raised for the arrangements left without one now, settled for the others.
            var officeIssues = _officeIssues.Select(i => new DataIssueInput(BillingDataIssues.Arrangement, i.Key, LegacyOffices.NotMigrated, i.Value.Key, i.Value.Value)).ToList();
            foreach (var chunk in _officeRecords.Chunk(1000))
            {
                var ids = chunk.ToHashSet();
                await dataIssues.SyncMigrationIssuesAsync(BillingDataIssues.Arrangement, ids, officeIssues.Where(i => ids.Contains(i.RecordId)).ToList(), ct,
                    c => c == LegacyOffices.NotMigrated);
            }
        }
    }

    /// <summary>
    /// The Readiness Scan's count of arrangements that will have no billing office and so can't bill until a User sets it (owner decision
    /// 2026-12-04: a firm fixes them before the Cutover): LegalDesk 12 rules with a blank or unknown <c>ID_ESCRITORIO</c>, SISJURI groups
    /// whose mother has no known <c>ORGNCODIG</c>, and the own arrangements of Matters billed by neither (a LegalDesk 12-only Tenant: all
    /// of them). The Pre-load reports the actual number: active arrangements billing something with no office.
    /// </summary>
    private long _scanWithoutOffice;
    private readonly HashSet<string> _scanGroupMatters = new(StringComparer.Ordinal);

    private async Task CountWithoutOfficeAsync(PreloadContext context, string s, IReadOnlySet<string> inRule, CancellationToken ct)
    {
        var report = context.Report.For("billing-arrangement");
        if (!context.DryRun)
        {
            report.Totals[WithoutBillingOffice] = await db.Arrangements.AsNoTracking()
                .LongCountAsync(a => a.Active && a.BillingOfficeId == null && db.Coverage.Any(c => c.ArrangementId == a.Id && c.ToMonth == null), ct);
            return;
        }

        var own = 0L;
        await foreach (var values in context.Source.QueryAsync($"SELECT c.id_caso FROM {s}.cad_caso c", ct))
        {
            var id = Text(values, "ID_CASO")!;
            if (!inRule.Contains(id) && !_scanGroupMatters.Contains(id))
            {
                own++;
            }
        }

        report.Totals[WithoutBillingOffice] = _scanWithoutOffice + own;
    }

    /// <summary>The Migration Report total of arrangements without a billing office (<see cref="CountWithoutOfficeAsync"/>).</summary>
    public const string WithoutBillingOffice = "arrangementsWithoutBillingOffice";

    /// <summary>The arrangements whose legacy billing office this run checked, and the ones it couldn't give one (legacy key, column and value).</summary>
    private readonly HashSet<Guid> _officeRecords = [];

    /// <summary>The legacy records already reported <see cref="LegacyOffices.NotMigrated"/> in this run.</summary>
    private readonly HashSet<string> _officeProblems = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, KeyValuePair<string, string>> _officeIssues = [];
    private LegacyOffices? _offices;

    /// <summary>
    /// The billing office a legacy record names (spec §8), as a platform Office: an office number the legacy has no office for, or one not
    /// brought over, is a Problem (the Cutover waits: an Invoice can't be numbered without its office's series); a record naming none
    /// (a SISJURI provisional Caso, a LegalDesk 12 rule left blank) is not. Either way the arrangement keeps the office it has, and,
    /// still without one, gets the Data Issue <see cref="LegacyOffices.NotMigrated"/> and can't bill until a User sets it.
    /// </summary>
    private (Guid? Office, bool Known) BillingOffice(EntityReport report, string legacyKey, string? legacyValue, (Guid? Office, bool Known) found)
    {
        // Once per legacy record, however many of its offices (its own, its Payors') are missing.
        if (legacyValue is not null && !found.Known && _officeProblems.Add(legacyKey))
        {
            report.Problem(LegacyOffices.NotMigrated, legacyKey);
        }

        return found;
    }

    /// <summary>Records the arrangement's office check for the Data Issue sync (<see cref="BillingOffice"/>).</summary>
    private void CheckOffice(BillingArrangement arrangement, string legacyKey, string column, string? legacyValue)
    {
        _officeRecords.Add(arrangement.Id);
        if (arrangement.BillingOfficeId is null)
        {
            _officeIssues[arrangement.Id] = new(legacyKey, $"{column}={legacyValue ?? ""}");
        }
        else
        {
            _officeIssues.Remove(arrangement.Id);
        }
    }

    /// <summary>The arrangements whose legacy currencies this run checked, and the ones with no ISO code (legacy key, columns and codes).</summary>
    private readonly HashSet<Guid> _currencyRecords = [];
    private readonly Dictionary<Guid, KeyValuePair<string, string>> _currencyIssues = [];

    /// <summary>
    /// Checks the legacy currencies an arrangement takes (billing-methods-m3b.md §6.1): with an ISO code each, nothing is left to confirm;
    /// one without keeps the placeholder, flags the arrangement (emission refuses it) and reports a Problem and a Data Issue, unless a
    /// User already confirmed its currency. <paramref name="settle"/> false only adds findings (the caps' invoice currencies).
    /// </summary>
    private void CheckCurrencies(EntityReport report, BillingArrangement arrangement, string legacyKey, LegacyCurrencies map, bool settle,
        params (string Column, string? Legacy, ArrangementCurrencyField Field)[] values)
    {
        _currencyRecords.Add(arrangement.Id);
        var unmapped = new List<string>();
        foreach (var field in values.Select(v => v.Field).Distinct())
        {
            var columns = values.Where(v => v.Field == field && map.Unmapped(v.Legacy)).Select(v => $"{v.Column}={v.Legacy}").ToList();
            if (columns.Count == 0)
            {
                if (settle)
                {
                    arrangement.CurrencyMapped(field);
                }
            }
            else if (arrangement.CheckOf(field) != CurrencyCheck.Confirmed) // a User confirmed it: theirs (ADR-0017)
            {
                arrangement.MarkCurrencyUnconfirmed(field);
                unmapped.AddRange(columns);
            }
        }

        if (unmapped.Count == 0)
        {
            return;
        }

        report.Problem(LegacyCurrencies.NotIso, legacyKey);
        var value = _currencyIssues.TryGetValue(arrangement.Id, out var before) ? $"{before.Value}; {string.Join("; ", unmapped)}" : string.Join("; ", unmapped);
        _currencyIssues[arrangement.Id] = new(legacyKey, value);
    }

    private const string ChildReason = "Caso filho faturado pelas regras do caso principal";

    /// <summary>
    /// Billing-arrangements §2 rule 16 for LegalDesk 12's children (<c>CAD_CASO.ID_CASO_MAE</c>; SISJURI's are its groups'): each kind of
    /// a child moves, all its months, onto the arrangement that bills its parent's same kind this month; the child's own arrangement,
    /// left empty, is deactivated. A child whose own Payors differ from its parent's arrangement's gets the informational Data Issue
    /// <c>group-member-own-payors</c> with its LegalDesk 12 Payor code. Parents go before their children (by depth), so a grandchild
    /// ends on the top Matter's arrangement. Children are a few per parent: a few statements per child.
    /// </summary>
    private async Task<(List<Guid> Records, List<DataIssueInput> Issues)> ChildrenRideParentsAsync(PreloadContext context, string s, HashSet<string> handled, CancellationToken ct)
    {
        var report = context.Report.For("billing-arrangement");
        if (!(await ColumnsAsync(context, s, "CAD_CASO", ct)).Contains("ID_CASO_MAE"))
        {
            return ([], []);
        }

        var legacy = new List<(string Child, string? Payor)>();
        await foreach (var values in context.Source.QueryAsync($"SELECT c.id_caso, c.id_clientepagador FROM {s}.cad_caso c WHERE c.id_caso_mae IS NOT NULL ORDER BY c.id_caso", ct))
        {
            if (!handled.Contains(Text(values, "ID_CASO")!))
            {
                legacy.Add((Text(values, "ID_CASO")!, Text(values, "ID_CLIENTEPAGADOR")));
            }
        }

        report.Totals["children"] = legacy.Count;
        if (context.DryRun || legacy.Count == 0)
        {
            return ([], []);
        }

        var ids = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, legacy.Select(l => l.Child).ToList(), ct);
        var summaries = await matters.GetAsync(ids.Values.ToList(), ct);
        var records = new List<Guid>();
        var issues = new List<DataIssueInput>();
        var touched = new HashSet<Guid>();
        var month = Months.Start(clock.Today);

        // Parents before their children (a grandchild follows its parent once the parent rides the grandparent).
        int Depth(Guid id)
        {
            var depth = 0;
            for (var at = id; summaries.GetValueOrDefault(at)?.ParentMatterId is { } up && summaries.ContainsKey(up) && depth < 50; at = up)
            {
                depth++;
            }

            return depth;
        }

        legacy = [.. legacy.OrderBy(l => ids.TryGetValue(l.Child, out var id) ? Depth(id) : 0)];
        foreach (var (child, payor) in legacy)
        {
            if (!ids.TryGetValue(child, out var childId) || summaries.GetValueOrDefault(childId)?.ParentMatterId is not { } parentId)
            {
                continue;
            }

            records.Add(childId);
            var billing = await ChildCoverage.ParentArrangementsAsync(db, parentId, month, ct);
            foreach (var (kind, parent) in billing)
            {
                var (cid, k, target) = (childId, kind, parent.Id);
                if (await db.Coverage.Where(c => c.MatterId == cid && c.ItemKind == k && c.ArrangementId != target)
                        .ExecuteUpdateAsync(u => u.SetProperty(c => c.ArrangementId, target), ct) > 0)
                {
                    touched.Add(target);
                    report.Count("childCoverageMoved");
                }
            }

            // The child's own arrangement (Legal's migration made one per Matter): emptied, deactivated; its Payors compared.
            var own = await db.Arrangements.Include(a => a.Coverage).FirstOrDefaultAsync(a => a.LegacySource == LegalLegacySources.Matter && a.LegacyId == child, ct);
            var parentFees = billing.TryGetValue(ItemKind.Fees, out var fees) ? await db.Arrangements.AsNoTracking().FirstOrDefaultAsync(a => a.Id == fees.Id, ct) : null;
            if (own is not null && parentFees is not null && own.Id != parentFees.Id)
            {
                var mine = own.Payors.Select(p => (p.PersonId, p.Share)).Order().ToList();
                var theirs = parentFees.Payors.Select(p => (p.PersonId, p.Share)).Order().ToList();
                if (!mine.SequenceEqual(theirs))
                {
                    issues.Add(new DataIssueInput(MatterEntity, childId, MatterPayorIssues.GroupMemberOwnPayors, child, $"{payor ?? "?"}:100"));
                    report.Issue(MatterPayorIssues.GroupMemberOwnPayors, child);
                }

                if (own.Active && own.Coverage.Count == 0)
                {
                    own.Deactivate(ChildReason, Actor, clock.Now);
                    touched.Add(own.Id);
                }
                else if (!own.Active && own.InactiveReason == ChildReason && own.Coverage.Count > 0)
                {
                    own.Activate(Actor, clock.Now);
                    touched.Add(own.Id);
                }
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        foreach (var chunk in touched.Chunk(500))
        {
            var list = chunk.ToList();
            await db.RefreshStatusAsync(db.Arrangements.Where(a => list.Contains(a.Id)), month, force: true, ct);
        }

        return (records, issues);
    }

    /// <summary>What the LegalDesk 12 rules decided: the Matters an active rule bills (legacy ids), and the Data Issues on Matters.</summary>
    private sealed record RulesOutcome(HashSet<string> InRule, IReadOnlyDictionary<string, Guid>? MatterIds, List<DataIssueInput> Issues);

    private async Task<RulesOutcome> RulesAsync(PreloadContext context, string s, HashSet<string> tables, CancellationToken ct)
    {
        var report = context.Report.For("billing-arrangement");
        var rules = new List<Rule>();
        // Billing Stopped per kind (BO:4137-4139; BA §4.4), where this copy's rules have the columns.
        var ruleColumns = await ColumnsAsync(context, s, "CAD_REGRA_FATURAMENTO", ct);
        string Stop(string column) => ruleColumns.Contains(column) ? $"r.{column.ToLowerInvariant()}" : $"NULL AS {column.ToLowerInvariant()}";
        await foreach (var values in context.Source.QueryAsync($"""
            SELECT r.id_regra_faturamento, r.nome, r.id_cliente, r.id_moeda, r.id_escritorio, r.cobrar_despesa, r.cobrar_tabelado, r.ativo, r.descritivo, r.observacao,
                   {Stop("ENCERRAMENTO_COBRANCA_HON")}, {Stop("ENCERRAMENTO_COBRANCA_DESP")}, {Stop("ENCERRAMENTO_COBRANCA_TAB")},
                   TO_CHAR(r.data_criacao, 'YYYY-MM-DD"T"HH24:MI:SS.FF3TZH:TZM') AS criada_em, t.codigo AS tipo_codigo
            FROM {s}.cad_regra_faturamento r
            LEFT JOIN {s}.cad_tipohonorarios t ON t.id_tipohonorario = r.id_tipohonorario
            ORDER BY r.id_regra_faturamento
            """, ct))
        {
            report.CountRead();
            rules.Add(new Rule(Text(values, "ID_REGRA_FATURAMENTO")!, Text(values, "NOME") ?? "", Text(values, "ID_CLIENTE")!, Text(values, "ID_MOEDA"),
                Text(values, "COBRAR_DESPESA") == "S", Text(values, "COBRAR_TABELADO") == "S", Text(values, "ATIVO") != "N",
                Text(values, "DESCRITIVO"), Text(values, "OBSERVACAO"), Text(values, "CRIADA_EM"), Text(values, "TIPO_CODIGO"))
            {
                Office = Text(values, "ID_ESCRITORIO"),
                Stop = new BillingStop(
                    Text(values, "ENCERRAMENTO_COBRANCA_HON") == "S" ? StoppedReason : null, Text(values, "ENCERRAMENTO_COBRANCA_TAB") == "S" ? StoppedReason : null,
                    Text(values, "ENCERRAMENTO_COBRANCA_DESP") == "S" ? StoppedReason : null),
            });
        }

        var members = new List<(string Rule, string Matter)>();
        await foreach (var values in context.Source.QueryAsync($"SELECT c.id_regra_faturamento, c.id_caso FROM {s}.cad_regra_faturamento_caso c ORDER BY c.id_regra_faturamento, c.id_caso", ct))
        {
            members.Add((Text(values, "ID_REGRA_FATURAMENTO")!, Text(values, "ID_CASO")!));
        }

        // The Payor's suggested values (billing-arrangements §8: DESCONTO_PADRAO, ID_MOEDA, ID_IDIOMARELATORIO, ID_IDIOMACARTA), read
        // only to name them in informational Data Issues (see Suggested); they exist only where the BackOffice update added them
        // (BackOffice LegalDesk 01 - Estrutura Dados.sql:5586-5871). Currencies and languages are ids of CAD_MOEDA / CAD_IDIOMA, named by their ISO code.
        var payorColumns = await ColumnsAsync(context, s, "CAD_REGRA_FATURAMENTO_PAGADOR", ct);
        string Optional(string column, string expression) => payorColumns.Contains(column) ? expression : $"NULL AS {column.ToLowerInvariant()}";
        var currencyIso = tables.Contains("CAD_MOEDA") && payorColumns.Contains("ID_MOEDA")
            ? $"COALESCE((SELECT m.iso FROM {s}.cad_moeda m WHERE m.id_moeda = p.id_moeda), p.id_moeda) AS moeda" : Optional("ID_MOEDA", "p.id_moeda AS moeda");
        string LanguageIso(string column) => tables.Contains("CAD_IDIOMA") && payorColumns.Contains(column)
            ? $"COALESCE((SELECT i.iso FROM {s}.cad_idioma i WHERE i.id_idioma = p.{column.ToLowerInvariant()}), p.{column.ToLowerInvariant()}) AS {column.ToLowerInvariant()}"
            : $"NULL AS {column.ToLowerInvariant()}";
        var payors = new List<LegacyPayor>();
        await foreach (var values in context.Source.QueryAsync(
            $"""
            SELECT p.id_regra_faturamento, p.id_pagador, p.perc_divisao, {Optional("DESCONTO_PADRAO", "p.desconto_padrao")}, {currencyIso},
                   {LanguageIso("ID_IDIOMARELATORIO")}, {LanguageIso("ID_IDIOMACARTA")}
            FROM {s}.cad_regra_faturamento_pagador p ORDER BY p.id_regra_faturamento, p.id_regra_faturamento_pag
            """, ct))
        {
            payors.Add(new LegacyPayor(Text(values, "ID_REGRA_FATURAMENTO")!, Text(values, "ID_PAGADOR")!, Convert.ToDecimal(values["PERC_DIVISAO"], CultureInfo.InvariantCulture),
                values.GetValueOrDefault("DESCONTO_PADRAO") is { } d and not DBNull ? Convert.ToDecimal(d, CultureInfo.InvariantCulture) : null,
                Text(values, "MOEDA"), Text(values, "ID_IDIOMARELATORIO"), Text(values, "ID_IDIOMACARTA")));
        }

        // LegalDesk 12's BackOffice billed only where it was the back-office (LD_BACKOFFICE = L; its rules screen exists only then,
        // MenuUtil.cs:1181-1190). With SISJURI (S) or Protheus (P) the rules were never billed: they stay in the Legacy Archive, the
        // SISJURI groups bill, and each Matter a rule would have taken gets legacy-rule-not-applied (decided 2026-12-01, option 1B).
        var backOffice = await BackOfficeAsync(context, s, report, ct);
        if (backOffice != "L")
        {
            return await RulesNotAppliedAsync(context, s, report, rules, members, ct);
        }

        // Per Matter and Item Kind (billing-arrangements §8): the active rules that bill that kind of the Matter; the most recently
        // created one wins. Two or more is a conflict, a Data Issue naming them (never a Problem). Only active rules take coverage, so a
        // Matter never moves to an inactive arrangement: one whose rules are all inactive keeps its own arrangement.
        var byRule = rules.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var wins = new Dictionary<(string Matter, ItemKind Kind), string>();
        var conflicts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in members.Where(m => byRule.ContainsKey(m.Rule)).GroupBy(m => m.Matter, StringComparer.Ordinal))
        {
            var candidates = group.Select(m => byRule[m.Rule]).DistinctBy(r => r.Id).Where(r => r.Active)
                .OrderByDescending(r => r.CreatedAt, StringComparer.Ordinal).ThenByDescending(r => r.Id, StringComparer.Ordinal).ToList();
            var conflicting = new List<Rule>();
            foreach (var kind in Enum.GetValues<ItemKind>())
            {
                var billing = candidates.Where(r => r.Kinds.Contains(kind)).ToList();
                if (billing.Count == 0)
                {
                    continue;
                }

                wins[(group.Key, kind)] = billing[0].Id;
                if (billing.Count > 1)
                {
                    conflicting.AddRange(billing);
                }
            }

            if (conflicting.Count > 0)
            {
                conflicts[group.Key] = string.Join("; ", candidates.Where(conflicting.Contains).Select(r => r.Id));
                report.Issue(CoverageConflict, group.Key);
            }
        }

        var allMatters = new List<string>();
        var matterCodes = new Dictionary<string, string>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync($"SELECT c.id_caso, c.codigo FROM {s}.cad_caso c ORDER BY c.id_caso", ct))
        {
            allMatters.Add(Text(values, "ID_CASO")!);
            matterCodes[Text(values, "ID_CASO")!] = Text(values, "CODIGO") ?? "";
        }

        var inRule = wins.Keys.Select(k => k.Matter).ToHashSet(StringComparer.Ordinal);
        var outside = allMatters.Where(m => !inRule.Contains(m)).ToList();
        foreach (var matter in outside)
        {
            report.Issue(ArrangementCreated, matter);
        }

        // Payor shares as LegalDesk 12 kept them (7 decimals) become cents; the cents lost go to the largest share, so a rule that
        // added up to 100 still does. A rule whose shares don't, or one with a Payor that wasn't migrated, is a Data Issue on its Matters.
        var payorFindings = new Dictionary<string, List<(string Code, string Value)>>(StringComparer.Ordinal);
        report.Totals["rules"] = rules.Count;
        report.Totals["coverageConflicts"] = conflicts.Count;
        report.Totals["mattersWithoutRule"] = outside.Count;
        // The Matters whose fees each rule won: an instalment is billed on one of them.
        var feesWon = wins.Where(w => w.Key.Kind == ItemKind.Fees).ToLookup(w => w.Value, w => w.Key.Matter, StringComparer.Ordinal);
        if (context.DryRun)
        {
            if (tables.Contains("CAD_REGRA_FATURAMENTO_PARCELA"))
            {
                await InstalmentsAsync(context, s, feesWon, matterCodes, new Dictionary<string, Guid>(), ct);
            }

            report.Totals["rulesToCreate"] = rules.Count;
            var scanOffices = _offices ??= await LegacyOffices.LoadAsync(context, referenceLists, dryRun: true, ct);
            foreach (var rule in rules)
            {
                report.CountCreated();
                if (rule.Office is not { } office || !BillingOffice(report, rule.Id, office, scanOffices.ById(office, dryRun: true)).Known)
                {
                    _scanWithoutOffice++; // blank, or an office not to be brought over: no billing office (owner decision 2026-12-04)
                }

                if (_ld12Currencies.Unmapped(rule.Currency))
                {
                    report.Problem(LegacyCurrencies.NotIso, rule.Id); // as the Pre-load will (the scan predicts Indicators' mapping)
                }
            }

            return new(inRule, null, []);
        }

        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, allMatters, ct);
        var clientIds = await clients.FindByLegacyIdsAsync(LegalLegacySources.Client, rules.Select(r => r.Client).Concat(payors.Select(p => p.Client)).Distinct().ToList(), ct);
        var clientPersons = await clients.GetAsync(clientIds.Values.Distinct().ToList(), ct);
        var feeTypes = await db.FeeTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.OrdinalIgnoreCase, ct);
        // Indexed by rule once: the loop below never scans every Matter or Payor per rule.
        var winsByRule = wins.GroupBy(w => w.Value, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.GroupBy(w => w.Key.Matter, StringComparer.Ordinal).Select(m => (Matter: m.Key, Kinds: m.Select(w => w.Key.Kind).ToArray())).ToList(), StringComparer.Ordinal);
        var membersByRule = members.ToLookup(m => m.Rule, m => m.Matter, StringComparer.Ordinal);
        var payorsByRule = payors.ToLookup(p => p.Rule, StringComparer.Ordinal);
        foreach (var chunk in rules.Chunk(500))
        {
            await LoadRulesAsync(context, report, chunk, winsByRule, payorsByRule, matterIds, clientIds, clientPersons, feeTypes, payorFindings, ct);
        }

        var left = await ReturnCoverageToOwnArrangementsAsync(wins, matterIds, ct);
        if (tables.Contains("CAD_REGRA_FATURAMENTO_PARCELA"))
        {
            await InstalmentsAsync(context, s, feesWon, matterCodes, matterIds, ct);
        }
        await DeactivateEmptyOwnArrangementsAsync(inRule, ct);

        // Data Issues on the Matters (ADR-0028): this step owns its codes only, never Legal's Payor issues.
        var issues = conflicts.Where(c => matterIds.ContainsKey(c.Key))
            .Select(c => new DataIssueInput(MatterEntity, matterIds[c.Key], CoverageConflict, c.Key, c.Value))
            .Concat(outside.Where(matterIds.ContainsKey).Select(m => new DataIssueInput(MatterEntity, matterIds[m], ArrangementCreated, m, null)))
            .Concat(left.Select(l => new DataIssueInput(MatterEntity, matterIds[l.Key], CoverageLeftOnRule, l.Key, l.Value)))
            .Concat(payorFindings.SelectMany(f => membersByRule[f.Key].Distinct(StringComparer.Ordinal).Where(matterIds.ContainsKey)
                .SelectMany(m => f.Value.Select(x => new DataIssueInput(MatterEntity, matterIds[m], x.Code, m, x.Value)))))
            .GroupBy(i => (i.RecordId, i.Code))
            .Select(g => g.Key.Code is MatterPayorIssues.PayorSuggestedDiscountNotApplied or MatterPayorIssues.PayorSuggestedTermsNotApplied
                ? g.First() with { LegacyValue = string.Join("; ", g.Select(i => i.LegacyValue).Distinct(StringComparer.Ordinal)) }
                : g.First())
            .ToList();
        foreach (var finding in payorFindings.SelectMany(f => f.Value.Select(x => (x.Code, f.Key))))
        {
            report.Issue(finding.Code, finding.Key);
        }

        return new(inRule, matterIds, issues);
    }

    /// <summary>
    /// LegalDesk 12's <c>LD_BACKOFFICE</c> preference (<c>SIS_PREFERENCIA</c>, the first licence's), and for the Readiness Scan the
    /// number of billing rules per value of their licence's preference (configuration value and count only).
    /// </summary>
    private static async Task<string?> BackOfficeAsync(PreloadContext context, string s, EntityReport report, CancellationToken ct)
    {
        var byLicence = new List<(string Licence, string Value)>();
        await foreach (var values in context.Source.QueryAsync(
            $"SELECT p.id_licenca, p.valor FROM {s}.sis_preferencia p WHERE p.nome = '{BackOfficePreference}' ORDER BY p.id_licenca", ct))
        {
            byLicence.Add((Text(values, "ID_LICENCA") ?? "", (Text(values, "VALOR") ?? "").ToUpperInvariant()));
        }

        // The first licence's value decides; licences that disagree block the Cutover until the firm confirms which back-office billed.
        if (byLicence.Select(l => l.Value).Distinct(StringComparer.Ordinal).Count() > 1)
        {
            report.Problem("backoffice-differs-by-licence", string.Join("; ", byLicence.Select(l => $"{l.Licence}={l.Value}")));
        }

        await foreach (var values in context.Source.QueryAsync($"""
            SELECT NVL(p.valor, '-') AS valor, COUNT(*) AS n
            FROM {s}.cad_regra_faturamento r
            LEFT JOIN {s}.sis_preferencia p ON p.id_licenca = r.id_licenca AND p.nome = '{BackOfficePreference}'
            GROUP BY NVL(p.valor, '-')
            """, ct))
        {
            report.Totals[$"rules:{BackOfficePreference}={Text(values, "VALOR") ?? "-"}"] = Convert.ToInt64(values["N"], CultureInfo.InvariantCulture);
        }

        return byLicence.Count > 0 ? byLicence[0].Value : null;
    }

    /// <summary>
    /// A back-office other than LegalDesk 12's: no rule becomes an arrangement or takes coverage (the archive keeps them), and every Matter an
    /// active rule includes gets Data Issue <c>legacy-rule-not-applied</c> naming those rules (newest first).
    /// </summary>
    private async Task<RulesOutcome> RulesNotAppliedAsync(
        PreloadContext context, string s, EntityReport report, List<Rule> rules, List<(string Rule, string Matter)> members, CancellationToken ct)
    {
        report.RowForRow = false; // archived only: nothing is created from the rows read
        report.Totals["rulesNotApplied"] = rules.Count;
        var active = rules.Where(r => r.Active).ToDictionary(r => r.Id, StringComparer.Ordinal);
        var named = members.Where(m => active.ContainsKey(m.Rule)).GroupBy(m => m.Matter, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => string.Join("; ", g.Select(m => active[m.Rule]).DistinctBy(r => r.Id)
                .OrderByDescending(r => r.CreatedAt, StringComparer.Ordinal).ThenByDescending(r => r.Id, StringComparer.Ordinal).Select(r => r.Id)), StringComparer.Ordinal);
        foreach (var matter in named.Keys)
        {
            report.Issue(LegacyRuleNotApplied, matter);
        }

        if (context.DryRun)
        {
            return new([], null, []);
        }

        var allMatters = new List<string>();
        await foreach (var values in context.Source.QueryAsync($"SELECT c.id_caso FROM {s}.cad_caso c ORDER BY c.id_caso", ct))
        {
            allMatters.Add(Text(values, "ID_CASO")!);
        }

        var matterIds = await matters.FindByLegacyIdsAsync(LegalLegacySources.Matter, allMatters, ct);

        // A run where LegalDesk 12 was the back-office may have given rules coverage: every Matter's rule-held coverage goes back to its own
        // arrangement (the SISJURI groups then take it), and every rule arrangement is deactivated with a reason a later L run reverses.
        // Their pending instalments stay pending on the inactive arrangement, which emission never bills.
        var left = await ReturnCoverageToOwnArrangementsAsync(new(), matterIds, ct);
        var deactivated = new List<Guid>();
        while (await db.Arrangements.Where(a => a.LegacySource == RuleSource && a.Active).OrderBy(a => a.Id).Take(500).ToListAsync(ct) is { Count: > 0 } page)
        {
            foreach (var arrangement in page)
            {
                arrangement.Deactivate(NotTheBackOffice, Actor, clock.Now);
                deactivated.Add(arrangement.Id);
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }

        foreach (var ids in deactivated.Chunk(500))
        {
            await db.RefreshStatusAsync(db.Arrangements.Where(a => ids.Contains(a.Id)), Months.Start(clock.Today), force: true, ct);
        }

        var issues = named.Where(n => matterIds.ContainsKey(n.Key)).Select(n => new DataIssueInput(MatterEntity, matterIds[n.Key], LegacyRuleNotApplied, n.Key, n.Value))
            .Concat(left.Select(l => new DataIssueInput(MatterEntity, matterIds[l.Key], CoverageLeftOnRule, l.Key, l.Value))).ToList();
        return new([], matterIds, issues);
    }

    /// <summary>
    /// The rules' Data Issues on the Matters (ADR-0028): conflicts and Matters in no rule on every Matter; Payor findings only on the
    /// Matters SISJURI's groups didn't take, which sync their own. This step owns its codes only, never Legal's Payor issues.
    /// </summary>
    private async Task SyncRuleIssuesAsync(IReadOnlyDictionary<string, Guid> matterIds, List<DataIssueInput> issues, HashSet<string> handled, CancellationToken ct)
    {
        static bool Coverage(string code) => code is CoverageConflict or ArrangementCreated or LegacyRuleNotApplied or CoverageLeftOnRule;
        static bool Payors(string code) => !Coverage(code) && MatterPayorIssues.RaisedByBillingPreload.Contains(code);
        foreach (var chunk in matterIds.Chunk(1000))
        {
            var ids = chunk.Select(m => m.Value).ToHashSet();
            await dataIssues.SyncMigrationIssuesAsync(MatterEntity, ids, issues.Where(i => ids.Contains(i.RecordId) && Coverage(i.Code)).ToList(), ct, Coverage);
            var mine = chunk.Where(m => !handled.Contains(m.Key)).Select(m => m.Value).ToHashSet();
            if (mine.Count > 0)
            {
                await dataIssues.SyncMigrationIssuesAsync(MatterEntity, mine, issues.Where(i => mine.Contains(i.RecordId) && Payors(i.Code)).ToList(), ct, Payors);
            }
        }
    }

    private async Task LoadRulesAsync(
        PreloadContext context, EntityReport report, Rule[] chunk, Dictionary<string, List<(string Matter, ItemKind[] Kinds)>> wins,
        ILookup<string, LegacyPayor> payors, IReadOnlyDictionary<string, Guid> matterIds, IReadOnlyDictionary<string, Guid> clientIds,
        IReadOnlyDictionary<Guid, ClientSummary> clientPersons, Dictionary<string, Guid> feeTypes, Dictionary<string, List<(string Code, string Value)>> findings,
        CancellationToken ct)
    {
        var keys = chunk.Select(r => r.Id).ToList();
        var existing = await db.Arrangements.Where(a => a.LegacySource == RuleSource && keys.Contains(a.LegacyId!)).ToDictionaryAsync(a => a.LegacyId!, StringComparer.Ordinal, ct);
        var missing = chunk.Count(r => !existing.ContainsKey(r.Id) && clientIds.ContainsKey(r.Client));
        var nextCode = missing > 0 ? await db.NextRangeAsync(BillingArrangementService.CodeCounter, missing, ct) : 0;
        var now = clock.Now;
        var moves = new List<(Guid Arrangement, Guid Matter, ItemKind[] Kinds)>();
        foreach (var rule in chunk)
        {
            if (!clientIds.TryGetValue(rule.Client, out var clientId) || !clientPersons.TryGetValue(clientId, out var client))
            {
                report.Problem("client-not-migrated", rule.Id); // the Client's own step refused it (already a Problem there)
                continue;
            }

            // The rule's currency through Indicators' legacy currencies; one with no ISO code is never replaced by a guess: the arrangement
            // keeps the one it has (a new one the firm's default, as a placeholder), its Matters get a Data Issue and the Cutover waits.
            var currency = _ld12Currencies.IsoFor(rule.Currency)
                ?? (existing.TryGetValue(rule.Id, out var held) ? held.Currency : BillingArrangement.DefaultCurrency);
            var shares = Shares(rule, payors[rule.Id].ToList(), clientIds, clientPersons, client, findings, currency);
            var offices = _offices ??= await LegacyOffices.LoadAsync(context, referenceLists, dryRun: false, ct);
            var data = new ArrangementData(
                ArrangementName(rule), rule.FeeTypeCode is { } code && FeeTypeCodes.TryGetValue(code, out var seeded) && feeTypes.TryGetValue(seeded, out var type) ? type : null,
                currency, BillingArrangement.DefaultLanguage, null, Clip(rule.Narrative), Clip(rule.Notes))
            {
                // The rule's office (spec §8); none, or one not brought over, keeps the arrangement's (a Data Issue while it has none).
                BillingOfficeId = rule.Office is { } office ? BillingOffice(report, rule.Id, office, offices.ById(office, dryRun: false)).Office : null,
            };
            if (existing.TryGetValue(rule.Id, out var arrangement))
            {
                arrangement.Update(data, arrangement.PayorsChangedByUser ? arrangement.Payors.Select(p => new PayorData(p.PersonId, p.AddressId, p.Share, p.PoNumber)).ToList() : shares, Actor, now);
                report.CountUpdated();
            }
            else
            {
                arrangement = BillingArrangement.Create(clientId, (nextCode++).ToString("D4", CultureInfo.InvariantCulture), data, shares, Actor, now);
                arrangement.SetLegacyKey(RuleSource, rule.Id);
                db.Arrangements.Add(arrangement);
                report.CountCreated();
            }

            CheckOffice(arrangement, rule.Id, "ID_ESCRITORIO", rule.Office);
            arrangement.StopFromPreload(rule.Stop); // until a User changes it (BA §4.4)
            CheckCurrencies(report, arrangement, rule.Id, _ld12Currencies, settle: true, ("ID_MOEDA", rule.Currency, ArrangementCurrencyField.Currency));
            if (!rule.Active && arrangement.Active)
            {
                arrangement.Deactivate(InactiveInLegacy, Actor, now);
            }
            else if (rule.Active && !arrangement.Active && arrangement.InactiveReason is InactiveInLegacy or NotTheBackOffice)
            {
                arrangement.Activate(Actor, now); // reactivated in the legacy; one a User deactivated here stays so
            }

            foreach (var (matter, kinds) in wins.GetValueOrDefault(rule.Id) ?? [])
            {
                if (matterIds.TryGetValue(matter, out var matterId))
                {
                    moves.Add((arrangement.Id, matterId, kinds));
                }
            }
        }

        await db.SaveChangesAsync(ct);

        // The Matters' coverage rows of the kinds each rule won move to its arrangement as they are (months kept), one statement per
        // Matter: a rerun finds them already there. Rows move, never overlap (the Matter keeps one row per kind and month); the
        // Pre-load runs before the Cutover, when no User edits coverage.
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            foreach (var (arrangementId, matterId, kinds) in moves)
            {
                await db.Coverage.Where(c => c.MatterId == matterId && kinds.Contains(c.ItemKind) && c.ArrangementId != arrangementId)
                    .ExecuteUpdateAsync(u => u.SetProperty(c => c.ArrangementId, arrangementId), ct);
            }

            await transaction.CommitAsync(ct);
        }

        // Statuses of the arrangements that gained coverage, for this month (spec §2 rule 7).
        var touched = moves.Select(m => m.Arrangement).Distinct().ToList();
        foreach (var ids in touched.Chunk(500))
        {
            await db.RefreshStatusAsync(db.Arrangements.Where(a => ids.Contains(a.Id)), Months.Start(clock.Today), force: true, ct);
        }

        db.ChangeTracker.Clear();
        context.Progress($"billing-arrangement: {report.Read} read");
    }

    /// <summary>
    /// The rules' Fixed-fee Instalments (<c>CAD_REGRA_FATURAMENTO_PARCELA</c>; prebill-emission §6.1), matched by legacy key
    /// <c>ldesk.cad_regra_faturamento_parcela:&lt;ID&gt;</c>, read as one ordered stream and written 500 rules at a time (a large firm has
    /// 300,000 rows over 50,000 rules: never a full list, never a query per rule).
    /// <list type="bullet">
    /// <item>Status as LegalDesk 12 decides it (<c>BackOffice LegalDesk 02 - Objetos.sql:146-157</c>: billed when it has a pre-bill),
    /// with that pre-bill read by <see cref="LegacyPrebills"/>: none or canceled → pending; open → pending, Data Issue
    /// <c>instalment-on-open-legacy-prebill</c> (open pre-bills are not migrated, so the first batch bills it again); invoiced → billed
    /// (with the pre-bill as its invoice key); unknown or missing → billed, Data Issue <c>instalment-on-closed-legacy-prebill</c>, as
    /// when <c>SITUACAO</c> disagrees with an invoiced pre-bill: never billed twice.</item>
    /// <item>Values (<c>NUMBER(17,7)</c>) in cents by <see cref="Money.Round"/>; Data Issue <c>instalment-value-rounded</c> when that
    /// changed them, <c>instalment-value-not-positive</c> when the base is zero or less.</item>
    /// <item>A missing due date is repaired from the reference end (or start), Data Issue <c>instalment-due-date-repaired</c>; with
    /// neither, a Problem.</item>
    /// <item>On the rule's first Matter by code among those whose fees the rule won (no such Matter: a Problem).</item>
    /// <item>Numbers per arrangement, stable: an instalment keeps its number on a re-run, a new one takes the next, so the unique
    /// (arrangement, number) never collides. Until one of our Pre-bills takes it, a re-run applies the legacy row again (status included, ADR-0017); one on our Pre-bill is
    /// left as it is; a pending migrated one whose legacy row is gone gets Data Issue <c>instalment-removed-in-legacy</c>.</item>
    /// </list>
    /// </summary>
    private async Task InstalmentsAsync(
        PreloadContext context, string s, ILookup<string, string> feesWon, Dictionary<string, string> matterCodes, IReadOnlyDictionary<string, Guid> matterIds,
        CancellationToken ct)
    {
        var report = context.Report.For("fixed-fee-instalment");
        var arrangements = context.DryRun
            ? new Dictionary<string, (Guid Id, string Currency)>(StringComparer.Ordinal)
            : (await db.Arrangements.AsNoTracking().Where(a => a.LegacySource == RuleSource).Select(a => new { a.Id, a.LegacyId, a.Currency }).ToListAsync(ct))
                .ToDictionary(a => a.LegacyId!, a => (a.Id, a.Currency), StringComparer.Ordinal);
        _orphans.Clear();
        _rehomed.Clear();
        _anyInstalments = !context.DryRun && await db.Instalments.AnyAsync(ct);
        _anyMigrated = _anyInstalments && await db.Instalments.AnyAsync(i => i.LegacySource == InstalmentSource, ct);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new List<List<LegacyInstalment>>();
        var current = new List<LegacyInstalment>();
        await foreach (var values in context.Source.QueryAsync($"""
            SELECT p.id_regra_faturamento_parc, p.id_regra_faturamento, p.numero_parcela, TO_CHAR(p.data_vencimento, 'YYYY-MM-DD') AS vencimento,
                   TO_CHAR(p.data_ref_inicial, 'YYYY-MM-DD') AS ref_inicial, TO_CHAR(p.data_ref_final, 'YYYY-MM-DD') AS ref_final, p.valor_base, p.valor_atualizado,
                   p.descricao, p.instrucao_revisao, p.situacao, p.revisado, p.id_prefatura, pf.codigo AS prefatura_codigo, pf.situacao AS prefatura_situacao
            FROM {s}.cad_regra_faturamento_parcela p
            LEFT JOIN {s}.fat_prefatura pf ON pf.id_prefatura = p.id_prefatura
            ORDER BY p.id_regra_faturamento, p.numero_parcela, p.data_vencimento, p.id_regra_faturamento_parc
            """, ct))
        {
            report.CountRead();
            var row = LegacyInstalment.Read(values);
            if (current.Count > 0 && current[0].Rule != row.Rule)
            {
                pending.Add(current);
                current = [];
                if (pending.Count >= RulesPerBatch)
                {
                    await WriteInstalmentsAsync(context, report, pending, arrangements, feesWon, matterCodes, matterIds, ct);
                    pending.Clear();
                }
            }

            seen.Add(row.Rule);
            current.Add(row);
        }

        if (current.Count > 0)
        {
            pending.Add(current);
        }

        await WriteInstalmentsAsync(context, report, pending, arrangements, feesWon, matterCodes, matterIds, ct);
        if (context.DryRun)
        {
            return;
        }

        // Rules whose every legacy instalment is gone: their pending migrated ones are orphans too.
        var gone = arrangements.Where(a => !seen.Contains(a.Key)).Select(a => a.Value.Id).ToList();
        foreach (var chunk in gone.Chunk(500))
        {
            if (!_anyMigrated)
            {
                break;
            }

            var ids = chunk.ToList();
            foreach (var o in await db.Instalments.AsNoTracking()
                .Where(i => ids.Contains(i.ArrangementId) && i.LegacySource == InstalmentSource && i.Status == InstalmentStatus.Pending)
                .Select(i => new { i.Id, i.LegacyId }).ToListAsync(ct))
            {
                _orphans.TryAdd(o.Id, o.LegacyId!);
            }
        }

        // Every batch has run: what no batch re-homed is gone from the legacy, counted and flagged once.
        var orphans = _orphans.Where(o => !_rehomed.Contains(o.Key)).ToList();
        foreach (var chunk in orphans.Chunk(500))
        {
            foreach (var (_, legacyId) in chunk)
            {
                report.Issue(BillingDataIssues.InstalmentRemovedInLegacy, legacyId);
            }

            await dataIssues.SyncMigrationIssuesAsync(BillingDataIssues.Instalment, chunk.Select(o => o.Key).ToList(),
                chunk.Select(o => new DataIssueInput(BillingDataIssues.Instalment, o.Key, BillingDataIssues.InstalmentRemovedInLegacy, o.Value, null)).ToList(),
                ct, BillingDataIssues.InstalmentCodes.Contains);
        }
    }

    /// <summary>Rules per write batch (500; a test lowers it to cross batches).</summary>
    internal static int RulesPerBatch { get; set; } = 500;

    private readonly Dictionary<Guid, string> _orphans = [];
    private readonly HashSet<Guid> _rehomed = [];

    /// <summary>Whether any instalment was migrated before (a first run skips the lookups of existing ones).</summary>
    private bool _anyMigrated;

    /// <summary>Whether the Tenant has any instalment at all (numbering starts at 1 otherwise).</summary>
    private bool _anyInstalments;

    /// <summary>One batch of rules' instalments: their existing rows in one query, the changes in one save, their Data Issues in one sync.</summary>
    private async Task WriteInstalmentsAsync(
        PreloadContext context, EntityReport report, List<List<LegacyInstalment>> rules, Dictionary<string, (Guid Id, string Currency)> arrangements,
        ILookup<string, string> feesWon, Dictionary<string, string> matterCodes, IReadOnlyDictionary<string, Guid> matterIds, CancellationToken ct)
    {
        if (rules.Count == 0)
        {
            return;
        }

        var arrangementIds = rules.Select(r => r[0].Rule).Where(arrangements.ContainsKey).Select(r => arrangements[r].Id).ToList();
        var existing = context.DryRun || arrangementIds.Count == 0 || !_anyInstalments
            ? []
            : await db.Instalments.Where(i => arrangementIds.Contains(i.ArrangementId)).ToListAsync(ct);
        var byArrangement = existing.ToLookup(i => i.ArrangementId);

        // Every migrated instalment of the batch's legacy keys, whichever arrangement holds it: a row moved to another rule is re-homed,
        // never duplicated (the legacy key is unique).
        var byLegacyKey = existing.Where(i => i.LegacySource == InstalmentSource && i.LegacyId is not null).ToDictionary(i => i.LegacyId!, StringComparer.Ordinal);
        var batchKeys = rules.SelectMany(r => r).Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        if (!context.DryRun && _anyMigrated)
        {
            foreach (var chunk in batchKeys.Where(k => !byLegacyKey.ContainsKey(k)).Chunk(500))
            {
                var keys = chunk.ToList();
                foreach (var other in await db.Instalments.Where(i => i.LegacySource == InstalmentSource && keys.Contains(i.LegacyId!)).ToListAsync(ct))
                {
                    byLegacyKey[other.LegacyId!] = other;
                }
            }
        }

        var rehomed = new HashSet<Guid>();
        var issues = new List<DataIssueInput>();
        var records = new List<Guid>();
        var now = clock.Now;
        foreach (var rows in rules)
        {
            var ruleId = rows[0].Rule;
            var matter = feesWon[ruleId].Where(m => context.DryRun || matterIds.ContainsKey(m)).OrderBy(m => matterCodes.GetValueOrDefault(m), StringComparer.Ordinal).FirstOrDefault();
            var arrangement = arrangements.GetValueOrDefault(ruleId);
            if (matter is null || (!context.DryRun && arrangement.Id == Guid.Empty))
            {
                foreach (var row in rows)
                {
                    report.Problem(matter is null ? "instalment-without-matter" : "instalment-rule-not-migrated", row.Id);
                }

                continue;
            }

            var mine = byArrangement[arrangement.Id].ToList();
            var next = mine.Count == 0 ? 1 : mine.Max(i => i.Number) + 1;
            foreach (var row in rows)
            {
                var (state, found) = row.Interpret();
                if (state is not { } status)
                {
                    report.Problem("instalment-without-due-date", row.Id);
                    continue;
                }

                foreach (var (code, _) in found)
                {
                    report.Issue(code, row.Id);
                }

                if (context.DryRun)
                {
                    report.CountCreated();
                    continue;
                }

                var data = new InstalmentData(matterIds[matter], row.From ?? row.Due!.Value, row.To ?? row.Due!.Value, row.Due!.Value, Money.Round(row.Base),
                    Clip(row.Description, FixedFeeTerms.DescriptionMaxLength), Clip(row.Note, FixedFeeInstalment.TextMaxLength));
                var corrected = row.Corrected is { } c ? Money.Round(c) : (decimal?)null;
                var invoiceKey = status == InstalmentStatus.Billed ? row.Prebill : null; // a pending one keeps no invoice
                if (byLegacyKey.Remove(row.Id, out var instalment))
                {
                    // Until one of our Pre-bills takes it, the legacy decides its status on every run (ADR-0017): an invoice canceled or a
                    // write-off undone in the legacy makes it pending again. One on our Pre-bill, or billed by our Invoices, is ours.
                    if (!instalment.OwnedByPlatform)
                    {
                        if (instalment.ArrangementId != arrangement.Id)
                        {
                            instalment.MoveTo(arrangement.Id, next++, arrangement.Currency, Actor, now);
                            rehomed.Add(instalment.Id);
                            _rehomed.Add(instalment.Id);
                        }

                        instalment.Set(data, Actor, now);
                        instalment.ApplyLegacy(InstalmentSource, row.Id, status, row.Approved, corrected, invoiceKey);
                    }

                    report.CountUpdated();
                }
                else
                {
                    instalment = FixedFeeInstalment.Create(arrangement.Id, next++, data, arrangement.Currency, Actor, now);
                    instalment.ApplyLegacy(InstalmentSource, row.Id, status, row.Approved, corrected, invoiceKey);
                    db.Instalments.Add(instalment);
                    report.CountCreated();
                }

                records.Add(instalment.Id);
                issues.AddRange(found.Select(f => new DataIssueInput(BillingDataIssues.Instalment, instalment.Id, f.Code, row.Id, f.Value)));
            }

            // Pending migrated instalments of this rule whose legacy row isn't in this batch: gone, unless a later batch re-homes them
            // (the row moved to a rule read later); flagged once every batch has run.
            foreach (var orphan in mine.Where(i => i.Status == InstalmentStatus.Pending && i.LegacySource == InstalmentSource && i.LegacyId is { } key && !batchKeys.Contains(key)))
            {
                _orphans.TryAdd(orphan.Id, orphan.LegacyId!);
            }
        }

        if (context.DryRun)
        {
            return;
        }

        await db.SaveChangesAsync(ct);
        await dataIssues.SyncMigrationIssuesAsync(BillingDataIssues.Instalment, records, issues, ct, BillingDataIssues.InstalmentCodes.Contains);
        db.ChangeTracker.Clear();
    }

    /// <summary>A legacy instalment row as read; <see cref="Interpret"/> turns it into a status and its Data Issues.</summary>
    private sealed record LegacyInstalment(
        string Id, string Rule, DateOnly? Due, DateOnly? From, DateOnly? To, decimal Base, decimal? Corrected, string? Description, string? Note, string? Situation,
        bool Approved, string? Prebill, string? PrebillNumber, string? PrebillSituation)
    {
        public static LegacyInstalment Read(IReadOnlyDictionary<string, object?> values)
        {
            static DateOnly? Day(string? text) => text is null ? null : DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            decimal? Number(string column) => values.GetValueOrDefault(column) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;
            var from = Day(Text(values, "REF_INICIAL"));
            var to = Day(Text(values, "REF_FINAL"));
            return new(Text(values, "ID_REGRA_FATURAMENTO_PARC")!, Text(values, "ID_REGRA_FATURAMENTO")!, Day(Text(values, "VENCIMENTO")), from, to,
                Number("VALOR_BASE") ?? 0m, Number("VALOR_ATUALIZADO"), Text(values, "DESCRICAO"), Text(values, "INSTRUCAO_REVISAO"),
                Text(values, "SITUACAO"), Text(values, "REVISADO") == "S", Text(values, "ID_PREFATURA"), Text(values, "PREFATURA_CODIGO"), Text(values, "PREFATURA_SITUACAO"));
        }

        /// <summary>A repaired due date (or null when it can't be), the status, and the Data Issues with the legacy values.</summary>
        public (InstalmentStatus? Status, List<(string Code, string? Value)> Issues) Interpret()
        {
            var found = new List<(string Code, string? Value)>();
            if (Due is null)
            {
                if ((To ?? From) is not { } repaired)
                {
                    return (null, found);
                }

                Due = repaired;
                found.Add((BillingDataIssues.InstalmentDueDateRepaired, null));
            }

            Corrected = InstalmentValues(Base, Corrected, found, zeroIsNotCorrected: true);

            var prebill = $"{PrebillNumber ?? Prebill}/{PrebillSituation ?? "?"}";
            InstalmentStatus status;
            if (Prebill is null || PrebillSituation == LegacyPrebills.Canceled)
            {
                status = InstalmentStatus.Pending;
            }
            else if (LegacyPrebills.IsOpen(PrebillSituation))
            {
                status = InstalmentStatus.Pending;
                found.Add((BillingDataIssues.InstalmentOnOpenLegacyPrebill, prebill));
            }
            else
            {
                status = InstalmentStatus.Billed;
                if (PrebillSituation != LegacyPrebills.Invoiced || Situation != "C")
                {
                    found.Add((BillingDataIssues.InstalmentOnClosedLegacyPrebill, $"{prebill}; {Situation ?? "?"}"));
                }
            }

            return (status, found);
        }

        public DateOnly? Due { get; private set; } = Due;

        public decimal? Corrected { get; private set; } = Corrected;
    }

    /// <summary>
    /// The value checks both legacy systems' instalments share: values in cents by <see cref="Money.Round"/>; returns the corrected
    /// value kept, adding <c>instalment-value-rounded</c> and <c>instalment-value-not-positive</c> as found. A corrected value below
    /// zero, or under a cent, is kept out with <c>instalment-corrected-not-positive</c>. Zero differs: LegalDesk 12 uses the corrected
    /// value only above zero (<c>BackOffice LegalDesk 02 - Objetos.sql:150</c>), so its zero means "not corrected"
    /// (<paramref name="zeroIsNotCorrected"/>); SISJURI bills <c>NVL(VALORATUALIZADO, VALORBASE)</c> (OBJ:345) and never offers a row
    /// whose value is 0 (OBJ:488), so its zero is flagged too, the base kept for the firm to decide.
    /// </summary>
    private static decimal? InstalmentValues(decimal value, decimal? corrected, List<(string Code, string? Value)> found, bool zeroIsNotCorrected)
    {
        static string Inv(decimal v) => v.ToString("0.#######", CultureInfo.InvariantCulture);
        if (corrected is { } set && (set < 0m || (set == 0m && !zeroIsNotCorrected) || (set > 0m && Money.Round(set) == 0m)))
        {
            found.Add((BillingDataIssues.InstalmentCorrectedNotPositive, Inv(set)));
        }

        if (corrected is { } kept && Money.Round(kept) <= 0m)
        {
            corrected = null;
        }

        if (Money.Round(value) != value || (corrected is { } c && Money.Round(c) != c))
        {
            found.Add((BillingDataIssues.InstalmentValueRounded, corrected is { } cv ? $"{Inv(value)}; {Inv(cv)}" : Inv(value)));
        }

        if (Money.Round(value) <= 0m)
        {
            found.Add((BillingDataIssues.InstalmentValueNotPositive, Inv(value)));
        }

        return corrected;
    }

    private static string? Clip(string? text, int max) => text is { } t && t.Length > max ? t[..max] : text;

    /// <summary>
    /// A re-run (or the delta) after a rule stopped winning a Matter's kind (the rule became inactive, or the Matter left it): those
    /// coverage rows go back to the Matter's own arrangement, reactivated if needed, so no Matter is left with an inactive one.
    /// </summary>
    /// <returns>
    /// The Matters (legacy id → rule) that have no own arrangement to go back to: their rows stay on the rule's arrangement, which no
    /// longer bills them, and each gets Data Issue <c>coverage-left-on-rule</c> (the firm moves them with "Trocar regra…").
    /// </returns>
    private async Task<Dictionary<string, string>> ReturnCoverageToOwnArrangementsAsync(Dictionary<(string Matter, ItemKind Kind), string> wins, IReadOnlyDictionary<string, Guid> matterIds, CancellationToken ct)
    {
        var kept = new Dictionary<string, string>(StringComparer.Ordinal);
        var legacyOf = matterIds.ToDictionary(m => m.Value, m => m.Key);
        var held = await db.Coverage.AsNoTracking()
            .Join(db.Arrangements.Where(a => a.LegacySource == RuleSource), c => c.ArrangementId, a => a.Id, (c, a) => new { c.MatterId, c.ItemKind, Rule = a.LegacyId! })
            .ToListAsync(ct);
        var back = held.Where(h => !legacyOf.TryGetValue(h.MatterId, out var legacy) || wins.GetValueOrDefault((legacy, h.ItemKind)) != h.Rule).ToList();
        foreach (var chunk in back.Chunk(500))
        {
            var keys = chunk.Where(h => legacyOf.ContainsKey(h.MatterId)).Select(h => legacyOf[h.MatterId]).Distinct().ToList();
            var own = await db.Arrangements.Where(a => a.LegacySource == LegalLegacySources.Matter && keys.Contains(a.LegacyId!)).ToDictionaryAsync(a => a.LegacyId!, StringComparer.Ordinal, ct);
            foreach (var h in chunk)
            {
                if (!legacyOf.TryGetValue(h.MatterId, out var legacy))
                {
                    continue; // not a migrated Matter of this legacy
                }

                if (!own.TryGetValue(legacy, out var arrangement))
                {
                    kept[legacy] = !kept.TryGetValue(legacy, out var named) ? h.Rule : named.Split("; ").Contains(h.Rule) ? named : $"{named}; {h.Rule}";
                    continue; // no own arrangement to go back to: the row stays where it is
                }

                if (!arrangement.Active)
                {
                    arrangement.Activate(Actor, clock.Now);
                }

                var (matterId, kind, ownId) = (h.MatterId, h.ItemKind, arrangement.Id);
                await db.Coverage.Where(c => c.MatterId == matterId && c.ItemKind == kind).ExecuteUpdateAsync(u => u.SetProperty(c => c.ArrangementId, ownId), ct);
            }

            await db.SaveChangesAsync(ct);
            var ownIds = own.Values.Select(o => o.Id).ToList();
            await db.RefreshStatusAsync(db.Arrangements.Where(a => ownIds.Contains(a.Id)), Months.Start(clock.Today), force: true, ct);
            db.ChangeTracker.Clear();
        }

        return kept;
    }

    /// <summary>A migrated Matter's own arrangement that its rule took every row from is deactivated (it would bill nothing).</summary>
    private async Task DeactivateEmptyOwnArrangementsAsync(HashSet<string> inRule, CancellationToken ct)
    {
        var keys = inRule.ToList();
        foreach (var chunk in keys.Chunk(500))
        {
            var list = chunk.ToList();
            var empty = await db.Arrangements.Where(a => a.LegacySource == LegalLegacySources.Matter && list.Contains(a.LegacyId!) && a.Active && !a.Coverage.Any()).ToListAsync(ct);
            foreach (var arrangement in empty)
            {
                arrangement.Deactivate("Casos cobrados pela regra de faturamento do sistema anterior", Actor, clock.Now);
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Readiness counts of the legacy pre-bills that are open (their entries migrate Unbilled) and the Problem for each Draft Invoice
    /// issued and not invoiced or canceled (prebill-emission §6.3).
    /// </summary>
    private static async Task PrebillsAsync(PreloadContext context, string s, HashSet<string> tables, CancellationToken ct)
    {
        var report = context.Report.For("legacy-prebill");
        if (tables.Contains("FAT_PREFATURA"))
        {
            await foreach (var values in context.Source.QueryAsync($"SELECT p.situacao, COUNT(*) AS n FROM {s}.fat_prefatura p GROUP BY p.situacao", ct))
            {
                var situation = Text(values, "SITUACAO") ?? "?";
                var count = Convert.ToInt64(values["N"], CultureInfo.InvariantCulture);
                report.Totals[LegacyPrebills.IsOpen(situation) ? $"open:{situation}" : $"closed:{situation}"] = count;
            }
        }

        if (tables.Contains("FAT_PREFATURA_BKO"))
        {
            await foreach (var values in context.Source.QueryAsync($"SELECT b.id_prefat_bko FROM {s}.fat_prefatura_bko b WHERE b.status_prefatura = 'ME' ORDER BY b.id_prefat_bko", ct))
            {
                report.CountRead(); // the rows this entity reconciles: open Draft Invoices, each a Problem
                report.Problem(OpenLegacyDraftInvoice, Text(values, "ID_PREFAT_BKO")!);
            }
        }
    }

    /// <summary>The columns a legacy table has (optional columns differ between LegalDesk 12 installations).</summary>
    private static async Task<HashSet<string>> ColumnsAsync(PreloadContext context, string s, string table, CancellationToken ct)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync(
            $"SELECT column_name FROM all_tab_columns WHERE owner = '{s.ToUpperInvariant()}' AND table_name = '{table}'", ct))
        {
            found.Add(Text(values, "COLUMN_NAME")!);
        }

        return found;
    }

    private static async Task<HashSet<string>> TablesAsync(PreloadContext context, string s, CancellationToken ct)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var values in context.Source.QueryAsync(
            $"SELECT table_name FROM all_tables WHERE owner = '{s.ToUpperInvariant()}' AND table_name IN ('CAD_REGRA_FATURAMENTO', 'CAD_REGRA_FATURAMENTO_PARCELA', 'FAT_PREFATURA', 'FAT_PREFATURA_BKO', 'CAD_MOEDA', 'CAD_IDIOMA')", ct))
        {
            found.Add(Text(values, "TABLE_NAME")!);
        }

        return found;
    }

    /// <summary>
    /// The rule's Payors in cents. When the legacy shares add up to 100, the cents lost to rounding go to the largest share (the first
    /// one on ties), so they still do; otherwise they are kept as rounded, with Data Issue <c>payor-shares-not-100</c> (the arrangement
    /// is not ready to bill until fixed). A Payor whose Client wasn't migrated is left out, with Data Issue <c>payor-not-migrated</c>.
    /// </summary>
    private static List<PayorData> Shares(
        Rule rule, List<LegacyPayor> legacy, IReadOnlyDictionary<string, Guid> clientIds, IReadOnlyDictionary<Guid, ClientSummary> persons,
        ClientSummary client, Dictionary<string, List<(string Code, string Value)>> findings, string currency)
    {
        void Find(string code, string value) => (findings.TryGetValue(rule.Id, out var list) ? list : findings[rule.Id] = []).Add((code, value));
        var known = new List<(Guid Person, decimal Share)>();
        foreach (var payor in legacy)
        {
            if (clientIds.TryGetValue(payor.Client, out var id) && persons.TryGetValue(id, out var summary))
            {
                known.Add((summary.PersonId, payor.Share));
                Suggested(payor, currency, Find);
            }
            else
            {
                Find(MatterPayorIssues.PayorNotMigrated, payor.Client);
            }
        }

        if (known.Count == 0)
        {
            return [new PayorData(client.PersonId, null, 100m)];
        }

        var total = known.Sum(k => k.Share);
        var rounded = known.Select(k => Math.Round(k.Share, 2, MidpointRounding.AwayFromZero)).ToArray();
        if (Math.Abs(total - 100m) < 0.00001m)
        {
            var largest = Array.IndexOf(rounded, rounded.Max());
            rounded[largest] += 100m - rounded.Sum();
        }
        else
        {
            Find(MatterPayorIssues.PayorSharesNot100, total.ToString("0.#######", CultureInfo.InvariantCulture));
        }

        return known.Select((k, i) => new PayorData(k.Person, null, rounded[i])).ToList();
    }

    /// <summary>
    /// A rule Payor's own discount, currency and languages are suggestions LegalDesk 12 never applied (billing-arrangements §8): the
    /// screen fills them from the Client (<c>InheritConfig</c>, <c>ViewModel/Cadastro/BackOffice/Basico/DefaultBackOfficeRegraFaturamentoPagadorView.cs:49-55</c>;
    /// column comment "sugerido do cliente", BO:5595) and no LegalDesk 12 computation or issuing code reads them (the rule Payor is
    /// read only by the rules that validate its registration, <c>Rule/Faturamento/PercentualSomaPagador.cs</c> and
    /// <c>Rule/BackOffice/ValidaCadastroDefinitivoRegraFaturamento.cs</c>; the BackOffice engine has no discount policy,
    /// <c>.ia/BackOffice/07-o-que-nao-esta-pronto.md:29</c>). Migrating them as active overrides would change what the Payor is
    /// billed, so they stay in the Legacy Archive and each one that would have mattered is named by an informational Data Issue
    /// for the firm to opt in: a discount other than 0, and a currency or language other than the arrangement's.
    /// </summary>
    private static void Suggested(LegacyPayor payor, string currency, Action<string, string> find)
    {
        if (payor.Discount is { } d && d != 0m)
        {
            find(MatterPayorIssues.PayorSuggestedDiscountNotApplied, string.Create(CultureInfo.InvariantCulture, $"{payor.Client}: {d:0.##}%"));
        }

        var terms = new List<string>();
        if (payor.Currency?.Trim().ToUpperInvariant() is { Length: > 0 } c && c != currency)
        {
            terms.Add($"currency {c}");
        }

        // The arrangement migrates in Portuguese with the cover letter "same as the invoice" (pt-BR for both).
        static bool Portuguese(string language) => language.Trim().StartsWith("pt", StringComparison.OrdinalIgnoreCase);
        if (payor.InvoiceLanguage is { } invoice && !Portuguese(invoice))
        {
            terms.Add($"invoiceLanguage {invoice}");
        }

        if (payor.CoverLetterLanguage is { } letter && !Portuguese(letter))
        {
            terms.Add($"coverLetterLanguage {letter}");
        }

        if (terms.Count > 0)
        {
            find(MatterPayorIssues.PayorSuggestedTermsNotApplied, $"{payor.Client}: {string.Join(", ", terms)}");
        }
    }

    private static string ArrangementName(Rule rule)
    {
        var name = BillingArrangement.Normalize(rule.Name);
        return string.IsNullOrEmpty(name) ? $"Regra {rule.Id}"[..Math.Min(BillingArrangement.NameMaxLength, rule.Id.Length + 6)] : name[..Math.Min(name.Length, BillingArrangement.NameMaxLength)];
    }

    private static string? Clip(string? text) => text is { Length: > BillingArrangement.TextMaxLength } ? text[..BillingArrangement.TextMaxLength] : text;

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        values.GetValueOrDefault(column) is { } v and not DBNull && Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } s ? s : null;

    /// <summary>A LegalDesk 12 rule Payor: its Client, share and own values (currency and languages as ISO codes).</summary>
    private sealed record LegacyPayor(
        string Rule, string Client, decimal Share, decimal? Discount, string? Currency, string? InvoiceLanguage, string? CoverLetterLanguage);

    private sealed record Rule(
        string Id, string Name, string Client, string? Currency, bool BillsExpenses, bool BillsServices, bool Active, string? Narrative, string? Notes,
        string? CreatedAt, string? FeeTypeCode)
    {
        /// <summary>Billing Stopped per kind (<c>ENCERRAMENTO_COBRANCA_HON/_TAB/_DESP</c>, BO:4137-4139).</summary>
        public BillingStop Stop { get; init; } = new();

        /// <summary>The rule's office (<c>ID_ESCRITORIO</c>, BO:4124), its billing office; null when left blank.</summary>
        public string? Office { get; init; }

        /// <summary>Fees and success fees always; services with <c>COBRAR_TABELADO</c>; expenses with <c>COBRAR_DESPESA</c>.</summary>
        public IReadOnlyList<ItemKind> Kinds { get; } =
            [ItemKind.Fees, ItemKind.SuccessFees, .. BillsServices ? new[] { ItemKind.Services } : [], .. BillsExpenses ? new[] { ItemKind.Expenses } : []];
    }
}
